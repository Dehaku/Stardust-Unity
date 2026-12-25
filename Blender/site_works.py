"""
Stardust: four works of the Celestial Engine's base camp, in the open-works industrial style at building size (PARTSTYLE.md; the kits are part_kit.py and
site_kit.py). Run headless:
  blender -b --factory-startup --python Blender/site_works.py -- <out.fbx or -> [preview folder] [Building,Building: only these]
- VaultFactories: three halls on one conveyor: a furnace and press, a robot line, and a crane yard with the finished part.
- HomeShipyard: a dry dock with a ship half built in it, under a travelling crane.
- TractorArray: three dishes on turning mounts over a power hall. The beams start at (-9, 9, 0), (0, 9, 0) and (9, 9, 0).
- MooviumThruster: a full-size drive on its test stand, nose down.
"""
import os, sys
sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from site_kit import *

SIDES = (-1, 1)
UPWARD = Matrix.Rotation(-PI / 2, 3, 'X')                                              # a tilt that stands the Z axis up: polar(a, r, height) and +Z shapes then work upright

def spin(a): return Matrix.Rotation(a, 3, 'Z')
def yellow(p): return p.piece("Yellow", "yellow")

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

def loft(b, near, far, x0, x1):
    """A block between two outlines of (z, y) points with as many corners, at x0 and x1. Flat faces."""
    def fn(bm):
        p, q = ([bm.verts.new((x, y, z)) for z, y in pts] for x, pts in ((x0, near), (x1, far)))
        bm.faces.new(p); bm.faces.new(q)
        for i in range(len(p)): bm.faces.new((p[i], p[i - 1], q[i - 1], q[i]))
        for f in bm.faces: f.material_index = 1
    b.add(fn)

def fin(b, angle, outline, width, bevel=0.0):
    """A flat outline of (radius, along) points, given a width, standing at an angle round the Z axis."""
    with placed(tilt=spin(angle)): slab(b, outline, width, axis='Y', bevel=bevel)

def cog(b, radius, depth, teeth, at=(0, 0, 0), tooth=0.3, arc=2 * PI, start=0.0):
    """A toothed wheel (or with arc, a sector of one) facing X."""
    pts = [] if arc > 6 else [(0.0, 0.0)]
    w = arc / teeth
    for k in range(teeth):
        for f, r in ((0.05, radius - tooth), (0.25, radius), (0.55, radius), (0.75, radius - tooth)):
            a = start + (k + f) * w
            pts.append((math.cos(a) * r, math.sin(a) * r))
    b.prism(pts, depth, at, 'X')

def robot(p, elbow, tip, size=1.0, weld=0.0):
    """A robot arm standing at (0, 0, 0) and reaching out along +Z; elbow and tip are (out, up) from its foot. weld: the radius of the light at its tip."""
    s = size
    p.dark.cyl(0.95 * s, 0.4 * s, (0, 0.2 * s, 0), 'Y', 10)
    p.steel.cyl(0.7 * s, 0.35 * s, (0, 0.5 * s, 0), 'Y', 10)
    for k in SIDES: p.frame.box((0.26 * s, 1.0 * s, 0.9 * s), (k * 0.48 * s, 1.2 * s, 0), 0.06)
    a, e, t = V(0, 1.3 * s, 0), V(0, elbow[1], elbow[0]), V(0, tip[1], tip[0])
    p.steel.cyl(0.32 * s, 1.5 * s, a, 'X', 8)
    beam(p.paint, a, e, 0.62 * s, 0.1)
    p.dark.cyl(0.46 * s, 0.95 * s, e, 'X', 8)
    p.steel.cyl(0.24 * s, 1.25 * s, e, 'X', 6)
    d = (t - e).normalized()
    w = t - d * 0.8 * s
    beam(p.frame, e, w, 0.48 * s, 0.08)
    p.steel.rod(w - d * 0.1, w + d * 0.3 * s, 0.34 * s, 8)
    p.dark.rod(w + d * 0.3 * s, t, 0.22 * s, 8, radius2=0.1)
    if weld: p.lit.ball(weld, t, segs=8)

# ------------------------------------------------------------------ Vault factories: the work goes along one line: furnace, press, robots, crane
BAYS = (-6.45, -2.7, 2.7, 6.45)                                                        # where each hall's four portal frames stand

