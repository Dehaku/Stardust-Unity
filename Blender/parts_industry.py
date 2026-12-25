"""
Stardust: the industry parts, in the open-works industrial style (PARTSTYLE.md; the kit is part_kit.py). Run headless:
  blender -b --factory-startup --python Blender/parts_industry.py -- <out.fbx or -> [preview folder] [Part,Part: only these]
"""
import os, sys
sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from part_kit import *

SIDES = (-1, 1)

def bar(b, start, end, wide, thick, bevel=0.0, flat=(1, 0, 0)):
    """A square bar from one point to another; `wide` is measured along `flat`, `thick` across it."""
    start, end = V(start), V(end)
    along = (end - start).normalized()
    up = along.cross(V(flat)).normalized()
    b.box((wide, thick, (end - start).length), (start + end) / 2, bevel, Matrix((up.cross(along), up, along)).transposed())

def inlet(p, at, r=0.11, axis='Z'):
    """The power socket on a back plate: a dark collar round a copper contact."""
    n = {'Z': V(0, 0, 1), 'X': V(1, 0, 0), 'Y': V(0, 1, 0)}[axis]
    p.steel.ring(r * 0.62, r, r * 0.4, at=at, axis=axis, segs=12, bevel=r * 0.1)
    p.copper.cyl(r * 0.63, r * 0.24, at=V(at) - n * (r * 0.03), axis=axis, segs=12)

def slab(b, points, depth, at=(0, 0, 0), axis='Z', bevel=0.0):
    """Builder.prism, but its faces stay flat: the kit's smoothing rounds off a cut corner next to a chamfer. Marked here, cut apart at the end."""
    place = {'Z': lambda u, v, t: (u, v, t), 'X': lambda u, v, t: (t, v, u), 'Y': lambda u, v, t: (u, t, v)}[axis]
    def fn(bm):
        f = bm.faces.new([bm.verts.new(place(u, v, -depth / 2)) for u, v in points])
        r = bmesh.ops.extrude_face_region(bm, geom=[f])
        bmesh.ops.translate(bm, vec=place(0, 0, depth), verts=[v for v in r['geom'] if isinstance(v, bmesh.types.BMVert)])
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        if bevel > 0: bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=1, affect='EDGES', profile=0.5)
        for f in bm.faces: f.material_index = 1
    b.add(fn, Matrix.Translation(V(at)))

def cut(half, corner, half2=None):
    """A square (or half x half2) outline with cut corners."""
    h2 = half if half2 is None else half2
    return [(-half, -h2 + corner), (-half + corner, -h2), (half - corner, -h2), (half, -h2 + corner), (half, h2 - corner), (half - corner, h2), (-half + corner, h2), (-half, h2 - corner)]

# ------------------------------------------------------------------ Fabricator: a C-frame press. Elements go in the funnel, hot pucks are pressed, cold ones lie in front
def fabricator():
    p = Part("Fabricator", tint=(0.40, 0.46, 0.54), paint=(0.22, 0.52, 1.0), glow=(0.45, 0.78, 1.0))
    zc = 0.08                                                                          # the ram's axis
    p.frame.box((0.98, 0.13, 0.98), at=(0, -0.435, 0), bevel=0.03)
    cheek = [(-0.45, -0.39), (0.44, -0.39), (0.44, -0.27), (0.34, -0.20), (-0.04, -0.20), (-0.13, -0.11), (-0.13, 0.03), (-0.04, 0.12), (0.36, 0.12), (0.42, 0.18), (0.42, 0.30), (0.34, 0.38), (-0.36, 0.38), (-0.45, 0.29)]
    for s in SIDES:                                                                    # two C-shaped cheeks take the force
        slab(p.frame, cheek, 0.17, at=(s * 0.375, 0, 0), axis='X', bevel=0.022)
        p.paint.box((0.175, 0.09, 0.03), at=(s * 0.375, 0.24, 0.42), bevel=0.01)
        slab(p.dark, [(-0.40, -0.28), (-0.20, -0.28), (-0.20, 0.10), (-0.10, 0.22), (0.20, 0.22), (0.20, 0.31), (-0.34, 0.31), (-0.40, 0.25)], 0.02, at=(s * 0.468, 0, 0), axis='X', bevel=0.006)
        p.steel.bolts([(s * 0.466, y, z) for y, z in ((0.25, 0.31), (-0.31, 0.31), (-0.31, 0.05))], 0.032, 0.03, 'X')
    p.frame.box((0.62, 0.20, 0.42), at=(0, 0.26, 0.13), bevel=0.025)                   # the crown between them
    p.dark.cyl(0.15, 0.07, at=(0, 0.385, zc), axis='Y', segs=16)
    p.steel.cyl(0.115, 0.06, at=(0, 0.445, zc), axis='Y', segs=16)                      # the hydraulic cylinder's cap
    p.steel.cyl(0.105, 0.22, at=(0, 0.10, zc), axis='Y', segs=16)                      # the ram
    p.dark.ring(0.10, 0.165, 0.05, at=(0, 0.145, zc), axis='Y', segs=16, bevel=0.012)
    p.dark.box((0.54, 0.075, 0.40), at=(0, 0.015, zc), bevel=0.02)                     # the moving platen, on four guide pins
    p.paint.box((0.36, 0.045, 0.02), at=(0, 0.015, zc + 0.203), bevel=0.006)
    for sx in SIDES:
        for sz in SIDES: p.steel.cyl(0.026, 0.56, at=(sx * 0.225, -0.10, zc + sz * 0.15), axis='Y', segs=8)
    p.steel.cyl(0.17, 0.06, at=(0, -0.05, zc), axis='Y', segs=20, radius2=0.20)        # upper die
    p.dark.box((0.56, 0.07, 0.42), at=(0, -0.345, zc), bevel=0.02)                     # the anvil
    p.steel.cyl(0.20, 0.06, at=(0, -0.285, zc), axis='Y', segs=20)                     # lower die
    p.copper.ring(0.19, 0.245, 0.05, at=(0, -0.235, zc), axis='Y', segs=20, bevel=0.012)      # induction coil round the hot puck
    p.steel.cyl(0.15, 0.13, at=(0, -0.20, zc), axis='Y', segs=20)                      # the puck, cold
    p.glow.cyl(0.175, 0.125, at=(0, -0.143, zc), axis='Y', segs=20)                    # and hot
    p.dark.box((0.62, 0.035, 0.20), at=(0, -0.36, 0.385), bevel=0.01)                  # finished pucks on the front tray
    for x in (-0.2, 0, 0.2):
        p.steel.cyl(0.085, 0.05, at=(x, -0.32, 0.39), axis='Y', segs=14)
        p.dark.cyl(0.045, 0.01, at=(x, -0.293, 0.39), axis='Y', segs=10)
    # the funnel and the mixing pot under it, behind the press
    p.steel.lathe([(0, -0.24), (0.10, -0.20), (0.16, -0.12), (0.16, 0.22), (0, 0.22)], at=(0, 0, -0.27), axis='Y', segs=16)
    for y in (-0.08, 0.16): p.dark.ring(0.15, 0.185, 0.05, at=(0, y, -0.27), axis='Y', segs=16, bevel=0.01)
    p.steel.pipe([(0, -0.20, -0.27), (0, -0.30, -0.27), (0, -0.30, -0.12)], 0.05)
    p.frame.lathe([(0.13, 0.20), (0.15, 0.20), (0.205, 0.44), (0.205, 0.495), (0.17, 0.495), (0.17, 0.45), (0.10, 0.28)], at=(0, 0, -0.27), axis='Y', segs=12)
    p.paint.ring(0.195, 0.213, 0.04, at=(0, 0.465, -0.27), axis='Y', segs=12)
    p.dark.cyl(0.13, 0.03, at=(0, 0.33, -0.27), axis='Y', segs=12)
    # the back
    p.dark.box((0.60, 0.66, 0.06), at=(0, -0.05, -0.44), bevel=0.015)
    p.steel.louvres((0, 0.12, -0.472), (0.44, 0, 0), (0, 1, 0), 4, 0.065, 0.022, 0.02)
    inlet(p, (0, -0.20, -0.475), 0.11)
