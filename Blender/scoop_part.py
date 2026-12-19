"""
Stardust: the Scoop (a gas intake, 3 x 3 x 1) look, built from code (run headless):
  blender -b --factory-startup --python Blender/scoop_part.py -- <out.fbx> [preview.png] [preview_front.png]

Every object is one mesh with one material, its vertices in the part's own space (metres, 1 m a block, centred on the part), so Unity can
give each the project's own materials by object name. The part's facing (Unity +Z) is Blender -Y here; up is +Z. The part fills
x and z from -1.5 to 1.5 and y (depth) from -0.5 (the intake face) to 0.5 (the back, which sits on the hull); nothing leaves that box.
- "ScoopFrame": the armoured square frame round the intake, its back plate, corner gussets and bolts (painted grey metal).
- "ScoopFunnel": the funnel walls going into the part, the square-to-round collar behind the frame and the throat floor (dark steel).
- "ScoopVanes": the guide vanes (twisted radial blades) and the bullet-shaped hub they hang from, inside the funnel (light steel).
- "ScoopPipes": the compressor ring, the conduits and flanges on the back plate (copper).
- "ScoopGlow": two thin rings that glow while scooping: the funnel's front lip and the inner throat (pale cyan-white).
"""
import bpy, bmesh, math, sys
from mathutils import Vector, Matrix

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = argv[0] if argv else "scoop_part.fbx"
PREVIEW = argv[1] if len(argv) > 1 else None
PREVIEW_FRONT = argv[2] if len(argv) > 2 else None

for o in list(bpy.data.objects): bpy.data.objects.remove(o, do_unlink=True)

def material(name, rgb, metallic=0.5, rough=0.5, emit=None):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes.get("Principled BSDF")
    b.inputs["Base Color"].default_value = (*rgb, 1)
    b.inputs["Metallic"].default_value = metallic
    b.inputs["Roughness"].default_value = rough
    if emit:
        b.inputs["Emission Color"].default_value = (*emit, 1)
        b.inputs["Emission Strength"].default_value = 4.0
    return m

MATS = {
    "frame": material("ScoopFrame", (0.36, 0.38, 0.40), 0.7, 0.5),
    "funnel": material("ScoopFunnel", (0.06, 0.065, 0.08), 0.8, 0.4),
    "vanes": material("ScoopVanes", (0.75, 0.77, 0.82), 0.95, 0.3),
    "copper": material("ScoopPipes", (0.80, 0.45, 0.22), 0.95, 0.35),
    "glow": material("ScoopGlow", (0.7, 0.95, 1.0), 0.0, 0.3, (0.6, 0.9, 1.0)),
}