def hall(p, x, saw):
    """A hall's frame. saw: which of the end bays (-1 back, 1 front) have a sawtooth roof."""
    with placed((x, 0, 0)):
        for z in BAYS:
            for s in SIDES:
                p.frame.box((0.75, 6.2, 0.85), (s * 3.0, 3.6, z), 0.1 if s * x > 0 or abs(z) > 5 else 0)
                if abs(z) > 5: p.frame.prism([(s * 2.8, 4.7), (s * 2.8, 6.2), (s * 1.3, 6.2)], 0.82, (0, 0, z))
                if abs(z) > 5: p.dark.box((1.0, 0.5, 1.1), (s * 3.0, 0.75, z))
            p.frame.box((6.4, 0.75, 0.85), (0, 6.5, z), 0.1 if abs(z) > 5 else 0)
        for s in SIDES: p.frame.box((0.6, 0.6, 13.2), (s * 3.0, 6.62, 0))
        p.frame.box((5.0, 0.35, 4.4), (0, 0.7, 0))                                     # a pale floor, so the work shows against it
        for side in saw:
            for k in range(2):
                a = (2.95 if side > 0 else -6.25) + k * 1.65
                p.dark.prism([(a, 6.4), (a + 1.6, 6.4), (a + 1.6, 8.0), (a + 1.45, 8.0)], 5.3, axis='X')
                p.frame.prism([(a - 0.1, 6.75), (a + 1.75, 8.4), (a + 1.75, 8.05), (a + 0.1, 6.55)], 5.9, axis='X')
                for q in (-1.4, 1.4): p.steel.prism([(a + 0.1, 6.95), (a + 1.6, 8.4), (a + 1.6, 8.2), (a + 0.3, 6.95)], 0.3, (q, 0.13, 0), 'X')