fabricator()

# ------------------------------------------------------------------ Assembler: three robot arms at a round bed
def arm(p, foot, turn, elbow, tip, size=1.0):
    """A robot arm: a turret at `foot`, an elbow and a tip at (outwards, up) from the shoulder, in the upright plane at angle `turn` round Y."""
    foot = V(foot)
    out = V(math.sin(turn), 0, math.cos(turn)); side = V(math.cos(turn), 0, -math.sin(turn)); up = V(0, 1, 0)
    w = 0.1 * size
    p.dark.cyl(0.115 * size, 0.07, at=foot + up * 0.035, axis='Y', segs=14)
    p.steel.cyl(0.085 * size, 0.05, at=foot + up * 0.09, axis='Y', segs=14)
    shoulder = foot + up * 0.17
    for s in SIDES: p.frame.box((0.035, 0.17, 0.12 * size), at=shoulder + side * (s * 0.075 * size) - up * 0.02, bevel=0.01, rot=Matrix.Rotation(turn, 3, 'Y'))
    e = shoulder + out * elbow[0] + up * elbow[1]
    t = shoulder + out * tip[0] + up * tip[1]
    p.steel.rod(shoulder - side * 0.11 * size, shoulder + side * 0.11 * size, 0.05 * size, 12)
    d = (e - shoulder).normalized()
    bar(p.frame, shoulder - d * 0.03, e + d * 0.03, w, 0.095 * size, 0.018, side)
    bar(p.paint, shoulder + d * 0.09, shoulder + d * ((e - shoulder).length - 0.09), w + 0.014, 0.062 * size, 0.008, side)
    p.dark.rod(e - side * 0.085 * size, e + side * 0.085 * size, 0.068 * size, 12)
    p.steel.rod(e - side * 0.098 * size, e + side * 0.098 * size, 0.034 * size, 8)
    f = (t - e).normalized()
    wrist = t - f * 0.13
    bar(p.frame, e, wrist, 0.085 * size, 0.085 * size, 0.016, side)
    p.steel.rod(wrist - f * 0.03, wrist + f * 0.03, 0.052 * size, 10)
    p.dark.rod(wrist + f * 0.03, t - f * 0.03, 0.04 * size, 8, radius2=0.026 * size)
    p.steel.rod(t - f * 0.035, t, 0.02, 6, radius2=0.012)
    return t

def assembler():
    p = Part("Assembler", tint=(0.34, 0.38, 0.50), paint=(0.06, 0.14, 0.75), glow=(0.30, 0.50, 1.0))
    slab(p.frame, cut(0.49, 0.13), 0.14, at=(0, -0.425, 0), axis='Y', bevel=0.03)
    z = 0.10                                                                           # the bed's middle
    p.dark.cyl(0.35, 0.05, at=(0, -0.335, z), axis='Y', segs=24)
    p.steel.ring(0.27, 0.32, 0.05, at=(0, -0.30, z), axis='Y', segs=24, bevel=0.012)
    p.glow.ring(0.215, 0.255, 0.02, at=(0, -0.298, z), axis='Y', segs=24)
    p.steel.cyl(0.20, 0.05, at=(0, -0.30, z), axis='Y', segs=20)
    for a in around(6): p.dark.box((0.10, 0.02, 0.035), at=(math.cos(a) * 0.155, -0.272, z + math.sin(a) * 0.155), rot=Matrix.Rotation(-a, 3, 'Y'))
    # the work: a small motor, its windings on and its lid still off
    p.dark.cyl(0.115, 0.05, at=(0, -0.255, z), axis='Y', segs=16)
    p.copper.ring(0.05, 0.10, 0.07, at=(0, -0.20, z), axis='Y', segs=16, bevel=0.018)
    p.steel.cyl(0.032, 0.14, at=(0, -0.19, z), axis='Y', segs=10)
    p.glow.ball(0.05, (0, -0.105, z), segs=10)                                         # the weld, where the three tips meet
    for s in SIDES: arm(p, (s * 0.365, -0.36, -0.03), -s * (PI / 2 - 0.40), (-0.02, 0.33), (0.275, 0.085), 1.15)
    slab(p.frame, [(-0.29, -0.36), (0.29, -0.36), (0.29, -0.16), (0.19, -0.06), (-0.19, -0.06), (-0.29, -0.16)], 0.25, at=(0, 0, -0.345), bevel=0.025)   # the third arm's stand
    arm(p, (0, -0.065, -0.335), 0, (0.045, 0.285), (0.395, -0.165), 1.25)
    p.dark.box((0.40, 0.17, 0.02), at=(0, -0.24, -0.471), bevel=0.006)                 # power and vents on its back
    inlet(p, (0, -0.24, -0.475), 0.075)
    for s in SIDES: p.steel.louvres((s * 0.14, -0.24, -0.487), (0.09, 0, 0), (0, 1, 0), 3, 0.045, 0.018, 0.012)
    for s in SIDES:                                                                    # bins of loose parts in the front corners
        p.dark.box((0.15, 0.09, 0.13), at=(s * 0.355, -0.32, 0.345), bevel=0.012, rot=Matrix.Rotation(s * PI / 4, 3, 'Y'))
        p.paint.box((0.160, 0.025, 0.140), at=(s * 0.355, -0.30, 0.345), bevel=0.006, rot=Matrix.Rotation(s * PI / 4, 3, 'Y'))
        for k in SIDES: p.steel.ball(0.03, (s * 0.355 + k * 0.03, -0.27, 0.345 - s * k * 0.03), segs=6)
        p.dark.box((0.012, 0.07, 0.46), at=(s * 0.489, -0.425, 0), bevel=0.004)        # vents along the sides
        for k in range(5): p.steel.box((0.014, 0.045, 0.02), at=(s * 0.493, -0.425, -0.16 + k * 0.08))
    p.dark.box((0.50, 0.06, 0.012), at=(0, -0.425, 0.489), bevel=0.004)
    for k in range(4): p.paint.box((0.07, 0.035, 0.012), at=(-0.18 + k * 0.12, -0.425, 0.494))
