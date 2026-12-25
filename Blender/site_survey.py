"""
Stardust: the first buildings of the Celestial Engine's camp, in the open-works industrial style (PARTSTYLE.md) on the shared site kit (site_kit.py).
  blender -b --factory-startup --python Blender/site_survey.py -- <out.fbx or -> [preview folder] [Building,Building: only these]
- SurveyCamp: a pressure cabin cradled in hoops, a core-sample drill rig with its racks, and a lattice mast with a dish.
- Observatory: a truss telescope on a fork, leaning out of the slit of an open ribbed dome that turns on wheels on a drum of machinery.
- Vault: six armoured silos in an eight-sided frame round a core; a round vault door toward the hole, matter couplings behind, a hatch on the roof.
- Refinery: three open towers: a still, a crusher over an induction furnace, and a cell that parts water into two gas columns.
Frame: y 0 is the deck, +Z points away from the hole, -Z toward it. Meshes are named <Building><Piece>; `Lit` is always on and nothing moves.
"""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from site_kit import *

SIDES = (-1, 1)
def turn(axis, degrees): return Matrix.Rotation(math.radians(degrees), 3, axis)
def compass(degrees, r, y=0.0):
    """A point at a bearing about up: 0 is +Z, 90 is +X, as `placed`'s yaw."""
    a = math.radians(degrees)
    return Vector((math.sin(a) * r, y, math.cos(a) * r))

def sweep(b, points, outs, wide, deep):
    """A square-edged bar bent along points; outs is the way its `deep` side faces at each point."""
    pts = [V(q) for q in points]
    def fn(bm):
        rows = []
        for k, q in enumerate(pts):
            way = (pts[min(k + 1, len(pts) - 1)] - pts[max(k - 1, 0)]).normalized()
            out = V(outs[k]).normalized(); side = way.cross(out).normalized()
            rows.append([bm.verts.new(q + side * (sx * wide / 2) + out * (so * deep / 2)) for sx, so in ((-1, -1), (1, -1), (1, 1), (-1, 1))])
        for p, q in zip(rows, rows[1:]):
            for i in range(4): bm.faces.new((p[i], p[(i + 1) % 4], q[(i + 1) % 4], q[i]))
        bm.faces.new(rows[0]); bm.faces.new(rows[-1][::-1])
    b.add(fn)

def arc(b, centre, u, v, radius, start, end, wide, deep, segs):
    """A bent bar round a centre, from start to end degrees, 0 along u and 90 along v."""
    outs = [V(u) * math.cos(math.radians(t)) + V(v) * math.sin(math.radians(t)) for t in (start + (end - start) * k / segs for k in range(segs + 1))]
    sweep(b, [V(centre) + o * radius for o in outs], outs, wide, deep)

def gear(b, radius, thick, teeth, at, tooth=0.3):
    """A cog standing across X."""
    b.cyl(radius, thick, at, 'X', segs=teeth)
    for a in around(teeth, PI / teeth):
        b.box((thick * 0.96, tooth, tooth * 0.8), V(at) + V(0, math.sin(a), math.cos(a)) * (radius + tooth * 0.3), rot=Matrix.Rotation(-a, 3, 'X') @ Matrix.Rotation(PI / 2, 3, 'X'))

def band(b, radius, tall, at, axis='Y', segs=16):
    """A strap round a solid drum: a plain disc, since its middle is never seen."""
    b.cyl(radius, tall, at, axis, segs)

def pipework(p, points, radius, segs=8):
    """A pipe whose end collars stand clear of it (the kit's flanged_pipe has their faces in one plane with the pipe's ends)."""
    p.steel.pipe(points, radius, segs)
    pts = [V(q) for q in points]
    for end, nxt in ((pts[0], pts[1]), (pts[-1], pts[-2])):
        d = (nxt - end).normalized()
        p.dark.rod(end - d * 0.13, end + d * max(0.25, radius * 0.9), max(radius * 1.45, radius + 0.16), segs)

def wheel(p, at, r, look=None):
    """A valve's hand wheel, facing +Z."""
    b = look or p.paint
    b.torus(r, 0.09, at, segs=10, rings=4)
    for a in (0, PI / 2): b.box((r * 2, 0.12, 0.1), at, rot=Matrix.Rotation(a, 3, 'Z'))

