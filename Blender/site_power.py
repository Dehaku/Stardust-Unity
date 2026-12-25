"""
Stardust: the Celestial Engine's camp, the buildings of power and light, in the open-works industrial style (PARTSTYLE.md; the kits are part_kit.py and
site_kit.py). Run headless:
  blender -b --factory-startup --python Blender/site_power.py -- <out.fbx or -> [preview folder] [Building,Building: only these]
- MooviumOmniThruster: a full-size Moovium omni-thruster clamped in an open test stand. Its lenses stand 4 m from (0, 8, 0); the sixth face is its feed.
- PlanetLaser: a tower laser firing straight up, a red beam tube through copper coils that narrow to the muzzle; the rim is at y 39 to 40, on the axis.
- Dicing: four emitter pillars hold a square frame of crossing beams over a rock already cut into 3 x 3.
Everything is in the building's own frame: metres, y 0 the deck, +Z away from the hole.
"""
import os, sys
sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from site_kit import *
import random

DIAGONALS, SIDES = around(4, PI / 4), around(4)
QUARTERS = (45, 135, 225, 315)
def turn(a): return Matrix.Rotation(a, 3, 'Z')

def fin(b, yaw, outline, width, bevel=0.1):
    """A flat outline of (distance from the axis, height) given a width, standing in the upright plane at this yaw."""
    with placed(yaw=yaw): b.prism(outline, width, axis='X', bevel=bevel)

def disc(b, r, low, high, bevel=0.0, segs=20, at=(0, 0, 0)):
    """An upright solid drum: cheaper than a ring where the middle isn't seen."""
    c = bevel
    b.lathe([(0, low), (r, low), (r, high), (0, high)] if c <= 0 else [(0, low), (r - c, low), (r, low + c), (r, high - c), (r - c, high), (0, high)], at, 'Y', segs)

def slab_ring(b, inner, outer, low, high, segs=20, bevel=0.0): b.ring(inner, outer, high - low, (0, (low + high) / 2, 0), 'Y', segs, bevel)

def marked_plinth(p, half, corner=1.2):
    """The family's plinth, but its yellow marks end lower than its lip: the kit's end 0.06 from it, which flickers."""
    plinth(p, half * 2, half * 2, corner=corner, marks=False)
    for yaw in QUARTERS:
        with placed(yaw=yaw): p.piece("Yellow", "yellow").box((corner * 0.95, 0.2, 0.26), (0, 0.13, (2 * half - corner) * math.sqrt(0.5)))

# ------------------------------------------------------------------ Moovium omni-thruster: the ship part at eight times its size, clamped by its four edges
SIX = [Matrix.Rotation(k * PI / 2, 3, 'Y') for k in range(4)] + [Matrix.Rotation(s * PI / 2, 3, 'X') for s in (-1, 1)]      # turns +Z to each face; the last looks down
CORNERS = [V(x, y, z) for x in (-1, 1) for y in (-1, 1) for z in (-1, 1)]

