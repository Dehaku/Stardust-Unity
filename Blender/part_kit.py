"""
Stardust: the shared kit for part models in the "open-works industrial" style (PARTSTYLE.md). A family script (parts_*.py) imports it, builds its
parts with it and calls finish(). Run headless:
  blender -b --factory-startup --python Blender/parts_tools.py -- <out.fbx or -> [preview folder] [Part,Part: only these]

EVERYTHING HERE IS IN UNITY'S PART SPACE: metres, 1 m a block, centred on the part; +Z is the facing (front), +Y up, +X right. The kit turns it
into Blender's axes at the end, so a script never thinks about them.

A Part has one mesh per material ("piece"): part.frame, .dark, .steel, .copper, .paint, .glow, and part.piece(name, look, pivot) for one that
moves or has its own material. Unity finds each by its mesh name, <Part><Piece> (ThrusterFrame, DrillBitSteel).
"""
import bpy, bmesh, math, os, sys
from mathutils import Vector, Matrix

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = ARGS[0] if ARGS and ARGS[0] != "-" else None
PREVIEW = ARGS[1] if len(ARGS) > 1 and ARGS[1] != "-" else None
ONLY = set(ARGS[2].split(",")) if len(ARGS) > 2 else None
for _o in list(bpy.data.objects): bpy.data.objects.remove(_o, do_unlink=True)