assembler()

# ------------------------------------------------------------------ Factory: a gantry printing a rocket bell, plated below the hot line and bare ribs above it
def factory():
    p = Part("Factory", tint=(0.48, 0.43, 0.38), paint=(1.0, 0.36, 0.04), glow=(1.0, 0.55, 0.15))
    p.frame.box((0.98, 0.12, 0.98), at=(0, -0.44, 0), bevel=0.03)
    for sx in SIDES:
        for sz in SIDES:
            p.frame.box((0.11, 0.72, 0.11), at=(sx * 0.425, -0.05, sz * 0.425), bevel=0.022)
            p.dark.box((0.15, 0.06, 0.15), at=(sx * 0.41, -0.361, sz * 0.41), bevel=0.015)
        p.frame.box((0.12, 0.10, 0.98), at=(sx * 0.425, 0.335, 0), bevel=0.022)         # the rails the bridge runs on
        p.steel.box((0.045, 0.03, 0.90), at=(sx * 0.425, 0.395, 0), bevel=0.006)
        bar(p.steel, (sx * 0.43, -0.32, -0.36), (sx * 0.43, 0.28, 0.02), 0.03, 0.04)      # braces on the sides
        bar(p.steel, (sx * 0.43, -0.32, 0.36), (sx * 0.43, 0.28, -0.02), 0.03, 0.04)
        p.dark.box((0.05, 0.10, 0.12), at=(sx * 0.43, 0.27, 0), bevel=0.012)
    zb = 0.05                                                                          # the bridge and the work under it
    p.paint.box((0.78, 0.10, 0.15), at=(0, 0.435, zb), bevel=0.02)
    for sx in SIDES:
        p.dark.box((0.15, 0.09, 0.24), at=(sx * 0.415, 0.4455, zb), bevel=0.02)
        for sz in SIDES: p.steel.cyl(0.028, 0.16, at=(sx * 0.415, 0.42, zb + sz * 0.08), axis='X', segs=8)
    p.dark.box((0.26, 0.13, 0.22), at=(0, 0.41, zb), bevel=0.02)                       # the trolley, and the fork that straddles the work
    p.steel.cyl(0.06, 0.10, at=(0, 0.33, zb), axis='Y', segs=12)
    p.frame.box((0.66, 0.07, 0.12), at=(0, 0.27, zb), bevel=0.018)
    for sx in SIDES:
        p.frame.box((0.08, 0.27, 0.10), at=(sx * 0.29, 0.13, zb), bevel=0.018)
        p.dark.box((0.10, 0.09, 0.12), at=(sx * 0.285, 0.0, zb), bevel=0.018)
        p.steel.rod((sx * 0.25, -0.01, zb), (sx * 0.175, -0.035, zb), 0.032, 8, radius2=0.014)
    p.dark.cyl(0.31, 0.04, at=(0, -0.365, zb), axis='Y', segs=24)                      # the turntable
    p.steel.ring(0.24, 0.29, 0.03, at=(0, -0.34, zb), axis='Y', segs=24, bevel=0.008)
    p.steel.lathe([(0, -0.335), (0.265, -0.335), (0.245, -0.25), (0.20, -0.15), (0.155, -0.055), (0, -0.055)], at=(0, 0, zb), axis='Y', segs=20)
    for y, r in ((-0.30, 0.262), (-0.20, 0.226), (-0.11, 0.184)): p.dark.ring(r - 0.02, r + 0.012, 0.022, at=(0, y, zb), axis='Y', segs=20)
    p.glow.ring(0.10, 0.165, 0.032, at=(0, -0.042, zb), axis='Y', segs=20)              # the hot line, where it grows
    for a in around(8, PI / 8):                                                         # ribs still to be plated
        c, d = math.cos(a), math.sin(a)
        p.steel.rod((c * 0.135, -0.055, zb + d * 0.135), (c * 0.115, 0.03, zb + d * 0.115), 0.013, 5)
        p.steel.rod((c * 0.115, 0.03, zb + d * 0.115), (c * 0.155, 0.10, zb + d * 0.155), 0.013, 5)
        p.steel.rod((c * 0.155, 0.10, zb + d * 0.155), (c * 0.155, 0.19, zb + d * 0.155), 0.013, 5)
    for y, r in ((0.03, 0.115), (0.10, 0.155), (0.185, 0.155)): p.steel.torus(r, 0.017, at=(0, y, zb), axis='Y', segs=16, rings=4)
    for k in range(2): p.steel.cyl(0.032, 0.62, at=(0, -0.352, 0.375 + k * 0.075), axis='X', segs=8)            # rollers: it leaves by the front
    for s in SIDES: p.dark.box((0.05, 0.07, 0.17), at=(s * 0.32, -0.35, 0.41), bevel=0.012)
    p.dark.box((0.74, 0.44, 0.05), at=(0, -0.16, -0.445), bevel=0.012)                 # the back
    p.frame.box((0.76, 0.05, 0.08), at=(0, 0.08, -0.44), bevel=0.014)
    inlet(p, (0, -0.16, -0.475), 0.10)
    for s in SIDES: p.steel.louvres((s * 0.24, -0.16, -0.472), (0.18, 0, 0), (0, 1, 0), 5, 0.065, 0.022, 0.018)
factory()