class Builder:
    """Collects pieces into one bmesh, then makes one object of them."""
    def __init__(self, name, mat):
        self.name, self.mat, self.bm = name, mat, bmesh.new()

    def add(self, verts_faces_fn, matrix):
        tmp = bmesh.new()
        verts_faces_fn(tmp)
        bmesh.ops.transform(tmp, matrix=matrix, verts=tmp.verts)
        me = bpy.data.meshes.new("tmp"); tmp.to_mesh(me); tmp.free()
        self.bm.from_mesh(me); bpy.data.meshes.remove(me)

    def box(self, size, at=(0, 0, 0), bevel=0.0, rot=None):
        def fn(bm):
            bmesh.ops.create_cube(bm, size=1.0)
            bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
            if bevel > 0:
                bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=2, affect='EDGES', profile=0.5)
        m = Matrix.Translation(Vector(at)) @ (rot.to_4x4() if rot else Matrix.Identity(4))
        self.add(fn, m)

    def cyl(self, radius, depth, at=(0, 0, 0), axis='Z', segs=32, radius2=None):
        def fn(bm):
            bmesh.ops.create_cone(bm, cap_ends=True, segments=segs, radius1=radius, radius2=radius if radius2 is None else radius2, depth=depth)
        rot = {'Z': Matrix.Identity(4), 'X': Matrix.Rotation(math.pi / 2, 4, 'Y'), 'Y': Matrix.Rotation(math.pi / 2, 4, 'X')}[axis]
        self.add(fn, Matrix.Translation(Vector(at)) @ rot)

    def torus(self, major, minor, at=(0, 0, 0), axis='Z', segs=48, rings=16):
        def fn(bm):
            grid = []
            for i in range(segs):
                a = 2 * math.pi * i / segs
                c = Vector((math.cos(a) * major, math.sin(a) * major, 0))
                radial = Vector((math.cos(a), math.sin(a), 0))
                grid.append([bm.verts.new(c + radial * math.cos(2 * math.pi * j / rings) * minor + Vector((0, 0, math.sin(2 * math.pi * j / rings) * minor))) for j in range(rings)])
            for i in range(segs):
                r0, r1 = grid[i], grid[(i + 1) % segs]
                for j in range(rings):
                    bm.faces.new((r0[j], r1[j], r1[(j + 1) % rings], r0[(j + 1) % rings]))
        rot = {'Z': Matrix.Identity(4), 'X': Matrix.Rotation(math.pi / 2, 4, 'Y'), 'Y': Matrix.Rotation(math.pi / 2, 4, 'X')}[axis]
        self.add(fn, Matrix.Translation(Vector(at)) @ rot)

    def loft(self, rings_fn):
        """rings_fn() -> a list of rings (lists of Vectors, equal counts), joined in a loop both ways: a closed solid."""
        def fn(bm):
            rings = [[bm.verts.new(p) for p in ring] for ring in rings_fn()]
            n = len(rings[0])
            for i in range(len(rings)):
                r0, r1 = rings[i], rings[(i + 1) % len(rings)]
                for j in range(n):
                    bm.faces.new((r0[j], r0[(j + 1) % n], r1[(j + 1) % n], r1[j]))
        self.add(fn, Matrix.Identity(4))

    def prism(self, poly, thick, matrix):
        """A flat polygon (x, y pairs) extruded +-thick/2 along z, then transformed."""
        def fn(bm):
            a = [bm.verts.new((x, y, -thick / 2)) for x, y in poly]
            b = [bm.verts.new((x, y, thick / 2)) for x, y in poly]
            n = len(poly)
            bm.faces.new(a); bm.faces.new(list(reversed(b)))
            for j in range(n):
                bm.faces.new((a[j], a[(j + 1) % n], b[(j + 1) % n], b[j]))
        self.add(fn, matrix)

    def finish(self):
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)
        me = bpy.data.meshes.new(self.name)
        self.bm.to_mesh(me); self.bm.free()
        me.materials.append(MATS[self.mat])
        ob = bpy.data.objects.new(self.name, me)
        bpy.context.scene.collection.objects.link(ob)
        for poly in me.polygons: poly.use_smooth = False
        return ob

made = []
SEG = 40

def circle(r, y, n=SEG):
    return [Vector((r * math.cos(2 * math.pi * j / n), y, r * math.sin(2 * math.pi * j / n))) for j in range(n)]

def square(h, y, n=SEG):
    """The same n angles as circle(), but on a square of half-size h."""
    out = []
    for j in range(n):
        a = 2 * math.pi * j / n
        c, s = math.cos(a), math.sin(a)
        k = h / max(abs(c), abs(s))
        out.append(Vector((c * k, y, s * k)))
    return out

def revolve(profile):
    """Profile of (radius, y) points (a closed loop) revolved round the Y axis."""
    return lambda: [circle(r, y) for r, y in profile]

# ------------------------------------------------------------------ ScoopFrame: front is -Y
OUTER, BORDER, HOLE = 1.49, 0.29, 1.2          # outer half-size, border width, half-size of the opening
FRONT, SHELF, BACKY = -0.46, 0.30, 0.42        # frame front face, where the frame meets the back plate, back plate's rear face
frame = Builder("ScoopFrame", "frame")
mid = (FRONT + SHELF) / 2
for sz in (-1, 1):
    frame.box((2 * OUTER, SHELF - FRONT, BORDER), at=(0, mid, sz * (HOLE + BORDER / 2)), bevel=0.03)