# ------------------------------------------------------------------ The survey camp: a cabin in a cradle, a drill over its cores, a mast that calls home
def survey_camp():
    p = Site("SurveyCamp", 10, 6, 14, tint=(0.44, 0.42, 0.38), paint=(0.9, 0.45, 0.12), glow=(1, 0.72, 0.35))
    # the cabin: a pressure vessel lying in three hoops, on two skids
    with placed((-5.9, 0, 0)):
        plinth(p, 8.2, 7.4, 0.6, 1.0)
        y, r = 2.75, 1.75
        p.steel.lathe([(0, -3.5), (1.1, -3.4), (r, -2.8), (r, 2.8), (1.1, 3.4), (0, 3.5)], (0, y, 0), 'X', 16)
        for x in (-2.75, 0, 2.75):
            with placed((x, y, 0), tilt=turn('X', 22.5)): p.frame.ring(1.72, 2.36, 0.7, axis='X', segs=8, bevel=0.1)
            for s in SIDES:
                beam(p.frame, (x, y - 0.5, s * 1.95), (x, 0.85, s * 2.9), 0.5, 0.07)
        for s in SIDES: p.frame.box((7.4, 0.5, 0.6), (0, 0.85, s * 2.9), 0.08)
        for x in (-1.4, 1.4): band(p.paint, 1.9, 0.5, (x, y, 0), 'X')
        # the look-out at the far end: a lit bay behind bars
        p.dark.ring(1.0, 1.55, 0.6, (-3.3, y, 0), 'X', 12, 0.08)
        p.lit.dome(1.1, -0.5, (-3.3, y, 0), 'X', 12, 3)
        for a in (30, 90, 150):
            up = V(0, math.sin(math.radians(a)), math.cos(math.radians(a)))
            arc(p.dark, (-2.8, y, 0), up, (-1, 0, 0), 1.1, 20, 160, 0.16, 0.3, 6)
        # windows along both sides
        for s in SIDES:
            for x in ((-2.0, -0.75, 0.75, 2.0) if s > 0 else (-2.0, -0.75)):
                n = V(0, 0.5, s * 0.866)
                p.dark.rod(V(x, y, 0) + n * 1.6, V(x, y, 0) + n * 1.98, 0.46, 8)
                p.lit.rod(V(x, y, 0) + n * 1.8, V(x, y, 0) + n * 2.1, 0.32, 8)
        # the airlock, toward the hole, with steps
        with placed((1.4, 0.9, -1.2), 180):
            p.frame.box((2.4, 3.0, 2.2), (0, 1.4, 0.8), 0.16)
            with placed((0, 0.1, 1.9)): door(p, 1.2, 2.2)
            p.dark.box((2.0, 0.24, 1.2), (0, -0.05, 2.45))
            for s in SIDES: beam(p.dark, (s * 0.45, -0.12, 2.9), (s * 0.45, -0.74, 4.0), 0.16, 0)
            for k in range(3): p.steel.box((1.5, 0.16, 0.42), (0, -0.23 - k * 0.24, 3.2 + k * 0.38))
            for s in SIDES: railing(p, [(s * 0.92, 0.05, 2.48), (s * 0.92, 0.05, 2.98)], 1.0, 1.0)
        # air bottles behind, and what stands on the roof
        for x in (-1.5, 1.5):
            p.dark.lathe([(0, -1.2), (0.5, -1.0), (0.5, 1.0), (0, 1.2)], (x, 1.55, 2.75), 'X', 8)
            band(p.paint, 0.64, 0.35, (x, 1.55, 2.75), 'X', 8)
        p.dark.box((6.6, 0.24, 1.5), (0, 4.95, 0), 0.05)
        railing(p, [(-3.2, 5.05, 0.65), (3.2, 5.05, 0.65)], 1.0, 1.6)
        p.frame.box((1.7, 0.9, 1.2), (-1.7, 5.5, -0.1), 0.1)
        p.dark.cyl(0.42, 0.24, (-1.7, 6.0, -0.1), 'Y', 10)
        p.steel.cyl(0.5, 0.5, (1.0, 5.3, -0.1), 'Y', 10); p.dark.cyl(0.36, 0.3, (1.0, 5.6, -0.1), 'Y', 10)
        with placed((3.35, 0.6, 1.0), 90): ladder(p, 4.6, 0.8, 0.45)
    # the rig: a derrick over its bore, and racks of the cores it drew
    with placed((4, 0, 3)):
        plinth(p, 6.4, 5.6, 0.6, 1.0)
        cx = 1.35
        for sx in SIDES:
            for sz in SIDES: beam(p.frame, (cx + sx * 1.45, 0.6, sz * 1.9), (cx + sx * 0.5, 6.9, sz * 0.5), 0.42, 0.06)
        for f in (0.36, 0.7):
            hx, hz, h = 1.45 - 0.95 * f, 1.9 - 1.4 * f, 0.6 + 6.3 * f
            for s in SIDES:
                p.frame.box((hx * 2, 0.26, 0.26), (cx, h, s * hz)); p.frame.box((0.26, 0.26, hz * 2), (cx + s * hx, h, 0))
        p.frame.box((1.7, 0.6, 1.7), (cx, 7.1, 0), 0.1)
        p.steel.cyl(0.55, 0.3, (cx, 7.75, 0), 'X', 12); p.dark.box((0.8, 0.5, 0.5), (cx, 7.55, 0), 0.05)
        p.steel.rod((cx, 0.6, 0), (cx, 6.9, 0), 0.2, 8)
        p.dark.cyl(0.62, 1.2, (cx, 4.0, 0), 'Y', 10); p.copper.cyl(0.74, 0.6, (cx, 4.0, 0), 'Y', 10)
        p.dark.cyl(1.25, 0.4, (cx, 0.8, 0), 'Y', 12); p.lit.ring(0.35, 0.85, 0.3, (cx, 1.0, 0), 'Y', 12); p.steel.cyl(0.4, 0.9, (cx, 1.2, 0), 'Y', 8)
        for z in (-2.2, 0, 2.2):
            for x in (-2.95, -0.55): p.frame.box((0.36, 2.9, 0.36), (x, 2.0, z), 0.05)
            for k in range(3): p.frame.box((2.4, 0.24, 0.3), (-1.75, 1.0 + k * 0.85, z))
        for row in range(3):
            for k in range(3 if row < 2 else 2):
                b = p.dark if (row + k) % 3 == 1 else p.steel
                b.cyl(0.32, 5.2, (-2.45 + k * 0.72, 1.44 + row * 0.85, 0), 'Z', 8)
        for s in SIDES: p.paint.box((2.8, 0.36, 0.6), (-1.75, 3.6, s * 2.12), 0.05)
    # the mast
    with placed((4, 0, -4)):
        plinth(p, 3.8, 3.8, 0.6, 0.8)
        def at(h): return 1.0 - 0.55 * (h - 0.6) / 10.9
        levels = [0.6, 3.0, 5.2, 7.3, 9.3, 11.5]
        for sx in SIDES:
            for sz in SIDES: beam(p.frame, (sx, 0.6, sz), (sx * 0.45, 11.5, sz * 0.45), 0.3, 0)
        for k, (a, b) in enumerate(zip(levels, levels[1:])):
            for t in range(4):
                with placed((0, 0, 0), t * 90):
                    w, v = at(a), at(b)
                    p.frame.rod((-w if (k + t) % 2 else w, a, w), (v if (k + t) % 2 else -v, b, v), 0.1, 4)
                    p.frame.box((v * 2, 0.18, 0.18), (0, b, v))
        p.frame.box((1.1, 1.8, 1.0), (0, 1.5, 0), 0.08); p.paint.box((0.7, 0.3, 1.26), (0, 2.0, 0))       # its radio cabinet
        p.dark.box((1.6, 0.3, 1.6), (0, 11.75, 0), 0.06)
        d = V(0.74, 0.62, -0.1).normalized(); c = V(0.95, 9.0, 0)
        p.dark.rod((0, 9.0, 0), c, 0.35, 8)
        p.steel.lathe([(0, -0.1), (0.8, 0.05), (1.5, 0.42), (1.85, 0.8), (1.85, 1.0), (1.4, 0.62), (0.7, 0.26), (0, 0.16)], c, segs=16, direction=d)
        for a in around(3):
            side = d.orthogonal().normalized(); other = d.cross(side)
            p.dark.rod(c + d * 0.6 + (side * math.cos(a) + other * math.sin(a)) * 1.3, c + d * 1.8, 0.07, 4)
        p.paint.rod(c + d * 1.5, c + d * 2.0, 0.24, 8)
        p.steel.box((3.2, 0.2, 0.2), (0, 12.3, 0)); p.dark.cyl(0.25, 1.0, (0, 12.3, 0), 'Y', 8)
        for s in SIDES: p.dark.box((0.5, 0.9, 0.5), (s * 1.45, 12.5, 0), 0.08)
        p.lit.ball(0.34, (0, 13.0, 0), 8); p.steel.rod((0, 13.2, 0), (0, 13.98, 0), 0.08, 5)
    # cables and a pipe between them
    pipework(p, [(-2.0, 1.2, 1.9), (-0.9, 1.2, 1.9), (0.9, 1.2, 1.9)], 0.24, 8)
    for z in (-1.9, -2.4): p.dark.pipe([(-2.1, 0.45, z), (1.2, 0.45, z), (3.2, 0.45, z - 0.9)], 0.14, 6)