# ------------------------------------------------------------------ Electrolysis: a cell of plates between two gas columns, water from the drum behind
def electrolysis():
    p = Part("Electrolysis", tint=(0.38, 0.48, 0.52), paint=(0.05, 0.62, 0.72), glow=(0.35, 0.95, 1.0))
    p.frame.box((0.98, 0.12, 0.98), at=(0, -0.44, 0), bevel=0.03)
    zc = 0.17
    for s in SIDES:                                                                    # a column each side: a cage round a riser, bubbles going up
        x = s * 0.32
        p.dark.cyl(0.165, 0.06, at=(x, -0.355, zc), axis='Y', segs=16)
        p.steel.cyl(0.15, 0.05, at=(x, -0.305, zc), axis='Y', segs=16)
        p.dark.cyl(0.045, 0.60, at=(x, -0.05, zc), axis='Y', segs=8)
        for a in around(6): p.steel.cyl(0.017, 0.56, at=(x + math.cos(a) * 0.135, -0.05, zc + math.sin(a) * 0.135), axis='Y', segs=5)
        p.steel.torus(0.137, 0.02, at=(x, -0.05, zc), axis='Y', segs=16, rings=4)
        p.steel.lathe([(0, 0.20), (0.155, 0.20), (0.155, 0.30), (0.13, 0.365), (0.07, 0.40), (0, 0.41)], at=(x, 0, zc), axis='Y', segs=16)
        p.paint.ring(0.15, 0.172, 0.055, at=(x, 0.245, zc), axis='Y', segs=16)
        p.dark.cyl(0.05, 0.05, at=(x, 0.42, zc), axis='Y', segs=10)
        p.steel.cyl(0.028, 0.06, at=(x, 0.46, zc), axis='Y', segs=8)
        for y in (-0.19, 0.0, 0.09): p.steel.cyl(0.10, 0.014, at=(x, y, zc), axis='Y', segs=10)     # sieve trays
        for y, r, a in ((-0.235, 0.045, 0), (-0.145, 0.055, 2.4), (-0.05, 0.06, 4.6), (0.045, 0.065, 1.2), (0.135, 0.06, 3.4)):
            p.glow.ball(r, (x + s * math.cos(a) * 0.05, y, zc + math.sin(a) * 0.05), segs=7)
        bar(p.frame, (s * 0.41, 0.02, -0.40), (s * 0.41, 0.02, 0.06), 0.08, 0.09, 0.018)    # an arm from the back wall steadies it
        p.frame.box((0.10, 0.10, 0.10), at=(s * 0.41, -0.33, -0.10), bevel=0.018)
    p.frame.box((0.42, 0.09, 0.12), at=(0, 0.253, zc), bevel=0.02)                      # the beam between them, which gathers the gas
    p.dark.box((0.33, 0.05, 0.42), at=(0, -0.36, zc + 0.01), bevel=0.012)               # the cell: plates in turn plus and minus, light between them
    p.frame.box((0.33, 0.44, 0.06), at=(0, -0.12, zc - 0.19), bevel=0.012)
    for k in range(5):
        (p.copper if k % 2 else p.steel).box((0.028, 0.36, 0.32), at=((k - 2) * 0.062, -0.155, zc + 0.02))
    for k in range(4): p.glow.box((0.02, 0.30, 0.27), at=((k - 1.5) * 0.062, -0.165, zc + 0.02))
    for y in (-0.30, 0.0): p.dark.box((0.34, 0.045, 0.035), at=(0, y, zc + 0.185), bevel=0.008)
    p.copper.box((0.34, 0.045, 0.06), at=(0, 0.05, zc + 0.11), bevel=0.008)
    p.steel.box((0.34, 0.045, 0.06), at=(0, 0.05, zc - 0.05), bevel=0.008)
    for s in SIDES: p.steel.rod((s * 0.09, 0.0, zc + 0.03), (s * 0.09, 0.22, zc + 0.03), 0.03, 8)
    p.frame.box((0.96, 0.50, 0.13), at=(0, -0.14, -0.405), bevel=0.025)                 # the back wall
    p.paint.cyl(0.13, 0.62, at=(0, 0.28, -0.30), axis='X', segs=16)                     # the water drum in its saddles
    for s in SIDES:
        p.steel.dome(0.13, 0.07, at=(s * 0.31, 0.28, -0.30), direction=(s, 0, 0), segs=16, rings=3)
        p.dark.ring(0.12, 0.15, 0.05, at=(s * 0.21, 0.28, -0.30), axis='X', segs=16)
        p.frame.box((0.12, 0.16, 0.20), at=(s * 0.21, 0.13, -0.34), bevel=0.018)
    p.steel.pipe([(0, 0.18, -0.29), (0, 0.10, -0.29), (0, 0.10, -0.05)], 0.032, segs=8)
    p.dark.box((0.80, 0.36, 0.02), at=(0, -0.14, -0.474), bevel=0.006)
    inlet(p, (0, -0.14, -0.477), 0.10)
    for s in SIDES: p.steel.louvres((s * 0.25, -0.14, -0.486), (0.18, 0, 0), (0, 1, 0), 4, 0.07, 0.022, 0.014)
electrolysis()

# ------------------------------------------------------------------ Refinery (5 m): rock falls through the hopper and the crusher into the furnace; columns and a tank part it
def cog(b, radius, depth, teeth, at, turn=0.0, tooth=0.16):
    """A toothed crusher disc round the Z axis."""
    pts = []
    for a in around(teeth, turn):
        w = PI / teeth
        for da, r in ((-w * 0.75, radius * (1 - tooth)), (-w * 0.3, radius), (w * 0.15, radius), (w * 0.45, radius * (1 - tooth))): pts.append(tuple(polar(a + da, r))[:2])
    slab(b, pts, depth, at)

def rock(b, at, r, seed):
    """A lump of rock: a crooked 20-sided ball."""
    def fn(bm):
        bmesh.ops.create_icosphere(bm, subdivisions=1, radius=r)
        for k, v in enumerate(bm.verts): v.co *= 0.82 + 0.36 * (math.sin(seed * 7.1 + k * 3.7) * 0.5 + 0.5)
    b.add(fn, Matrix.Translation(V(at)) @ Matrix.Rotation(seed * 1.3, 4, 'X') @ Matrix.Rotation(seed * 2.1, 4, 'Y'))

def flange(p, at, r, axis='Z'):
    """An outlet: a dark collar with bolts round a steel mouth."""
    p.dark.ring(r * 0.62, r, r * 0.45, at=at, axis=axis, segs=16, bevel=r * 0.08)

def column(p, x, z, r, foot, top, bands, painted):
    """A standing vessel with a domed top, collars, and a painted band."""
    p.dark.cyl(r * 1.12, 0.22, at=(x, foot + 0.11, z), axis='Y', segs=18)
    p.steel.lathe([(0, foot + 0.2), (r, foot + 0.2), (r, top - r * 0.75), (r * 0.85, top - r * 0.35), (r * 0.45, top - r * 0.06), (0, top)], at=(x, 0, z), axis='Y', segs=18)
    for y in bands: p.dark.ring(r * 0.95, r * 1.12, 0.12, at=(x, y, z), axis='Y', segs=18)
    for y, h in painted: p.paint.ring(r * 0.95, r * 1.05, h, at=(x, y, z), axis='Y', segs=18)