for sx in (-1, 1):
    frame.box((BORDER, SHELF - FRONT, 2 * HOLE), at=(sx * (HOLE + BORDER / 2), mid, 0), bevel=0.03)
frame.box((2 * OUTER, BACKY - SHELF, 2 * OUTER), at=(0, (SHELF + BACKY) / 2, 0), bevel=0.03)     # back plate
for sx in (-1, 1):            # corner gussets and bolts on the frame's front face (front at -0.46, they reach -0.50)
    for sz in (-1, 1):
        frame.box((0.4, 0.04, 0.4), at=(sx * 1.29, -0.48, sz * 1.29), bevel=0.015)
        frame.cyl(0.055, 0.02, at=(sx * 1.29, -0.49, sz * 1.29), axis='Y', segs=10)
    for k in (-0.6, 0.0, 0.6):
        frame.cyl(0.04, 0.04, at=(sx * 1.345, -0.48, k), axis='Y', segs=8)
        frame.cyl(0.04, 0.04, at=(k, -0.48, sx * 1.345), axis='Y', segs=8)
made.append(frame.finish())

# ------------------------------------------------------------------ ScoopFunnel: dark walls going in, a collar from the square to the round
funnel = Builder("ScoopFunnel", "funnel")
funnel.loft(revolve([(1.12, -0.40), (0.95, -0.15), (0.72, 0.05), (0.55, 0.26),      # inner wall, front to back
                     (0.63, 0.26), (0.80, 0.05), (1.03, -0.15), (1.20, -0.40)]))      # outer wall, back to front
funnel.loft(lambda: [circle(1.12, -0.40), square(HOLE, -0.40), square(HOLE, -0.30), circle(1.12, -0.30)])   # corner collar
funnel.cyl(0.62, 0.06, at=(0, 0.27, 0), axis='Y', segs=SEG)          # the throat's dark floor
made.append(funnel.finish())

# ------------------------------------------------------------------ ScoopVanes: twisted radial blades round a bullet hub
vanes = Builder("ScoopVanes", "vanes")
vanes.cyl(0.2, 0.5, at=(0, -0.10, 0), axis='Y', segs=24, radius2=0.0)    # the nose, tip toward the front
vanes.cyl(0.2, 0.14, at=(0, 0.22, 0), axis='Y', segs=24)
BLADES = 10
for k in range(BLADES):
    a = 2 * math.pi * k / BLADES
    m = Matrix.Rotation(a, 4, 'Y') @ Matrix.Rotation(math.radians(22), 4, 'X')      # twist about the radial axis, then spread round Y
    # flat polygon (radius, y) hugging the funnel wall at its outer edge; x is the radius, y the depth, z (thickness) the tangent
    vanes.prism([(0.15, -0.14), (0.98, -0.28), (0.74, 0.04), (0.60, 0.22), (0.15, 0.22)], 0.04, m)
made.append(vanes.finish())

# ------------------------------------------------------------------ ScoopPipes: compressor ring and conduits on the back plate (rear face is y = 0.5)
pipes = Builder("ScoopPipes", "copper")
PY = 0.42
pipes.torus(0.85, 0.06, at=(0, PY, 0), axis='Y', segs=40, rings=6)          # compressor ring
pipes.torus(0.55, 0.05, at=(0, PY, 0), axis='Y', segs=32, rings=6)
for s in (-1, 1):             # conduits out to the edges, horizontal and vertical
    pipes.cyl(0.06, 0.6, at=(s * 1.15, PY, 0), axis='X', segs=12)
    pipes.cyl(0.06, 0.6, at=(0, PY, s * 1.15), axis='Z', segs=12)
    pipes.cyl(0.075, 0.1, at=(s * 1.44, PY, 0), axis='X', segs=12)          # end flanges
    pipes.cyl(0.075, 0.1, at=(0, PY, s * 1.44), axis='Z', segs=12)
