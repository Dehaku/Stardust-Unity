"""
Stardust: the Fusion converter and Fission converter looks, built from code (run headless):
  blender -b --factory-startup --python Blender/converter_parts.py -- <out.fbx> [preview folder] [ReactorParts.fbx or -] [views]
(ReactorParts.fbx shows the generators beside them; views, e.g. fusion_front,together, renders only those)

Every object is one mesh with one material, its vertices in the part's own space (metres, 1 m a block, centred on the part), so Unity can
give each the project's own materials, as with reactor_parts.py. The part's facing (Unity +Z) is Blender -Y here; up is +Z. Both parts are
3 x 3 x 3 and stay inside their box (checked at the end).
- Fusion converter, two become one: an injector from each side fires into one caged reaction chamber.
  "FusionConvFrame" (base, side walls, top beams), "FusionConvDark" (tungsten armour, power cabinets, collars), "FusionConvSteel" (injector
  barrels, the chamber's cage, pipes), "FusionConvCoils" (magnet rings, bus bars), "FusionConvGlow" (the reaction and the two beams).
- Fission converter, one becomes two: a barrel at the top fires down into a core, which splits into two caged vessels below.
  "FissionConvFrame" (the lead shield), "FissionConvDark" (vessel caps, control rods, collars), "FissionConvSteel" (barrel, ducts, cages),
  "FissionConvCoils" (magnet rings, bus bars), "FissionConvGlow" (the core, the ducts' sight glasses and the two fragments).
The glow is the view's flame: it is scaled about its own centre, so it is symmetrical about it.
"""
import bpy, bmesh, math, os, sys
from mathutils import Vector, Matrix

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = argv[0] if argv else "converter_parts.fbx"
PREVIEW = argv[1] if len(argv) > 1 else None
GENERATORS = argv[2] if len(argv) > 2 and argv[2] != "-" else None
VIEWS = argv[3].split(",") if len(argv) > 3 else None        # e.g. fusion_front,together: only these

for o in list(bpy.data.objects): bpy.data.objects.remove(o, do_unlink=True)

