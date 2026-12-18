"""
Stardust: the Fission generator, Fusion generator and Coolant pump looks, built from code (run headless):
  blender -b --factory-startup --python Blender/reactor_parts.py -- <out.fbx> [preview.png]

Every object is one mesh with one material, its vertices in the part's own space (metres, 1 m a block, centred on the part), so Unity can
give each the project's own materials (StardustSceneBuilder.Reactor.cs). The part's facing (Unity +Z) is Blender -Y here; up is +Z.
- Fission generator, 3 x 3 x 3: "FissionHousing" (riveted lead-grey box), "FissionTrim" (corner pillars, bands, control-rod drives),
  "FissionPipes" (coolant pipes on the sides, the window's rim), "FissionCore" (the glowing core behind the round front window).
- Fusion generator, 3 x 3 x 3: "FusionFrame" (base, top plate, corner columns), "FusionSteel" (central solenoid and the coils' supports),
  "FusionCoils" (eight field coils round the ring), "FusionPlasma" (the glowing plasma ring between the coils).
- Coolant pump, 1 x 1 x 1: "PumpBody", "PumpFlanges" (the intake at the back, the outlet at the front), "PumpMotor" (with fins, on top),
  "PumpCoolant" (sight glasses on the sides, coloured by the coolant), "PumpRingHot" (red, on the outlet: the side that gives heat) and
  "PumpRingCold" (blue, on the intake: the side that takes heat).
"""
import bpy, bmesh, math, sys
from mathutils import Vector, Matrix

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = argv[0] if argv else "reactor_parts.fbx"
PREVIEW = argv[1] if len(argv) > 1 else None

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
    "housing": material("Housing", (0.36, 0.38, 0.40), 0.7, 0.55),
    "trim": material("Trim", (0.10, 0.11, 0.13), 0.7, 0.4),
    "steel": material("Steel", (0.75, 0.77, 0.82), 0.95, 0.3),
    "copper": material("Copper", (0.80, 0.45, 0.22), 0.95, 0.35),
    "glow": material("Glow", (1.0, 0.55, 0.15), 0.0, 0.3, (1.0, 0.45, 0.1)),
    "plasma": material("Plasma", (0.6, 0.85, 1.0), 0.0, 0.3, (0.55, 0.8, 1.0)),
    "hot": material("PaintHot", (0.85, 0.12, 0.08), 0.2, 0.5),
    "cold": material("PaintCold", (0.1, 0.3, 0.9), 0.2, 0.5),
    "coolant": material("Coolant", (0.3, 0.9, 1.0), 0.0, 0.2, (0.2, 0.8, 1.0)),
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

    def torus(self, major, minor, at=(0, 0, 0), axis='Z', segs=48, rings=16, arc=(0.0, 2 * math.pi)):
        def fn(bm):
            a0, a1 = arc
            full = abs(a1 - a0 - 2 * math.pi) < 1e-6
            n = segs if full else segs + 1
            grid = []
            for i in range(n):
                a = a0 + (a1 - a0) * i / segs
                c = Vector((math.cos(a) * major, math.sin(a) * major, 0))
                radial = Vector((math.cos(a), math.sin(a), 0))
                ring = []
                for j in range(rings):
                    b = 2 * math.pi * j / rings
                    ring.append(bm.verts.new(c + radial * math.cos(b) * minor + Vector((0, 0, math.sin(b) * minor))))
                grid.append(ring)
            for i in range(segs if full else segs):
                r0, r1 = grid[i], grid[(i + 1) % n]
                for j in range(rings):
                    bm.faces.new((r0[j], r1[j], r1[(j + 1) % rings], r0[(j + 1) % rings]))
            if not full:
                bm.faces.new(list(reversed(grid[0]))); bm.faces.new(grid[-1])
        rot = {'Z': Matrix.Identity(4), 'X': Matrix.Rotation(math.pi / 2, 4, 'Y'), 'Y': Matrix.Rotation(math.pi / 2, 4, 'X')}[axis]
        self.add(fn, Matrix.Translation(Vector(at)) @ rot)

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

# ------------------------------------------------------------------ Fission generator (3 x 3 x 3); front is -Y
H = 1.5
housing = Builder("FissionHousing", "housing")
housing.box((2.7, 2.7, 2.7), bevel=0.06)
for sx in (-1, 1):            # side panels standing proud, with rivet rows
    for sz in (-1, 1):
        housing.box((0.04, 1.0, 0.9), at=(sx * 1.37, 0, sz * 0.55))
        for k in range(5):
            housing.cyl(0.035, 0.03, at=(sx * 1.395, -0.45 + k * 0.225, sz * 1.04), axis='X', segs=8)