def refinery():
    p = Part("Refinery", size=(5, 5, 5), tint=(0.46, 0.40, 0.37), paint=(0.26, 0.085, 0.045), glow=(1.0, 0.48, 0.12), budget=12000)
    p.frame.box((4.94, 0.5, 4.94), at=(0, -2.23, 0), bevel=0.10)
    zt = 0.45                                                                          # the tower's middle
    for sx in SIDES:
        for sz in SIDES: p.frame.box((0.40, 3.3, 0.40), at=(sx * 1.05, -0.4, zt + sz * 1.3), bevel=0.06)
        p.frame.box((0.34, 0.34, 2.4), at=(sx * 1.05, 0.12, zt), bevel=0.05)
        p.dark.box((0.10, 0.95, 2.2), at=(sx * 1.02, 0.76, zt), bevel=0.03)
        for z in (zt - 0.7, zt, zt + 0.7): p.steel.cyl(0.09, 0.06, at=(sx * 1.08, 0.76, z), axis='X', segs=6)
    for sz in SIDES: p.frame.box((1.8, 0.34, 0.34), at=(0, 0.12, zt + sz * 1.3), bevel=0.05)
    # the hopper: four sloping walls and a painted lip, rocks in it
    def walls(b, foot, lip, y0, y1, thick):
        def fn(bm):
            rings = [[bm.verts.new((sx * w, y, sz * w)) for sx, sz in ((-1, -1), (1, -1), (1, 1), (-1, 1))] for w, y in ((foot, y0), (lip, y1), (lip - thick, y1), (foot - thick, y0))]
            for k in range(4):
                for i in range(4): bm.faces.new((rings[k][i], rings[k][(i + 1) % 4], rings[(k + 1) % 4][(i + 1) % 4], rings[(k + 1) % 4][i]))
        b.add(fn, Matrix.Translation((0, 0, zt)))
    walls(p.frame, 1.12, 1.82, 1.28, 2.25, 0.16)
    walls(p.dark, 1.05, 1.60, 1.36, 2.10, 0.09)
    walls(p.paint, 1.90, 1.90, 2.12, 2.42, 0.26)
    p.dark.box((2.0, 0.10, 2.0), at=(0, 1.38, zt))
    for k, (x, z, y, r) in enumerate(((-0.75, 0.7, 1.95, 0.55), (0.6, 0.75, 1.9, 0.62), (0.05, -0.1, 2.05, 0.6), (-0.8, -0.7, 1.9, 0.6), (0.85, -0.6, 1.95, 0.55), (-0.1, 0.95, 1.8, 0.45), (0.05, -0.95, 1.85, 0.45), (1.05, 0.1, 1.95, 0.35), (-1.05, 0.05, 1.95, 0.4))):
        rock(p.dark if k % 3 == 0 else p.frame, (x * 0.88, y - 0.12, zt + z * 0.88), r, k + 1)
    # the crusher: two toothed rollers turning into each other
    for s in SIDES:
        for k in range(3): cog(p.steel if k % 2 == 0 else p.dark, 0.50 if k % 2 == 0 else 0.44, 0.40, 9, (s * 0.42, 0.78, zt + 0.95 - k * 0.55), turn=s * 0.15 + k * 0.3)
        p.dark.cyl(0.17, 2.7, at=(s * 0.42, 0.78, zt), segs=10)
        p.steel.cyl(0.10, 2.8, at=(s * 0.42, 0.78, zt), segs=6)
    # the furnace: a hot core behind bars
    p.dark.lathe([(0.5, 0.0), (0.82, -0.12), (0.82, -0.36), (0.5, -0.36)], at=(0, 0, zt + 0.1), axis='Y', segs=20)
    p.dark.lathe([(0, -2.0), (0.95, -2.0), (0.95, -1.8), (0.80, -1.6), (0, -1.6)], at=(0, 0, zt + 0.1), axis='Y', segs=20)
    p.dark.cyl(0.42, 1.3, at=(0, -0.97, zt + 0.1), axis='Y', segs=12)
    p.glow.cyl(0.56, 1.16, at=(0, -0.97, zt + 0.1), axis='Y', segs=20)
    for a in around(10, PI / 10): p.steel.cyl(0.055, 1.35, at=(math.cos(a) * 0.72, -0.97, zt + 0.1 + math.sin(a) * 0.72), axis='Y', segs=6)
    for y in (-0.72, -1.22): p.steel.torus(0.72, 0.075, at=(0, y, zt + 0.1), axis='Y', segs=20, rings=5)
    for y in (-0.28, -1.66): p.copper.ring(0.80, 0.93, 0.13, at=(0, y, zt + 0.1), axis='Y', segs=20, bevel=0.03)       # its heating coils
    for sx in SIDES:                                                                   # braces on the tower's sides
        bar(p.steel, (sx * 1.05, -1.9, zt - 1.1), (sx * 1.05, 0.0, zt - 0.15), 0.12, 0.16)
        bar(p.steel, (sx * 1.05, -1.9, zt + 1.1), (sx * 1.05, 0.0, zt + 0.15), 0.12, 0.16)
        for sz in SIDES: p.dark.box((0.56, 0.20, 0.56), at=(sx * 1.05, -1.90, zt + sz * 1.3), bevel=0.05)
    # what it parts: two tall columns, a slim one and a squat tank, each with its way out at the front
    column(p, 1.86, 0.95, 0.52, -2.0, 2.3, (-1.0, 0.0, 1.0), ((1.45, 0.3),))
    column(p, 1.90, -1.35, 0.42, -2.0, 1.6, (-0.8, 0.4), ((0.9, 0.24),))
    column(p, -1.86, 1.05, 0.55, -2.0, 0.1, (-1.2,), ((-0.65, 0.3),))
    column(p, -1.86, -1.25, 0.52, -2.0, 2.3, (-1.0, 0.0, 1.0), ((1.45, 0.3),))
    for x, z, y, r in ((1.86, 0.95, 0.5, 0.52), (-1.86, -1.25, 0.5, 0.52)):             # a walkway round each tall one, with its rail
        p.frame.ring(r, 0.64, 0.08, at=(x, y, z), axis='Y', segs=14)
        p.steel.torus(0.60, 0.03, at=(x, y + 0.32, z), axis='Y', segs=14, rings=4)
        for a in around(7): p.steel.cyl(0.025, 0.32, at=(x + math.cos(a) * 0.60, y + 0.18, z + math.sin(a) * 0.60), axis='Y', segs=4)
    for x, z in ((1.86, 0.95), (-1.86, 1.05)):
        s = 1 if x > 0 else -1
        p.steel.pipe([(s * 0.7, -1.5, zt + 0.1), (s * 1.6, -1.5, zt + 0.1)], 0.13, 10)
        p.steel.rod((x, -1.62, z), (x, -1.62, 2.36), 0.17, 12)
        flange(p, (x, -1.62, 2.38), 0.32)
        p.frame.box((0.42, 0.42, 0.30), at=(x, -1.84, 2.0), bevel=0.05)
    p.steel.rod((0, -1.70, zt + 0.8), (0, -1.70, 2.36), 0.22, 12)
    flange(p, (0, -1.70, 2.38), 0.40)
    p.frame.box((0.55, 0.40, 0.30), at=(0, -1.86, 2.08), bevel=0.05)
    p.steel.pipe([(-1.86, 0.0, 1.05), (-1.86, 0.45, 1.05), (-1.86, 0.45, -0.9)], 0.13, 10)
    p.steel.pipe([(1.90, 1.5, -1.35), (1.90, 1.9, -1.35), (1.90, 1.9, 0.6)], 0.12, 10)
    # the back
    p.dark.box((2.6, 2.9, 0.3), at=(0, -0.5, -2.05), bevel=0.06)
    p.frame.box((2.5, 0.3, 0.9), at=(0, 1.05, -1.75), bevel=0.06)
    p.frame.box((2.2, 2.6, 0.9), at=(0, -0.6, -1.55), bevel=0.06)
    p.steel.louvres((0, 0.35, -2.21), (1.9, 0, 0), (0, 1, 0), 5, 0.2, 0.07, 0.06)
    inlet(p, (0, -1.05, -2.22), 0.45)