def moovium_omni():
    p = Site("MooviumOmniThruster", 6, 6, 14, (0.47, 0.38, 0.42), (0.97, 0.84, 0.90), (1.0, 0.48, 0.78), glow_strength=1.2)
    marked_plinth(p, 6)
    def faces(make, which=SIX):
        for m in which:
            with placed(tilt=m): make()
    with placed((0, 8, 0), tilt=Matrix.Scale(8, 3)):                                   # in here: the part's own space, 1 block = 8 m (see parts_drives.py)
        OUTER, INNER, W, C = 0.59, 0.48, 0.07, 0.018
        section = [(INNER, -W), (OUTER - C, -W), (OUTER, -W + C), (OUTER, W - C), (OUTER - C, W), (INNER, W)]
        far, near = (OUTER + W) * math.sqrt(0.5) - 0.010, (OUTER - W) * math.sqrt(0.5)
        for axis in 'XYZ':
            for a in DIAGONALS:
                c, s = math.cos(a), math.sin(a)
                p.frame.prism([(r * c - t * s, r * s + t * c) for r, t in section], 2 * near + 0.02, axis=axis)
                if axis != 'Y': p.paint.prism([(r * c - t * s, r * s + t * c) for r, t in ((0.57, -0.036), (0.606, -0.036), (0.606, 0.036), (0.57, 0.036))], 0.34, axis=axis)
        for q in CORNERS:
            out = [V(far, near, near), V(near, far, near), V(near, near, far)]
            def knuckle(bm):
                for k in (1.0, 0.72):
                    for o in out: bm.verts.new((o.x * q.x * k, o.y * q.y * k, o.z * q.z * k))
                bmesh.ops.convex_hull(bm, input=bm.verts)
            p.frame.add(knuckle)
            p.dark.rod(q * 0.10, q * 0.31, 0.035, 6)
            p.steel.lathe([(0, -0.02), (0.045, -0.02), (0.045, 0.016), (0, 0.016)], at=q * ((far + 2 * near) / 3), segs=6, direction=q)
        def lens():
            p.frame.lathe([(0.185, 0.40), (0.262, 0.40), (0.262, 0.468), (0.236, 0.494), (0.185, 0.494)], segs=20)
            p.lit.dome(0.15, 0.055, at=(0, 0, 0.432), segs=16, rings=2)
            p.steel.lathe([(0.145, 0.42), (0.19, 0.47), (0.145, 0.47)], segs=16)
        faces(lens, SIX[:4] + SIX[4:5])
        def barrel():
            p.dark.lathe([(0, 0.18), (0.145, 0.18), (0.145, 0.39), (0.185, 0.45), (0, 0.42)], segs=12)
            for a in SIDES: p.dark.box((0.13, 0.085, 0.05), at=polar(a, 0.315, 0.41), rot=turn(a))
        faces(barrel)
        faces(lambda: [p.copper.ring(0.14, r, 0.05, at=(0, 0, z), segs=12) for z, r in ((0.25, 0.20), (0.325, 0.235))], SIX[:5])
        p.lit.ball(0.19, segs=12)
    # the test stand: an open A-frame at each corner, its jaws round the cage's upright edge
    for yaw in QUARTERS:
        with placed(yaw=yaw):
            beam(p.frame, (0, 0.4, 7.0), (0, 9.3, 6.2), 0.9, 0.12)
            beam(p.frame, (0, 0.4, 3.3), (0, 6.6, 6.0), 0.7, 0.1)
            beam(p.frame, (0, 2.9, 4.6), (0, 2.9, 6.6), 0.5, 0.08)
            p.dark.box((1.7, 0.5, 4.9), (0, 0.8, 5.0), 0.08)                           # its foot
            p.dark.box((0.7, 2.9, 0.7), (0, 7.9, 5.45), 0.08)                          # the load cell, and the two jaws
            for y in (6.9, 8.9):
                p.dark.box((1.9, 0.55, 1.9), (0, y, 4.85), 0.1)
                for x in (-1.0, 1.0): p.steel.rod((x, y, 4.0), (x, y, 5.95), 0.16, 6)
            p.paint.box((1.15, 0.5, 1.15), (0, 8.0, 6.32), rot=Matrix.Rotation(-0.09, 3, 'X'))
    # the feed: a stout column up into the cage's sixth face, two storage flasks and their lines
    disc(p.dark, 1.9, 0.5, 1.5, 0.15, 16)
    disc(p.steel, 1.05, 1.4, 4.2, 0, 14)
    for y in (1.9, 2.7): disc(p.copper, 1.45, y, y + 0.45, 0, 14)
    disc(p.frame, 1.7, 3.6, 4.45, 0.15, 16)
    for s in (-1, 1):
        at = (s * 4.55, 0, 0)
        p.steel.lathe([(0, 0.9), (0.95, 0.9), (0.95, 3.5), (0.6, 4.1), (0, 4.2)], at, 'Y', 12)
        for y in (0.5, 2.6): disc(p.dark, 1.12, y, y + (0.9 if y < 1 else 0.35), 0, 12, at)
        p.lit.box((0.3, 1.0, 0.7), (s * 5.42, 2.0, 0))                                 # its sight glass
        flanged_pipe(p, [(s * 3.7, 1.9, 0), (s * 2.6, 1.9, 0), (s * 2.6, 3.95, 0), (s * 1.6, 3.95, 0)], 0.26, 8)
    # a service platform under the outer lens, and the control cabin toward the hole
    p.frame.box((5.4, 0.35, 2.3), (0, 3.3, 4.2), 0.06)
    for x in (-2.4, 2.4): p.frame.box((0.4, 2.7, 0.4), (x, 1.85, 5.0))
    railing(p, [(-2.55, 3.47, 3.4), (-2.55, 3.47, 5.2), (1.4, 3.47, 5.2)])
    with placed((2.05, 0.6, 5.3)): ladder(p, 3.9)
    p.frame.box((3.4, 3.0, 2.0), (0, 2.0, -4.2), 0.15)
    p.dark.box((2.4, 0.35, 1.3), (0, 3.55, -4.2), 0.08)
    with placed((0, 0.6, -5.2), 180): door(p, 1.3, 2.1)