def vault_factories():
    p = Site("VaultFactories", 11.5, 7, 14, (0.48, 0.43, 0.38), (1, 0.36, 0.04), (1, 0.55, 0.15))
    plinth(p, 23, 14, 0.6, 1.0)
    hall(p, 8, (1,)); hall(p, 0, (-1, 1)); hall(p, -8, (-1,))
    # the line through all three: a roller bed
    p.dark.box((21.6, 0.5, 2.0), (0, 1.35, 0))
    for s in SIDES: p.frame.box((21.8, 0.6, 0.3), (0, 1.55, s * 1.15))
    for k in range(10): p.steel.cyl(0.22, 1.9, (-9.9 + k * 2.2, 1.62, 0), 'Z', 6)
    for x in (-10, -5, -1.5, 1.5, 5.2, 10.4): p.frame.box((0.5, 0.8, 1.7), (x, 0.8, 0))

    # furnace: a round vessel wound with copper, its fire seen front and back; the stack goes up from it
    with placed((8, 0, -4.4)):
        p.dark.cyl(2.0, 0.6, (0, 0.85, 0), 'Y', 16)
        p.dark.lathe([(0, 1.0), (1.55, 1.0), (1.55, 4.6), (0.9, 5.7), (0, 5.7)], axis='Y', segs=16)
        for y in (3.05, 3.75, 4.45): p.copper.ring(1.5, 1.95, 0.45, (0, y, 0), 'Y', 10, 0.1)
        for s in SIDES:
            p.frame.box((1.9, 1.5, 0.7), (0, 1.75, s * 1.5), 0.1)
            p.lit.box((1.3, 0.8, 0.3), (0, 1.75, s * 1.85))
            for k in (-0.35, 0.35): p.dark.box((0.16, 0.9, 0.2), (k, 1.75, s * 2.05))
    p.frame.box((6.0, 0.35, 3.2), (8, 6.75, -4.57), 0.06)                              # a flat roof there, with a hood round the stack
    p.dark.lathe([(0.8, 6.9), (1.7, 6.9), (1.6, 7.5), (1.0, 8.3), (0.8, 8.3)], (8, 0, -4), 'Y', 12)
    p.frame.lathe([(0, 6), (0.85, 6), (0.7, 13.2), (0, 13.2)], (8, 0, -4), 'Y', 12)
    for y in (9.6, 11.0): p.dark.ring(0.7, 0.95, 0.3, (8, y, -4), 'Y', 12)
    p.paint.ring(0.6, 0.88, 0.9, (8, 12.45, -4), 'Y', 12)
    p.dark.ring(0.55, 1.0, 0.4, (8, 13.5, -4), 'Y', 12, 0.08)
    p.dark.cyl(0.6, 0.2, (8, 13.3, -4), 'Y', 12)
    for a in (0.6, 2.54, 4.71): p.steel.rod((8 + math.cos(a) * 0.8, 10.9, -4 + math.sin(a) * 0.8), (8 + math.cos(a) * 2.4, 6.9, -4.3 + math.sin(a) * 1.4), 0.08, 5)
    railing(p, [(10.8, 6.9, -3.1), (10.8, 6.9, -6.0), (5.2, 6.9, -6.0), (5.2, 6.9, -3.1)], every=2.9)

    # press: four columns through a crown that stands above the roof, a hot billet under the ram
    with placed((8, 0, 0)):
        p.frame.box((4.4, 1.4, 3.9), (0, 1.05, 0), 0.12)
        p.dark.box((3.0, 0.4, 2.9), (0, 1.85, 0), 0.06)
        p.lit.box((1.7, 0.7, 1.5), (0, 2.4, 0), 0.12)
        for sx in SIDES:
            for sz in SIDES:
                p.steel.cyl(0.3, 7.2, (sx * 1.65, 5.0, sz * 1.4), 'Y', 10)
                p.dark.cyl(0.48, 0.45, (sx * 1.65, 8.75, sz * 1.4), 'Y', 6)
        p.dark.box((4.3, 0.7, 3.7), (0, 3.75, 0), 0.1)
        p.steel.cyl(0.85, 3.2, (0, 5.5, 0), 'Y', 14)
        p.frame.box((4.4, 1.5, 3.9), (0, 7.75, 0), 0.18)
        for s in SIDES: p.paint.box((3.0, 0.8, 0.3), (0, 7.75, s * 1.95), 0.06)
        p.dark.cyl(1.15, 0.8, (0, 8.8, 0), 'Y', 14)
        p.steel.cyl(0.85, 0.7, (0, 9.4, 0), 'Y', 14)
        flanged_pipe(p, [(0, 9.5, -0.6), (0, 9.5, -2.45), (0, 6.0, -2.45)], 0.2, 8)

    # robots over the line in the middle hall, putting an engine bell together
    p.dark.cyl(1.25, 0.35, (0, 1.95, 0), 'Y', 14)
    p.steel.lathe([(0, 2.1), (1.15, 2.1), (0.95, 2.7), (0.6, 3.4), (0.45, 3.7), (0, 3.7)], (0, 0, 0), 'Y', 14)
    p.copper.ring(0.35, 0.75, 0.4, (0, 3.75, 0), 'Y', 12)
    for sx, sz, t in ((1, 1, 3.4), (-1, -1, 2.8)):
        with placed((sx * 1.9, 0.55, sz * 2.0), math.degrees(math.atan2(-sx, -sz))): robot(p, (-0.4, 5.2), (2.05, t), 1.1, 0.26)
    for x, r in ((4.0, 0.0), (-4.0, 1.0)):                                             # what goes in and what comes out
        if r: p.steel.lathe([(0, 1.8), (1.0, 1.8), (0.8, 2.4), (0.5, 3.1), (0, 3.1)], (x, 0, 0), 'Y', 12)
        else: p.steel.box((1.3, 0.6, 1.3), (x, 2.1, 0), 0.1)

    # the crane yard: rails, a bridge, and a finished thruster on the hook
    with placed((-8, 0, 0)):
        for s in SIDES: p.steel.box((0.25, 0.3, 9.0), (s * 3.0, 7.0, 2.2))
        z = 3.0
        for k in SIDES: p.paint.box((6.6, 0.75, 0.5), (0, 7.75, z + k * 0.65), 0.08)
        for s in SIDES:
            p.dark.box((0.7, 0.7, 2.4), (s * 3.12, 7.35, z), 0.08)
        p.dark.box((1.7, 0.8, 1.5), (0, 8.3, z), 0.1)
        p.steel.cyl(0.42, 1.2, (0, 8.75, z), 'X', 10)
        for k in SIDES: p.steel.rod((k * 0.4, 8.0, z), (k * 0.4, 5.6, z), 0.08, 5)
        yellow(p).box((1.4, 0.5, 0.7), (0, 5.5, z), 0.08)
        thruster(p, (0, 3.6, z))
        p.steel.box((4.4, 0.3, 3.0), (0, 0.7, 4.6))                                    # where it is put down
        for s in SIDES: yellow(p).box((0.35, 0.3, 3.3), (s * 2.2, 0.85, 4.6))
    # the front bays of the other two: ingots for the press, bells waiting for their drives
    with placed((8, 0, 4.6)):
        p.frame.box((4.8, 0.4, 2.8), (0, 0.75, 0), 0.06)
        for x, y, z in ((-1.4, 1.3, -0.6), (0, 1.3, -0.6), (1.4, 1.3, -0.6), (-1.4, 1.3, 0.7), (0, 1.3, 0.7), (-0.7, 2.05, -0.6), (0.7, 2.05, -0.6)): p.steel.box((1.1, 0.7, 1.0), (x, y, z))
    with placed((0, 0, 4.7)):
        p.frame.box((4.8, 0.4, 2.8), (0, 0.75, 0), 0.06)
        for x in (-1.25, 1.25): p.steel.lathe([(0, 0.9), (1.05, 0.9), (0.85, 1.6), (0.5, 2.5), (0, 2.5)], (x, 0, 0), 'Y', 12)
    # walls: louvred on the outer sides, a closed back with a door
    for s in SIDES:
        for z in (-4.57, 4.57):
            p.dark.box((0.3, 2.0, 3.0), (s * 11.05, 1.6, z))
            p.frame.louvres((s * 11.05, 4.2, z), (0, 0, 3.0), (0, 1, 0), 4, 0.75, 0.3, 0.3)
        p.steel.rod((s * 11.1, 0.9, -2.3), (s * 11.1, 6.2, 2.3), 0.12, 5)
        p.steel.rod((s * 11.1, 0.9, 2.3), (s * 11.1, 6.2, -2.3), 0.12, 5)
    for x in (0, -8):
        p.dark.box((5.6, 5.6, 0.38), (x, 3.3, -6.36))
        p.frame.louvres((x, 4.9, -6.65), (4.4, 0, 0), (0, 1, 0), 3, 0.7, 0.3, 0.3)
    with placed((-8, 0.6, -6.5), 180): door(p, 1.4, 2.3)
    with placed((11.1, 0.6, -5.4), 90): ladder(p, 6.6, off=0.3, step=0.8)
    for x in (8, 0, -8): p.paint.box((5.0, 0.5, 0.3), (x, 6.5, 6.85), 0.06)