def material(name, rgb, metallic=0.5, rough=0.5, emit=None, strength=4.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes.get("Principled BSDF")
    b.inputs["Base Color"].default_value = (*rgb, 1)
    b.inputs["Metallic"].default_value = metallic
    b.inputs["Roughness"].default_value = rough
    if emit:
        b.inputs["Emission Color"].default_value = (*emit, 1)
        b.inputs["Emission Strength"].default_value = strength
    return m

MATS = {
    "fusion_body": material("FusionConvBody", (0.40, 0.38, 0.50), 0.7, 0.5),
    "fission_body": material("FissionConvBody", (0.34, 0.38, 0.33), 0.7, 0.55),
    "dark": material("Dark", (0.07, 0.075, 0.09), 0.7, 0.42),
    "steel": material("Steel", (0.72, 0.74, 0.80), 0.95, 0.3),
    "copper": material("Copper", (0.80, 0.42, 0.20), 0.95, 0.35),
    "fusion_glow": material("FusionConvGlow", (0.35, 0.08, 0.75), 0.0, 0.4, (0.50, 0.10, 1.0), 1.6),
    "fission_glow": material("FissionConvGlow", (0.15, 0.55, 0.05), 0.0, 0.4, (0.22, 1.0, 0.04), 1.1),
}

AXIS = {'Z': Matrix.Identity(4), 'X': Matrix.Rotation(math.pi / 2, 4, 'Y'), 'Y': Matrix.Rotation(math.pi / 2, 4, 'X')}

class Builder:
    """Collects pieces into one bmesh, then makes one object of them."""
    def __init__(self, name, mat):
        self.name, self.mat, self.bm = name, mat, bmesh.new()

    def add(self, fn, matrix):
        tmp = bmesh.new()
        fn(tmp)
        bmesh.ops.recalc_face_normals(tmp, faces=tmp.faces)
        bmesh.ops.transform(tmp, matrix=matrix, verts=tmp.verts)
        me = bpy.data.meshes.new("tmp"); tmp.to_mesh(me); tmp.free()
        self.bm.from_mesh(me); bpy.data.meshes.remove(me)

    def box(self, size, at=(0, 0, 0), bevel=0.0, rot=None):
        def fn(bm):
            bmesh.ops.create_cube(bm, size=1.0)
            bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
            if bevel > 0: bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=1, affect='EDGES', profile=0.5)
        self.add(fn, Matrix.Translation(Vector(at)) @ (rot.to_4x4() if rot else Matrix.Identity(4)))

    def prism(self, points, depth, at=(0, 0, 0), bevel=0.0):
        """A flat outline in X and Z, given depth along Y."""
        def fn(bm):
            f = bm.faces.new([bm.verts.new((x, -depth / 2, z)) for x, z in points])
            r = bmesh.ops.extrude_face_region(bm, geom=[f])
            bmesh.ops.translate(bm, vec=(0, depth, 0), verts=[v for v in r['geom'] if isinstance(v, bmesh.types.BMVert)])
            if bevel > 0: bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=1, affect='EDGES', profile=0.5)
        self.add(fn, Matrix.Translation(Vector(at)))

    def cyl(self, radius, depth, at=(0, 0, 0), axis='Z', segs=24, radius2=None):
        def fn(bm): bmesh.ops.create_cone(bm, cap_ends=True, segments=segs, radius1=radius, radius2=radius if radius2 is None else radius2, depth=depth)
        self.add(fn, Matrix.Translation(Vector(at)) @ AXIS[axis])

    def rod(self, a, b, radius, segs=12, radius2=None):
        """A cylinder (or cone) from a to b."""
        a, b = Vector(a), Vector(b)
        def fn(bm): bmesh.ops.create_cone(bm, cap_ends=True, segments=segs, radius1=radius, radius2=radius if radius2 is None else radius2, depth=(b - a).length)
        self.add(fn, Matrix.Translation((a + b) / 2) @ (b - a).to_track_quat('Z', 'Y').to_matrix().to_4x4())

    def ring(self, inner, outer, depth, at=(0, 0, 0), axis='Z', segs=28, direction=None, bevel=0.0):
        """A flat-sided ring (a washer): what the magnet coils and collars are made of."""
        def fn(bm):
            loops = []
            for r, z in ((inner, -depth / 2), (outer, -depth / 2), (outer, depth / 2), (inner, depth / 2)):
                loops.append([bm.verts.new((math.cos(2 * math.pi * i / segs) * r, math.sin(2 * math.pi * i / segs) * r, z)) for i in range(segs)])
            for k in range(4):
                p, q = loops[k], loops[(k + 1) % 4]
                for i in range(segs): bm.faces.new((p[i], p[(i + 1) % segs], q[(i + 1) % segs], q[i]))
            if bevel > 0:
                edges = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > 1.0]
                bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=1, affect='EDGES', profile=0.5)
        rot = Vector(direction).to_track_quat('Z', 'Y').to_matrix().to_4x4() if direction else AXIS[axis]
        self.add(fn, Matrix.Translation(Vector(at)) @ rot)

    def torus(self, major, minor, at=(0, 0, 0), rot=None, segs=28, rings=6):
        def fn(bm):
            grid = []
            for i in range(segs):
                a = 2 * math.pi * i / segs
                radial = Vector((math.cos(a), math.sin(a), 0))
                grid.append([bm.verts.new(radial * (major + math.cos(2 * math.pi * j / rings) * minor) + Vector((0, 0, math.sin(2 * math.pi * j / rings) * minor))) for j in range(rings)])
            for i in range(segs):
                p, q = grid[i], grid[(i + 1) % segs]
                for j in range(rings): bm.faces.new((p[j], q[j], q[(j + 1) % rings], p[(j + 1) % rings]))
        self.add(fn, Matrix.Translation(Vector(at)) @ (rot if rot else Matrix.Identity(4)))

    def ball(self, radius, at=(0, 0, 0), segs=32):
        self.add(lambda bm: bmesh.ops.create_uvsphere(bm, u_segments=segs, v_segments=segs // 2, radius=radius), Matrix.Translation(Vector(at)))

    def pipe(self, points, radius, segs=10):
        """Straight runs with a ball at each bend."""
        for a, b in zip(points, points[1:]): self.rod(a, b, radius, segs)
        for p in points[1:-1]: self.ball(radius * 1.02, p, segs=segs)

    def finish(self):
        me = bpy.data.meshes.new(self.name)
        self.bm.to_mesh(me); self.bm.free()
        me.materials.append(MATS[self.mat])
        for poly in me.polygons: poly.use_smooth = True
        me.set_sharp_from_angle(angle=math.radians(35))     # round things round, edges crisp
        ob = bpy.data.objects.new(self.name, me)
        bpy.context.scene.collection.objects.link(ob)
        return ob

made = []

# ------------------------------------------------------------------ Fusion converter: ->( o )<-
frame, dark = Builder("FusionConvFrame", "fusion_body"), Builder("FusionConvDark", "dark")
steel, coils = Builder("FusionConvSteel", "steel"), Builder("FusionConvCoils", "copper")
glow = Builder("FusionConvGlow", "fusion_glow")
C = Vector((0, -0.1, 0.12))         # the chamber's middle

frame.box((2.96, 2.96, 0.32), at=(0, 0, -1.32), bevel=0.05)
for s in (-1, 1):                    # side walls with cut corners, holding the injectors
    wall = [(-1.44, -1.2), (1.44, -1.2), (1.44, 0.75), (0.8, 1.44), (-0.8, 1.44), (-1.44, 0.75)]
    b = Builder("tmp", "dark"); b.prism(wall, 0.2, bevel=0.03)
    me = bpy.data.meshes.new("tmp"); b.bm.to_mesh(me); b.bm.free()
    me.transform(Matrix.Translation((s * 1.36, 0, 0)) @ Matrix.Rotation(math.pi / 2, 4, 'Z'))
    frame.bm.from_mesh(me); bpy.data.meshes.remove(me)
for sy in (-0.72, 0.72):             # beams across the top
    frame.box((2.6, 0.2, 0.2), at=(0, sy, 1.34), bevel=0.03)
frame.box((0.9, 1.3, 0.16), at=(0, 0, 1.36), bevel=0.03)
frame.box((2.5, 0.16, 1.5), at=(0, 1.36, -0.4), bevel=0.03)          # back wall, low

for s in (-1, 1):                    # an injector from each side: stepped barrel, magnets, collar on the wall
    x = lambda d: (C.x + s * d, C.y, C.z)
    steel.rod(x(1.32), x(0.98), 0.5, 32)
    steel.rod(x(1.0), x(0.6), 0.36, 32, radius2=0.17)
    dark.ring(0.44, 0.66, 0.12, at=x(1.24), axis='X', segs=28, bevel=0.02)
    for d, r in ((1.09, 0.6), (0.94, 0.52), (0.79, 0.44)):
        coils.ring(r - 0.17, r, 0.1, at=x(d), axis='X', segs=28, bevel=0.02)
    for k in range(8):               # the collar's bolts
        a = math.pi / 8 + k * math.pi / 4
        steel.cyl(0.035, 0.05, at=(C.x + s * 1.17, C.y + math.cos(a) * 0.56, C.z + math.sin(a) * 0.56), axis='X', segs=6)
    glow.rod(x(0.66), x(0.3), 0.085, 16)                              # the beam
    # the outside of the wall: a port where the element goes in
    dark.ring(0.26, 0.44, 0.06, at=(s * 1.46, C.y, C.z), axis='X', segs=28)
    steel.cyl(0.26, 0.04, at=(s * 1.46, C.y, C.z), axis='X', segs=32)
    for sy in (-1, 1):               # armour strips on the wall
        dark.box((0.04, 0.34, 1.0), at=(s * 1.465, sy * 0.98, -0.45), bevel=0.01)

glow.ball(0.36, C, segs=20)
for a in (math.pi / 4, -math.pi / 4):   # the cage: two slanted hoops and one upright, so the reaction shows between them
    steel.torus(0.62, 0.045, at=C, rot=Matrix.Rotation(a, 4, 'X'), segs=32)
steel.torus(0.62, 0.05, at=C, rot=AXIS['X'], segs=32)
for s in (-1, 1): steel.torus(0.5, 0.035, at=C + Vector((s * 0.36, 0, 0)), rot=AXIS['X'], segs=28)
for s in (-1, 1):                    # compression magnets above and below
    coils.ring(0.2, 0.46, 0.12, at=(C.x, C.y, C.z + s * 0.76), segs=28, bevel=0.02)
    coils.ring(0.2, 0.38, 0.1, at=(C.x, C.y, C.z + s * 0.9), segs=28, bevel=0.02)
steel.cyl(0.2, 0.5, at=(C.x, C.y, 1.06), segs=24)
steel.cyl(0.24, 0.55, at=(C.x, C.y, -0.92), segs=24)                  # the pedestal: what was made leaves down it
dark.cyl(0.52, 0.12, at=(C.x, C.y, -1.12), segs=32, radius2=0.42)
steel.rod((0, -0.1, -0.88), (0, -1.42, -0.88), 0.13, 20)              # and out of the front
dark.ring(0.12, 0.25, 0.1, at=(0, -1.42, -0.88), axis='Y', segs=20, bevel=0.015)
frame.prism([(-0.34, -1.2), (0.34, -1.2), (0.16, -0.88), (-0.16, -0.88)], 0.16, at=(0, -1.18, 0), bevel=0.02)   # its saddle
for s in (-1, 1):                    # the back: two louvred panels and a power inlet between them
    dark.box((0.8, 0.04, 1.2), at=(s * 0.78, 1.455, -0.4), bevel=0.012)
    for k in range(7): steel.box((0.62, 0.03, 0.05), at=(s * 0.78, 1.475, -0.85 + k * 0.15))
dark.ring(0.13, 0.27, 0.07, at=(0, 1.455, -0.4), axis='Y', segs=20, bevel=0.012)
coils.cyl(0.13, 0.05, at=(0, 1.455, -0.4), axis='Y', segs=24)

for sx in (-0.74, 0, 0.74):          # power cabinets at the back, with bus bars over the top
    dark.box((0.62, 0.36, 1.5), at=(sx, 1.12, -0.42), bevel=0.03)
    for k in range(5): steel.box((0.44, 0.02, 0.05), at=(sx, 0.935, -0.9 + k * 0.13))
    coils.box((0.1, 0.1, 0.35), at=(sx - 0.14, 1.12, 0.48)); coils.box((0.1, 0.1, 0.35), at=(sx + 0.14, 1.12, 0.48))
for dy, z in ((-0.02, 0.62),): coils.box((2.3, 0.14, 0.08), at=(0, 1.12 + dy, z), bevel=0.01)
for s in (-1, 1): coils.pipe([(s * 1.1, 1.12, 0.62), (s * 1.1, 0.6, 0.62), (s * 1.09, 0.44, C.z + 0.3)], 0.05, segs=8)
for b in (frame, dark, steel, coils, glow): made.append(b.finish())

# ------------------------------------------------------------------ Fission converter: one above, two below
frame, dark = Builder("FissionConvFrame", "fission_body"), Builder("FissionConvDark", "dark")
steel, coils = Builder("FissionConvSteel", "steel"), Builder("FissionConvCoils", "copper")
glow = Builder("FissionConvGlow", "fission_glow")
Y = -0.35                            # the works stand near the open front
CORE = Vector((0, Y, 0.18))
ENDS = [Vector((s * 0.82, Y, -0.72)) for s in (-1, 1)]

frame.box((2.96, 2.96, 0.3), at=(0, 0, -1.33), bevel=0.05)
frame.box((2.96, 2.96, 0.26), at=(0, 0, 1.33), bevel=0.05)
frame.box((2.7, 1.1, 2.5), at=(0, 0.88, 0), bevel=0.06)              # the lead shield, thick at the back
for s in (-1, 1):
    frame.box((0.26, 2.5, 2.5), at=(s * 1.33, 0.1, 0), bevel=0.05)
    wedge = [(s * 1.25, 1.22), (s * 0.66, 1.22), (s * 1.25, 0.3)]     # braces in the top corners
    frame.prism(wedge if s < 0 else wedge[::-1], 0.5, at=(0, Y + 0.1, 0), bevel=0.02)
    for k in (-0.75, 0.0, 0.75):     # ribs on the shield's outside, with rivets
        dark.box((0.05, 0.16, 2.3), at=(s * 1.465, k + 0.1, 0), bevel=0.015)
    for ky in (-0.37, 0.37):
        for kz in range(6): steel.cyl(0.035, 0.03, at=(s * 1.468, ky + 0.1, -0.95 + kz * 0.38), axis='X', segs=6)
frame.prism([(-0.3, -1.2), (0.3, -1.2), (0, -0.42)], 0.7, at=(0, Y, 0), bevel=0.03)      # the wedge that parts the two streams

steel.cyl(0.3, 0.9, at=(0, Y, 0.85), segs=32)                         # the barrel
steel.cyl(0.3, 0.16, at=(0, Y, 0.5), segs=32, radius2=0.3)
dark.cyl(0.52, 0.14, at=(0, Y, 1.17), segs=32)
for z in (1.02, 0.86, 0.70): coils.ring(0.28, 0.5 - (1.02 - z) * 0.3, 0.1, at=(0, Y, z), segs=28, bevel=0.02)

glow.ball(0.33, CORE, segs=20)
steel.torus(0.47, 0.06, at=CORE, rot=AXIS['Y'], segs=32)              # the core's hoops
steel.torus(0.47, 0.04, at=CORE, rot=AXIS['X'], segs=32)
steel.torus(0.44, 0.04, at=CORE + Vector((0, 0, 0.12)), segs=32)
for end in ENDS:
    d = (end - CORE).normalized()
    a, b = CORE + d * 0.44, end - d * 0.34
    steel.rod(a, a + (b - a) * 0.3, 0.17, 24); steel.rod(a + (b - a) * 0.7, b, 0.17, 24)         # a duct, with a sight glass in its middle
    glow.rod(a + (b - a) * 0.28, a + (b - a) * 0.72, 0.12, 20)
    for t in (0.26, 0.74): dark.ring(0.12, 0.225, 0.07, at=a + (b - a) * t, direction=d, segs=20, bevel=0.012)
    coils.ring(0.16, 0.27, 0.08, at=a + (b - a) * 0.0, direction=d, segs=20, bevel=0.015)
    glow.ball(0.21, end, segs=14)                                     # a fragment in its caged vessel
    dark.cyl(0.38, 0.16, at=end + Vector((0, 0, -0.38)), segs=32)
    dark.cyl(0.36, 0.1, at=end + Vector((0, 0, 0.3)), segs=32, radius2=0.26)
    for k in range(8):
        q = math.pi / 8 + k * math.pi / 4
        steel.cyl(0.026, 0.62, at=end + Vector((math.cos(q) * 0.32, math.sin(q) * 0.32, -0.04)), segs=6)
    steel.ring(0.29, 0.35, 0.05, at=end + Vector((0, 0, -0.06)), segs=28)
    # each part leaves by its own port in the front
    steel.rod((end.x, Y - 0.2, -0.97), (end.x, -1.42, -0.97), 0.1, 16)
    dark.ring(0.1, 0.2, 0.09, at=(end.x, -1.43, -0.97), axis='Y', segs=20, bevel=0.012)

for sx in (-0.95, 0.95):             # boron control rods through the lid
    for sy in (0.35, 0.95):
        steel.cyl(0.05, 0.3, at=(sx, sy, 1.33), segs=12)
        dark.cyl(0.13, 0.05, at=(sx, sy, 1.47), segs=16)
for sx in (-0.45, 0.45):             # power: bus bars over the lid to the barrel
    coils.box((0.12, 1.5, 0.05), at=(sx, 0.55, 1.46), bevel=0.01)
dark.box((1.2, 0.3, 0.07), at=(0, 1.25, 1.46), bevel=0.02)
dark.cyl(0.36, 0.06, at=(0, Y, 1.454), segs=32); steel.cyl(0.24, 0.02, at=(0, Y, 1.485), segs=32)                # where the element goes in
for s in (-1, 1):                    # back panels
    dark.box((0.8, 0.04, 1.9), at=(s * 0.8, 1.445, 0), bevel=0.012)
    for k in range(3): steel.box((0.6, 0.03, 0.05), at=(s * 0.8, 1.47, -0.75 + k * 0.12))
dark.ring(0.13, 0.27, 0.07, at=(0, 1.455, 0.6), axis='Y', segs=20, bevel=0.012)
coils.cyl(0.13, 0.05, at=(0, 1.455, 0.6), axis='Y', segs=24)
coils.box((0.12, 0.03, 0.62), at=(0, 1.45, 0.96), bevel=0.008)
for b in (frame, dark, steel, coils, glow): made.append(b.finish())

# ------------------------------------------------------------------ checks and export
ok = True
for o in made:
    lo = [min(v.co[i] for v in o.data.vertices) for i in range(3)]; hi = [max(v.co[i] for v in o.data.vertices) for i in range(3)]
    tris = sum(len(p.vertices) - 2 for p in o.data.polygons)
    inside = min(lo) >= -1.5001 and max(hi) <= 1.5001
    ok &= inside
    print(f"[converter] {o.name:18} {tris:6} tris  x {lo[0]:+.2f}..{hi[0]:+.2f}  y {lo[1]:+.2f}..{hi[1]:+.2f}  z {lo[2]:+.2f}..{hi[2]:+.2f}  {'ok' if inside else 'OUTSIDE ITS BOX'}")
print("[converter] all inside 3 x 3 x 3:", ok)

bpy.ops.object.select_all(action='DESELECT')
for o in made: o.select_set(True)
bpy.context.view_layer.objects.active = made[0]
bpy.ops.export_scene.fbx(filepath=OUT, use_selection=True, object_types={'MESH'}, axis_forward='-Z', axis_up='Y',
                         apply_scale_options='FBX_SCALE_ALL', bake_space_transform=True, mesh_smooth_type='FACE', add_leaf_bones=False)
print("[converter] wrote", OUT)

if PREVIEW:
    os.makedirs(PREVIEW, exist_ok=True)
    s = bpy.context.scene
    engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties['engine'].enum_items]
    s.render.engine = 'BLENDER_EEVEE' if 'BLENDER_EEVEE' in engines else 'BLENDER_EEVEE_NEXT'
    if s.world is None: s.world = bpy.data.worlds.new("World")
    s.world.use_nodes = True
    s.world.node_tree.nodes["Background"].inputs[0].default_value = (0.16, 0.17, 0.19, 1)
    s.view_settings.view_transform = 'AgX'
    def light(name, kind, energy, at, size=3.0, colour=(1, 1, 1)):
        d = bpy.data.lights.new(name, kind); d.energy = energy; d.color = colour
        if kind == 'AREA': d.size = size
        ob = bpy.data.objects.new(name, d); ob.location = at
        ob.rotation_euler = (Vector((0, 0, 0)) - Vector(at)).to_track_quat('-Z', 'Y').to_euler()
        s.collection.objects.link(ob); return ob
    light("Key", 'SUN', 4.0, (-4, -9, 6)); light("Rim", 'SUN', 2.5, (6, 7, 5), colour=(0.8, 0.88, 1)); light("Fill", 'SUN', 1.6, (8, -8, 1))
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); s.collection.objects.link(cam); s.camera = cam
    def shot(name, target, direction, distance, lens, size):
        if VIEWS and name not in VIEWS: return
        cam.location = Vector(target) + Vector(direction).normalized() * distance
        cam.rotation_euler = (-Vector(direction)).to_track_quat('-Z', 'Y').to_euler()
        cam.data.lens = lens
        s.render.resolution_x, s.render.resolution_y = size
        s.render.filepath = os.path.join(PREVIEW, name + ".png")
        bpy.ops.render.render(write_still=True)
    fusion = [o for o in made if o.name.startswith("FusionConv")]; fission = [o for o in made if o.name.startswith("FissionConv")]
    def show(objs):
        for o in made: o.hide_render = o not in objs
    for name, objs in (("fusion", fusion), ("fission", fission)):
        show(objs)
        shot(name + "_front", (0, 0, 0), (0.55, -1, 0.42), 8.2, 62, (1000, 1000))
        shot(name + "_back", (0, 0, 0), (-0.7, 1, 0.5), 8.2, 62, (700, 700))
        shot(name + "_face", (0, 0, 0), (0, -1, 0.02), 8.2, 62, (700, 700))
    show(made)
    if GENERATORS and (not VIEWS or "together" in VIEWS):
        before = set(bpy.data.objects)
        bpy.ops.import_scene.fbx(filepath=GENERATORS)
        look = {"Housing": "housing", "Frame": "housing", "Trim": "dark", "Steel": "steel", "Pipes": "steel", "Coils": "copper", "Core": "core", "Plasma": "plasma"}
        MATS["housing"] = material("GenHousing", (0.42, 0.44, 0.48), 0.7, 0.5)
        MATS["core"] = material("GenCore", (1, 0.55, 0.15), 0, 0.3, (1, 0.4, 0.08)); MATS["plasma"] = material("GenPlasma", (0.6, 0.85, 1), 0, 0.3, (0.4, 0.7, 1))
        for o in set(bpy.data.objects) - before:
            if o.type != 'MESH' or o.name.startswith("Pump"): o.hide_render = True; continue
            key = "Fission" if o.name.startswith("Fission") else "Fusion"
            o.data.materials.clear(); o.data.materials.append(MATS[look[o.name[len(key):]]])
            o.location.x += -5.7 if key == "Fission" else 5.7
    for o in fission: o.location.x = -1.9
    for o in fusion: o.location.x = 1.9
    shot("together", (0, 0, -0.1), (0.12, -1, 0.42), 15.5, 40 if GENERATORS else 70, (1600, 640))
    print("[converter] previews in", PREVIEW)