refinery()

# ------------------------------------------------------------------ Builder bay: an arched hangar for two builder drones, a dock pad held out in its mouth
def drone(p, at, turn=0.0, size=1.0):
    """A little builder drone: a painted body with an eye, two arms folded in front and four small jets."""
    r = Matrix.Rotation(turn, 3, 'Y'); at = V(at); k = size
    q = lambda *c: at + r @ (V(*c) * k)
    p.paint.box((0.17 * k, 0.13 * k, 0.19 * k), at=at, bevel=0.03 * k, rot=r)
    p.dark.box((0.12 * k, 0.075 * k, 0.02), at=q(0, 0.005, 0.095), bevel=0.008, rot=r)
    p.steel.rod(q(0, 0.01, 0.10), q(0, 0.01, 0.12), 0.026 * k, 8)
    for s in SIDES:
        for z in SIDES: p.dark.rod(q(s * 0.095, -0.03, z * 0.065), q(s * 0.095, 0.05, z * 0.065), 0.034 * k, 7, radius2=0.024 * k)
        p.steel.pipe([q(s * 0.055, -0.06, 0.05), q(s * 0.075, -0.12, 0.09), q(s * 0.045, -0.12, 0.17)], 0.014 * k, 5)

def builder_bay():
    p = Part("BuilderBay", tint=(0.38, 0.48, 0.44), paint=(0.25, 0.85, 0.58), glow=(0.25, 0.85, 1.0), reach=(0, 0, 0, 0.1))
    p.frame.box((0.98, 0.11, 0.98), at=(0, -0.44, 0), bevel=0.03)
    def arch(b, z, depth, o=0.485, i=0.375, top=0.49, bevel=0.022):
        slab(b, [(-o, -0.40), (-o, 0.18), (-o + 0.26, top), (o - 0.26, top), (o, 0.18), (o, -0.40), (i, -0.40), (i, 0.14), (i - 0.20, top - 0.11), (-i + 0.20, top - 0.11), (-i, 0.14), (-i, -0.40)], depth, at=(0, 0, z), bevel=bevel)
    arch(p.frame, 0.41, 0.15)
    arch(p.frame, -0.17, 0.09)
    arch(p.frame, -0.42, 0.13)
    for s in SIDES:
        bar(p.frame, (s * 0.36, 0.30, -0.44), (s * 0.36, 0.30, 0.44), 0.09, 0.08, 0.018, (0.8, 0.6 * -s, 0))      # beams along the shoulders
        p.dark.box((0.05, 0.20, 0.80), at=(s * 0.445, -0.29, 0), bevel=0.014)           # low side walls, vented
        for k in range(4): p.steel.box((0.02, 0.12, 0.028), at=(s * 0.472, -0.29, 0.03 + k * 0.07))
        for k in range(2): p.steel.box((0.02, 0.12, 0.028), at=(s * 0.472, -0.29, -0.32 + k * 0.05))
    slab(p.dark, [(-0.40, -0.40), (-0.40, 0.15), (-0.21, 0.40), (0.21, 0.40), (0.40, 0.15), (0.40, -0.40)], 0.05, at=(0, 0, -0.40), bevel=0.01)                 # the back wall
    # the drones on their charging posts
    for s in SIDES:
        drone(p, (s * 0.15, 0.11, 0.06), s * 0.45, 1.15)
        p.dark.cyl(0.11, 0.04, at=(s * 0.15, -0.37, 0.06), axis='Y', segs=12)
        p.steel.cyl(0.04, 0.42, at=(s * 0.15, -0.17, 0.06), axis='Y', segs=8)
        p.copper.ring(0.038, 0.072, 0.05, at=(s * 0.15, -0.02, 0.06), axis='Y', segs=10)
    # the dock pad, on four arms from the front arch
    for a in (0.62, PI - 0.62, -0.72, -PI + 0.72):
        bar(p.steel, polar(a, 0.44, 0.44), polar(a, 0.20, 0.50), 0.06, 0.05, 0.01, (-math.sin(a), math.cos(a), 0))
        p.dark.box((0.10, 0.10, 0.05), at=polar(a, 0.485, 0.485), bevel=0.014)
    p.dark.cyl(0.235, 0.05, at=(0, 0, 0.515), segs=24)
    p.steel.ring(0.19, 0.25, 0.04, at=(0, 0, 0.55), segs=24, bevel=0.01)
    p.paint.cyl(0.192, 0.03, at=(0, 0, 0.545), segs=24)
    for a in around(4, PI / 4): p.dark.box((0.07, 0.035, 0.008), at=polar(a, 0.15, 0.561), rot=Matrix.Rotation(a, 3, 'Z'))
    p.steel.ring(0.09, 0.115, 0.03, at=(0, 0, 0.565), segs=20)
    p.piece("Lit", "glow").dome(0.092, 0.03, at=(0, 0, 0.565), segs=20, rings=3)
    # signs and power
    for s in SIDES:
        p.paint.box((0.112, 0.16, 0.02), at=(s * 0.43, -0.16, 0.482), bevel=0.006)
        p.steel.louvres((s * 0.22, -0.12, -0.43), (0.18, 0, 0), (0, 1, 0), 5, 0.06, 0.02, 0.03)
    p.paint.box((0.34, 0.05, 0.02), at=(0, 0.435, 0.482), bevel=0.006)
    inlet(p, (0, -0.12, -0.44), 0.10)
builder_bay()