def thruster(p, at):
    """A finished part: a drive block with its bell down."""
    with placed(at):
        p.frame.box((2.4, 1.5, 2.2), (0, 0.4, 0), 0.25)
        p.paint.box((2.65, 0.4, 1.4), (0, 0.4, 0), 0.06)
        p.copper.ring(0.5, 0.9, 0.35, (0, -0.5, 0), 'Y', 12, 0.06)
        p.steel.lathe([(0.4, -0.5), (0.6, -0.5), (1.15, -1.9), (0.95, -1.9)], (0, 0, 0), 'Y', 14)
vault_factories()

# ------------------------------------------------------------------ Home shipyard: a dry dock, a ship half plated on its cradle, a travelling crane over it
HULL = [(1.5, 3.7), (3.0, 4.9), (3.3, 6.2), (2.3, 7.8), (0.9, 8.4)]                      # half the ship's cross-section, (z, y) from the keel up
def section(k=1.0, mid=6.0):
    half = [(z * k, mid + (y - mid) * k) for z, y in HULL]
    return half + [(-z, y) for z, y in reversed(half)]

def lattice(p, a, c, across, up, bays, chord=0.42, web=0.18):
    """site_kit's truss made light: four square chords and one zigzag on every face."""
    a, c, across, up = V(a), V(c), V(across) / 2, V(up) / 2
    run = c - a
    corners = [-across - up, across - up, across + up, -across + up]
    for q in corners: beam(p.frame, a + q, c + q, chord, 0)
    for i in range(4):
        for k in range(bays):
            q, r = (corners[i], corners[(i + 1) % 4]) if (k + i) % 2 else (corners[(i + 1) % 4], corners[i])
            p.frame.rod(a + q + run * (k / bays), a + r + run * ((k + 1) / bays), web, segs=4)

