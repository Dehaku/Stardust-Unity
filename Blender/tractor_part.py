"""
Stardust: the Tractor beam (a beam projector, 1 x 1 x 1) look, built from code (run headless):
  blender -b --factory-startup --python Blender/tractor_part.py -- <out.fbx>
(the game's copy is Assets/Prefabs/Stardust/Models/TractorPart.fbx)

Every object is one mesh with one material, its vertices in the part's own space (metres, 1 m a block, centred on the part), so Unity can
give each the project's own materials, as with converter_parts.py. The part's facing (Unity +Z) is Blender -Y here; up is +Z. The part
stays inside x, y, z = +/-0.5 (checked at the end): the back (Unity z = -0.5) is the mounting plate, the beam leaves the front.
- "TractorFrame": the stepped drum, the dish's rim and the four prongs leaning in round it (main hull).
- "TractorDark": the square base plate, the dish's face, the lens, the vents and the prongs' inner pads.
- "TractorSteel": the drum's rings, the struts, the prong pins and tips, the lens collar and the bolts.
- "TractorGlow": the emitter core (a dome over the dark lens) and a thin ring in the dish. It is shown only while the beam works, so the
  dark lens and a steel ring sit underneath it. It is symmetrical about the beam's axis.
UVs are box-projected, one unit a metre.
"""
import bpy, bmesh, math, sys
from mathutils import Vector, Matrix

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = argv[0] if argv else "TractorPart.fbx"

for o in list(bpy.data.objects): bpy.data.objects.remove(o, do_unlink=True)

def material(name, rgb, metallic=0.5, rough=0.5, emit=None):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes.get("Principled BSDF")
    b.inputs["Base Color"].default_value = (*rgb, 1)
    b.inputs["Metallic"].default_value = metallic
    b.inputs["Roughness"].default_value = rough
    if emit:
        b.inputs["Emission Color"].default_value = (*emit, 1)
        b.inputs["Emission Strength"].default_value = 2.0
    return m

MATS = {
    "frame": material("TractorFrame", (0.36, 0.40, 0.48), 0.7, 0.5),
    "dark": material("TractorDark", (0.07, 0.075, 0.09), 0.7, 0.42),
    "steel": material("TractorSteel", (0.72, 0.74, 0.80), 0.95, 0.3),
    "glow": material("TractorGlow", (0.1, 0.8, 0.9), 0.0, 0.4, (0.1, 0.85, 1.0)),
}

def at_(x, u, z):
    """A point given as (across, along the beam, up) in Blender's axes: the beam (Unity +Z) is -Y."""
    return Vector((x, -u, z))

BEAM = Matrix.Rotation(math.pi / 2, 4, 'X')      # turns local +Z into the beam direction, -Y