# ------------------------------------------------------------------ Transport bay: a cargo drone on two launch rails, held by clamps, its jets over a blast plate
def transport_bay():
    p = Part("TransportBay", tint=(0.42, 0.47, 0.53), paint=(0.13, 0.30, 0.50), glow=(0.35, 0.75, 1.0))
    p.frame.box((0.98, 0.11, 0.74), at=(0, -0.44, -0.12), bevel=0.025)
    for s in SIDES:                                                                    # two launch rails, out past the floor: a beam, a bright runner, coils along it
        x = s * 0.22
        p.frame.box((0.13, 0.12, 0.94), at=(x, -0.36, 0.0), bevel=0.02)
        p.steel.box((0.05, 0.05, 0.94), at=(x, -0.285, 0.005), bevel=0.01)
        for z in (-0.02, 0.09, 0.20, 0.31): p.copper.box((0.158, 0.10, 0.055), at=(x, -0.355, z), bevel=0.012)
        p.dark.box((0.15, 0.14, 0.05), at=(x, -0.36, 0.465), bevel=0.012)
        p.steel.box((0.035, 0.045, 0.38), at=(s * 0.12, -0.402, 0.275), bevel=0.008)
    p.dark.box((0.42, 0.06, 0.05), at=(0, -0.40, 0.465), bevel=0.012)
    # the drone: a cargo pod between two rings, a blunt nose with an eye, four jets behind, shoes on the rails
    y, z0 = 0.05, 0.05
    def hull(b, z, depth, r, bevel): slab(b, [tuple(V(*c) * r) for c in cut(1.0, 0.55)], depth, at=(0, y, z), bevel=bevel)
    hull(p.paint, z0, 0.36, 0.245, 0.02)
    for z in (z0 - 0.17, z0 + 0.17): hull(p.dark, z, 0.075, 0.265, 0.018)
    p.steel.lathe([(0, 0.19), (0.225, 0.19), (0.225, 0.235), (0.13, 0.36), (0, 0.36)], at=(0, y, z0), segs=12)
    p.paint.lathe([(0.20, 0.248), (0.225, 0.246), (0.170, 0.319), (0.155, 0.315)], at=(0, y, z0), segs=12)
    p.dark.cyl(0.095, 0.03, at=(0, y, z0 + 0.365), segs=12)
    lit = p.piece("Lit", "glow")
    lit.dome(0.062, 0.03, at=(0, y, z0 + 0.375), segs=12, rings=2)
    for sx in SIDES:
        for sy in SIDES: p.dark.lathe([(0.045, -0.20), (0.075, -0.29), (0.055, -0.29), (0.03, -0.20)], at=(sx * 0.11, y + sy * 0.11, z0), segs=10)
        p.dark.box((0.02, 0.17, 0.19), at=(sx * 0.247, y, z0), bevel=0.006)             # cargo doors on its sides
        p.steel.box((0.02, 0.03, 0.13), at=(sx * 0.257, y, z0), bevel=0.006)
        for z in (z0 - 0.17, z0 + 0.17):
            bar(p.steel, (sx * 0.17, y - 0.20, z), (sx * 0.22, -0.25, z), 0.05, 0.04, 0.008, (0, 0, 1))
            p.dark.box((0.10, 0.055, 0.11), at=(sx * 0.22, -0.255, z), bevel=0.014)
    p.dark.box((0.17, 0.02, 0.19), at=(0, y + 0.247, z0), bevel=0.006)
    # clamps: a hook each side of both rings, with a pad on the drone
    for s in SIDES:
        claw = [(0.485, -0.40), (0.485, 0.24), (0.38, 0.42), (0.24, 0.42), (0.205, 0.36), (0.33, 0.33), (0.375, 0.22), (0.375, -0.20), (0.34, -0.30), (0.34, -0.40)]
        for z in (z0 - 0.17, z0 + 0.12):
            slab(p.frame, [(s * c[0], c[1]) for c in claw], 0.10, at=(0, 0, z), bevel=0.02)
            bar(p.steel, (s * 0.30, 0.36, z), (s * 0.20, 0.265, z), 0.07, 0.06, 0.01, (0, 0, 1))
            p.steel.rod((s * 0.40, y, z), (s * 0.28, y, z), 0.035, 8)
            p.dark.box((0.03, 0.12, 0.08), at=(s * 0.28, y, z), bevel=0.008)
        p.dark.box((0.05, 0.16, 0.56), at=(s * 0.455, -0.22, -0.09), bevel=0.014)
        for z in (z0 - 0.17, z0 + 0.12): p.paint.box((0.02, 0.12, 0.104), at=(s * 0.480, 0.12, z), bevel=0.006)
    # the blast wall behind the jets
    slab(p.frame, cut(0.48, 0.14, 0.41), 0.13, at=(0, 0.02, -0.405), bevel=0.025)
    p.dark.cyl(0.27, 0.03, at=(0, y, -0.335), segs=16)
    p.dark.box((0.66, 0.58, 0.02), at=(0, 0.02, -0.468), bevel=0.006)
    inlet(p, (0, -0.04, -0.476), 0.11)
    p.steel.louvres((0, 0.21, -0.482), (0.50, 0, 0), (0, 1, 0), 3, 0.06, 0.022, 0.012)
transport_bay()

# ------------------------------------------------------------------ The four producers: a jewel's setting, eight talons round a core that shows in front and behind
def talon(b, angle, back, outline, width, bevel=0.0):
    """A flat outline of (radius, z) points, given a width, standing at an angle round the facing axis."""
    out = polar(angle, 1.0); side = V(-out.y, out.x, 0); way = -1 if back else 1
    def fn(bm):
        face = bm.faces.new([bm.verts.new(out * r + V(0, 0, z * way) - side * (width / 2)) for r, z in outline])
        made = bmesh.ops.extrude_face_region(bm, geom=[face])
        bmesh.ops.translate(bm, vec=side * width, verts=[v for v in made['geom'] if isinstance(v, bmesh.types.BMVert)])
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        if bevel > 0: bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=1, affect='EDGES', profile=0.5)
        for f in bm.faces: f.material_index = 1
    b.add(fn)

def octagon(b, inner, outer, depth, bevel=0.0, z=0.0):
    """An eight-sided ring with flat top and sides; its sizes are measured to the flats."""
    k = 1 / math.cos(PI / 8); i, o, h, c = inner * k, outer * k, depth / 2, bevel
    prof = [(i, -h), (o - c, -h), (o, -h + c), (o, h - c), (o - c, h), (i, h)]
    def fn(bm):
        loops = [[bm.verts.new(polar(a, r, w)) for a in around(8, PI / 8)] for r, w in prof]
        for n in range(6):
            for m in range(8): bm.faces.new((loops[n][m], loops[n][(m + 1) % 8], loops[(n + 1) % 6][(m + 1) % 8], loops[(n + 1) % 6][m]))
        for f in bm.faces: f.material_index = 1
    b.add(fn, Matrix.Translation((0, 0, z)))