def home_shipyard():
    p = Site("HomeShipyard", 11, 7.8, 20.8, (0.45, 0.40, 0.34), (0.9, 0.45, 0.12), (0.45, 0.8, 1))
    plinth(p, 21.8, 15.4, 0.6, 1.4)
    # the dock: thick walls with buttresses, open above, a gate at the bow
    p.dark.box((17.0, 1.0, 11.4), (0, 1.0, 0))
    for s in SIDES:
        p.frame.box((18.0, 2.5, 1.2), (0, 1.75, s * 6.2), 0.14)
        for x in (-7.6, -3.8, 0, 3.8, 7.6): p.frame.box((0.9, 2.1, 0.4), (x, 1.6, s * 6.8))
        p.lit.box((15.0, 0.2, 0.2), (0, 2.5, s * 5.55))
    p.frame.box((1.0, 2.5, 11.4), (-8.5, 1.75, 0), 0.14)
    p.dark.box((0.8, 2.0, 11.4), (8.5, 1.6, 0), 0.1)
    for z in (-4, -2, 0, 2, 4): p.steel.box((0.4, 1.7, 0.4), (8.85, 1.55, z))
    # cradle
    for x in (-5.8, -2.0, 1.8, 5.4):
        p.dark.box((1.0, 1.6, 2.0), (x, 2.2, 0), 0.1)
        for s in SIDES:
            beam(p.frame, (x, 1.5, s * 4.7), (x, 4.5, s * 2.9), 0.55, 0)
            p.dark.box((0.9, 0.35, 1.0), (x, 1.6, s * 4.7))
    # the ship: keel, bare ribs with the reactor among them, engines behind, a finished bow
    p.steel.box((13.0, 0.7, 0.9), (-0.8, 3.45, 0), 0.1)
    for x in (-4.6, -3.0, -1.4, 0.2, 1.8):
        pts = section()
        for a, b in zip(pts, pts[1:] + pts[:1]): beam(p.steel, (x, a[1], a[0]), (x, b[1], b[0]), 0.36, 0)
    for z, y in (HULL[1], HULL[3]):
        for s in SIDES: p.steel.rod((-5.6, y, s * z), (3.0, y, s * z), 0.13, 5)
    for x, w in ((-3.8, 1.2), (1.0, 1.2)):                                             # the first plates, low on its sides
        for s in SIDES: p.frame.prism([(s * 1.75, 3.7), (s * 3.25, 4.9), (s * 3.55, 6.1), (s * 3.3, 6.1), (s * 3.0, 5.0), (s * 1.65, 3.95)], w, (x, 0, 0), 'X')
    p.dark.cyl(1.2, 3.8, (-1.5, 5.9, 0), 'X', 12)
    for x in (-2.6, -1.4, -0.2): p.copper.ring(1.15, 1.65, 0.6, (x, 5.9, 0), 'X', 12, 0.12)
    p.dark.box((0.7, 2.0, 1.2), (-1.4, 4.4, 0))
    slab(p.frame, section(1.06), 1.7, (-6.3, 0, 0), 'X', 0.16)
    slab(p.frame, section(1.06), 1.6, (3.4, 0, 0), 'X', 0.16)
    p.dark.prism(section(0.92), 0.8, (4.4, 0, 0), 'X')
    loft(p.frame, section(1.0), section(0.62, 5.5), 4.7, 7.9)                          # the bow, with the bridge's window across it
    p.dark.box((0.5, 0.9, 2.4), (7.8, 5.9, 0), 0.12)
    p.dark.box((1.3, 0.7, 1.7), (5.7, 8.0, 0), 0.15)
    for s in SIDES:
        p.paint.box((1.0, 1.1, 0.35), (3.4, 5.8, s * 3.42), 0.06)
        for y in (5.0, 7.1): p.steel.lathe([(0.35, 0), (0.55, 0), (0.95, -1.25), (0.75, -1.25)], (-7.1, y, s * 1.25), 'X', 12)

    # gantry
    for sx in SIDES:
        for sz in SIDES:
            lattice(p, (sx * 10, 1.0, sz * 6.75), (sx * 10, 18.4, sz * 6.75), (1.0, 0, 0), (0, 0, 1.2), 6)
            p.dark.box((1.7, 0.8, 2.0), (sx * 10, 0.9, sz * 6.7), 0.1)
            beam(p.frame, (sx * 10, 14.6, sz * 6.2), (sx * 10, 18.3, sz * 3.0), 0.5)
        p.frame.box((1.0, 1.1, 13.0), (sx * 10, 18.7, 0), 0.12)
    for sz in SIDES:
        lattice(p, (-10.4, 18.9, sz * 6.75), (10.4, 18.9, sz * 6.75), (0, 0, 0.9), (0, 1.5, 0), 9, 0.4)
        p.steel.box((20.4, 0.25, 0.3), (0, 19.95, sz * 6.75))
    # crane
    x = -1.4
    for k in SIDES: p.paint.box((0.6, 0.9, 13.0), (x + k * 0.95, 20.2, 0), 0.1)
    for sz in SIDES: p.dark.box((3.6, 0.6, 1.1), (x, 20.1, sz * 6.75), 0.1)
    p.dark.box((2.9, 0.7, 2.6), (x, 20.0, 0.4), 0.1)
    p.steel.cyl(0.5, 2.0, (x, 20.2, 0.4), 'X', 10)
    for kx in SIDES:
        for kz in SIDES: p.steel.rod((x + kx * 0.6, 19.8, 0.4 + kz * 0.5), (x + kx * 0.6, 14.4, 0.4 + kz * 0.5), 0.07, 4)
    yellow(p).box((1.9, 0.8, 1.6), (x, 14.2, 0.4), 0.1)
    p.steel.torus(0.45, 0.14, (x, 13.5, 0.4), 'X', 10, 4)
    # what it carries: the next stretch of hull, open at its ends
    for kz in SIDES:
        for kx in SIDES: p.steel.rod((x, 13.2, 0.4), (x + kx * 0.6, 12.2, 0.4 + kz * 1.5), 0.08, 4)
    with placed((x, 0, 0.4)):
        for kz in SIDES: slab(p.frame, [(kz * 1.0, 12.4), (kz * 2.3, 11.4), (kz * 2.6, 10.2), (kz * 2.1, 10.2), (kz * 1.85, 11.2), (kz * 0.8, 11.95)], 2.0, axis='X')
        p.frame.box((2.0, 0.5, 2.1), (0, 12.15, 0))
        for kx in (-0.7, 0.7): p.steel.box((0.3, 0.35, 4.4), (kx, 10.5, 0))
        p.paint.box((1.0, 0.3, 1.4), (0, 12.4, 0), 0.06)
    # robots on the dock walls
    for rx, s in ((-3.0, 1), (0.2, -1)):
        with placed((rx, 2.9, s * 6.2), 180 if s > 0 else 0): robot(p, (0.3, 5.2), (3.5, 4.9), 1.0, 0.32)
    # a walkway across the stern, with the yard's cabin on it and a ladder up
    p.frame.box((1.7, 0.4, 12.4), (-9.9, 10.4, 0), 0.06)
    p.dark.box((1.5, 0.3, 11.0), (-9.9, 10.55, 0))
    for q in (-10.6, -9.2): railing(p, [(q, 10.6, -5.7), (q, 10.6, 1.0)], every=3.4)
    p.dark.box((2.0, 2.2, 3.0), (-9.8, 11.7, 3.0), 0.12)
    p.frame.box((2.3, 0.35, 3.4), (-9.8, 12.9, 3.0), 0.08)
    p.lit.box((0.3, 0.8, 2.2), (-8.8, 11.9, 3.0))
    for q in (0, 4.0): beam(p.frame, (-9.9, 8.2, 5.9 * (1 if q else -1)), (-9.9, 10.3, 3.6 * (1 if q else -1)), 0.4, 0)
    with placed((-9.55, 0.6, -5.0), 90): ladder(p, 9.9, off=0.1, step=0.8)
home_shipyard()

