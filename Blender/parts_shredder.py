"""
Stardust: the grinder's shredder in the open-works industrial style (PARTSTYLE.md; the kit is part_kit.py). Run headless:
  blender -b --factory-startup --python Blender/parts_shredder.py -- <out.fbx or -> [preview folder] [Part,Part: only these]

GrinderShredder.cs lays the pieces out for the grinder's width, one combined mesh a shaft and one for all the mounts:
- "GrinderRotor": 1 m of shaft along X with a cutter wheel at x -0.25 and +0.25, the second turned half a tooth. Each tooth is a steel chisel bolted in a
  holder. The teeth lead with a positive turn about X. `Edge` is the hard tips, which glow while grinding.
- "GrinderMount": what holds one end of one shaft: a bearing housing on two struts and a drive shaft from the grinder's face. The middle of the shaft is the
  origin, +X is outward, +Z away from the grinder; it is the same upside down, so the other side is this one turned half round.
- "GrinderLink": the tie between two mounts, one shaft above the other; its origin is halfway.
Fixed: tips 1.12 m from the axis, shafts 2 m apart with their wheels 0.25 m apart in between, so past a radius of 0.88 nothing may be over 0.22 thick.
The original shredder is shredder_rotor.py.
"""
import os, sys
sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from part_kit import *

TINT, PAINT, GLOW = (0.36, 0.27, 0.21), (0.72, 0.24, 0.03), (1.0, 0.35, 0.05)      # the Grinder's
TEETH = 4
WHEELS = ((-0.25, 0.0), (0.25, PI / TEETH))
MOUNT_X, FACE = 2.0, -1.05                                                           # where the mount starts along the shaft, and the grinder's face

def slab(b, outline, width, x, angle=0.0, chamfer=0.02):
    """A plate across the shaft: an outline of (along the turn, out from the axis) points, both its rims chamfered."""
    middle = sum((Vector(p) for p in outline), Vector((0, 0))) / len(outline)
    def fn(bm):
        layers = []
        for side, inset in ((-1, chamfer), (-1, 0), (1, 0), (1, chamfer)):
            loop = []
            for p in outline:
                q = Vector(p); d = middle - q
                q += d.normalized() * min(inset * 1.4, d.length * 0.4)
                a = angle
                y, z = math.cos(a) * q.y - math.sin(a) * q.x, math.sin(a) * q.y + math.cos(a) * q.x
                loop.append(bm.verts.new((x + side * (width / 2 - (chamfer if inset == 0 else 0)), y, z)))
            layers.append(loop)
        n = len(outline)
        for p, q in zip(layers, layers[1:]):
            for i in range(n): bm.faces.new((p[i], p[(i + 1) % n], q[(i + 1) % n], q[i]))
        bm.faces.new(layers[0]); bm.faces.new(layers[-1])
    b.add(fn)

def rotor():
    p = Part("GrinderRotor", size=(1, 2.24, 2.24), tint=TINT, paint=PAINT, glow=GLOW, reach=(0.001, 0.001, 0.001, 0.001), budget=1400)
    p.steel.cyl(0.33, 1.0, axis='X', segs=6)
    edge = p.piece("Edge", "steel")
    for x, turned in WHEELS:
        rim = []                                                                     # the wheel: a gullet in front of each tooth
        for k in range(TEETH):
            for a, r in ((-32, 0.70), (-8, 0.76), (13, 0.70), (30, 0.61)):
                t = math.radians(k * 360 / TEETH + a); rim.append((math.sin(t) * r, math.cos(t) * r))
        slab(p.dark, rim, 0.17, x, turned, 0.03)
        p.paint.cyl(0.50, 0.235, at=(x, 0, 0), axis='X', segs=8)                     # the clamping hub, and its nut
        p.dark.cyl(0.41, 0.33, at=(x, 0, 0), axis='X', segs=8)
        for k in range(TEETH):
            a = turned + k * 2 * PI / TEETH
            slab(p.frame, [(-0.37, 0.56), (0.13, 0.53), (0.16, 0.80), (-0.12, 0.86), (-0.37, 0.72)], 0.29, x, a, 0.035)      # the holder
            slab(p.steel, [(-0.10, 0.74), (0.11, 0.70), (0.19, 0.90), (0.27, 1.03), (-0.06, 1.02)], 0.17, x, a, 0.02)     # the chisel
            slab(edge, [(0.165, 0.90), (0.315, 1.055), (0.20, 1.10), (0.02, 1.045)], 0.205, x, a, 0.02)                                      # its hard tip
            q = Vector((-0.12, 0.70))
            p.steel.cyl(0.062, 0.36, at=(x, math.cos(a) * q.y - math.sin(a) * q.x, math.sin(a) * q.y + math.cos(a) * q.x), axis='X', segs=6)      # the bolt through it
rotor()

def beam(b, a, c, wide, high, bevel):
    """A square beam from a to c in the plane across the shaft: wide along the shaft."""
    a, c = V(a), V(c); z = (c - a).normalized(); x = Vector((1, 0, 0)); y = z.cross(x)
    b.box((wide, high, (c - a).length), (a + c) / 2, bevel, Matrix((x, y, z)).transposed())