for sz in (-1, 1):            # back panels
    housing.box((1.0, 0.04, 0.9), at=(0, 1.37, sz * 0.55))
made.append(housing.finish())

trim = Builder("FissionTrim", "trim")
for sx in (-1, 1):
    for sy in (-1, 1):
        trim.box((0.3, 0.3, 2.96), at=(sx * 1.33, sy * 1.33, 0), bevel=0.03)
for sz in (-1, 1):
    trim.box((2.96, 2.96, 0.22), at=(0, 0, sz * 1.37), bevel=0.03)
for sx in (-0.6, 0.6):        # control-rod drives on top
    for sy in (-0.6, 0.6):
        trim.cyl(0.16, 0.36, at=(sx, sy, 1.6), segs=16)
        trim.cyl(0.2, 0.06, at=(sx, sy, 1.79), segs=16)
trim.box((1.2, 0.08, 0.5), at=(0, -1.38, -0.95), bevel=0.02)   # a warning plate under the window
made.append(trim.finish())

pipes = Builder("FissionPipes", "steel")
for sx in (-1, 1):            # coolant pipes down the sides
    for k in (-0.75, 0, 0.75):
        pipes.cyl(0.08, 2.7, at=(sx * 1.47, k, 0), segs=12)
        for sz in (-1.05, 1.05):
            pipes.cyl(0.11, 0.08, at=(sx * 1.47, k, sz), segs=12)
pipes.torus(0.82, 0.09, at=(0, -1.38, 0.12), axis='Y', segs=40, rings=10)      # the window's rim
for k in range(8):            # its bolts
    a = k * math.pi / 4
    pipes.cyl(0.05, 0.08, at=(math.cos(a) * 0.98, -1.4, 0.12 + math.sin(a) * 0.98), axis='Y', segs=8)
made.append(pipes.finish())

core = Builder("FissionCore", "glow")
core.cyl(0.74, 0.16, at=(0, -1.33, 0.12), axis='Y', segs=40)
for k in range(7):            # the fuel rods' ends, a hex pattern, standing out of the glow
    a = k * math.pi / 3
    r = 0 if k == 6 else 0.42
    core.cyl(0.11, 0.08, at=(math.cos(a) * r, -1.43, 0.12 + math.sin(a) * r), axis='Y', segs=12)
made.append(core.finish())

# ------------------------------------------------------------------ Fusion generator (3 x 3 x 3): a tokamak ring in a frame
frame = Builder("FusionFrame", "housing")
frame.box((2.96, 2.96, 0.36), at=(0, 0, -1.3), bevel=0.04)
frame.box((2.96, 2.96, 0.2), at=(0, 0, 1.38), bevel=0.03)
for sx in (-1, 1):
    for sy in (-1, 1):
        frame.box((0.28, 0.28, 2.6), at=(sx * 1.34, sy * 1.34, 0.05), bevel=0.03)
made.append(frame.finish())

steel = Builder("FusionSteel", "steel")
steel.cyl(0.3, 2.4, at=(0, 0, 0.05), segs=24)                     # central solenoid
steel.cyl(0.38, 0.12, at=(0, 0, -1.06), segs=24)
steel.cyl(0.38, 0.12, at=(0, 0, 1.22), segs=24)
for k in range(8):            # the coils' struts down to the base
    a = k * math.pi / 4 + math.pi / 8
    steel.box((0.1, 0.1, 0.9), at=(math.cos(a) * 1.05, math.sin(a) * 1.05, -0.65))
made.append(steel.finish())

coils = Builder("FusionCoils", "copper")
for k in range(8):            # D-shaped field coils, squared off: a short thick torus arc each
    a = k * math.pi / 4 + math.pi / 8
    rot = Matrix.Rotation(a, 3, 'Z')
    coils.box((0.2, 0.2, 0.95), at=(math.cos(a) * 0.62, math.sin(a) * 0.62, 0.05), rot=rot)   # inner leg
    coils.box((0.2, 0.2, 0.95), at=(math.cos(a) * 1.48, math.sin(a) * 1.48, 0.05), rot=rot)   # outer leg
    coils.box((1.06, 0.2, 0.2), at=(math.cos(a) * 1.05, math.sin(a) * 1.05, 0.48), rot=rot)   # top
    coils.box((1.06, 0.2, 0.2), at=(math.cos(a) * 1.05, math.sin(a) * 1.05, -0.38), rot=rot)  # bottom
made.append(coils.finish())

plasma = Builder("FusionPlasma", "plasma")
plasma.torus(1.05, 0.24, at=(0, 0, 0.05), axis='Z', segs=64, rings=16)
made.append(plasma.finish())