# ------------------------------------------------------------------ Tractor array: three dishes, each a lens held by four prongs, on turning mounts over a power hall
def petal(b, a, half, inner, outer, thick=0.16):
    """One plate of a dish round Z: from radius inner to outer, half its angle to each side of a; the points are (radius, along)."""
    def fn(bm):
        rows = []
        for r, z in (inner, ((inner[0] + outer[0]) / 2, inner[1] + (outer[1] - inner[1]) * 0.36), outer):
            rows.append([bm.verts.new(polar(a + k * half, r, z + t)) for t in (0, -thick) for k in (-1, 1)])
        for q, w in zip(rows, rows[1:]):
            for i, j in ((0, 1), (1, 3), (3, 2), (2, 0)): bm.faces.new((q[i], q[j], w[j], w[i]))
        for q in (rows[0], rows[-1]): bm.faces.new((q[0], q[1], q[3], q[2]))
    b.add(fn)

def horn(b, a, line, shape=((-0.3, 0.5), (0.3, 0.5), (0.5, 0.1), (0.3, -0.5), (-0.3, -0.5), (-0.5, 0.1))):
    """A prong round Z: a tapering bar along a line of (radius, along, width, thickness). shape: its cross-section, (across, outward)."""
    def fn(bm):
        rows = []
        for k, (r, z, w, t) in enumerate(line):
            (r0, z0), (r1, z1) = line[max(k - 1, 0)][:2], line[min(k + 1, len(line) - 1)][:2]
            d = Vector((r1 - r0, z1 - z0)).normalized(); n = Vector((d.y, -d.x))       # n points out, away from the beam
            rows.append([bm.verts.new((r + n.x * v * t, u * w, z + n.y * v * t)) for u, v in shape])
        for q, w in zip(rows, rows[1:]):
            for i in range(len(shape)): bm.faces.new((q[i], q[i - 1], w[i - 1], w[i]))
        bm.faces.new(rows[0]); bm.faces.new(rows[-1])
        for f in bm.faces: f.material_index = 1
    with placed(tilt=spin(a)): b.add(fn)

def dish(p, at, way):
    way, at = V(way).normalized(), V(at)
    side = V(0, 1, 0).cross(way).normalized()
    turned = Matrix((side, way.cross(side), way)).transposed()
    back = 3.1                                                                         # from the lens to the shaft it nods on
    hub = at - way * back
    with placed(at, tilt=turned):                                                      # +Z is the beam, the lens at 0
        p.frame.ring(3.3, 3.72, 0.5, (0, 0, -1.15), segs=16, bevel=0.12)
        n = 8
        for a in around(n, PI / n):
            petal(p.dark, a, PI / n * 0.72, (1.2, -2.05), (3.35, -1.2))
        for a in around(n):
            fin(p.frame, a, [(0.9, -2.5), (0.9, -1.95), (2.2, -1.72), (3.4, -1.05), (3.4, -1.5), (2.3, -2.2)], 0.22)
        p.steel.ring(2.15, 2.4, 0.3, (0, 0, -1.72), segs=n)
        # the emitter: a wound barrel with the lens on it
        p.frame.lathe([(0, -2.7), (1.3, -2.7), (1.45, -2.4), (1.45, -1.9), (1.2, -1.7), (0, -1.7)], segs=10)
        p.dark.cyl(0.7, 1.6, (0, 0, -1.1), segs=10)
        for z in (-1.42, -0.95): p.copper.lathe([(0.65, z - 0.17), (0.95, z - 0.17), (1.1, z), (0.95, z + 0.17), (0.65, z + 0.17)], segs=10)
        p.steel.lathe([(0.7, -0.6), (1.1, -0.6), (1.1, -0.2), (0.95, 0.0), (0.7, 0.0)], segs=10)
        p.lit.dome(0.78, 0.55, (0, 0, -0.25), segs=12, rings=3)
        for a in around(4, PI / 4):
            horn(p.frame, a, [(3.15, -1.65, 0.8, 0.6), (3.5, -0.9, 0.85, 0.75), (2.75, 0.45, 0.7, 0.6), (1.65, 1.35, 0.45, 0.4)])
            horn(p.paint, a, [(3.78, -0.75, 0.45, 0.4), (3.05, 0.55, 0.42, 0.4), (2.4, 1.07, 0.35, 0.35)], ((-0.5, 0.5), (0.5, 0.5), (0.5, -0.5), (-0.5, -0.5)))
            p.steel.ball(0.36, polar(a, 1.6, 1.35), segs=6)
        # its back: the shaft and a toothed sector
        p.frame.box((2.0, 1.5, 1.3), (0, 0, -back + 0.1))
        p.steel.cyl(0.38, 4.8, (0, 0, -back), 'X', 10)
    yaw = math.degrees(math.atan2(way.x, way.z))
    with placed((hub.x, 0, hub.z), yaw):
        y = hub.y
        p.dark.cyl(2.15, 0.5, (0, 3.35, 0), 'Y', 12)
        p.steel.cyl(2.36, 0.25, (0, 3.6, 0), 'Y', 14)
        p.frame.cyl(2.1, 0.5, (0, 3.9, 0), 'Y', 12)
        for s in SIDES:
            p.frame.prism([(-1.35, 4.0), (1.35, 4.0), (0.62, y + 0.3), (0.3, y + 0.62), (-0.3, y + 0.62), (-0.62, y + 0.3)], 0.55, (s * 1.7, 0, 0), 'X')
            p.dark.cyl(0.55, 0.3, (s * 2.05, y, 0), 'X', 10)
        lean = math.atan2(way.y, math.hypot(way.x, way.z))
        cog(p.steel, 1.75, 0.35, 6, (0.95, y, 0), 0.25, arc=PI * 0.9, start=lean + PI - PI * 0.45)
        p.dark.cyl(0.4, 1.4, (0.85, 4.5, -1.3), 'X', 10)