def setting(name, tint, paint, glow):
    """The producers' shared chassis; the core is added by each."""
    p = Part(name, tint=tint, paint=paint, glow=glow)
    octagon(p.frame, 0.36, 0.475, 0.26, bevel=0.03)
    for s in SIDES: octagon(p.paint, 0.37, 0.412, 0.02, z=s * 0.134)                    # an inlay on each face
    p.dark.lathe([(0, -0.02), (0.31, -0.04), (0.39, -0.09), (0.39, 0.09), (0.31, 0.04), (0, 0.02)], segs=16)      # the dish behind the core, both ways
    for s in SIDES: p.steel.torus(0.33, 0.02, at=(0, 0, s * 0.075), segs=20, rings=4)
    for a in around(4, PI / 4):                                                        # windings on the slanted sides, a talon out of each, both ways
        p.copper.box((0.17, 0.24, 0.17), at=polar(a, 0.415), bevel=0.02, rot=Matrix.Rotation(a, 3, 'Z'))
        for back in (False, True):
            talon(p.frame, a, back, [(0.37, 0.06), (0.535, 0.06), (0.572, 0.17), (0.535, 0.34), (0.44, 0.45), (0.32, 0.485), (0.30, 0.435), (0.415, 0.34), (0.445, 0.16)], 0.13, 0.022)
            talon(p.paint, a, back, [(0.550, 0.16), (0.580, 0.172), (0.543, 0.346), (0.448, 0.458), (0.428, 0.440), (0.513, 0.332)], 0.055)
            f = -1 if back else 1
            p.steel.rod(polar(a, 0.335, f * 0.462), polar(a, 0.265, f * 0.40), 0.038, 6, radius2=0.012)
    for a in around(4):                                                                # a socket on each flat side: feed, power, and two ways out
        r = Matrix.Rotation(a, 3, 'Z')
        p.dark.box((0.05, 0.26, 0.20), at=polar(a, 0.460), bevel=0.012, rot=r)
        p.steel.ring(0.045, 0.075, 0.03, at=polar(a, 0.484), direction=polar(a, 1.0), segs=10)
        p.copper.rod(polar(a, 0.45), polar(a, 0.494), 0.046, 10)
    return p

def tube(b, points, radius, segs=6):
    """A closed tube through these points."""
    def fn(bm):
        n = len(points); loops = []
        for k in range(n):
            t = (points[(k + 1) % n] - points[k - 1]).normalized()
            u = t.cross(points[k].normalized()).normalized(); w = t.cross(u)
            loops.append([bm.verts.new(points[k] + (u * math.cos(a) + w * math.sin(a)) * radius) for a in around(segs)])
        for k in range(n):
            for j in range(segs): bm.faces.new((loops[k][j], loops[k][(j + 1) % segs], loops[(k + 1) % n][(j + 1) % segs], loops[(k + 1) % n][j]))
    b.add(fn)

def moovium_producer():                                                                # Moovium: a knot that chases its own tail
    p = setting("MooviumProducer", (0.52, 0.44, 0.52), (0.95, 0.35, 0.75), (1.0, 0.55, 0.9))
    def knot(n, s): return [V((math.sin(t) + 2 * math.sin(2 * t)) * 0.083, (math.cos(t) - 2 * math.cos(2 * t)) * 0.083, s * (0.18 - math.sin(3 * t) * 0.055)) for t in around(n)]
    for s in SIDES:                                                                    # one each side, on three pins
        tube(p.steel, knot(27, s), 0.03, 4)
        tube(p.glow, knot(36, s), 0.046, 5)
        for a in around(3, PI / 6): p.steel.rod(polar(a, 0.21, s * 0.03), polar(a, 0.21, s * 0.19), 0.02, 5)
moovium_producer()

def gravitite_producer():                                                              # Gravitite: a black ball, light bent round it and a disc falling in
    p = setting("GravititeProducer", (0.40, 0.38, 0.54), (0.34, 0.20, 0.95), (0.5, 0.4, 1.0))
    p.dark.ball(0.205, segs=16)
    tilt = V(0.34, 0.94, 0)
    p.steel.ring(0.20, 0.325, 0.016, direction=tilt, segs=20)
    p.glow.ring(0.195, 0.335, 0.03, direction=tilt, segs=24)
    for s in SIDES: p.glow.torus(0.225, 0.019, at=(0, 0, s * 0.10), segs=24, rings=4)
gravitite_producer()

def helium3_producer():                                                                # Helium-3: its nucleus of three, and two electrons on their hoops
    p = setting("Helium3Producer", (0.54, 0.48, 0.36), (0.95, 0.62, 0.10), (1.0, 0.8, 0.3))
    for a in around(3, PI / 2):
        p.steel.ball(0.115, polar(a, 0.135), segs=8)
        p.glow.ball(0.135, polar(a, 0.135), segs=10)
    for s in SIDES:
        n = V(s * 0.72, 0.30, 0.62).normalized(); u = n.cross(V(0, 0, 1)).normalized(); w = n.cross(u)
        p.steel.torus(0.295, 0.014, direction=n, segs=20, rings=4)
        for k in SIDES:
            p.dark.ball(0.03, (u * 0.35 + w * 0.94) * (k * 0.295), segs=6)
            p.glow.ball(0.04, (u * 0.35 + w * 0.94) * (k * 0.295), segs=6)
helium3_producer()

def crystal(b, way, length, r, segs=6):
    """A pointed crystal from the middle outwards."""
    way = V(way).normalized()
    b.lathe([(0, 0), (r * 0.75, 0), (r, length * 0.68), (0, length)], direction=way, segs=segs)

def cryonite_producer():                                                               # Cryonite: a burst of ice crystals
    p = setting("CryoniteProducer", (0.42, 0.50, 0.54), (0.30, 0.78, 0.95), (0.5, 0.9, 1.0))
    ways = [((0.05, 0.1, 1), 0.43, 0.095), ((0.8, 0.35, 0.62), 0.37, 0.07), ((-0.55, 0.75, 0.66), 0.38, 0.075), ((-0.75, -0.4, 0.62), 0.37, 0.07), ((0.45, -0.8, 0.66), 0.38, 0.075), ((0.3, 0.9, 0.32), 0.31, 0.055), ((-0.15, -0.9, 0.32), 0.31, 0.055)]
    for w, l, r in ways:
        for s in SIDES:
            crystal(p.steel, V(*w) * s, l * 0.93, r * 0.86, 5)
            crystal(p.glow, V(*w) * s, l, r)
cryonite_producer()

for _p in PARTS:
    for _b in _p.pieces:              # many-cornered faces are cut to triangles here: Unity may cut a hollow outline wrongly. Then slabs get flat faces
        bmesh.ops.triangulate(_b.bm, faces=[f for f in _b.bm.faces if len(f.verts) > 4])
        bmesh.ops.split_edges(_b.bm, edges=[e for e in _b.bm.edges if len(e.link_faces) == 2 and all(f.material_index == 1 for f in e.link_faces) and e.calc_face_angle(0) > 0.2])
        for f in _b.bm.faces: f.material_index = 0
finish("industry")