# ------------------------------------------------------------------ Coolant pump (1 x 1 x 1): intake at the back (+Y), outlet at the front (-Y)
body = Builder("PumpBody", "housing")
body.box((0.72, 0.6, 0.62), at=(0, 0, -0.08), bevel=0.04)
made.append(body.finish())

fl = Builder("PumpFlanges", "trim")
for sy in (-1, 1):
    fl.cyl(0.24, 0.14, at=(0, sy * 0.36, -0.08), axis='Y', segs=24)
    fl.cyl(0.36, 0.06, at=(0, sy * 0.47, -0.08), axis='Y', segs=24)
    for k in range(6):
        a = k * math.pi / 3
        fl.cyl(0.035, 0.05, at=(math.cos(a) * 0.3, sy * 0.5, -0.08 + math.sin(a) * 0.3), axis='Y', segs=8)
fl.box((0.86, 0.86, 0.06), at=(0, 0, -0.46), bevel=0.02)   # base plate
made.append(fl.finish())

motor = Builder("PumpMotor", "steel")
motor.cyl(0.2, 0.3, at=(0, 0, 0.38), segs=24)
for k in range(10):
    a = k * math.pi / 5
    motor.box((0.05, 0.08, 0.26), at=(math.cos(a) * 0.21, math.sin(a) * 0.21, 0.38), rot=Matrix.Rotation(a, 3, 'Z'))
motor.cyl(0.08, 0.06, at=(0, 0, 0.56), segs=16)
made.append(motor.finish())

# Painted rings on the flanges' faces: red on the outlet (the hot side: it gives heat, -Y), blue on the intake (the cold side: it takes heat, +Y).
hot = Builder("PumpRingHot", "hot")
hot.torus(0.19, 0.045, at=(0, -0.5, -0.08), axis='Y', segs=32, rings=8)
made.append(hot.finish())
cold = Builder("PumpRingCold", "cold")
cold.torus(0.19, 0.045, at=(0, 0.5, -0.08), axis='Y', segs=32, rings=8)
made.append(cold.finish())

coolant = Builder("PumpCoolant", "coolant")
for sx in (-1, 1):
    coolant.cyl(0.14, 0.04, at=(sx * 0.37, 0, -0.08), axis='X', segs=20)
made.append(coolant.finish())

# ------------------------------------------------------------------ export
bpy.ops.object.select_all(action='DESELECT')
for o in made: o.select_set(True)
bpy.context.view_layer.objects.active = made[0]
bpy.ops.export_scene.fbx(filepath=OUT, use_selection=True, object_types={'MESH'}, axis_forward='-Z', axis_up='Y',
                         apply_scale_options='FBX_SCALE_ALL', bake_space_transform=True, mesh_smooth_type='FACE', add_leaf_bones=False)
print("[reactor] wrote", OUT)

if PREVIEW:
    # The three parts side by side: Fission, Fusion, pump (scaled up 2x so it reads).
    offsets = {"Fission": (-3.6, 0, 0), "Fusion": (0, 0, 0), "Pump": (3.0, 0, 0)}
    for o in made:
        key = "Fission" if o.name.startswith("Fission") else "Fusion" if o.name.startswith("Fusion") else "Pump"
        o.location = offsets[key]
        if key == "Pump": o.scale = (2, 2, 2)
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); bpy.context.scene.collection.objects.link(cam)
    bpy.context.scene.camera = cam
    cam.location = (3.5, -11, 6); cam.rotation_euler = (math.radians(64), 0, math.radians(17))
    cam.data.lens = 35
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", 'SUN')); sun.data.energy = 4; sun.rotation_euler = (math.radians(50), math.radians(-25), math.radians(30))
    bpy.context.scene.collection.objects.link(sun)
    fill = bpy.data.objects.new("Fill", bpy.data.lights.new("Fill", 'SUN')); fill.data.energy = 1.0; fill.rotation_euler = (math.radians(-60), 0, math.radians(-120))
    bpy.context.scene.collection.objects.link(fill)
    s = bpy.context.scene
    engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties['engine'].enum_items]
    s.render.engine = 'BLENDER_EEVEE' if 'BLENDER_EEVEE' in engines else 'BLENDER_EEVEE_NEXT'
    s.render.resolution_x, s.render.resolution_y = 1200, 600
    if s.world is None: s.world = bpy.data.worlds.new("World")
    s.world.use_nodes = True
    s.world.node_tree.nodes["Background"].inputs[0].default_value = (0.05, 0.06, 0.08, 1)
    s.render.filepath = PREVIEW
    bpy.ops.render.render(write_still=True)
    print("[reactor] preview", PREVIEW)