survey_camp()

# ------------------------------------------------------------------ The observatory: a telescope you can see all of
def observatory():
    p = Site("Observatory", 7, 8.5, 18, tint=(0.38, 0.42, 0.48), paint=(0.55, 0.72, 0.9), glow=(0.4, 0.75, 1))
    plinth(p, 14, 17, 0.6, 3.4)
    # the drum: machinery in the bays between eight columns
    p.dark.cyl(5.4, 4.5, (0, 2.8, 0), 'Y', 16)
    p.frame.cyl(6.9, 0.6, (0, 0.85, 0), 'Y', 24)
    p.frame.ring(4.4, 6.95, 1.0, (0, 5.3, 0), 'Y', 24, 0.14)
    for k in range(8):
        with placed((0, 0, 0), 22.5 + 45 * k): p.frame.box((1.0, 4.2, 1.1), (0, 2.9, 6.2), 0.12)
    with placed((0, 1.1, -5.3), 180):
        p.frame.box((2.4, 3.2, 0.9), (0, 1.5, 0.2), 0.12)
        with placed((0, 0.1, 0.7)): door(p, 1.3, 2.3)
        for k in range(2): p.steel.box((2.0, 0.3, 0.5), (0, -0.27 - k * 0.18, 1.5 + k * 0.45))
    for yaw in (45, -45):                                                               # the dome's drive: motors with copper windings
        with placed((0, 0, 0), yaw):
            for s in SIDES:
                p.dark.cyl(0.75, 2.6, (s * 0.95, 2.6, 5.75), 'Y', 10)
                for h in (2.0, 3.1): band(p.copper, 0.92, 0.6, (s * 0.95, h, 5.75), segs=10)
                p.steel.rod((s * 0.95, 3.8, 5.75), (s * 0.95, 5.0, 5.75), 0.22, 8)
    for yaw in (90, -90):
        with placed((0, 0, 0), yaw):
            p.steel.louvres((0, 2.9, 5.6), (3.0, 0, 0), (0, 1, 0), 5, 0.6, 0.24, 0.5)
    for yaw in (135, -135):
        with placed((0, 0, 0), yaw):
            for x in (-1.1, 0, 1.1): pipework(p, [(x, 1.1, 5.8), (x, 4.9, 5.8)], 0.3, 8)
            wheel(p, (0, 3.0, 6.25), 0.5)
    with placed((0, 0, 5.4)):                                                           # cooling for the camera, behind
        p.steel.lathe([(0, -1.7), (0.8, -1.4), (0.8, 1.4), (0, 1.7)], (0, 2.0, 1.5), 'X', 12)
        for s in SIDES:
            p.frame.box((0.5, 1.5, 1.7), (s * 0.95, 1.2, 1.5), 0.08)
            pipework(p, [(s * 0.5, 2.6, 1.5), (s * 0.5, 3.8, 1.5), (s * 0.5, 3.8, 0)], 0.2, 8)
        band(p.paint, 0.95, 0.5, (0, 2.0, 1.5), 'X', 12)
    # the track and the wheels the dome turns on
    p.steel.ring(6.0, 6.5, 0.24, (0, 5.9, 0), 'Y', 24)
    for k in range(12):
        with placed((0, 0, 0), 15 + 30 * k): p.dark.cyl(0.3, 0.5, (0, 6.2, 6.25), 'Z', 8)
    y = 6.5
    p.frame.ring(5.7, 6.9, 0.6, (0, y + 0.2, 0), 'Y', 24, 0.12)
    # the dome: two arches along the slit, ribs down each side, plates low down
    R, slit = 6.2, 2.6
    flat = math.sqrt(R * R - slit * slit)
    for s in SIDES:
        arc(p.frame, (s * slit, y, 0), (0, 0, 1), (0, 1, 0), flat, 2, 178, 0.7, 0.8, 16)
        for z in (-3.5, 0, 3.5):
            r = math.sqrt(R * R - z * z)
            arc(p.frame, (0, y, z), (s, 0, 0), (0, 1, 0), r, 2, math.degrees(math.acos(slit / r)), 0.5, 0.6, 5)
        h = 3.3; r = math.sqrt(R * R - h * h); edge = math.degrees(math.acos(slit / r))
        arc(p.frame, (0, y + h, 0), (s, 0, 0), (0, 0, 1), r, -edge, edge, 0.45, 0.6, 8)
        def plate(bm, s=s, r=5.95, t=0.2):
            rows = []
            for depth in (r, r - t):
                for e in range(4):
                    el = math.asin(3.3 / R) * e / 3; lim = math.asin(slit / (r * math.cos(el)))
                    rows.append([bm.verts.new((s * math.sin(lim + (PI - 2 * lim) * k / 8) * math.cos(el) * depth, y + 0.2 + math.sin(el) * depth, math.cos(lim + (PI - 2 * lim) * k / 8) * math.cos(el) * depth)) for k in range(9)])
            for base in (0, 4):
                for e in range(3):
                    for k in range(8): bm.faces.new((rows[base + e][k], rows[base + e][k + 1], rows[base + e + 1][k + 1], rows[base + e + 1][k]))
            for k in range(8): bm.faces.new((rows[3][k], rows[3][k + 1], rows[7][k + 1], rows[7][k]))
            for e in range(3):
                for k in (0, 8): bm.faces.new((rows[e][k], rows[e + 1][k], rows[4 + e + 1][k], rows[4 + e][k]))
        p.dark.add(plate)
    for k in range(5):                                                                  # the shutter, rolled back behind
        a = math.radians(176 - k * 13)
        b = p.paint if k == 4 else p.dark
        b.box((slit * 2 - 0.6, 1.15, 0.3), (0, y + math.sin(a) * 5.75, math.cos(a) * 5.75), 0.06, turn('X', -math.degrees(a)))
    # the mount: a turntable and a fork
    p.dark.cyl(3.9, 0.5, (0, 5.4, 0), 'Y', 20); p.steel.cyl(3.5, 0.4, (0, 5.7, 0), 'Y', 20)
    py = 9.0
    for s in SIDES:
        p.frame.prism([(-1.7, 5.8), (1.7, 5.8), (0.9, py + 0.5), (0.4, py + 0.9), (-0.4, py + 0.9), (-0.9, py + 0.5)], 0.8, (s * 3.2, 0, 0), 'X', 0.12)
        p.steel.cyl(0.62, 1.8, (s * 3.0, py, 0), 'X', 12); p.dark.cyl(0.4, 0.3, (s * 3.95, py, 0), 'X', 8)
        gear(p.steel, 1.8, 0.3, 14, (s * 2.52, py, 0))
        p.dark.box((0.8, 0.8, 0.8), (s * 3.0, 6.7, 1.85), 0.1); p.copper.cyl(0.36, 0.5, (s * 3.6, 6.7, 1.85), 'X', 8)
    # the telescope, its tube along local +Z
    with placed((0, py, 0), tilt=turn('X', -55)):
        p.frame.ring(1.8, 2.3, 1.2, (0, 0, 0), segs=16, bevel=0.12)
        p.lit.lathe([(0, 0.0), (1.85, 0.0), (1.85, 0.35), (1.0, 0.2), (0, 0.14)], segs=16)                     # the mirror, in the middle ring where it shows
        p.frame.cyl(2.05, 0.5, (0, 0, -1.5), segs=16)
        p.dark.cyl(1.6, 0.7, (0, 0, -2.0), segs=12)
        for a in around(8): p.steel.rod(polar(a, 1.85, -1.4), polar(a, 1.85, -0.4), 0.2, 6)
        for q in range(4):
            foot = PI / 4 + q * PI / 2
            for t in SIDES: p.steel.rod(polar(foot + t * 0.12, 2.02, 0.4), polar(foot + t * PI / 4 * 0.9, 1.6, 8.9), 0.19, 6)
        p.frame.ring(1.5, 1.92, 0.4, (0, 0, 4.6), segs=16)
        p.frame.ring(1.35, 1.7, 1.0, (0, 0, 9.05), segs=16); p.paint.ring(1.5, 1.9, 0.5, (0, 0, 9.05), segs=16)
        for a in around(4, PI / 4): p.dark.box((1.2, 0.16, 0.6), polar(a, 0.95, 9.1), rot=Matrix.Rotation(a, 3, 'Z'))
        p.dark.cyl(0.55, 1.3, (0, 0, 8.85), segs=10); p.steel.cyl(0.7, 0.3, (0, 0, 8.2), segs=10)