def mount():
    p = Part("GrinderMount", size=(5, 2, 2.3), tint=TINT, paint=PAINT, glow=GLOW, budget=1500)
    m = MOUNT_X + 0.27
    # the foot on the grinder's face, and two struts out to the housing
    p.frame.box((0.42, 1.90, 0.16), at=(m, 0, FACE + 0.04), bevel=0.035)
    for s in (-1, 1):
        beam(p.frame, (m, s * 0.74, FACE + 0.06), (m, s * 0.30, -0.08), 0.30, 0.24, 0.035)
        p.dark.box((0.38, 0.34, 0.16), at=(m, s * 0.74, FACE + 0.15), bevel=0.03)                        # the strut's shoe, bolted
        for x in (-0.13, 0.13): p.steel.cyl(0.05, 0.06, at=(m + x, s * 0.865, FACE + 0.24), segs=6)
    # the housing: an eight-sided block with the bearing's steel race showing on both faces
    side = [tuple(polar(a, 0.56))[:2] for a in around(8, PI / 8)]
    p.frame.prism(side, 0.36, at=(m, 0, 0), axis='X', bevel=0.045)
    p.steel.ring(0.24, 0.43, 0.46, at=(m, 0, 0), axis='X', segs=16, bevel=0.03)
    p.dark.cyl(0.30, 0.450, at=(m - 0.011, 0, 0), axis='X', segs=12)
    p.steel.cyl(0.25, 0.30, at=(MOUNT_X - 0.05, 0, 0), axis='X', segs=12)                                 # the journal, out to a shaft that ends short
    p.steel.cyl(0.11, 0.06, at=(m + 0.199, 0, 0), axis='X', segs=6)
    # the drive: from the gearbox behind the frame to a bevel box on the housing
    p.steel.rod((m, 0, FACE), (m, 0, -0.5), 0.10, 10)
    p.dark.cyl(0.17, 0.12, at=(m, 0, FACE + 0.17), segs=10)
    p.dark.cyl(0.18, 0.20, at=(m, 0, -0.57), segs=10)
    p.copper.cyl(0.145, 0.10, at=(m, 0, -0.42 - 0.31), segs=10)
    # the guard in front: an armoured nose with hazard paint
    p.dark.prism([(0.36, 0.44), (0.57, 0.24), (0.57, -0.24), (0.36, -0.44), (0.30, -0.36), (0.44, -0.18), (0.44, 0.18), (0.30, 0.36)], 0.42, at=(m, 0, 0), axis='X')
    for y in (-0.13, 0.13): p.paint.box((0.436, 0.10, 0.10), at=(m, y, 0.53), bevel=0.015)
mount()

def link():
    p = Part("GrinderLink", size=(5, 2, 2.3), tint=TINT, paint=PAINT, glow=GLOW, budget=300)
    m = MOUNT_X + 0.27
    p.frame.box((0.24, 1.06, 0.26), at=(m, 0, 0.0), bevel=0.035)                                           # housing to housing
    p.dark.box((0.32, 0.30, 0.34), at=(m, 0, 0.0), bevel=0.035)
    p.paint.box((0.33, 0.12, 0.35), at=(m, 0, 0.0), bevel=0.03)
    p.frame.box((0.36, 0.20, 0.12), at=(m, 0, FACE + 0.035), bevel=0.02)                                   # foot to foot
link()

def assembly():
    """Preview only: the 5 m grinder's shredder as GrinderShredder lays it out, from in front and from the side."""
    s = bpy.context.scene
    for o in list(s.collection.objects): s.collection.objects.unlink(o)
    by = {q.name: q for q in PARTS}
    def put(name, m):
        for o in by[name].objects:
            c = bpy.data.objects.new(o.name + "Set", o.data); s.collection.objects.link(c); c.matrix_world = TO_BLENDER @ m @ TO_BLENDER.inverted()
    for i, y in enumerate((1.0, -1.0)):
        turn = Matrix.Rotation(PI * i, 4, 'Y'); spin = Matrix.Rotation(0.3, 4, 'X')
        for k in range(4): put("GrinderRotor", Matrix.Translation((-0.125 if i else 0.125, y, 0)) @ turn @ spin @ Matrix.Translation((k - 1.5, 0, 0)))
        for side in (0, 1): put("GrinderMount", Matrix.Translation((0, y, 0)) @ Matrix.Rotation(PI * side, 4, 'Z'))
    for side in (0, 1): put("GrinderLink", Matrix.Rotation(PI * side, 4, 'Z'))
    for energy, at in ((4.0, (-4, -9, 6)), (2.5, (6, 7, 5)), (1.8, (8, -8, 1))):
        light = bpy.data.lights.new("Sun", 'SUN'); light.energy = energy
        ob = bpy.data.objects.new("Sun", light); ob.rotation_euler = (-Vector(at)).to_track_quat('-Z', 'Y').to_euler(); s.collection.objects.link(ob)
    cam = bpy.data.objects.new("Cam2", bpy.data.cameras.new("Cam2")); s.collection.objects.link(cam); s.camera = cam
    cam.data.type = 'ORTHO'; cam.data.ortho_scale = 6.4
    s.render.resolution_x, s.render.resolution_y = 1100, 900
    for name, d in (("front", (0.5, -1, 0.35)), ("side", (1, -0.12, 0.1)), ("back", (0.6, 1, 0.3))):
        d = Vector(d).normalized(); cam.location = d * 30; cam.rotation_euler = d.to_track_quat('Z', 'Y').to_euler()
        s.render.filepath = os.path.join(PREVIEW, "shredder_" + name + ".png"); bpy.ops.render.render(write_still=True)

finish("shredder")
if PREVIEW and ONLY is None: assembly()