for k in range(4):            # clamps on the ring
    a = k * math.pi / 2 + math.pi / 4
    pipes.box((0.16, 0.14, 0.16), at=(math.cos(a) * 0.85, PY, math.sin(a) * 0.85), bevel=0.02, rot=Matrix.Rotation(a, 3, 'Y'))
made.append(pipes.finish())

# ------------------------------------------------------------------ ScoopGlow: the funnel's front lip and the inner throat
glow = Builder("ScoopGlow", "glow")
glow.torus(1.1, 0.03, at=(0, -0.38, 0), axis='Y', segs=SEG + 8, rings=6)
glow.torus(0.6, 0.04, at=(0, 0.18, 0), axis='Y', segs=SEG, rings=6)
made.append(glow.finish())

# ------------------------------------------------------------------ measure
lo, hi = Vector((9e9,) * 3), Vector((-9e9,) * 3)
for o in made:
    me = o.data
    me.calc_loop_triangles()
    print("[scoop] %-12s %5d tris, %5d verts" % (o.name, len(me.loop_triangles), len(me.vertices)))
    for v in me.vertices:
        for i in range(3):
            lo[i] = min(lo[i], v.co[i]); hi[i] = max(hi[i], v.co[i])
print("[scoop] total tris", sum(len(o.data.loop_triangles) for o in made))
print("[scoop] bounds min", tuple(round(x, 4) for x in lo), "max", tuple(round(x, 4) for x in hi))
print("[scoop] inside 3x3x1 box:", all(abs(lo[i]) <= (1.5, 0.5, 1.5)[i] + 1e-6 and abs(hi[i]) <= (1.5, 0.5, 1.5)[i] + 1e-6 for i in range(3)))

# ------------------------------------------------------------------ export
bpy.ops.object.select_all(action='DESELECT')
for o in made: o.select_set(True)
bpy.context.view_layer.objects.active = made[0]
bpy.ops.export_scene.fbx(filepath=OUT, use_selection=True, object_types={'MESH'}, axis_forward='-Z', axis_up='Y',
                         apply_scale_options='FBX_SCALE_ALL', bake_space_transform=True, mesh_smooth_type='FACE', add_leaf_bones=False)
print("[scoop] wrote", OUT)

# ------------------------------------------------------------------ previews
def look_at(ob, target=(0, 0, 0)):
    d = Vector(target) - ob.location
    ob.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()

def render(loc, path, lens=50):
    s = bpy.context.scene
    cam = bpy.data.objects.get("Cam")
    if cam is None:
        cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); s.collection.objects.link(cam)
    cam.location = loc; look_at(cam); cam.data.lens = lens
    s.camera = cam
    s.render.filepath = path
    bpy.ops.render.render(write_still=True)
    print("[scoop] preview", path)

if PREVIEW or PREVIEW_FRONT:
    s = bpy.context.scene
    # lights are in front of the part (-Y) so the intake is lit
    for name, energy, rot in (("Sun", 4, (50, 0, 25)), ("Fill", 1.5, (75, 0, -70))):
        l = bpy.data.objects.new(name, bpy.data.lights.new(name, 'SUN')); l.data.energy = energy
        l.rotation_euler = tuple(math.radians(x) for x in rot)
        s.collection.objects.link(l)
    engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties['engine'].enum_items]
    s.render.engine = 'BLENDER_EEVEE' if 'BLENDER_EEVEE' in engines else 'BLENDER_EEVEE_NEXT'
    s.render.resolution_x, s.render.resolution_y = 900, 800
    if s.world is None: s.world = bpy.data.worlds.new("World")
    s.world.use_nodes = True
    s.world.node_tree.nodes["Background"].inputs[0].default_value = (0.05, 0.06, 0.08, 1)
    if PREVIEW: render((3.6, -6.2, 3.2), PREVIEW)
    if PREVIEW_FRONT: render((0, -9.0, 0), PREVIEW_FRONT, lens=60)