class Builder:
    """Collects pieces into one bmesh, then makes one object of them."""
    def __init__(self, name, mat):
        self.name, self.mat, self.bm = name, mat, bmesh.new()

    def add(self, fn, matrix=Matrix.Identity(4)):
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
        self.add(fn, Matrix.Translation(Vector(at)) @ (rot if rot else Matrix.Identity(4)))

    def rod(self, a, b, radius, segs=10):
        a, b = Vector(a), Vector(b)
        def fn(bm): bmesh.ops.create_cone(bm, cap_ends=True, segments=segs, radius1=radius, radius2=radius, depth=(b - a).length)
        self.add(fn, Matrix.Translation((a + b) / 2) @ (b - a).to_track_quat('Z', 'Y').to_matrix().to_4x4())

    def lathe(self, profile, segs=24, turn=0.0):
        """(radius, along the beam) points turned round the beam's axis. A profile that starts and ends at radius 0 is a solid;
        any other is taken as a closed loop (a ring)."""
        solid = profile[0][0] == 0 and profile[-1][0] == 0
        def fn(bm):
            loops = []
            for r, u in profile:
                if r == 0: loops.append([bm.verts.new((0, 0, u))])
                else: loops.append([bm.verts.new((math.cos(turn + 2 * math.pi * i / segs) * r, math.sin(turn + 2 * math.pi * i / segs) * r, u)) for i in range(segs)])
            for k in range(len(loops) - (1 if solid else 0)):
                p, q = loops[k], loops[(k + 1) % len(loops)]
                for i in range(segs):
                    j = (i + 1) % segs
                    if len(p) == 1: bm.faces.new((p[0], q[j], q[i]))
                    elif len(q) == 1: bm.faces.new((p[i], p[j], q[0]))
                    else: bm.faces.new((p[i], p[j], q[j], q[i]))
        self.add(fn, BEAM)

    def node(self, radius, at):
        """A faceted ball."""
        self.add(lambda bm: bmesh.ops.create_icosphere(bm, subdivisions=1, radius=radius), Matrix.Translation(Vector(at)))

    def torus(self, major, minor, u, segs=24, rings=4):
        self.lathe([(major + math.cos(2 * math.pi * j / rings) * minor, u + math.sin(2 * math.pi * j / rings) * minor) for j in range(rings)], segs)

    def arm(self, angle, outline, width, bevel=0.012):
        """A flat outline of (radius, along the beam) points, given a width, standing at an angle round the beam's axis."""
        radial = Vector((math.cos(angle), 0, math.sin(angle))); side = Vector((-math.sin(angle), 0, math.cos(angle)))
        def fn(bm):
            f = bm.faces.new([bm.verts.new(radial * r + at_(0, u, 0) - side * (width / 2)) for r, u in outline])
            made = bmesh.ops.extrude_face_region(bm, geom=[f])
            bmesh.ops.translate(bm, vec=side * width, verts=[v for v in made['geom'] if isinstance(v, bmesh.types.BMVert)])
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
            if bevel > 0: bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=1, affect='EDGES', profile=0.5)
        self.add(fn)

    def finish(self):
        me = bpy.data.meshes.new(self.name)
        self.bm.normal_update()
        uv = self.bm.loops.layers.uv.new("UVMap")        # box projection, a unit a metre
        for f in self.bm.faces:
            n = f.normal
            axis = max(range(3), key=lambda i: abs(n[i]))
            a, b = [(1, 2), (0, 2), (0, 1)][axis]
            for loop in f.loops: loop[uv].uv = (loop.vert.co[a] + 0.5, loop.vert.co[b] + 0.5)
        self.bm.to_mesh(me); self.bm.free()
        me.materials.append(MATS[self.mat])
        for poly in me.polygons: poly.use_smooth = True
        me.set_sharp_from_angle(angle=math.radians(35))     # round things round, edges crisp
        ob = bpy.data.objects.new(self.name, me)
        bpy.context.scene.collection.objects.link(ob)
        return ob

frame, dark = Builder("TractorFrame", "frame"), Builder("TractorDark", "dark")
steel, glow = Builder("TractorSteel", "steel"), Builder("TractorGlow", "glow")

def polar(angle, r, u): return at_(math.cos(angle) * r, u, math.sin(angle) * r)

CORNERS = [math.pi / 4 + k * math.pi / 2 for k in range(4)]     # where the prongs and struts stand
SIDES = [k * math.pi / 2 for k in range(4)]                     # where the vents are

# the mounting plate, flush on the hull at the back, and the raised square on it
dark.box((0.98, 0.09, 0.98), at=at_(0, -0.455, 0), bevel=0.025)
frame.box((0.78, 0.07, 0.78), at=at_(0, -0.39, 0), bevel=0.025)
for sx in (-1, 1):
    for sz in (-1, 1):
        steel.rod(at_(sx * 0.42, -0.42, sz * 0.42), at_(sx * 0.42, -0.385, sz * 0.42), 0.038, 6)

# the stepped drum: a wide foot, a waist, and the head that holds the dish
frame.lathe([(0, -0.37), (0.33, -0.37), (0.35, -0.35), (0.35, -0.22), (0.33, -0.20), (0, -0.20)])
dark.lathe([(0, -0.21), (0.25, -0.21), (0.25, -0.05), (0, -0.05)])
frame.lathe([(0, -0.06), (0.31, -0.06), (0.385, 0.015), (0.385, 0.13), (0.365, 0.15), (0, 0.10)])
for u in (-0.165, -0.11):                                        # cooling fins round the waist
    dark.lathe([(0.24, u - 0.012), (0.305, u - 0.012), (0.305, u + 0.012), (0.24, u + 0.012)])
steel.torus(0.345, 0.022, -0.205)
steel.torus(0.315, 0.022, -0.055)
for a in SIDES:                                                  # a vent on each side of the foot
    rot = Matrix.Rotation(-a, 4, 'Y')
    dark.box((0.045, 0.11, 0.17), at=polar(a, 0.345, -0.285), bevel=0.012, rot=rot)
    for k in (-1, 0, 1):
        side = Vector((-math.sin(a), 0, math.cos(a)))
        steel.box((0.016, 0.09, 0.022), at=polar(a, 0.368, -0.285) + side * (k * 0.048), rot=rot)