moovium_omni()

# ------------------------------------------------------------------ Planet laser
def planet_laser():
    p = Site("PlanetLaser", 9, 9, 40, (0.33, 0.33, 0.38), (0.95, 0.72, 0.25), (1.0, 0.30, 0.22))
    plinth(p, 18, 18, corner=5.27, marks=False)
    # the base: a ring of capacitors standing between eight armoured ribs, round the pump chamber
    disc(p.dark, 5.3, 0.5, 5.6, 0, 20)
    slab_ring(p.frame, 3.2, 5.7, 5.3, 6.2, 20, 0.2)
    with placed(yaw=22.5):
        slab_ring(p.frame, 7.9, 9.1, 4.9, 5.6, 8, 0.15)
    for k in range(8):
        fin(p.frame, 22.5 + 45 * k, [(5.0, 0.5), (9.2, 0.5), (9.2, 4.3), (8.4, 5.9), (5.0, 5.9)], 0.8, 0.12)
        with placed(yaw=45 * k):
            if k != 4:
                for x in (-1.35, 1.35):
                    at = (x, 0, 6.75)
                    p.steel.lathe([(0, 0.6), (1.05, 0.6), (1.05, 4.2), (0.75, 4.7), (0, 4.7)], at, 'Y', 10)
                    disc(p.dark, 1.2, 1.6, 2.4, 0, 10, at)
                    disc(p.paint, 0.5, 4.6, 5.0, 0, 6, at)
                p.copper.box((3.3, 0.3, 0.45), (0, 5.15, 6.75))
                p.copper.box((0.6, 0.35, 2.7), (0, 6.4, 5.55))
                p.copper.box((0.6, 1.5, 0.35), (0, 5.8, 6.75))
    with placed((0, 0.6, -5.4), 180): p.frame.box((4.0, 4.3, 2.4), (0, 2.1, 1.0), 0.15)
    with placed((0, 0.6, -7.6), 180): door(p)
    # the beam tube, seen between the coils in its cage of rods
    p.lit.cyl(0.8, 31.0, (0, 21.6, 0), 'Y', 10)
    for a in SIDES: p.steel.rod((math.cos(a) * 1.25, 6, math.sin(a) * 1.25), (math.cos(a) * 1.25, 35, math.sin(a) * 1.25), 0.16, 6)
    STAGES = [(9.3, 3.55, 3.4), (15.2, 3.2, 3.0), (20.6, 2.85, 2.6), (25.5, 2.45, 2.2), (30.0, 2.05, 1.8)]
    def leg(y): return 4.9 + (2.95 - 4.9) * (y - 6) / 28.0                             # the legs' middle line
    for y, r, h in STAGES:
        lo, hi, q = y - h / 2, y + h / 2, r - 0.15
        for low in (lo, hi - 0.4): disc(p.dark, r, low, low + 0.4, 0, 16)
        p.copper.lathe([(0, lo + 0.3), (q, lo + 0.3), (q, y - 0.22), (q - 0.5, y), (q, y + 0.22), (q, hi - 0.3), (0, hi - 0.3)], axis='Y', segs=16)
        for yaw in QUARTERS:
            with placed(yaw=yaw): p.dark.box((0.6, h * 0.5, leg(y) - r + 0.8), (0, y, (leg(y) + r) / 2 - 0.3))
        for yaw, b in ((0, p.copper), (180, p.copper), (90, p.steel), (270, p.steel)):  # each stage taps the bars and the coolant mains
            with placed(yaw=yaw): b.box((0.45, 0.45, leg(y) - r + 0.3), (0, y, (leg(y) + r) / 2 - 0.1))
    for yaw in (0, 180):
        with placed(yaw=yaw): beam(p.copper, (0, 6.3, leg(6.3)), (0, 30.4, leg(30.4)), 0.5, 0)
    for yaw in (90, 270):
        with placed(yaw=yaw): p.steel.rod((0, 5.8, leg(5.8)), (0, 33.6, leg(33.6)), 0.3, 8)
    for yaw in QUARTERS:
        fin(p.frame, yaw, [(4.3, 5.8), (5.6, 5.8), (3.35, 34), (2.6, 34)], 0.9, 0.12)
    with placed((0, 0, 0), tilt=Matrix.Rotation(PI / 4, 3, 'Y') @ Matrix.Rotation(-math.atan(2.25 / 28.2), 3, 'X')):
        with placed((0, 6.4, 6.05)): ladder(p, 15.6, step=1.0)
    # platforms
    for y in (11.6, 21.2):
        r = leg(y) + 1.5
        with placed(yaw=22.5):
            slab_ring(p.frame, leg(y) - 0.7, r, y - 0.18, y + 0.18, 8)
            railing(p, [(math.sin(a) * (r - 0.15), y + 0.18, math.cos(a) * (r - 0.15)) for a in around(8, PI / 2 - 0)], every=3, closed=True)
    # the head
    slab_ring(p.frame, 1.5, 3.4, 33.4, 34.6, 20, 0.2)
    p.dark.lathe([(0, 34.4), (2.7, 34.4), (2.7, 35.4), (1.9, 37.2), (0, 37.2)], axis='Y', segs=20)
    for y, r in ((35.0, 3.0), (35.9, 2.75)): disc(p.paint, r, y, y + 0.35, 0, 20)
    p.lit.cyl(1.15, 2.4, (0, 38.2, 0), 'Y', 16)
    for yaw in QUARTERS: fin(p.frame, yaw, [(2.2, 34.4), (3.2, 34.4), (3.2, 36.6), (2.7, 39.5), (1.9, 39.5), (1.9, 37.4)], 0.8, 0.1)
    p.dark.ring(1.5, 2.5, 0.7, (0, 38.95, 0), 'Y', 20)
    p.steel.lathe([(1.35, 39.1), (2.15, 39.1), (2.15, 39.75), (1.95, 40), (1.6, 40), (1.35, 39.6)], axis='Y', segs=20)
    p.lit.dome(1.4, 0.45, (0, 39.35, 0), 'Y', 20, 3)