observatory()

# ------------------------------------------------------------------ The vault: the heaviest thing here
def vault():
    p = Site("Vault", 11, 11, 15, tint=(0.42, 0.40, 0.36), paint=(0.95, 0.72, 0.25), glow=(1, 0.75, 0.3))
    plinth(p, 22, 22, 0.8, 6.4, marks=False)
    p.dark.cyl(5.7, 10.8, (0, 6.0, 0), 'Y', 16)
    with placed((0, 0, 0), 22.5):                                                       # two eight-sided rings and a column at each corner
        p.frame.ring(10.6, 11.7, 1.0, (0, 1.2, 0), 'Y', 8, 0.16)
        p.frame.ring(10.6, 11.7, 1.1, (0, 11.2, 0), 'Y', 8, 0.16)
    for k in range(8):
        with placed((0, 0, 0), 22.5 + 45 * k):
            p.frame.box((1.5, 10.4, 1.4), (0, 6.2, 10.5), 0.18)
            p.frame.prism([(8.6, 1.5), (11.4, 1.5), (11.4, 3.0), (11.1, 4.2), (8.6, 5.4)], 2.0, axis='X', bevel=0.16)
            p.frame.prism([(5.0, 11.4), (11.1, 11.2), (11.1, 11.9), (9.6, 12.4), (5.6, 13.9), (4.4, 13.9)], 1.2, axis='X', bevel=0.14)
            p.dark.box((0.8, 5.0, 0.3), (0, 7.6, 11.25))
    for yaw in (45, 90, 135, -45, -90, -135):                                           # the silos
        with placed(compass(yaw, 7.75), yaw):
            p.steel.lathe([(0, 0.7), (2.3, 0.7), (2.3, 11.3), (1.9, 12.2), (0.9, 12.7), (0, 12.7)], axis='Y', segs=14)
            for h, tall in ((2.2, 2.0), (9.8, 1.4)): band(p.dark, 2.46, tall, (0, h, 0), segs=14)
            band(p.frame, 2.5, 0.5, (0, 6.4, 0), segs=14); band(p.paint, 2.46, 0.5, (0, 8.2, 0), segs=14)
            p.dark.box((0.8, 2.0, 0.5), (0, 4.6, 2.15)); p.lit.box((0.36, 1.5, 0.3), (0, 4.6, 2.4))
            p.dark.cyl(0.7, 0.5, (0, 12.85, 0), 'Y', 10); p.steel.cyl(0.4, 0.3, (0, 13.2, 0), 'Y', 8)
    # the door, toward the hole
    with placed((0, 5.5, 0), 180):
        slab = [(-3.6, -4.7), (3.6, -4.7), (3.6, 3.4), (2.4, 5.1), (-2.4, 5.1), (-3.6, 3.4)]
        p.frame.prism(slab, 4.6, (0, 0, 7.4), bevel=0.2)
        p.dark.ring(2.9, 3.55, 0.7, (0, -0.4, 9.85), segs=24, bevel=0.12)
        p.lit.cyl(2.95, 0.3, (0, -0.4, 9.75), segs=24)
        p.steel.lathe([(0, 9.7), (2.45, 9.7), (2.45, 10.15), (2.2, 10.4), (0, 10.4)], (0, -0.4, 0), segs=24)
        p.dark.cyl(1.5, 0.3, (0, -0.4, 10.4), segs=16)
        p.steel.torus(0.95, 0.12, (0, -0.4, 10.8), segs=14, rings=5)
        p.steel.cyl(0.3, 0.6, (0, -0.4, 10.65), segs=8)
        for a in around(3, PI / 2): p.steel.rod(V(0, -0.4, 10.8), polar(a, 0.95, 10.8) + V(0, -0.4, 0), 0.09, 5)
        for a in around(8, PI / 8):
            c = V(0, -0.4, 0)
            p.steel.rod(polar(a, 1.4, 10.42) + c, polar(a, 3.0, 10.42) + c, 0.2, 8)
            p.dark.box((0.7, 0.8, 0.6), polar(a, 3.25, 10.35) + c, 0.0, Matrix.Rotation(a, 3, 'Z'))
        hazard(p, 4.4, 0.7, 7, (0, 4.2, 9.75))
    # matter couplings and the crew's way in, on the far side
    with placed((0, 0, 0), 0):
        p.frame.prism([(-3.6, 0.8), (3.6, 0.8), (3.6, 8.9), (2.4, 10.6), (-2.4, 10.6), (-3.6, 8.9)], 3.2, (0, 0, 6.8), bevel=0.2)
        for s in SIDES:
            pipework(p, [(s * 2.2, 3.0, 10.4), (s * 2.2, 3.0, 9.4), (s * 2.2, 8.6, 9.4), (s * 2.2, 8.6, 8.2)], 0.75, 10)
            band(p.paint, 0.95, 0.5, (s * 2.2, 6.6, 9.4), segs=10)
            p.dark.ring(0.6, 1.3, 0.6, (s * 2.2, 3.0, 10.65), segs=12)
            p.dark.box((1.4, 1.4, 0.4), (s * 2.2, 8.6, 8.5)); p.dark.box((0.8, 1.6, 1.0), (s * 2.2, 1.5, 9.4))
        with placed((0, 0.8, 8.45)): door(p, 1.4, 2.6)
        with placed((0, 4.1, 8.4)): ladder(p, 7.4, 0.9, 0.5, 0.75)
    for yaw in (0, 180):                                                                # a deck over each way in
        with placed((0, 0, 0), yaw):
            p.dark.box((6.8, 0.4, 4.6), (0, 11.35, 8.1))
            railing(p, [(-3.3, 11.7, 10.45), (3.3, 11.7, 10.45)], 1.1, 1.7)
            for s in SIDES: p.steel.cyl(0.6, 0.7, (s * 1.7, 11.8, 7.6), 'Y', 8)
    # the roof, and its hatch, drawn a little open
    p.frame.lathe([(0, 11.2), (5.9, 11.2), (5.9, 12.6), (4.8, 13.3), (0, 13.3)], axis='Y', segs=16)
    p.dark.ring(3.0, 4.0, 1.0, (0, 13.6, 0), 'Y', 16)
    p.lit.cyl(3.05, 0.4, (0, 13.5, 0), 'Y', 16)
    for s in SIDES:
        half = [(s * 0.35, -2.75), (s * 1.9, -2.75), (s * 3.2, -1.4), (s * 3.2, 1.4), (s * 1.9, 2.75), (s * 0.35, 2.75)]
        p.steel.prism(half, 0.5, (0, 14.3, 0), 'Y', 0.1)
        p.dark.box((1.3, 0.4, 3.0), (s * 1.9, 14.6, 0), 0.08)
        p.piece("Yellow", "yellow").box((0.3, 0.3, 5.0), (s * 0.62, 14.55, 0))