PI = math.pi
TO_BLENDER = Matrix(((-1, 0, 0, 0), (0, 0, -1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))      # Unity's part space to Blender's (a mirror: faces are flipped back)
_AXIS = {'Z': Matrix.Identity(4), 'X': Matrix.Rotation(PI / 2, 4, 'Y'), 'Y': Matrix.Rotation(-PI / 2, 4, 'X')}  # turns local +Z to the axis

def _material(name, rgb, metallic, rough, emit=None, strength=1.6, alpha=1.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes.get("Principled BSDF")
    b.inputs["Base Color"].default_value = (*rgb, 1)
    b.inputs["Metallic"].default_value = metallic
    b.inputs["Roughness"].default_value = rough
    if emit:
        b.inputs["Emission Color"].default_value = (*emit, 1)
        b.inputs["Emission Strength"].default_value = strength
    if alpha < 1: b.inputs["Alpha"].default_value = alpha
    return m

_SHARED = {
    "dark": lambda: _material("Dark", (0.07, 0.075, 0.09), 0.7, 0.42),
    "steel": lambda: _material("Steel", (0.72, 0.74, 0.80), 0.95, 0.3),
    "copper": lambda: _material("Copper", (0.80, 0.42, 0.20), 0.95, 0.35),
    "yellow": lambda: _material("Yellow", (0.85, 0.62, 0.10), 0.4, 0.45),          # Unity's PartTerminal: hazard and handling marks
    "foil": lambda: _material("Foil", (0.90, 0.68, 0.22), 0.95, 0.22),
    "solar": lambda: _material("Solar", (0.03, 0.08, 0.30), 0.85, 0.15),
    "hot": lambda: _material("Hot", (0.85, 0.12, 0.08), 0.2, 0.5),                   # Unity's PartPaintHot and PartPaintCold: where heat leaves and enters
    "cold": lambda: _material("Cold", (0.10, 0.30, 0.90), 0.2, 0.5),
    "window": lambda: _material("Window", (1.0, 0.78, 0.40), 0.1, 0.1, (1.0, 0.65, 0.25), 1.3),
}
_shared = {}

def V(*p): return Vector(p[0]) if len(p) == 1 else Vector(p)
def polar(angle, r, z=0.0): return Vector((math.cos(angle) * r, math.sin(angle) * r, z))      # round the facing axis; angle 0 is +X, PI/2 is up
def around(count, start=0.0): return [start + 2 * PI * k / count for k in range(count)]

class Builder:
    """Collects pieces into one mesh of one material."""
    def __init__(self, name, look, mat, pivot=None):
        self.name, self.look, self.mat, self.bm = name, look, mat, bmesh.new()
        self.pivot = Vector(pivot) if pivot is not None else None
        self.used = False

    def add(self, fn, matrix=Matrix.Identity(4)):
        tmp = bmesh.new()
        fn(tmp)
        bmesh.ops.recalc_face_normals(tmp, faces=tmp.faces)
        bmesh.ops.transform(tmp, matrix=matrix, verts=tmp.verts)
        me = bpy.data.meshes.new("tmp"); tmp.to_mesh(me); tmp.free()
        self.bm.from_mesh(me); bpy.data.meshes.remove(me)
        self.used = True

    def box(self, size, at=(0, 0, 0), bevel=0.0, rot=None):
        """A box; bevel is the width of its chamfer. rot is a rotation Matrix."""
        def fn(bm):
            bmesh.ops.create_cube(bm, size=1.0)
            bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
            if bevel > 0: bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=1, affect='EDGES', profile=0.5)
        self.add(fn, Matrix.Translation(V(at)) @ (rot.to_4x4() if rot else Matrix.Identity(4)))

    def prism(self, points, depth, at=(0, 0, 0), axis='Z', bevel=0.0):
        """A flat outline given a thickness along an axis, centred on it. Outline points are (x, y) for Z, (z, y) for X, (x, z) for Y."""
        place = {'Z': lambda a, b, t: (a, b, t), 'X': lambda a, b, t: (t, b, a), 'Y': lambda a, b, t: (a, t, b)}[axis]
        def fn(bm):
            f = bm.faces.new([bm.verts.new(place(a, b, -depth / 2)) for a, b in points])
            r = bmesh.ops.extrude_face_region(bm, geom=[f])
            bmesh.ops.translate(bm, vec=place(0, 0, depth), verts=[v for v in r['geom'] if isinstance(v, bmesh.types.BMVert)])
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
            if bevel > 0: bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=1, affect='EDGES', profile=0.5)
        self.add(fn, Matrix.Translation(V(at)))

    def cyl(self, radius, depth, at=(0, 0, 0), axis='Z', segs=20, radius2=None):
        """A cylinder, or a cone with radius at the axis' low end and radius2 at its high end."""
        def fn(bm): bmesh.ops.create_cone(bm, cap_ends=True, segments=segs, radius1=radius, radius2=radius if radius2 is None else radius2, depth=depth)
        self.add(fn, Matrix.Translation(V(at)) @ _AXIS[axis])

    def rod(self, a, b, radius, segs=10, radius2=None):
        """A cylinder (or cone) from a to b."""
        a, b = V(a), V(b)
        def fn(bm): bmesh.ops.create_cone(bm, cap_ends=True, segments=segs, radius1=radius, radius2=radius if radius2 is None else radius2, depth=(b - a).length)
        self.add(fn, Matrix.Translation((a + b) / 2) @ (b - a).to_track_quat('Z', 'Y').to_matrix().to_4x4())

    def pipe(self, points, radius, segs=8):
        """Straight runs with a ball at each bend."""
        for a, b in zip(points, points[1:]): self.rod(a, b, radius, segs)
        for p in points[1:-1]: self.ball(radius * 1.02, p, segs=segs)

    def lathe(self, profile, at=(0, 0, 0), axis='Z', segs=24, direction=None):
        """(radius, height) points turned round an axis. From radius 0 to radius 0 it is a solid; otherwise the outline closes on itself (a ring)."""
        def fn(bm):
            loops = []
            for r, z in profile:
                if r <= 1e-6: loops.append([bm.verts.new((0, 0, z))])
                else: loops.append([bm.verts.new((math.cos(2 * PI * i / segs) * r, math.sin(2 * PI * i / segs) * r, z)) for i in range(segs)])
            solid = len(loops[0]) == 1 and len(loops[-1]) == 1
            for k in range(len(loops) - 1 if solid else len(loops)):
                p, q = loops[k], loops[(k + 1) % len(loops)]
                for i in range(segs):
                    j = (i + 1) % segs
                    if len(p) == 1 and len(q) == 1: continue
                    if len(p) == 1: bm.faces.new((p[0], q[i], q[j]))
                    elif len(q) == 1: bm.faces.new((p[i], p[j], q[0]))
                    else: bm.faces.new((p[i], p[j], q[j], q[i]))
        turn = V(direction).to_track_quat('Z', 'Y').to_matrix().to_4x4() if direction is not None else _AXIS[axis]
        self.add(fn, Matrix.Translation(V(at)) @ turn)

    def ring(self, inner, outer, depth, at=(0, 0, 0), axis='Z', segs=24, bevel=0.0, direction=None):
        """A flat-sided ring (a washer), its outer edges chamfered: magnet coils, collars, flanges."""
        h, c = depth / 2, bevel
        p = [(inner, -h), (outer, -h), (outer, h), (inner, h)] if c <= 0 else [(inner, -h), (outer - c, -h), (outer, -h + c), (outer, h - c), (outer - c, h), (inner, h)]
        self.lathe(p, at, axis, segs, direction)

    def torus(self, major, minor, at=(0, 0, 0), axis='Z', segs=24, rings=6, direction=None):
        self.lathe([(major + math.cos(2 * PI * j / rings) * minor, math.sin(2 * PI * j / rings) * minor) for j in range(rings)], at, axis, segs, direction)

    def ball(self, radius, at=(0, 0, 0), segs=16, squash=(1, 1, 1)):
        def fn(bm):
            bmesh.ops.create_uvsphere(bm, u_segments=segs, v_segments=max(4, segs // 2), radius=radius)
            bmesh.ops.scale(bm, vec=Vector(squash), verts=bm.verts)
        self.add(fn, Matrix.Translation(V(at)))

    def dome(self, radius, height, at=(0, 0, 0), axis='Z', segs=20, rings=4, direction=None):
        """A lens or cap: flat at its foot, bulging along the axis."""
        pts = [(0, 0)] + [(radius * math.cos(k / rings * PI / 2), height * math.sin(k / rings * PI / 2)) for k in range(rings)] + [(0, height)]
        self.lathe(pts, at, axis, segs, direction)

    def bolts(self, places, radius=0.03, height=0.03, axis='Z'):
        """Hexagon bolt heads standing at these places."""
        for p in places: self.cyl(radius, height, p, axis, segs=6)

    def louvres(self, centre, across, up, count, spacing, thick=0.02, out=0.02):
        """A bank of slats: `across` and `up` are vectors (the slats' full length, and the unit way they stack); they stand out along across x up."""
        across, up = V(across), V(up).normalized()
        n = across.normalized().cross(up)
        rot = Matrix((across.normalized(), up, n)).transposed()
        for k in range(count): self.box((across.length, thick, out), V(centre) + up * ((k - (count - 1) / 2) * spacing), rot=rot)

    def finish(self):
        bm = self.bm
        bmesh.ops.transform(bm, matrix=TO_BLENDER, verts=bm.verts)
        bmesh.ops.reverse_faces(bm, faces=bm.faces)          # the axes are mirrored, so the faces turn back
        bmesh.ops.dissolve_degenerate(bm, edges=bm.edges, dist=1e-5)      # faces with no area, from bevels that met
        bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4])      # so Unity never has to guess how to cut an outline with a notch in it
        bm.normal_update()
        uv = bm.loops.layers.uv.new("UVMap")                 # box projection, one unit a metre
        for f in bm.faces:
            n = f.normal
            axis = max(range(3), key=lambda i: abs(n[i]))
            a, b = [(1, 2), (0, 2), (0, 1)][axis]
            for loop in f.loops: loop[uv].uv = (loop.vert.co[a] + 0.5, loop.vert.co[b] + 0.5)
        me = bpy.data.meshes.new(self.name)
        bm.to_mesh(me); bm.free()
        me.materials.append(self.mat)
        for poly in me.polygons: poly.use_smooth = True
        me.set_sharp_from_angle(angle=math.radians(35))      # round things round, edges crisp
        ob = bpy.data.objects.new(self.name, me)
        bpy.context.scene.collection.objects.link(ob)
        return ob

