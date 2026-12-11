"""
Stardust: the grinder's shredder rotor, built from code (run headless):
  blender -b --factory-startup --python Blender/shredder_rotor.py -- <out.fbx> [preview.png]

Inspired by twin-shaft metal shredders: a hexagonal shaft carrying hooked cutter discs. Two objects are made:
- "RotorModule": 1 m of shaft along +X with two cutter discs at x = -0.25 and +0.25, the second turned half a tooth so the hooks stagger.
  Unity tiles it along a shaft and spins it about X. The hooks lead in the +angle direction about +X (right-handed, Y toward Z).
  Material slots: "Steel" (body) and "Edge" (the faces at the hook tips, which glow while grinding).
- "Bearing": the block each shaft end sits in (does not spin).
- "Cheek": a 1 m bevelled block, the side plate that holds a column of bearings and ties them back to the grinder's face; Unity scales
  it to the shaft count and the gap to the face.
Units are metres; the disc tip radius is 1.12 m, the hub 0.32 m across flats... (circumradius 0.32).
"""
import bpy, bmesh, math, sys
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = argv[0] if argv else "shredder.fbx"
PREVIEW = argv[1] if len(argv) > 1 else None

TEETH = 5
DISC_T = 0.16           # disc thickness
DISC_X = (-0.25, 0.25)  # disc centres along the module
HUB_R = 0.32
# One tooth as (angle in degrees from the tooth's start, radius): a long ramp up to a forward-leaning hook, then an undercut back to the root.
TOOTH = [(0, 0.78), (14, 0.83), (28, 0.89), (42, 0.96), (53, 1.03), (62, 1.12), (60.5, 0.97), (58, 0.87), (63, 0.80), (67, 0.78)]

def material(name, rgb, metallic, rough):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*rgb, 1)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = rough
    return m

def disc_outline(turn_deg):
    pts = []
    step = 360.0 / TEETH
    for t in range(TEETH):
        for a, r in TOOTH:
            ang = math.radians(t * step + a * step / 72.0 + turn_deg)
            pts.append((r * math.cos(ang), r * math.sin(ang)))   # (y, z)
    return pts

def add_prism(bm, outline_yz, x0, x1, edge_mat_radius=None):
    """Extrudes a closed outline in the YZ plane from x0 to x1; returns the new faces. Faces touching the outer radius get material 1."""
    a = [bm.verts.new((x0, y, z)) for y, z in outline_yz]
    b = [bm.verts.new((x1, y, z)) for y, z in outline_yz]
    n = len(outline_yz)
    faces = [bm.faces.new(list(reversed(a))), bm.faces.new(b)]
    for i in range(n):
        j = (i + 1) % n
        f = bm.faces.new((a[i], a[j], b[j], b[i]))
        if edge_mat_radius is not None:
            r = max(math.hypot(v.co.y, v.co.z) for v in f.verts)
            if r > edge_mat_radius: f.material_index = 1
        faces.append(f)
    return faces

def build_module():
    me = bpy.data.meshes.new("RotorModule")
    bm = bmesh.new()
    hexagon = [(HUB_R * math.cos(math.radians(60 * k + 30)), HUB_R * math.sin(math.radians(60 * k + 30))) for k in range(6)]
    add_prism(bm, hexagon, -0.5, 0.5)
    for i, x in enumerate(DISC_X):
        add_prism(bm, disc_outline(i * 180.0 / TEETH), x - DISC_T / 2, x + DISC_T / 2, edge_mat_radius=1.0)
        # a collar either side of each disc, as a shredder's spacers
        collar = [(0.45 * math.cos(math.radians(30 * k)), 0.45 * math.sin(math.radians(30 * k))) for k in range(12)]
        add_prism(bm, collar, x - DISC_T / 2 - 0.05, x - DISC_T / 2)
        add_prism(bm, collar, x + DISC_T / 2, x + DISC_T / 2 + 0.05)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bmesh.ops.triangulate(bm, faces=bm.faces, quad_method='BEAUTY', ngon_method='BEAUTY')
    bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new("RotorModule", me)
    return ob

def build_bearing():
    me = bpy.data.meshes.new("Bearing")
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts: v.co = Vector((v.co.x * 0.3, v.co.y * 0.8, v.co.z * 0.8))
    bmesh.ops.bevel(bm, geom=list(bm.edges), offset=0.06, segments=1, affect='EDGES')
    # the round cap the shaft goes into
    cap = [(0.36 * math.cos(math.radians(30 * k)), 0.36 * math.sin(math.radians(30 * k))) for k in range(12)]
    add_prism(bm, cap, -0.22, 0.22)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bmesh.ops.triangulate(bm, faces=bm.faces, quad_method='BEAUTY', ngon_method='BEAUTY')
    bm.to_mesh(me); bm.free()
    return bpy.data.objects.new("Bearing", me)