vault()

# ------------------------------------------------------------------ The refinery: rock and ice in, metals and gases out
def tower(p, x, hx, hz, top, levels, leg, brace=True):
    """An open tower of four legs and rings of beams."""
    for sx in SIDES:
        for sz in SIDES: p.frame.box((leg, top - 0.5, leg), (x + sx * hx, (top + 0.5) / 2, sz * hz), 0.09)
    for h in levels:
        for s in SIDES:
            p.frame.box((hx * 2, leg * 0.8, leg * 0.7), (x, h, s * hz), 0.07); p.frame.box((leg * 0.7, leg * 0.8, hz * 2), (x + s * hx, h, 0), 0.07)

def refinery():
    p = Site("Refinery", 10, 3, 14.6, tint=(0.46, 0.40, 0.37), paint=(0.85, 0.36, 0.10), glow=(1, 0.48, 0.12))
    plinth(p, 20, 6, 0.6, 1.0)
    # the still
    x = -7
    tower(p, x, 2.2, 2.2, 9.6, (4.8, 9.2), 0.6)
    p.steel.lathe([(0, 1.0), (1.6, 1.0), (1.6, 6.4), (1.2, 7.4), (1.2, 12.9), (0.75, 13.5), (0, 13.5)], (x, 0, 0), 'Y', 16)
    p.dark.cyl(1.9, 0.9, (x, 0.9, 0), 'Y', 16)
    p.frame.box((0.6, 0.48, 4.4), (x, 4.8, 0)); p.frame.box((4.4, 0.5, 0.6), (x, 9.2, 0))
    for h, r in ((2.4, 1.6), (5.9, 1.6), (10.7, 1.2), (12.6, 1.2)): band(p.dark, r + 0.2, 0.45, (x, h, 0))
    band(p.paint, 1.4, 0.7, (x, 11.8, 0))
    p.dark.ring(1.2, 2.3, 0.22, (x, 9.75, 0), 'Y', 8)
    with placed((x, 9.8, 0), 22.5): railing(p, [compass(45 * k, 2.2) for k in range(8)], 1.1, 2.0, True)
    for h in (3.7, 6.0, 8.2): pipework(p, [(x - 1.0, h, 0), (x - 2.55, h, 0), (x - 2.55, 0.8, 0)] if h > 8 else [(x - 1.0, h, 0), (x - 2.5, h, 0)], 0.25, 8)
    # crusher and furnace
    x = 0
    tower(p, x, 2.3, 2.3, 10.4, (7.6, 10.1), 0.9)
    with placed((x, 0, 0), 45):
        p.frame.lathe([(1.6, 10.2), (3.7, 12.6), (3.7, 13.4), (3.35, 13.4), (3.35, 12.7), (1.3, 10.4)], axis='Y', segs=4)
        p.paint.lathe([(3.5, 12.75), (3.9, 12.75), (3.9, 13.15), (3.5, 13.15)], axis='Y', segs=4)
    for q in ((-0.9, 12.5, 0.6, 1.0), (0.9, 12.6, -0.4, 1.05), (0.1, 12.4, -1.2, 0.8), (0.2, 12.9, 0.9, 0.8), (-1.3, 12.6, -0.9, 0.7)): p.dark.ball(q[3], q[:3], 6, (1.1, 0.8, 0.95))
    for s in SIDES:
        p.steel.cyl(0.4, 4.4, (0, 8.9, s * 0.8), 'X', 8)
        for k in range(3): gear(p.steel, 0.68, 0.55, 6, ((k - 1) * 1.15 + s * 0.28, 8.9, s * 0.8), 0.42)
    p.dark.lathe([(0, 6.7), (1.9, 6.7), (1.9, 7.2), (1.3, 8.2), (0, 8.2)], axis='Y', segs=14)
    p.lit.cyl(1.5, 3.2, (0, 5.2, 0), 'Y', 14)
    p.dark.lathe([(0, 1.6), (1.1, 1.6), (1.9, 2.8), (1.9, 3.8), (0, 3.8)], axis='Y', segs=14)
    for h in (4.35, 5.25, 6.15): p.copper.ring(1.72, 2.08, 0.42, (0, h, 0), 'Y', 14)
    for a in around(8, PI / 8): p.steel.rod((math.cos(a) * 1.65, 3.6, math.sin(a) * 1.65), (math.cos(a) * 1.65, 6.9, math.sin(a) * 1.65), 0.13, 5)
    for s in SIDES:
        p.dark.box((1.2, 0.35, 1.5), (0, 1.9, s * 1.7), 0.06, turn('X', s * 25)); p.lit.box((0.6, 0.2, 1.4), (0, 2.1, s * 1.75), rot=turn('X', s * 25))
        p.frame.box((2.4, 0.7, 1.0), (0, 0.9, s * 2.35), 0.08)
        for k in (-0.7, 0, 0.7): p.steel.box((0.5, 0.3, 0.7), (k, 1.35, s * 2.35), 0.05)
    # the cell and its two gas columns
    x = 7
    tower(p, x, 2.35, 2.2, 7.6, (7.2,), 0.6)
    for s in SIDES:
        c = x + s * 1.55
        p.steel.lathe([(0, 4.6), (0.9, 4.8), (1.2, 5.3), (1.2, 11.2), (0.8, 11.9), (0, 12.1)], (c, 0, 0), 'Y', 14)
        for h in (5.6, 8.4): band(p.dark, 1.38, 0.5, (c, h, 0), segs=14)
        band(p.paint, 1.38, 0.9 if s > 0 else 0.4, (c, 10.5, 0), segs=14)
        p.frame.box((0.7, 0.5, 4.4), (c, 6.1 + 1.1, 0))
        for z in SIDES: p.dark.box((0.7, 1.3, 0.4), (c, 9.4, z * 1.15)); p.lit.box((0.34, 0.9, 0.3), (c, 9.4, z * 1.34))
        pipework(p, [(x + s * 0.5, 3.4, 0), (x + s * 0.5, 4.0, 0), (c, 4.9, 0)], 0.35, 8)
        pipework(p, [(c, 11.9, 0), (c, 13.95, 0), (c, 13.95, -1.9)], 0.3, 8)
    p.dark.box((3.6, 0.4, 3.2), (x, 0.9, 0), 0.06)
    for k in range(7): (p.copper if k % 2 else p.dark).box((0.3, 2.2, 2.6), (x - 1.35 + k * 0.45, 2.2, 0), 0.04)
    p.steel.box((3.4, 0.3, 0.4), (x, 3.4, 0.9), 0.05); p.steel.box((3.4, 0.3, 0.4), (x, 3.4, -0.9), 0.05)
    # what joins them: the main across the top, catwalks with rails
    pipework(p, [(-7, 13.45, 0), (-7, 13.95, 0), (-7, 13.95, -1.9), (9.3, 13.95, -1.9)], 0.42, 10)
    for s in SIDES: p.frame.box((0.5, 0.9, 0.9), (s * 1.5, 13.6, -2.3), 0.06)
    for a, b in ((-4.9, -2.2), (2.2, 4.8)):
        p.dark.box((b - a, 0.24, 1.5), ((a + b) / 2, 7.7, 0), 0.04)
        for s in SIDES: railing(p, [(a, 7.8, s * 0.65), (b, 7.8, s * 0.65)], 1.1, 1.4)
    with placed((-7, 0.6, 2.5)): ladder(p, 9.4, 0.8, 0.35)
refinery()

finish("site_survey")