def tractor_array():
    p = Site("TractorArray", 13, 4, 12, (0.36, 0.42, 0.47), (0.05, 0.6, 0.72), (0.35, 0.9, 1))
    plinth(p, 25.6, 7.8, 0.6, 1.2)
    dish(p, (0, 9, 0), (0, 0.906, 0.423))
    for s in SIDES: dish(p, (s * 9, 9, 0), (s * 0.342, 0.852, 0.397))
    # the power hall: a strong room under each dish, and between them open bays where the coils stand, seen from above too
    for x, w in ((-9, 6.8), (0, 5.8), (9, 6.8)):
        p.frame.box((w, 0.7, 7.4), (x, 2.95, 0), 0.14)
        p.dark.box((w - 0.9, 2.2, 5.6), (x, 1.6, 0))
        for sx in SIDES:
            for sz in SIDES: p.frame.box((0.9, 2.3, 0.9), (x + sx * (w / 2 - 0.5), 1.6, sz * 2.9), 0.1 if abs(x + sx * w / 2) > 10 else 0)
        for sz in SIDES: p.steel.louvres((x - (0.8 if x < -5 and sz < 0 else 0), 1.55, sz * 2.85), (w * 0.45 * sz, 0, 0), (0, 1, 0), 3, 0.5, 0.2, 0.24)
    for x in (-4.25, 4.25):
        for s in SIDES:
            p.frame.box((3.2, 0.5, 0.5), (x, 2.95, s * 3.0))
            p.dark.cyl(0.5, 3.4, (x, 2.1, s * 1.45), 'Y', 8)
            for y in (1.6, 2.7): p.copper.lathe([(0.45, y - 0.42), (0.8, y - 0.42), (1.0, y), (0.8, y + 0.42), (0.45, y + 0.42)], (x, 0, s * 1.45), 'Y', 8)
            p.steel.cyl(0.32, 0.9, (x, 4.0, s * 1.45), 'Y', 8)
        p.copper.box((0.35, 0.3, 3.4), (x, 4.1, 0))                                    # the bus bar over them
        p.dark.box((2.0, 0.5, 5.0), (x, 0.8, 0))
    with placed((-7.4, 0.6, -2.8), 180): door(p, 1.2, 1.8)
    with placed((12.0, 0.6, 0), 90): ladder(p, 2.7, off=0.45)
    for s in SIDES:
        railing(p, [(s * 12.2, 3.3, 3.1), (s * 7.0, 3.3, 3.1)], every=2.6)
tractor_array()

# ------------------------------------------------------------------ Moovium thruster: the drive itself, ten times life, nose down in its thrust frame
def feed(p, points, sunk):
    """A pipe whose last end is sunk that deep into what it feeds, with a collar where it goes in and one at its foot."""
    p.steel.pipe(points, 0.3, 8)
    a, b, y, z = V(points[0]), V(points[1]), V(points[-2]), V(points[-1])
    d = (y - z).normalized()
    p.dark.rod(a, a + (b - a).normalized() * 0.3, 0.45, 8)
    p.dark.rod(z + d * (sunk - 0.1), z + d * (sunk + 0.3), 0.45, 8)