def build_cheek():
    me = bpy.data.meshes.new("Cheek")
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.bevel(bm, geom=list(bm.edges), offset=0.04, segments=1, affect='EDGES')
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bmesh.ops.triangulate(bm, faces=bm.faces, quad_method='BEAUTY', ngon_method='BEAUTY')
    bm.to_mesh(me); bm.free()
    return bpy.data.objects.new("Cheek", me)

bpy.ops.wm.read_factory_settings(use_empty=True)
steel = material("Steel", (0.30, 0.31, 0.33), 0.9, 0.42)
edge = material("Edge", (0.62, 0.62, 0.64), 1.0, 0.25)
module = build_module(); module.data.materials.append(steel); module.data.materials.append(edge)
bearing = build_bearing(); bearing.data.materials.append(steel)
cheek = build_cheek(); cheek.data.materials.append(steel)
for ob in (module, bearing, cheek):
    bpy.context.scene.collection.objects.link(ob)
    for p in ob.data.polygons: p.use_smooth = False
    tris = len(ob.data.polygons)
    print(f"[shredder] {ob.name}: {tris} triangles, {len(ob.data.vertices)} verts")

bpy.ops.object.select_all(action='SELECT')
bpy.ops.export_scene.fbx(filepath=OUT, use_selection=True, object_types={'MESH'}, axis_forward='-Z', axis_up='Y',
                         apply_scale_options='FBX_SCALE_ALL', bake_space_transform=True, mesh_smooth_type='FACE', add_leaf_bones=False)
print("[shredder] wrote", OUT)

if PREVIEW:
    # A two-shaft preview like the grinder's face: an upper and a lower rotor (the lower turned to spin the other way), three modules long.
    for row, (z, yaw) in enumerate(((1.0, 0.0), (-1.0, math.pi))):
        for k in range(3):
            c = module.copy(); c.data = module.data
            c.location = (k - 1 + (0.125 if row == 0 else -0.125), 0, z); c.rotation_euler = (0, 0, yaw)
            bpy.context.scene.collection.objects.link(c)
    module.hide_render = True; bearing.hide_render = True; cheek.hide_render = True
    # the bearings and side cheeks, as GrinderShredder lays them out (the face is the plane y = +1.05 here, behind the shafts)
    for side in (-1, 1):
        for z in (1.0, -1.0):
            b = bearing.copy(); b.data = bearing.data; b.location = (side * 1.7, 0, z); b.hide_render = False
            bpy.context.scene.collection.objects.link(b)
        c = cheek.copy(); c.data = cheek.data; c.hide_render = False
        c.location = (side * 2.0, 0.25, 0); c.scale = (0.3, 1.7, 3.2)
        bpy.context.scene.collection.objects.link(c)
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); bpy.context.scene.collection.objects.link(cam)
    bpy.context.scene.camera = cam
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", 'SUN')); sun.data.energy = 5; sun.rotation_euler = (math.radians(50), math.radians(-25), math.radians(40))
    bpy.context.scene.collection.objects.link(sun)
    fill = bpy.data.objects.new("Fill", bpy.data.lights.new("Fill", 'SUN')); fill.data.energy = 1.2; fill.rotation_euler = (math.radians(-60), 0, math.radians(-120))
    bpy.context.scene.collection.objects.link(fill)
    world = bpy.data.worlds.new("W"); world.use_nodes = True; world.node_tree.nodes["Background"].inputs[0].default_value = (0.05, 0.05, 0.07, 1); world.node_tree.nodes["Background"].inputs[1].default_value = 1.5
    bpy.context.scene.world = world
    s = bpy.context.scene; s.render.engine = 'BLENDER_EEVEE' if 'BLENDER_EEVEE' in [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties['engine'].enum_items] else 'BLENDER_EEVEE_NEXT'
    s.render.resolution_x, s.render.resolution_y = 900, 600
    views = {"": ((5.5, -7.5, 3.6), (math.radians(70), 0, math.radians(36))),       # three-quarter
             "_end": ((9.0, 0.0, 0.0), (math.radians(90), 0, math.radians(90)))}   # along the shafts: the hooks' profile
    for suffix, (loc, rot) in views.items():
        cam.location = loc; cam.rotation_euler = rot
        s.render.filepath = PREVIEW.replace(".png", suffix + ".png")
        bpy.ops.render.render(write_still=True)
        print("[shredder] preview", s.render.filepath)