PARTS = []

class Part:
    """
    One part's model. size: its tier 1 box in blocks. tint: the frame's muted colour. paint: the part's identity colour, for small painted areas.
    glow: the light's colour. reach: how far past the box it may stick out, as (x, y, back, front) in metres; 0 unless the part's row says otherwise.
    budget: most triangles.
    """
    def __init__(self, name, size=(1, 1, 1), tint=(0.40, 0.43, 0.50), paint=(0.8, 0.5, 0.2), glow=(0.2, 0.8, 1.0), reach=(0, 0, 0, 0), budget=4000, glow_strength=1.6):
        self.name, self.size, self.reach, self.budget = name, size, reach, budget
        self.pieces = []
        self._looks = {"frame": lambda: _material(name + "Tint", tint, 0.7, 0.5), "paint": lambda: _material(name + "Paint", paint, 0.45, 0.45),
                       "glow": lambda: _material(name + "Glow", tuple(c * 0.7 for c in glow), 0.0, 0.4, glow, glow_strength)}
        self._mats = {}
        self.wanted = ONLY is None or name in ONLY
        PARTS.append(self)

    def _mat(self, look):
        if look in _SHARED:
            if look not in _shared: _shared[look] = _SHARED[look]()
            return _shared[look]
        if look not in self._mats: self._mats[look] = self._looks[look]()
        return self._mats[look]

    def piece(self, name, look, pivot=None):
        """A mesh of its own: something that moves (give its pivot) or needs its own material in the game. look: frame, dark, steel, copper, paint, glow, yellow, foil, solar, window, hot, cold."""
        for p in self.pieces:
            if p.name == self.name + name: return p
        b = Builder(self.name + name, look, self._mat(look), pivot)
        self.pieces.append(b)
        return b

    frame = property(lambda s: s.piece("Frame", "frame"))
    dark = property(lambda s: s.piece("Dark", "dark"))
    steel = property(lambda s: s.piece("Steel", "steel"))
    copper = property(lambda s: s.piece("Copper", "copper"))
    paint = property(lambda s: s.piece("Paint", "paint"))
    glow = property(lambda s: s.piece("Glow", "glow"))