# the dish: a proud rim, a shallow dark face stepping down to the lens
frame.lathe([(0.305, 0.14), (0.385, 0.12), (0.385, 0.18), (0.36, 0.215), (0.33, 0.215), (0.305, 0.19)])
dark.lathe([(0, 0.09), (0.33, 0.09), (0.33, 0.17), (0.31, 0.18), (0.22, 0.145), (0.13, 0.128), (0, 0.128)])
steel.torus(0.222, 0.012, 0.148)                                 # seen when the glow is off
glow.torus(0.222, 0.017, 0.153, rings=6)
steel.lathe([(0.105, 0.12), (0.14, 0.12), (0.14, 0.158), (0.125, 0.172), (0.105, 0.172)], segs=18)     # the lens collar

def dome(radius, foot, height, rings=4):
    pts = [(0, foot)]
    for k in range(rings):
        a = k / rings * math.pi / 2
        pts.append((radius * math.cos(a), foot + height * math.sin(a)))
    pts.append((0, foot + height))
    return pts

dark.lathe(dome(0.102, 0.125, 0.085, rings=3), segs=18)                   # the lens
glow.lathe(dome(0.108, 0.135, 0.085, rings=3), segs=18)                   # the emitter core, just over it

# four field prongs round the rim: tapered fins leaning in towards the beam, each ending in a node (not a claw: nothing hooks)
PRONG = [(0.345, -0.02), (0.450, 0.015), (0.470, 0.105), (0.420, 0.240), (0.275, 0.410), (0.228, 0.385), (0.325, 0.245), (0.372, 0.110)]
for a in CORNERS:
    frame.arm(a, PRONG, 0.13, bevel=0.018)
    dark.arm(a, [(0.462, 0.100), (0.481, 0.108), (0.431, 0.248), (0.337, 0.362), (0.321, 0.349), (0.414, 0.236)], 0.062, bevel=0)   # a stripe down its back
    steel.node(0.047, polar(a, 0.247, 0.403))                                                                                 # the node
    side = Vector((-math.sin(a), 0, math.cos(a)))
    steel.rod(polar(a, 0.41, 0.045) - side * 0.098, polar(a, 0.41, 0.045) + side * 0.098, 0.036, 8)                              # the pin
    # a pair of struts from the plate to the prong's root
    for s in (-1, 1):
        steel.rod(polar(a, 0.50, -0.37) + side * (s * 0.055), polar(a, 0.41, 0.045) + side * (s * 0.055), 0.024, 6)
    dark.box((0.11, 0.05, 0.17), at=polar(a, 0.485, -0.373), rot=Matrix.Rotation(-a, 4, 'Y'))                          # the struts' shoe

made = [b.finish() for b in (frame, dark, steel, glow)]

# ------------------------------------------------------------------ checks and export
ok = True
total = 0
for o in made:
    lo = [min(v.co[i] for v in o.data.vertices) for i in range(3)]; hi = [max(v.co[i] for v in o.data.vertices) for i in range(3)]
    tris = sum(len(p.vertices) - 2 for p in o.data.polygons); total += tris
    inside = min(lo) >= -0.5001 and max(hi) <= 0.5001
    ok &= inside
    # printed as Unity's part space: Blender x, z, y is Unity -x, y, -z
    print(f"[tractor] {o.name:13} {tris:5} tris  x {-hi[0]:+.3f}..{-lo[0]:+.3f}  y {lo[2]:+.3f}..{hi[2]:+.3f}  z {-hi[1]:+.3f}..{-lo[1]:+.3f}  {'ok' if inside else 'OUTSIDE ITS BOX'}")
print("[tractor] total tris", total, " all inside 1 x 1 x 1:", ok)

bpy.ops.object.select_all(action='DESELECT')
for o in made: o.select_set(True)
bpy.context.view_layer.objects.active = made[0]
bpy.ops.export_scene.fbx(filepath=OUT, use_selection=True, object_types={'MESH'}, axis_forward='-Z', axis_up='Y',
                         apply_scale_options='FBX_SCALE_ALL', bake_space_transform=True, mesh_smooth_type='FACE', add_leaf_bones=False)
print("[tractor] wrote", OUT)