def moovium_thruster():
    p = Site("MooviumThruster", 6, 6, 13, (0.47, 0.38, 0.42), (0.97, 0.84, 0.90), (1, 0.48, 0.78), glow_strength=1.2)
    plinth(p, 12, 12, 0.6, 3.4)
    quarters = around(4, PI / 4)
    m = 5.3                                                                            # the pearl's height
    with placed(tilt=UPWARD):
        # thrust frame: four C-shaped yokes from the foot ring to the head ring, bolted down
        for a in quarters:
            fin(p.frame, a, [(3.0, 0.5), (5.2, 0.5), (5.95, 1.5), (5.95, 8.7), (4.8, 10.0), (3.0, 10.0), (3.0, 8.8), (4.4, 7.6), (4.4, 2.8), (3.0, 1.8)], 1.5, 0.18)
            fin(p.paint, a, [(5.8, 3.6), (6.09, 3.6), (6.09, 7.0), (5.8, 7.0)], 0.9)
            for z in (2.6, 7.95): fin(p.dark, a, [(4.2, z - 0.35), (6.1, z - 0.35), (6.1, z + 0.35), (4.2, z + 0.35)], 1.76)
        p.frame.ring(2.4, 4.2, 1.2, (0, 0, 1.2), segs=20, bevel=0.2)
        p.frame.ring(2.9, 4.6, 1.3, (0, 0, 9.4), segs=20, bevel=0.2)
        # the drive: two wound magnet cones with their tips on the pearl, and the pearl in its hoops
        for s in SIDES:
            p.dark.lathe([(0, m + s * 3.8), (3.2, m + s * 3.8), (3.2, m + s * 3.2), (1.1, m + s * 1.4), (0, m + s * 1.4)], segs=16)
            for d, r in ((3.0, 3.6), (2.2, 2.7)): p.copper.ring(1.3, r, 0.6, (0, 0, m + s * d), segs=18, bevel=0.14)
        p.lit.ball(1.6, (0, 0, m), segs=12)
        for a in (PI / 4, -PI / 4): p.dark.ring(1.7, 2.1, 0.4, (0, 0, m), segs=14, direction=(math.cos(a), math.sin(a), 0))
        # the bell, opening upward: ribbed outside, a ringed lens in its throat behind four vanes
        p.dark.lathe([(1.6, 9.0), (2.9, 9.0), (3.35, 10.2), (4.0, 12.2), (3.6, 12.2), (2.7, 10.4), (1.6, 9.8)], segs=20)
        p.steel.ring(3.45, 4.25, 0.45, (0, 0, 12.35), segs=20, bevel=0.12)
        p.copper.ring(3.0, 3.85, 0.45, (0, 0, 10.75), segs=20, bevel=0.12)
        for a in around(8, PI / 8): fin(p.frame, a, [(3.2, 10.0), (4.25, 10.0), (4.35, 12.2), (3.8, 12.2)], 0.45)
        p.frame.ring(1.95, 2.5, 0.4, (0, 0, 10.35), segs=18)
        p.lit.dome(1.95, 0.6, (0, 0, 10.0), segs=16, rings=3)
        p.lit.ring(2.72, 2.95, 0.3, (0, 0, 11.0), segs=20)
        for a in around(4): fin(p.steel, a, [(0.5, 10.75), (3.2, 10.9), (3.4, 11.5), (0.5, 11.05)], 0.28)
        p.steel.cyl(0.62, 0.6, (0, 0, 10.95), segs=10)
    # tie rods from the head ring to shoes on the deck
    for a in around(4):
        for d in (-0.32, 0.32):
            foot = V(math.cos(a + d) * 5.3, 0.6, math.sin(a + d) * 5.3)
            if a == PI / 2: foot = V(math.cos(a + d * 1.3) * 5.3, 0.6, math.sin(a + d * 1.3) * 5.3)
            p.steel.rod(foot, (math.cos(a + d) * 4.2, 9.1, math.sin(a + d) * 4.2), 0.15, 6)
            p.dark.cyl(0.4, 0.5, foot + V(0, 0.2, 0), 'Y', 6)
    # tanks at its foot and their feed lines into the lower collar
    for s in SIDES:
        with placed((s * 4.75, 0, 0)):
            p.dark.cyl(1.05, 0.5, (0, 0.8, 0), 'Y', 12)
            p.steel.lathe([(0, 0.9), (0.85, 0.9), (0.85, 3.7), (0.5, 4.2), (0, 4.3)], axis='Y', segs=12)
            p.paint.ring(0.8, 1.0, 0.6, (0, 2.9, 0), 'Y', 12)
            p.dark.ring(0.8, 1.0, 0.3, (0, 1.6, 0), 'Y', 12)
        feed(p, [(s * 4.75, 4.2, 0), (s * 4.75, 7.5, 0), (s * 2.4, 7.5, 0)], 0.35)
    with placed((0, 0, -4.7)):                                                         # the pump, facing the hole
        p.frame.box((2.4, 1.3, 1.6), (0, 1.1, 0), 0.12)
        p.dark.cyl(0.6, 2.8, (0, 2.0, 0), 'X', 10)
        feed(p, [(0, 2.3, 0), (0, 3.1, 0), (0, 3.1, 2.3)], 0.35)
    # the way up: a stand with a rail before the pearl, and a ladder to it
    with placed((0, 0, 4.75)):
        p.frame.box((3.6, 0.35, 1.6), (0, 3.6, 0), 0.06)
        for s in SIDES: p.frame.box((0.35, 3.2, 0.35), (s * 1.5, 2.0, 0.4))
        railing(p, [(-1.7, 3.75, -0.6), (-1.7, 3.75, 0.7), (-0.5, 3.75, 0.7)], every=1.5)
        railing(p, [(0.5, 3.75, 0.7), (1.7, 3.75, 0.7), (1.7, 3.75, -0.6)], every=1.5)
        with placed((0, 0.6, 0.65)): ladder(p, 4.1, off=0.25)
        p.dark.box((0.9, 1.0, 0.5), (1.0, 4.2, -0.3), 0.06)
        p.lit.box((0.6, 0.3, 0.3), (1.0, 4.7, -0.05))
moovium_thruster()

for _p in kit.PARTS:                      # many-cornered faces are cut to triangles, then slabs get flat faces
    for _b in _p.pieces:
        bmesh.ops.triangulate(_b.bm, faces=[f for f in _b.bm.faces if len(f.verts) > 4])
        bmesh.ops.split_edges(_b.bm, edges=[e for e in _b.bm.edges if len(e.link_faces) == 2 and all(f.material_index == 1 for f in e.link_faces) and e.calc_face_angle(0) > 0.2])
        for f in _b.bm.faces: f.material_index = 0
finish("site_works")