def finish(family):
    """Checks every part, exports the family's meshes as one FBX and renders the previews."""
    good = True
    done = []
    for part in PARTS:
        part.pieces = [p for p in part.pieces if p.used]
        if not part.wanted: continue
        half = [s / 2 for s in part.size]
        lo_ok = (-half[0] - part.reach[0], -half[1] - part.reach[1], -half[2] - part.reach[2])
        hi_ok = (half[0] + part.reach[0], half[1] + part.reach[1], half[2] + part.reach[3])
        part.objects, total, notes = [], 0, []
        for p in part.pieces:
            lo = [min(v.co[i] for v in p.bm.verts) for i in range(3)]; hi = [max(v.co[i] for v in p.bm.verts) for i in range(3)]
            tris = sum(len(f.verts) - 2 for f in p.bm.faces); total += tris
            inside = all(lo[i] >= lo_ok[i] - 1e-4 and hi[i] <= hi_ok[i] + 1e-4 for i in range(3))
            if not inside: notes.append(p.name + " OUTSIDE ITS BOX")
            pivot = f"  pivot {tuple(round(c, 3) for c in p.pivot)}" if p.pivot else ""
            print(f"[parts]   {p.name:26} {p.look:7} {tris:5} tris  x {lo[0]:+.3f}..{hi[0]:+.3f}  y {lo[1]:+.3f}..{hi[1]:+.3f}  z {lo[2]:+.3f}..{hi[2]:+.3f}{pivot}")
            part.objects.append(p.finish())
        if total > part.budget: notes.append(f"OVER BUDGET ({part.budget})")
        good &= not notes
        done.append(part)
        print(f"[parts] {part.name:20} {len(part.pieces)} pieces {total:6} tris  {'ok' if not notes else '; '.join(notes)}")
    print(f"[parts] {family}: {len(done)} parts, all checks passed: {good}")
    made = [o for part in done for o in part.objects]
    if OUT and ONLY is None and made:
        bpy.ops.object.select_all(action='DESELECT')
        for o in made: o.select_set(True)
        bpy.context.view_layer.objects.active = made[0]
        bpy.ops.export_scene.fbx(filepath=OUT, use_selection=True, object_types={'MESH'}, axis_forward='-Z', axis_up='Y',
                                 apply_scale_options='FBX_SCALE_ALL', bake_space_transform=True, mesh_smooth_type='FACE', add_leaf_bones=False)
        print("[parts] wrote", OUT)
    if PREVIEW: _preview(family, done)