planet_laser()

# ------------------------------------------------------------------ Dicing
def dicing():
    p = Site("Dicing", 7, 7, 18, (0.38, 0.36, 0.42), (0.95, 0.72, 0.25), (1.0, 0.30, 0.22))
    marked_plinth(p, 7)
    CUT, GAP = 0.95, 0.75                                                              # half the middle piece's width, and how far apart the pieces stand
    LINE = CUT + GAP / 2
    # the bed: a square walkway on four blocks round a dark table, the rams under it seen from the sides
    for yaw in (0, 90, 180, 270):
        with placed(yaw=yaw):
            p.frame.box((13.4, 0.7, 2.6), (0, 2.65, 5.4), 0.12)
            p.frame.box((3.2, 2.0, 3.2), (4.9, 1.5, 4.9), 0.15)
            for x in (-4.9, 4.9): p.dark.box((2.0, 1.0, 0.4), (x, 1.4, 6.45))
    p.dark.box((8.4, 0.5, 8.4), (0, 2.45, 0))
    for s in (-LINE, LINE):                                                            # the cuts go on across the table, lit
        p.lit.box((0.22, 0.3, 7.6), (s, 2.72, 0)); p.lit.box((7.6, 0.3, 0.22), (0, 2.72, s))
    for yaw in (0, 90, 270):                                                           # pumps between the blocks
        with placed(yaw=yaw):
            for x in (-1.5, 1.5):
                p.steel.cyl(0.62, 2.4, (x, 1.35, 5.4), 'X', 10)
                p.dark.cyl(0.78, 0.5, (x, 1.35, 5.4), 'X', 10)
    p.frame.box((2.6, 2.0, 1.6), (0, 1.5, -5.65))
    with placed((0, 0.6, -6.45), 180): door(p, 1.2, 1.7)
    # the rock: one rough block, cut and drawn apart, the middle lifted so the pieces tell from the side too
    rnd = random.Random(11)
    lump = []
    for high, wide in ((0, 0.86), (1.5, 1.0), (3.8, 1.0), (4.9, 0.93), (5.5, 0.72)):   # a squarish outline at each height, roughened
        for a in around(12, 0.13 * high):
            c, q = math.cos(a), math.sin(a)
            far = 2.85 * wide * rnd.uniform(0.88, 1.0) * (abs(c) ** 6 + abs(q) ** 6) ** (-1 / 6)
            lump.append(Vector((c * far, high + (rnd.uniform(-0.35, 0.35) if high else 0), q * far)))
    B = [(-9, -CUT), (-CUT, CUT), (CUT, 9)]
    for i in range(3):
        for j in range(3):
            def cell(bm):
                for v in lump: bm.verts.new(v)
                bmesh.ops.convex_hull(bm, input=bm.verts)
                bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
                for n, at in (((1, 0, 0), B[i][1]), ((-1, 0, 0), -B[i][0]), ((0, 0, 1), B[j][1]), ((0, 0, -1), -B[j][0])):
                    n = Vector(n)
                    bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=n * at, plane_no=n, clear_outer=True)
                pts = [v.co.copy() for v in bm.verts]
                bm.clear()
                for q in pts: bm.verts.new(q)
                bmesh.ops.convex_hull(bm, input=bm.verts)
                bmesh.ops.dissolve_limit(bm, angle_limit=0.02, verts=bm.verts, edges=bm.edges)
            lift = 4.0 + 0.75 * ((i == 1) + (j == 1))
            x, z = (i - 1) * GAP, (j - 1) * GAP
            before = len(p.frame.bm.faces)
            with placed((x, lift, z)): p.frame.add(cell)
            bm = p.frame.bm
            bm.faces.ensure_lookup_table()
            bmesh.ops.split_edges(bm, edges=list({e for f in bm.faces[before:] for e in f.edges}))      # broken rock: every facet flat
            x, z = (i - 1) * (1.85 + GAP), (j - 1) * (1.85 + GAP)
            p.steel.cyl(0.42, lift - 0.8, (x, (lift + 0.4) / 2, z), 'Y', 8)            # its ram and its seat
            p.dark.box((1.25, 0.3, 1.25), (x, lift - 0.12, z))
    # the pillars: an angle of heavy plate, open inward, round a wound column
    for k, yaw in enumerate(range(0, 360, 90)):
        with placed(yaw=yaw):
            with placed((4.9, 0, 4.9)):
                p.frame.prism([(0.8, 0.8), (0.8, -0.55), (0.35, -0.55), (0.35, 0.35), (-0.55, 0.35), (-0.55, 0.8)], 13.4, (0, 9.6, 0), 'Y', 0.1)
                for y in (6.4, 11.6):                                                  # armour on its two outer sides
                    p.dark.box((0.8, 3.6, 0.3), (0.12, y, 0.8)); p.dark.box((0.3, 3.6, 0.8), (0.8, y, 0.12))
                p.steel.cyl(0.42, 13.2, (-0.3, 9.4, -0.3), 'Y', 10)
                for y in (4.6, 8.2, 11.8):
                    for t in range(2): disc(p.copper, 0.75, y + t * 0.95, y + t * 0.95 + 0.65, 0, 10, (-0.3, 0, -0.3))
                for y in (3.6, 7.2, 10.8, 14.2): p.dark.box((1.5, 0.5, 1.5), (-0.1, y, -0.1), 0.06)
                p.frame.box((2.0, 1.5, 2.0), (0, 15.8, 0), 0.2)
                p.paint.box((1.6, 0.4, 1.6), (0, 16.6, 0), 0.08)
                p.dark.cyl(0.75, 0.9, (0, 17.1, 0), 'Y', 12)
                p.steel.ring(0.5, 0.85, 0.35, (0, 17.75, 0), 'Y', 12)
                p.lit.dome(0.5, 0.25, (0, 17.55, 0), 'Y', 12, 2)
            # one side of the frame of beams: two emitters, each firing across at the one facing it
            for y in (15.35, 16.25): p.frame.box((8.0, 0.45, 0.9), (0, y, 5.0), 0.08)
            for x in (-LINE, LINE):
                p.dark.box((1.1, 1.75, 1.5), (x, 15.8, 5.05), 0.12)
                p.copper.cyl(0.62, 0.5, (x, 15.8, 4.1), 'Z', 12)
                p.steel.cyl(0.42, 1.2, (x, 15.8, 3.9), 'Z', 10)
                p.paint.box((0.6, 0.4, 0.4), (x, 16.6, 5.05))
            railing(p, [(-3.6, 3.0, 6.5), (3.6, 3.0, 6.5)] if k != 1 else [(-3.6, 3.0, 6.5), (1.6, 3.0, 6.5)])
    with placed((6.57, 0.6, -2.5), 90): ladder(p, 3.4)
    for s in (-LINE, LINE):
        p.lit.box((7.0, 0.24, 0.24), (0, 15.8, s)); p.lit.box((0.24, 0.24, 7.0), (s, 15.8, 0))
        for t in (-LINE, LINE): p.lit.box((0.18, 13.2, 0.18), (s, 9.3, t))
dicing()

finish("site_power")