def _preview(family, parts):
    """One sheet: a column a part, seen from its front (above) and its back (below), each scaled to the same size."""
    os.makedirs(PREVIEW, exist_ok=True)
    s = bpy.context.scene
    engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties['engine'].enum_items]
    s.render.engine = 'BLENDER_EEVEE' if 'BLENDER_EEVEE' in engines else 'BLENDER_EEVEE_NEXT'
    if s.world is None: s.world = bpy.data.worlds.new("World")
    s.world.use_nodes = True
    s.world.node_tree.nodes["Background"].inputs[0].default_value = (0.16, 0.17, 0.19, 1)
    s.view_settings.view_transform = 'AgX'
    for energy, at, colour in ((4.0, (-4, -9, 6), (1, 1, 1)), (2.5, (6, 7, 5), (0.8, 0.88, 1)), (1.8, (8, -8, 1), (1, 1, 1))):
        light = bpy.data.lights.new("Sun", 'SUN'); light.energy = energy; light.color = colour
        ob = bpy.data.objects.new("Sun", light); ob.rotation_euler = (-Vector(at)).to_track_quat('-Z', 'Y').to_euler(); s.collection.objects.link(ob)
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); s.collection.objects.link(cam); s.camera = cam
    cam.data.type = 'ORTHO'
    columns = min(len(parts), 5)
    rows = (len(parts) + columns - 1) // columns
    gap, tall = 1.75, 1.62
    d = Vector((0.42, -1, 0.38)).normalized()             # from the parts to the camera; the sheet's grid runs along the camera's own right and up
    face = d.to_track_quat('Z', 'Y')
    right, up = face @ Vector((1, 0, 0)), face @ Vector((0, 1, 0))
    def spot(col, row): return right * (col * gap) - up * (row * tall)
    for i, part in enumerate(parts):
        corners = [o.matrix_world @ v.co for o in part.objects for v in o.data.vertices]
        middle = sum(((max(c[k] for c in corners) + min(c[k] for c in corners)) / 2 * Vector([float(k == j) for j in range(3)]) for k in range(3)), Vector())
        k = 1.12 / max(max(c[a] for c in corners) - min(c[a] for c in corners) for a in range(3))
        col, row = i % columns, i // columns
        for back in (False, True):
            at = spot(col, row * 2 + back)
            turn = Matrix.Rotation(PI if back else 0.0, 4, 'Z')
            for o in part.objects:
                c = o if not back else bpy.data.objects.new(o.name + "Back", o.data)
                if back: s.collection.objects.link(c)
                c.matrix_world = Matrix.Translation(at) @ turn @ Matrix.Scale(k, 4) @ Matrix.Translation(-middle)
        label = bpy.data.curves.new("Label", 'FONT'); label.body = part.name; label.size = 0.13; label.align_x = 'CENTER'
        ob = bpy.data.objects.new("Label", label); s.collection.objects.link(ob)
        ob.data.materials.append(_material("Text", (1, 1, 1), 0, 1, (1, 1, 1), 1.0))
        ob.location = spot(col, row * 2) + up * 0.84 + d * 2
        ob.rotation_euler = face.to_euler()
    wide, high = columns * gap, rows * 2 * tall
    middle = spot((columns - 1) / 2, (rows * 2 - 1) / 2) + up * 0.08
    cam.location = middle + d * 40
    cam.rotation_euler = face.to_euler()
    px = 330 if len(parts) > 2 else 620
    s.render.resolution_x, s.render.resolution_y = int(columns * px), int(columns * px * high * 1.0 / wide)
    cam.data.ortho_scale = max(wide, high) * 1.04
    s.render.filepath = os.path.join(PREVIEW, (family if ONLY is None else "_".join(sorted(ONLY))[:60]) + ".png")
    bpy.ops.render.render(write_still=True)
    print("[parts] preview", s.render.filepath)
