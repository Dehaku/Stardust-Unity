"""
Stardust: the tools parts, in the open-works industrial style (PARTSTYLE.md; the kit is part_kit.py). Run headless:
  blender -b --factory-startup --python Blender/parts_tools.py -- <out.fbx or -> [preview folder] [Part,Part: only these]
"""
import os, sys
sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from part_kit import *

# ------------------------------------------------------------------ shapes this family needs on top of the kit
CORNERS = around(4, PI / 4)
SIDES = around(4)

def turn(angle): return Matrix.Rotation(angle, 3, 'Z')

def arm(b, angle, outline, width, bevel=0.012, shift=0.0):
    """A flat outline of (radius, z) points given a width, standing at an angle round the facing axis; shift moves it sideways."""
    out, side = polar(angle, 1), polar(angle + PI / 2, 1)
    def fn(bm):
        f = bm.faces.new([bm.verts.new(out * r + Vector((0, 0, z)) + side * (shift - width / 2)) for r, z in outline])
        made = bmesh.ops.extrude_face_region(bm, geom=[f])
        bmesh.ops.translate(bm, vec=side * width, verts=[v for v in made['geom'] if isinstance(v, bmesh.types.BMVert)])
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        if bevel > 0: bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=1, affect='EDGES', profile=0.5)
    b.add(fn)

def bar(b, start, end, wide, high, bevel=0.012, up=(0, 1, 0)):
    """A square beam from start to end: high along up, wide across it."""
    start, end = V(start), V(end)
    z = (end - start).normalized(); x = V(up).cross(z).normalized(); y = z.cross(x)
    b.box((wide, high, (end - start).length), (start + end) / 2, bevel, Matrix((x, y, z)).transposed())

def holed(b, outline, hole, depth, at=(0, 0, 0), bevel=0.02, segs=24, axis='Z'):
    """A plate of any convex outline (x, y) with a round hole through it, its outer edges chamfered."""
    corners = [Vector((x, y)) for x, y in outline]
    def edge(a):                                             # how far out the outline is at this angle
        d = Vector((math.cos(a), math.sin(a))); best = 9.0
        for p, q in zip(corners, corners[1:] + corners[:1]):
            e = q - p; det = d.x * -e.y + d.y * e.x
            if abs(det) < 1e-9: continue
            t = (p.x * -e.y + p.y * e.x) / det; s = (d.x * p.y - d.y * p.x) / det
            if t > 0 and -1e-6 <= s <= 1 + 1e-6: best = min(best, t)
        return best
    own = [math.atan2(c.y, c.x) % (2 * PI) for c in corners]
    angles = sorted(own + [a for a in around(segs) if all(abs(a - o) > 0.06 for o in own)])
    h = depth / 2
    def fn(bm):
        loops = []
        for place in ('hole-', 'out-', 'side-', 'side+', 'out+', 'hole+'):
            z = -h if place in ('hole-', 'out-') else h if place in ('hole+', 'out+') else -h + bevel if place == 'side-' else h - bevel
            loops.append([bm.verts.new(polar(a, hole if 'hole' in place else edge(a) - (bevel if 'out' in place else 0), z)) for a in angles])
        for k in range(6):
            p, q = loops[k], loops[(k + 1) % 6]
            for i in range(len(angles)):
                j = (i + 1) % len(angles)
                bm.faces.new((p[i], p[j], q[j], q[i]))
    turned = {'Z': Matrix.Identity(4), 'X': Matrix.Rotation(PI / 2, 4, 'Y'), 'Y': Matrix.Rotation(-PI / 2, 4, 'X')}[axis]
    b.add(fn, Matrix.Translation(V(at)) @ turned)

def cut_square(half, cut):
    """A square with its corners cut off, for holed and prism."""
    c = half - cut
    return [(half, -c), (half, c), (c, half), (-c, half), (-half, c), (-half, -c), (-c, -half), (c, -half)]

def sweep(b, path, section):
    """A closed outline carried along a path. path: (origin, across, up) for each step; section: (across, up) points."""
    def fn(bm):
        loops = [[bm.verts.new(o + x * a + y * c) for a, c in section] for o, x, y in path]
        n = len(section)
        for p, q in zip(loops, loops[1:]):
            for i in range(n): bm.faces.new((p[i], p[(i + 1) % n], q[(i + 1) % n], q[i]))
        bm.faces.new(loops[0]); bm.faces.new(loops[-1])
    b.add(fn)

def helix(b, turns, start, end, radius, section, first=0.0, steps=14, axis='Z', at=(0, 0, 0)):
    """An outline of (outward, along) points wound round an axis from start to end; radius is a number or a function of the place along."""
    n = max(2, int(turns * steps)); path = []
    m = {'Z': Matrix.Identity(3), 'X': Matrix.Rotation(PI / 2, 3, 'Y'), 'Y': Matrix.Rotation(-PI / 2, 3, 'X')}[axis]
    for i in range(n + 1):
        t = i / n; a = first + 2 * PI * turns * t; z = start + (end - start) * t
        r = radius(z) if callable(radius) else radius
        path.append((V(at) + m @ polar(a, r, z), m @ polar(a, 1), m @ Vector((0, 0, 1))))
    sweep(b, path, section)

def round_section(r, sides=5): return [(math.cos(a) * r, math.sin(a) * r) for a in around(sides, PI / sides)]

def inlet(p, at=(0, 0, -0.485), r=0.13):
    """The power inlet on a back plate: a dark collar round a copper contact."""
    x, y, z = at
    p.dark.ring(r * 0.55, r, 0.026, at=at, segs=16, bevel=0.008)
    p.copper.cyl(r * 0.58, 0.02, at=at, segs=12)

# ------------------------------------------------------------------ Drill: a fat spiral-bladed bit in the throat of a four-armed thrust frame
def drill():
    p = Part("Drill", tint=(0.40, 0.36, 0.27), paint=(0.88, 0.52, 0.05), glow=(1.0, 0.50, 0.10), reach=(0, 0, 0, 0.1))
    p.frame.prism(cut_square(0.49, 0.10), 0.10, at=(0, 0, -0.43), bevel=0.025)         # the back plate
    p.dark.prism(cut_square(0.36, 0.08), 0.016, at=(0, 0, -0.482))
    for a in CORNERS:                                                                  # arms from its corners in to the collar
        arm(p.frame, a, [(0.47, -0.40), (0.60, -0.40), (0.60, -0.10), (0.49, 0.10), (0.41, 0.13), (0.38, 0.05), (0.48, -0.12)], 0.15, 0.022)
        arm(p.paint, a, [(0.585, -0.32), (0.612, -0.32), (0.612, -0.095), (0.525, 0.06), (0.495, 0.06), (0.585, -0.11)], 0.09, 0)
        arm(p.frame, a, [(0.26, -0.15), (0.52, -0.15), (0.52, -0.07), (0.26, -0.07)], 0.09, 0)           # the bearing's spokes
        p.steel.bolts([polar(a, 0.53, -0.375)], 0.035, 0.03)
    p.frame.ring(0.35, 0.445, 0.09, at=(0, 0, 0.09), segs=24, bevel=0.02)              # the collar the bit stands out of
    p.dark.ring(0.335, 0.41, 0.03, at=(0, 0, 0.138), segs=24)
    p.glow.ring(0.345, 0.385, 0.024, at=(0, 0, 0.16), segs=24)

    p.dark.cyl(0.25, 0.05, at=(0, 0, -0.355), segs=20)                                 # the motor: windings between two end bells
    p.dark.cyl(0.17, 0.24, at=(0, 0, -0.24), segs=12)
    for a in around(8): p.copper.box((0.10, 0.115, 0.18), at=polar(a, 0.19, -0.24), bevel=0.018, rot=turn(a))
    p.frame.ring(0.10, 0.29, 0.06, at=(0, 0, -0.11), segs=20, bevel=0.015)
    for a in SIDES:                                                                    # thrust rams, plate to collar
        p.dark.rod(polar(a, 0.40, -0.39), polar(a, 0.40, -0.12), 0.052, 8)
        p.steel.rod(polar(a, 0.40, -0.14), polar(a, 0.40, 0.08), 0.03, 8)
        p.steel.cyl(0.062, 0.035, at=polar(a, 0.40, -0.12), segs=8)

    steel, dark = p.piece("BitSteel", "steel", pivot=(0, 0, 0.26)), p.piece("BitDark", "dark", pivot=(0, 0, 0.26))
    shape = [(0.300, 0.02), (0.312, 0.15), (0.275, 0.25), (0.215, 0.36), (0.145, 0.46), (0.070, 0.545), (0.0, 0.595)]      # the cone: (radius, z)
    steel.lathe([(0, -0.02), (0.27, -0.02)] + shape, segs=22)
    steel.cyl(0.285, 0.05, at=(0, 0, -0.045), segs=20)                                 # the drive gear behind it
    for a in around(12): steel.box((0.05, 0.05, 0.05), at=polar(a, 0.295, -0.045), rot=turn(a))
    def place(t):                                                                      # a point on the cone's side (t 0 to 1, foot to tip): radius, z
        k = min(int(t * 5), 4); (r0, z0), (r1, z1) = shape[k + 1], shape[min(6, k + 2)]
        return r0 + (r1 - r0) * (t * 5 - k), z0 + (z1 - z0) * (t * 5 - k)
    for flute, last in ((0, 0.86), (1, 0.70)):                                         # two cutting flutes winding in to the tip; one stops short, so the turning shows
        points = []
        for i in range(27):
            r_, z_ = place(last * i / 26); points.append(polar(flute * PI + 9.0 * last * i / 26, r_, z_))
        path = []
        for i, o in enumerate(points):
            along = (points[min(i + 1, 26)] - points[max(i - 1, 0)]).normalized()
            out = Vector((o.x, o.y, 0)).normalized() * 0.8 + Vector((0, 0, 0.6)); out = (out - along * out.dot(along)).normalized()
            path.append((o, out, along.cross(out) * (1.0 - 0.45 * i / 26)))
        sweep(dark, path, [(-0.03, -0.046), (0.026, -0.026), (0.026, 0.026), (-0.03, 0.046)])
        for i in range(2, 26, 4):                                                      # hard teeth along them
            o, out, side = path[i]
            steel.rod(o + out * 0.01, o + out * 0.045, 0.020, 5, radius2=0.010)
    inlet(p)
    for s in (-1, 1): p.steel.louvres((0, s * 0.235, -0.494), (0.36, 0, 0), (0, 1, 0), 3, 0.05, 0.022, 0.01)
drill()

# ------------------------------------------------------------------ Laser cutter: four glowing tubes in copper coils, their light joined in one great lens
def laser_cutter():
    p = Part("LaserCutter", tint=(0.42, 0.31, 0.34), paint=(0.72, 0.07, 0.15), glow=(1.0, 0.08, 0.14))
    lit = p.piece("Lit", "glow")
    p.frame.prism(cut_square(0.49, 0.06), 0.11, at=(0, 0, -0.425), bevel=0.025)         # the back plate
    p.dark.prism(cut_square(0.35, 0.05), 0.016, at=(0, 0, -0.482))
    for a in CORNERS:
        lit.rod(polar(a, 0.535, -0.33), polar(a, 0.535, 0.14), 0.062, 8)              # a resonator tube, its coil and its two mirrors
        helix(p.copper, 3.5, -0.27, 0.09, 0.09, [(0.022, 0), (0, 0.026), (-0.022, 0), (0, -0.026)], steps=8, at=polar(a, 0.535, 0))
        p.dark.rod(polar(a, 0.535, -0.38), polar(a, 0.535, -0.30), 0.105, 10)
        p.steel.rod(polar(a, 0.535, 0.10), polar(a, 0.535, 0.14), 0.098, 10)
        arm(p.frame, a, [(0.30, 0.13), (0.63, 0.13), (0.63, 0.20), (0.55, 0.28), (0.38, 0.28), (0.30, 0.34)], 0.16, 0.02)   # the mirror block turns the light in to the lens
        arm(p.paint, a, [(0.45, 0.27), (0.553, 0.27), (0.636, 0.195), (0.65, 0.21), (0.563, 0.292), (0.45, 0.292)], 0.09, 0)
    p.dark.cyl(0.22, 0.56, at=(0, 0, -0.12), segs=16)                                  # the cooled core, with a bank of fins on each side
    for a in SIDES:
        side = polar(a + PI / 2, 1)
        for k in range(5): p.steel.box((0.24, 0.026, 0.38), at=polar(a, 0.33, -0.15) + side * ((k - 2) * 0.072), rot=turn(a))
        for z in (-0.25, -0.05): p.copper.rod(polar(a, 0.40, z) - side * 0.17, polar(a, 0.40, z) + side * 0.17, 0.022, 6)
    # the lens: a stepped barrel, a knurled focus ring, a dark throat and the glass
    p.frame.lathe([(0.20, 0.10), (0.33, 0.10), (0.38, 0.15), (0.38, 0.34), (0.20, 0.34)], segs=24)
    for a in around(10, PI / 10): p.dark.box((0.05, 0.10, 0.09), at=polar(a, 0.38, 0.29), bevel=0.012, rot=turn(a))
    p.dark.lathe([(0.20, 0.32), (0.36, 0.32), (0.36, 0.44), (0.32, 0.48), (0.29, 0.48), (0.20, 0.39)], segs=24)
    p.steel.ring(0.17, 0.225, 0.07, at=(0, 0, 0.41), segs=24, bevel=0.012)
    p.dark.cyl(0.18, 0.05, at=(0, 0, 0.385), segs=16)
    lit.dome(0.168, 0.08, at=(0, 0, 0.41), segs=20, rings=3)
    inlet(p)
    for s in (-1, 1): p.steel.louvres((0, s * 0.235, -0.494), (0.44, 0, 0), (0, 1, 0), 3, 0.05, 0.022, 0.01)
laser_cutter()

# ------------------------------------------------------------------ Ooze beam: three glands feed a caged bulb of goo that sprays out of its lip
def ooze_beam():
    p = Part("OozeBeam", tint=(0.33, 0.40, 0.33), paint=(0.22, 0.62, 0.12), glow=(0.35, 1.0, 0.15), reach=(0, 0, 0, 0.1))
    lit = p.piece("Lit", "glow")
    p.frame.prism(cut_square(0.49, 0.16), 0.10, at=(0, 0, -0.43), bevel=0.025)          # the back plate
    p.dark.prism(cut_square(0.35, 0.11), 0.016, at=(0, 0, -0.482))
    lit.ball(0.245, (0, 0, 0.24), segs=16, squash=(1, 1, 1.05))                         # the goo bulb
    p.dark.lathe([(0, -0.12), (0.15, -0.12), (0.19, -0.06), (0.27, 0.03), (0.27, 0.09), (0.22, 0.11), (0, 0.02)], segs=20)       # the cup it sits in
    p.steel.ring(0.24, 0.29, 0.04, at=(0, 0, 0.06), segs=20, bevel=0.01)
    p.dark.lathe([(0.10, 0.44), (0.17, 0.43), (0.20, 0.52), (0.20, 0.57), (0.17, 0.60), (0.13, 0.60), (0.10, 0.52)], segs=18)     # the lip it sprays from
    p.steel.ring(0.165, 0.215, 0.035, at=(0, 0, 0.545), segs=18, bevel=0.008)
    for a in around(5, PI / 2):                                                        # the cage: claws from the cup round to the lip
        arm(p.frame, a, [(0.24, 0.00), (0.33, 0.04), (0.375, 0.18), (0.355, 0.33), (0.27, 0.46), (0.21, 0.51), (0.18, 0.45), (0.245, 0.39), (0.30, 0.29), (0.31, 0.18), (0.27, 0.09), (0.23, 0.06)], 0.085, 0.013)
        arm(p.paint, a, [(0.368, 0.12), (0.386, 0.18), (0.368, 0.325), (0.345, 0.36), (0.33, 0.35), (0.355, 0.18)], 0.05, 0)
    lit.dome(0.125, 0.07, at=(0, 0, 0.50), segs=14, rings=3)                           # goo swelling in the lip, and a drip off it
    lit.ball(0.034, (0, -0.205, 0.575), segs=8, squash=(1, 1.3, 0.7))
    for a in around(3, PI / 2):                                                        # the glands: hooped bladders with a sight glass, each with a fat hose to the cup
        c, out, side = polar(a, 0.33, -0.23), polar(a, 1), polar(a + PI / 2, 1)
        p.dark.lathe([(0, -0.16), (0.09, -0.15), (0.14, -0.08), (0.14, 0.04), (0.09, 0.11), (0, 0.12)], at=c, segs=12)
        p.steel.ring(0.12, 0.152, 0.035, at=c + Vector((0, 0, 0.035)), segs=12)
        lit.box((0.03, 0.09, 0.055), at=c + out * 0.133 + Vector((0, 0, -0.02)), rot=turn(a))
        p.steel.cyl(0.055, 0.04, at=c + Vector((0, 0, 0.125)), segs=10)
        p.dark.pipe([c + Vector((0, 0, 0.12)), c + out * 0.03 + Vector((0, 0, 0.20)), polar(a, 0.26, 0.03)], 0.042, 8)
        b = a + PI / 3                                                                 # and the braces between them
        arm(p.frame, b, [(0.30, -0.40), (0.485, -0.40), (0.485, -0.30), (0.27, 0.03), (0.20, 0.03), (0.16, -0.08)], 0.10, 0.015)
        arm(p.paint, b, [(0.493, -0.375), (0.493, -0.293), (0.385, -0.13), (0.365, -0.145), (0.475, -0.31)], 0.06, 0)
    p.steel.cyl(0.10, 0.30, at=(0, 0, -0.25), segs=12)                                 # the pump between them
    p.copper.ring(0.09, 0.15, 0.09, at=(0, 0, -0.30), segs=12, bevel=0.015)
    inlet(p)
    for s in (-1, 1): p.steel.louvres((0, s * 0.225, -0.494), (0.32, 0, 0), (0, 1, 0), 3, 0.05, 0.022, 0.01)
ooze_beam()

# ------------------------------------------------------------------ Mass cannon: a coil gun: a heavy barrel sliding in an open cradle between its capacitors
def mass_cannon():
    p = Part("MassCannon", tint=(0.36, 0.37, 0.39), paint=(0.90, 0.40, 0.08), glow=(1.0, 0.50, 0.12), reach=(0, 0, 0, 0.57))
    # what slides back 0.3 at the shot: nothing that stands still may be in its way behind it
    steel, dark, frame = (p.piece("Barrel" + n, n.lower(), pivot=(0, 0, 0)) for n in ("Steel", "Dark", "Frame"))
    steel.lathe([(0.13, -0.04), (0.20, -0.04), (0.20, 1.0), (0.13, 1.0)], segs=16)
    dark.lathe([(0, 0.93), (0.145, 0.93), (0.145, 0.90), (0, 0.90)], segs=16)           # the bore's dark bottom
    for i, z in enumerate((0.25, 0.45, 0.65, 0.85)):                                   # the coils: dark ones that stay, lit ones over them that come on in turn
        dark.ring(0.195, 0.225, 0.05, at=(0, 0, z), segs=16)
        p.piece(f"Ring{i}", "glow", pivot=(0, 0, z)).ring(0.19, 0.25, 0.07, at=(0, 0, z), segs=16)
    frame.lathe([(0.12, 0.94), (0.23, 0.94), (0.26, 0.97), (0.26, 1.04), (0.23, 1.07), (0.15, 1.07), (0.12, 1.02)], segs=18)     # the muzzle brake
    for a in CORNERS: dark.box((0.10, 0.09, 0.07), at=polar(a, 0.225, 1.005), rot=turn(a))
    for a in CORNERS: frame.box((0.07, 0.06, 0.72), at=polar(a, 0.222, 0.56), rot=turn(a))        # rails that tie the coils together
    frame.ring(0.12, 0.26, 0.10, at=(0, 0, -0.05), segs=18, bevel=0.02)                # the breech ring

    for s in (-1, 1):                                                                  # recoil rods, from the breech ring into the still cylinders on the yoke
        frame.box((0.10, 0.17, 0.08), at=(0, s * 0.315, -0.05))
        steel.rod((0, s * 0.355, -0.08), (0, s * 0.355, 0.30), 0.028, 8)

    # the cradle, open above and in front: a back plate, four beams and the yoke the barrel slides through
    p.frame.prism(cut_square(0.49, 0.06), 0.08, at=(0, 0, -0.442), bevel=0.02)
    p.dark.prism(cut_square(0.36, 0.05), 0.016, at=(0, 0, -0.482))
    p.frame.ring(0.268, 0.375, 0.15, at=(0, 0, 0.13), segs=18, bevel=0.025)
    p.dark.ring(0.276, 0.335, 0.03, at=(0, 0, 0.21), segs=18)
    for a in CORNERS:
        x, y = (0.415 if math.cos(a) > 0 else -0.415), (0.415 if math.sin(a) > 0 else -0.415)
        p.frame.box((0.14, 0.14, 0.60), at=(x, y, -0.11), bevel=0.022)
        arm(p.frame, a, [(0.34, 0.07), (0.56, 0.02), (0.56, 0.17), (0.34, 0.19)], 0.15, 0.015)
        p.paint.box((0.152, 0.152, 0.12), at=(x, y, 0.07), bevel=0)
        p.steel.bolts([(x, y, 0.195)], 0.04, 0.03)
    for s in (-1, 1):
        p.dark.rod((0, s * 0.355, 0.05), (0, s * 0.355, 0.36), 0.062, 8)              # a recoil cylinder
        p.steel.rod((0, s * 0.355, 0.35), (0, s * 0.355, 0.385), 0.07, 6)
        for k in range(3):                                                             # capacitors down each side, on a bus bar
            z = -0.31 + k * 0.145
            p.dark.cyl(0.066, 0.30, at=(s * 0.40, -0.12, z), axis='Y', segs=8)
            p.copper.cyl(0.04, 0.05, at=(s * 0.40, 0.05, z), axis='Y', segs=6)
            p.steel.cyl(0.07, 0.03, at=(s * 0.40, 0.02, z), axis='Y', segs=8)
        p.copper.box((0.05, 0.035, 0.42), at=(s * 0.40, 0.085, -0.17))
        p.copper.pipe([(s * 0.40, 0.085, 0.02), (s * 0.36, 0.02, 0.05), (s * 0.31, 0.02, 0.09)], 0.03, 5)
        p.dark.box((0.10, 0.13, 0.30), at=(s * 0.425, 0.20, -0.26), bevel=0.015)       # the vent
        for y in (0.165, 0.20, 0.235): p.steel.box((0.02, 0.014, 0.22), at=(s * 0.478, y, -0.28))
    inlet(p)
    for s in (-1, 1): p.steel.louvres((s * 0.235, 0, -0.494), (0, 0.44, 0), (1, 0, 0), 3, 0.05, 0.022, 0.01)
mass_cannon()

# ------------------------------------------------------------------ Charge launcher: a fat mortar on trunnions, fed from a revolver drum of charges
def charge_launcher():
    p = Part("ChargeLauncher", tint=(0.38, 0.36, 0.33), paint=(0.90, 0.36, 0.04), glow=(1.0, 0.10, 0.05), reach=(0, 0, 0, 0.24))
    p.frame.prism(cut_square(0.49, 0.08), 0.10, at=(0, 0, -0.43), bevel=0.025)          # the back plate
    p.dark.prism(cut_square(0.36, 0.06), 0.016, at=(0, 0, -0.482))
    # the drum: six charges between two plates, on a hub
    p.dark.cyl(0.15, 0.42, at=(0, 0, -0.19), segs=12)
    for z in (-0.335, -0.015):
        p.dark.ring(0.10, 0.40, 0.05, at=(0, 0, z), segs=20)
        for a in around(6): p.steel.box((0.07, 0.10, 0.036), at=polar(a, 0.41, z), rot=turn(a))       # its ratchet teeth
    for a in around(6, PI / 6):
        p.paint.lathe([(0, -0.31), (0.12, -0.31), (0.14, -0.29), (0.14, -0.06), (0.12, -0.04), (0, -0.04)], at=polar(a, 0.315), segs=9)
        p.dark.ring(0.12, 0.148, 0.05, at=polar(a, 0.315, -0.175), segs=9)
    # the mortar: a thick tube, hooped, open at the front
    p.frame.lathe([(0.20, 0.02), (0.27, 0.02), (0.29, 0.06), (0.29, 0.20), (0.255, 0.24), (0.255, 0.44), (0.29, 0.48), (0.29, 0.56), (0.265, 0.585), (0.215, 0.585), (0.20, 0.55)], segs=24)
    p.dark.cyl(0.21, 0.05, at=(0, 0, 0.36), segs=16)
    p.steel.ring(0.24, 0.28, 0.05, at=(0, 0, 0.30), segs=24)
    p.steel.ring(0.24, 0.28, 0.05, at=(0, 0, 0.40), segs=24)
    p.paint.ring(0.27, 0.30, 0.035, at=(0, 0, 0.52), segs=24)
    for s in (-1, 1):                                                                  # its carriage: a braced cheek each side, a trunnion through it
        for t in (-1, 1):
            bar(p.frame, (s * 0.425, t * 0.40, -0.40), (s * 0.425, t * 0.05, 0.16), 0.11, 0.12, 0.018)
        p.frame.cyl(0.14, 0.12, at=(s * 0.425, 0, 0.14), axis='X', segs=12)
        p.steel.rod((s * 0.24, 0, 0.14), (s * 0.495, 0, 0.14), 0.075, 12)
        p.dark.cyl(0.04, 0.01, at=(s * 0.495, 0, 0.14), axis='X', segs=6)
        # above and below: the rams that take the kick
        p.dark.rod((0, s * 0.44, -0.40), (0, s * 0.44, 0.02), 0.05, 8)
        p.steel.rod((0, s * 0.44, 0.0), (0, s * 0.36, 0.18), 0.03, 8)
        p.frame.box((0.12, 0.16, 0.09), at=(0, s * 0.33, 0.155), bevel=0.015)
    # the next charge, waiting in the muzzle with its lamp on
    charge = p.piece("Charge", "paint")
    charge.lathe([(0, 0.38), (0.19, 0.38), (0.19, 0.62), (0.15, 0.665), (0, 0.665)], segs=16)
    p.piece("Lit", "glow").dome(0.06, 0.07, at=(0, 0, 0.66), segs=12, rings=3)
    p.dark.ring(0.055, 0.09, 0.03, at=(0, 0, 0.67), segs=12)
    inlet(p)
    for s in (-1, 1): p.steel.louvres((s * 0.235, 0, -0.494), (0, 0.44, 0), (1, 0, 0), 3, 0.05, 0.022, 0.01)
charge_launcher()

# ------------------------------------------------------------------ Towing tether: a great reel of cable, paid out under itself and through a roller muzzle
def towing_tether():
    p = Part("TowingTether", tint=(0.31, 0.38, 0.41), paint=(0.05, 0.60, 0.72), glow=(0.15, 0.90, 1.0), reach=(0, 0, 0, 0.28))
    W = Vector((0, 0.195, -0.09))                                                      # the reel's middle: its underside is level with the barrel
    p.frame.prism(cut_square(0.49, 0.06), 0.09, at=(0, 0, -0.435), bevel=0.022)         # the back plate
    p.dark.prism(cut_square(0.36, 0.05), 0.016, at=(0, 0, -0.482))
    for s in (-1, 1):                                                                  # the side frames: a bearing held up by three struts
        x = s * 0.425
        p.frame.cyl(0.13, 0.11, at=(x, W.y, W.z), axis='X', segs=12)
        bar(p.frame, (x, -0.42, -0.42), (x, -0.42, 0.30), 0.12, 0.12, 0.02)
        bar(p.frame, (x, 0.36, -0.42), (x, W.y, W.z), 0.10, 0.13, 0.018)
        bar(p.frame, (x, W.y, W.z), (x, -0.03, 0.31), 0.10, 0.13, 0.018)
        bar(p.frame, (x, -0.42, 0.25), (x, 0.03, 0.29), 0.115, 0.12, 0.02, up=(0, 0, 1))
        bar(p.frame, (x, W.y, W.z), (x, -0.40, -0.22), 0.08, 0.10, 0, up=(0, 0, 1))
        bar(p.frame, (s * 0.44, -0.01, 0.31), (s * 0.18, -0.01, 0.38), 0.10, 0.12, 0.015)   # an arm in to the barrel
        p.steel.cyl(0.07, 0.03, at=(s * 0.482, W.y, W.z), axis='X', segs=6)
        p.paint.lathe([(0.10, -0.02), (0.27, -0.02), (0.29, 0.0), (0.27, 0.02), (0.10, 0.02)], at=(s * 0.325, W.y, W.z), axis='X', segs=18)    # the reel's flange
        for a in around(4, PI / 4): p.dark.cyl(0.035, 0.05, at=(s * 0.325, W.y + math.cos(a) * 0.20, W.z + math.sin(a) * 0.20), axis='X', segs=6)
    turns = [(r, -0.305 + (k + e) * 0.0871) for k in range(7) for r, e in ((0.165, 0.0), (0.21, 0.5))]
    p.steel.lathe([(0.08, -0.305)] + turns + [(0.165, 0.305), (0.08, 0.305)], at=W, axis='X', segs=14)      # the wound cable
    p.steel.rod((0, 0, -0.10), (0, 0, 0.36), 0.03, 8)                                   # and the end of it, off to the barrel
    p.steel.rod((-0.40, -0.12, 0.17), (0.40, -0.12, 0.17), 0.032, 8)                    # the guide that lays the cable evenly: two rollers on a slide
    p.dark.box((0.24, 0.10, 0.11), at=(0, -0.115, 0.17), bevel=0.018)
    for s in (-1, 1): p.steel.cyl(0.035, 0.15, at=(s * 0.067, -0.01, 0.17), axis='Y', segs=8)
    M = Vector((0, -0.265, -0.20))                                                     # the motor below, geared up to the reel
    for s in (-1, 1): p.dark.cyl(0.125, 0.09, at=M + Vector((s * 0.20, 0, 0)), axis='X', segs=12)
    p.dark.cyl(0.09, 0.40, at=M, axis='X', segs=10)
    for a in around(8): p.copper.box((0.30, 0.055, 0.05), at=M + Vector((0, math.cos(a), math.sin(a))) * 0.095, rot=Matrix.Rotation(a, 3, 'X'))
    for s in (-1, 1): p.frame.box((0.12, 0.20, 0.17), at=(s * 0.20, M.y, -0.32))
    p.steel.cyl(0.17, 0.035, at=M + Vector((-0.27, 0, 0)), axis='X', segs=16)
    for a in around(12): p.steel.box((0.035, 0.045, 0.05), at=M + Vector((-0.27, math.cos(a) * 0.175, math.sin(a) * 0.175)), rot=Matrix.Rotation(a, 3, 'X'))
    # the barrel, and the square muzzle with a roller on each side for the line to run over
    p.frame.lathe([(0.10, 0.30), (0.17, 0.30), (0.20, 0.33), (0.20, 0.46), (0.165, 0.50), (0.165, 0.62), (0.10, 0.62)], segs=18)
    p.paint.ring(0.15, 0.21, 0.05, at=(0, 0, 0.40), segs=20)
    p.steel.ring(0.15, 0.185, 0.04, at=(0, 0, 0.54), segs=20)
    holed(p.dark, cut_square(0.21, 0.05), 0.13, 0.07, at=(0, 0, 0.625), bevel=0.015, segs=16)
    for a in CORNERS: p.frame.box((0.12, 0.09, 0.15), at=polar(a, 0.25, 0.69), bevel=0, rot=turn(a))
    for a in SIDES:
        side = polar(a + PI / 2, 1)
        p.steel.rod(polar(a, 0.19, 0.71) - side * 0.15, polar(a, 0.19, 0.71) + side * 0.15, 0.042, 8)
    p.dark.cyl(0.14, 0.06, at=(0, 0, 0.62), segs=16)
    p.piece("Lit", "glow").ring(0.055, 0.115, 0.05, at=(0, 0, 0.655), segs=16)
    p.steel.lathe([(0, 0.60), (0.06, 0.60), (0.06, 0.70), (0.04, 0.72), (0.04, 0.78), (0, 0.78)], segs=10)      # the cable's end fitting
    inlet(p)
    for s in (-1, 1): p.steel.louvres((0, s * 0.235, -0.494), (0.44, 0, 0), (0, 1, 0), 3, 0.05, 0.022, 0.01)
towing_tether()

# ------------------------------------------------------------------ Sensor array: a petalled dish on its turning yoke, with a mast of instruments round it
def sensor_array():
    p = Part("SensorArray", tint=(0.32, 0.41, 0.38), paint=(0.04, 0.50, 0.38), glow=(0.20, 1.0, 0.70))
    lit = p.piece("Lit", "glow")
    D = Vector((-0.10, -0.10, 0))                                                      # the dish's axis
    p.frame.prism(cut_square(0.49, 0.06), 0.09, at=(0, 0, -0.435), bevel=0.022)         # the back plate
    p.dark.prism(cut_square(0.36, 0.05), 0.016, at=(0, 0, -0.482))
    # the dish: eight petals on ribs, a rim to hold them, and the feed on three legs in front
    bowl = [(0.09, 0.045), (0.20, 0.075), (0.30, 0.135), (0.375, 0.215)]
    for k in range(8):
        a0, a1 = PI / 4 * k + 0.02, PI / 4 * (k + 1) - 0.02
        def petal(bm, a0=a0, a1=a1):
            sheets = [[[bm.verts.new(D + polar(a0 + (a1 - a0) * i / 2, r, z - thick)) for i in range(3)] for r, z in bowl] for thick in (0, 0.022)]
            for sheet in sheets:
                for m in range(3):
                    for i in range(2): bm.faces.new((sheet[m][i], sheet[m][i + 1], sheet[m + 1][i + 1], sheet[m + 1][i]))
            rim = lambda s: [s[0][0], s[0][1], s[0][2], s[1][2], s[2][2], s[3][2], s[3][1], s[3][0], s[2][0], s[1][0]]
            q, r = rim(sheets[0]), rim(sheets[1])
            for i in range(10): bm.faces.new((q[i], q[(i + 1) % 10], r[(i + 1) % 10], r[i]))
        (p.paint if k % 4 == 1 else p.frame).add(petal)
        a = PI / 4 * k                                                                 # a rib behind each gap
        p.steel.rod(D + polar(a, 0.10, 0.0), D + polar(a, 0.365, 0.185), 0.02, 5)
    p.steel.torus(0.375, 0.018, at=D + Vector((0, 0, 0.21)), segs=24, rings=5)
    p.dark.lathe([(0, 0.02), (0.12, 0.02), (0.12, 0.06), (0.09, 0.085), (0, 0.085)], at=D, segs=16)
    for a in around(3, PI / 2): p.steel.rod(D + polar(a, 0.36, 0.21), D + polar(a, 0.05, 0.405), 0.014, 5)
    p.dark.lathe([(0, 0.33), (0.035, 0.33), (0.07, 0.38), (0.07, 0.44), (0, 0.44)], at=D, segs=12)       # the feed looks back into the dish
    p.steel.rod(D + Vector((0, 0, 0.08)), D + Vector((0, 0, 0.34)), 0.018, 6)
    lit.dome(0.05, 0.035, at=D + Vector((0, 0, 0.438)), segs=12, rings=3)
    # its mount: a geared turntable on the plate and a fork to the dish's back
    p.dark.cyl(0.26, 0.06, at=D + Vector((0, 0, -0.37)), segs=20)
    p.steel.cyl(0.22, 0.05, at=D + Vector((0, 0, -0.32)), segs=18)
    for a in around(12): p.steel.box((0.045, 0.05, 0.05), at=D + polar(a, 0.23, -0.32), rot=turn(a))
    for s in (-1, 1):
        bar(p.frame, D + Vector((s * 0.15, 0, -0.32)), D + Vector((s * 0.15, 0, -0.03)), 0.07, 0.16, 0.015)
    p.steel.rod(D + Vector((-0.21, 0, -0.07)), D + Vector((0.21, 0, -0.07)), 0.05, 10)  # the tilt axle, with its motor
    p.copper.rod(D + Vector((-0.10, 0, -0.07)), D + Vector((0.10, 0, -0.07)), 0.085, 12)
    p.dark.box((0.10, 0.10, 0.12), at=D + Vector((0, 0, -0.02)))
    # the mast up the side and the boom over the top
    p.frame.box((0.11, 0.94, 0.11), at=(0.41, 0, -0.12), bevel=0.02)
    for y in (-0.38, 0.30): p.frame.box((0.10, 0.11, 0.26), at=(0.41, y, -0.29), bevel=0.015)
    p.frame.box((0.70, 0.09, 0.09), at=(0.05, 0.40, -0.12), bevel=0.018)
    p.frame.box((0.09, 0.09, 0.26), at=(-0.27, 0.40, -0.29), bevel=0.015)
    p.paint.box((0.12, 0.10, 0.12), at=(0.41, 0.14, -0.12), bevel=0.02)
    p.dark.cyl(0.085, 0.06, at=(-0.27, 0.40, -0.05), segs=12)                          # a scanner drum looking out of the boom's end
    p.dark.cyl(0.075, 0.09, at=(0.41, 0.42, 0.0), axis='Y', segs=12)
    p.steel.rod((0.12, 0.40, -0.10), (0.12, 0.40, 0.42), 0.02, 6)                       # a comb aerial
    for k, w in enumerate((0.30, 0.26, 0.22, 0.18, 0.14)): p.steel.box((w, 0.024, 0.024), at=(0.12, 0.40, -0.01 + k * 0.10))
    p.dark.box((0.15, 0.22, 0.16), at=(0.405, -0.13, 0.0), bevel=0.02)                 # twin cameras
    for y in (-0.18, -0.08):
        p.steel.cyl(0.045, 0.06, at=(0.405, y, 0.10), segs=10)
        p.dark.cyl(0.032, 0.02, at=(0.405, y, 0.125), segs=8)
    for y in (-0.26, 0.10):                                                            # receivers on the plate, cabled to the dish and the mast
        p.dark.box((0.13, 0.28, 0.12), at=(-0.40, y, -0.34), bevel=0.018)
        for k in range(4): p.steel.box((0.10, 0.02, 0.02), at=(-0.40, y - 0.075 + k * 0.05, -0.275))
    p.copper.pipe([(-0.40, 0.22, -0.34), (-0.40, 0.29, -0.34), (-0.20, 0.29, -0.34), (-0.14, 0.17, -0.34)], 0.022, 6)
    p.copper.pipe([(0.14, -0.10, -0.34), (0.26, -0.10, -0.34), (0.26, -0.13, -0.10), (0.36, -0.13, -0.08)], 0.022, 6)
    inlet(p)
    p.steel.louvres((0, 0.235, -0.494), (0.44, 0, 0), (0, 1, 0), 3, 0.05, 0.022, 0.01)
    p.steel.louvres((0, -0.235, -0.494), (0.44, 0, 0), (0, 1, 0), 3, 0.05, 0.022, 0.01)
sensor_array()

# ------------------------------------------------------------------ Mooring clamp: two great hooked jaws, each thrown shut by its own ram
def mooring_clamp():
    p = Part("MooringClamp", tint=(0.42, 0.40, 0.31), paint=(0.92, 0.66, 0.04), glow=(0.75, 0.95, 0.22), reach=(0, 0, 0, 0.4))
    p.frame.prism(cut_square(0.49, 0.08), 0.10, at=(0, 0, -0.43), bevel=0.025)          # the back plate
    p.dark.prism(cut_square(0.36, 0.06), 0.016, at=(0, 0, -0.482))
    for t in (-1, 1):                                                                  # the body: a deck above and below, the jaws hinged between them
        p.frame.prism([(-0.46, -0.39), (0.46, -0.39), (0.46, 0.16), (0.36, 0.27), (0.24, 0.27), (0.13, 0.08), (-0.13, 0.08), (-0.24, 0.27), (-0.36, 0.27), (-0.46, 0.16)],
                      0.10, at=(0, t * 0.36, 0), axis='Y', bevel=0.02)
        p.dark.box((0.44, 0.02, 0.26), at=(0, t * 0.415, -0.20))
        for x in (-0.11, 0, 0.11): p.steel.box((0.05, 0.02, 0.20), at=(x, t * 0.421, -0.20))
    JAW = [(0.26, 0.08), (0.40, 0.08), (0.475, 0.26), (0.49, 0.60), (0.45, 0.77), (0.33, 0.885), (0.20, 0.90), (0.20, 0.79), (0.29, 0.73), (0.345, 0.60), (0.34, 0.38), (0.25, 0.24)]
    for s in (-1, 1):
        hinge = Vector((s * 0.33, 0, 0.16))
        p.steel.cyl(0.055, 0.86, at=hinge, axis='Y', segs=10)                          # the hinge pin
        for t in (-1, 1): p.dark.cyl(0.085, 0.03, at=hinge + Vector((0, t * 0.42, 0)), axis='Y', segs=6)
        for t in (-1, 1): p.frame.prism([(s * x, z) for x, z in JAW], 0.10, at=(0, t * 0.17, 0), axis='Y', bevel=0.016)       # two side plates to a jaw
        for x, z in ((0.415, 0.42), (0.42, 0.66)): p.steel.cyl(0.035, 0.36, at=(s * x, 0, z), axis='Y', segs=8)
        p.paint.prism([(s * x, z) for x, z in ((0.482, 0.62), (0.455, 0.785), (0.335, 0.893), (0.19, 0.898), (0.19, 0.80), (0.295, 0.745), (0.36, 0.62))], 0.20, axis='Y', bevel=0.016)   # the hook
        for y in (-0.12, 0, 0.12): p.steel.rod((s * 0.20, y, 0.85), (s * 0.13, y, 0.80), 0.035, 5, radius2=0.012)
        # the ram: from the back of the body to the middle of the jaw
        a, b = Vector((s * 0.12, 0, -0.34)), Vector((s * 0.415, 0, 0.42)); d = b - a
        p.dark.rod(a, a + d * 0.62, 0.08, 12)
        p.steel.rod(a + d * 0.60, a + d * 0.65, 0.09, 12)
        p.steel.rod(a + d * 0.6, b, 0.042, 8)
        p.steel.cyl(0.065, 0.16, at=b, axis='Y', segs=10)
        p.copper.pipe([a + d * 0.12 + Vector((0, 0.07, 0)), a + d * 0.12 + Vector((0, 0.17, 0)), a + d * 0.55 + Vector((0, 0.17, 0)), a + d * 0.55 + Vector((0, 0.07, 0))], 0.02, 6)
    # the pad a rock is held against, with the guide light in it
    p.frame.box((0.16, 0.30, 0.44), at=(0, 0, -0.18), bevel=0.02)
    p.dark.cyl(0.15, 0.06, at=(0, 0, 0.08), segs=12)
    p.steel.ring(0.06, 0.10, 0.04, at=(0, 0, 0.115), segs=12)
    p.piece("Lit", "glow").dome(0.06, 0.04, at=(0, 0, 0.11), segs=12, rings=3)
    inlet(p)
    for s in (-1, 1): p.steel.louvres((0, s * 0.235, -0.494), (0.44, 0, 0), (0, 1, 0), 3, 0.05, 0.022, 0.01)
mooring_clamp()

# ------------------------------------------------------------------ Docking arm: a latched docking ring held out on six rams, a bellows tunnel through the middle
# Two of them meet face to face at z 0.5: nothing passes that plane, and left and right are the same, so each latch meets the other's keep.
def docking_arm():
    p = Part("DockingArm", tint=(0.35, 0.40, 0.46), paint=(0.10, 0.45, 0.85), glow=(0.40, 0.80, 1.0))
    p.frame.prism(cut_square(0.49, 0.12), 0.10, at=(0, 0, -0.43), bevel=0.025)          # the back plate
    p.dark.prism(cut_square(0.36, 0.08), 0.016, at=(0, 0, -0.482))
    p.dark.lathe([(0, -0.39)] + [(r, -0.38 + (k + e) * 0.085) for k in range(6) for r, e in ((0.17, 0.0), (0.235, 0.5))] + [(0.17, 0.13), (0, 0.13)], segs=16)      # the bellows
    p.steel.ring(0.16, 0.26, 0.05, at=(0, 0, -0.36), segs=16)
    for k, a in enumerate(around(6, PI / 6)):                                          # the rams, leaning in pairs, so the ring can be moved every way
        lean = PI / 9 * (1 if k % 2 == 0 else -1)
        foot, head = polar(a + lean, 0.42, -0.37), polar(a - lean * 0.55, 0.37, 0.13)
        d = head - foot
        p.dark.rod(foot, foot + d * 0.55, 0.048, 8)
        p.steel.rod(foot + d * 0.52, foot + d * 0.60, 0.055, 8)
        p.steel.rod(foot + d * 0.55, head, 0.028, 6)
        p.steel.ball(0.055, foot + Vector((0, 0, 0.0)), segs=8)
    # the head: a heavy ring, the steel mating face, and the hatch of eight petals in it
    p.frame.lathe([(0.30, 0.10), (0.40, 0.10), (0.455, 0.155), (0.455, 0.33), (0.42, 0.365), (0.30, 0.365)], segs=24)
    p.steel.lathe([(0.29, 0.34), (0.385, 0.34), (0.385, 0.47), (0.365, 0.498), (0.315, 0.498), (0.29, 0.47)], segs=24)
    p.dark.cyl(0.31, 0.05, at=(0, 0, 0.33), segs=24)
    for k in range(8):
        a = PI / 4 * k
        out, side = polar(a, 1), polar(a + PI / 2, 1)
        def petal(bm):
            pts = [(0.075, 0.018), (0.275, 0.098), (0.29, 0.0), (0.275, -0.098), (0.075, -0.018)]
            low = [bm.verts.new(out * r + side * w + Vector((0, 0, 0.34))) for r, w in pts]
            top = [bm.verts.new(out * r + side * w + Vector((0, 0, 0.44 - 0.055 * (r - 0.075) / 0.2))) for r, w in pts]
            bm.faces.new(low); bm.faces.new(top)
            for i in range(5): bm.faces.new((low[i], low[(i + 1) % 5], top[(i + 1) % 5], top[i]))
        (p.frame if k % 2 else p.paint).add(petal)
    p.steel.cyl(0.085, 0.09, at=(0, 0, 0.40), segs=8)
    p.piece("Lit", "glow").dome(0.05, 0.03, at=(0, 0, 0.443), segs=12, rings=2)
    for a in CORNERS:                                                                  # latches: a hook in its housing, reaching the mating face
        arm(p.paint, a, [(0.40, 0.12), (0.53, 0.12), (0.53, 0.36), (0.49, 0.42), (0.40, 0.42)], 0.16, 0.018)
        arm(p.steel, a, [(0.40, 0.40), (0.50, 0.40), (0.50, 0.46), (0.47, 0.497), (0.39, 0.497), (0.39, 0.465), (0.42, 0.45)], 0.075, 0.008)
        p.steel.rod(polar(a, 0.485, 0.27) - polar(a + PI / 2, 0.10), polar(a, 0.485, 0.27) + polar(a + PI / 2, 0.10), 0.03, 8)
    for s in (-1, 1):                                                                  # what crosses when docked: power left and right, storage pipes above and below
        p.dark.box((0.09, 0.22, 0.20), at=(s * 0.435, 0, 0.38), bevel=0.015)
        for y in (-0.055, 0.055): p.copper.box((0.045, 0.06, 0.03), at=(s * 0.44, y, 0.483))
        p.steel.rod((0, s * 0.43, 0.30), (0, s * 0.43, 0.493), 0.05, 10)
        p.dark.ring(0.045, 0.065, 0.06, at=(0, s * 0.43, 0.44), segs=10)
        p.dark.cyl(0.03, 0.006, at=(0, s * 0.43, 0.496), segs=8)
        p.copper.pipe([(s * 0.44, 0, 0.29), (s * 0.44, 0, 0.0), (s * 0.40, 0, -0.38)], 0.026, 6)
    inlet(p)
    for s in (-1, 1): p.steel.louvres((0, s * 0.235, -0.494), (0.40, 0, 0), (0, 1, 0), 3, 0.05, 0.022, 0.01)
docking_arm()

# ------------------------------------------------------------------ Grinder: a five metre rock crusher: a steel hopper behind the shredder shafts, narrowing to a hot throat
# The shafts are a model of their own (parts_shredder.py) in front of the open face: their discs reach back to z 2.4, their side plates stand on the front frame.
def grinder():
    p = Part("Grinder", size=(5, 5, 5), tint=(0.36, 0.27, 0.21), paint=(0.72, 0.24, 0.03), glow=(1.0, 0.35, 0.05), budget=12000)
    # the frame: a front ring round the open face, a middle ring, four great beams between them and the back
    for s in (-1, 1):
        p.frame.box((4.98, 0.29, 0.58), at=(0, s * 2.345, 2.175), bevel=0.05)
        p.frame.box((0.276, 4.44, 0.57), at=(s * 2.339, 0, 2.175), bevel=0.05)
        p.frame.box((4.6, 0.36, 0.44), at=(0, s * 2.29, -0.45), bevel=0.05)
        p.frame.box((0.36, 4.4, 0.44), at=(s * 2.29, 0, -0.45), bevel=0.05)
        for t in (-1, 1): p.frame.box((0.60, 0.60, 4.5), at=(s * 2.18, t * 2.18, -0.17), bevel=0.10)
        for t in (-1, 1): bar(p.frame, (s * 2.34, t * 1.95, -0.6), (s * 2.34, t * 0.35, -2.1), 0.24, 0.34, 0.04)      # braces at the back of each side
    for s in (-1, 1):                                                                  # gussets in the corners above and below, bolted
        for t in (-1, 1):
            p.frame.prism([(s * 1.95, 1.95), (s * 0.95, 1.95), (s * 1.95, 0.85)], 0.22, at=(0, t * 2.30, 0), axis='Y', bevel=0.04)
            p.steel.bolts([(s * x, t * 2.42, z) for x, z in ((1.75, 1.75), (1.35, 1.75), (1.75, 1.32))], 0.09, 0.08, 'Y')
    p.frame.box((4.98, 4.98, 0.34), at=(0, 0, -2.30), bevel=0.06)
    # the hopper: four sloping plates from the face in to the throat, lined with wear bars
    back, front = Vector((0.95, 0.70, 0.35)), Vector((1.70, 2.15, 2.00))
    for a in range(4):
        r = Matrix.Rotation(a * PI / 2, 3, 'Z')
        w0, w1, h0, h1 = (back.x, front.x, back.y, front.y) if a % 2 == 0 else (back.y, front.y, back.x, front.x)
        def plate(bm):
            low = [r @ Vector(q) for q in ((-w0, h0, back.z), (w0, h0, back.z), (w1, h1, front.z), (-w1, h1, front.z))]
            v = [bm.verts.new(q) for q in low] + [bm.verts.new(q + r @ Vector((0, 0.10, -0.12))) for q in low]
            for f in ((0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)): bm.faces.new([v[i] for i in f])
        p.dark.add(plate)
        for k in range(5):
            f = (k - 2) / 2.5
            bar(p.steel, r @ Vector((w0 * f, h0 - 0.02, back.z + 0.06)), r @ Vector((w1 * f, h1 - 0.05, front.z - 0.03)), 0.13, 0.10, 0.02, up=r @ Vector((0, 1, 0)))
        for k in range(4):                                                             # stiffeners outside
            f = (k - 1.5) / 2
            bar(p.frame, r @ Vector((w0 * f, h0 + 0.16, back.z - 0.05)), r @ Vector((w1 * f, h1 + 0.06, front.z - 0.18)), 0.12, 0.16, 0, up=r @ Vector((0, 1, 0)))
    for s in (-1, 1):                                                                  # the step at each side, clear of the shafts' discs
        p.dark.box((0.56, 4.3, 0.10), at=(s * 1.96, 0, 1.97), bevel=0.02)
        for y in (-1, 1):
            p.steel.bolts([(s * 1.95, y * q, 2.03) for q in (0.35, 1.75)], 0.09, 0.05)
    # the throat: a hot slot behind a grate, in the head of the furnace
    p.dark.box((2.3, 1.8, 0.24), at=(0, 0, 0.20), bevel=0.04)
    p.glow.box((1.86, 1.36, 0.10), at=(0, 0, 0.36))
    for k in range(4): p.steel.box((0.12, 1.44, 0.16), at=(-0.66 + k * 0.44, 0, 0.44), bevel=0.02)
    p.steel.box((1.94, 0.12, 0.10), at=(0, 0, 0.41), bevel=0.02)
    # the furnace behind it, and the four hooped tanks its melt is piped to
    p.dark.cyl(0.95, 2.1, at=(0, 0, -0.95), segs=16)
    for z in (-0.1, -0.55): p.steel.ring(0.90, 1.08, 0.16, at=(0, 0, z), segs=16, bevel=0.03)
    p.frame.box((1.0, 3.9, 0.40), at=(0, 0, -1.45), bevel=0.05)                         # the bulkhead the tanks are strapped to
    p.frame.box((3.9, 0.7, 0.40), at=(0, 0, -1.45), bevel=0.05)
    for a in CORNERS:
        c = Vector(((1.36 if math.cos(a) > 0 else -1.36), (1.36 if math.sin(a) > 0 else -1.36), 0))
        p.dark.lathe([(0, -2.15), (0.56, -2.15), (0.60, -2.05), (0.60, -1.00), (0.42, -0.78), (0, -0.74)], at=c, segs=14)
        for z in (-1.86, -1.12): p.steel.ring(0.56, 0.665, 0.13, at=c + Vector((0, 0, z)), segs=14)
        p.paint.ring(0.56, 0.635, 0.28, at=c + Vector((0, 0, -1.49)), segs=14)
        p.steel.pipe([c + Vector((0, 0, -0.80)), c + Vector((0, 0, -0.52)), polar(a, 0.90, -0.33)], 0.15, 8)
        p.dark.ring(0.12, 0.24, 0.10, at=c + Vector((0, 0, -0.72)), segs=10)
    # motors: one to each end of each shaft, through a gearbox standing behind the front frame
    for s in (-1, 1):
        for y in (-1, 1):
            p.frame.box((0.62, 1.10, 0.62), at=(s * 2.12, y, 1.58), bevel=0.06)
            p.steel.cyl(0.40, 0.08, at=(s * 2.45, y, 1.58), axis='X', segs=16)
            p.dark.cyl(0.22, 0.06, at=(s * 2.469, y, 1.58), axis='X', segs=8)
            m = Vector((s * 1.92, y, 0))
            p.steel.rod(m + Vector((0, 0, 1.0)), m + Vector((0, 0, 1.40)), 0.16, 10)
            p.dark.cyl(0.46, 0.26, at=m + Vector((0, 0, 0.92)), segs=16)
            p.dark.cyl(0.46, 0.30, at=m + Vector((0, 0, -0.30)), segs=16)
            p.dark.cyl(0.34, 1.0, at=m + Vector((0, 0, 0.30)), segs=12)
            for a in around(8, PI / 8): p.copper.box((0.17, 0.24, 0.94), at=m + polar(a, 0.36, 0.31), bevel=0.04, rot=turn(a))
            p.paint.ring(0.40, 0.485, 0.12, at=m + Vector((0, 0, 0.94)), segs=16)
    # hazard bars on the front frame, bolts at its corners
    for s in (-1, 1):
        for t in (-1, 1):
            p.dark.box((0.86, 0.29, 0.66), at=(s * 2.068, t * 2.353, 2.160), bevel=0.03)    # armoured corners, clear of the open face
            p.dark.box((0.29, 0.86, 0.66), at=(s * 2.353, t * 2.068, 2.154), bevel=0.03)
            p.dark.box((0.74, 0.74, 0.74), at=(s * 2.128, t * 2.128, -2.126), bevel=0.06)
            p.steel.bolts([(s * 2.34, t * 2.34, 2.485)], 0.11, 0.03)
        for x in (-1.4, -0.7, 0, 0.7, 1.4): p.paint.box((0.36, 0.306, 0.612), at=(x, s * 2.345, 2.18), bevel=0.05)
    # the back: louvred panels, the power inlet and two outlets
    for s in (-1, 1):
        p.dark.box((1.35, 3.6, 0.04), at=(s * 1.45, 0, -2.462), bevel=0.012)
        p.steel.louvres((s * 1.45, 0.95, -2.49), (1.05, 0, 0), (0, 1, 0), 7, 0.20, 0.07, 0.02)
        p.dark.ring(0.26, 0.44, 0.05, at=(s * 1.45, -1.05, -2.475), segs=20, bevel=0.012)
        p.steel.ring(0.20, 0.34, 0.034, at=(s * 1.45, -1.05, -2.474), segs=20)
    p.dark.ring(0.28, 0.55, 0.05, at=(0, 0.6, -2.475), segs=20, bevel=0.012)
    p.copper.cyl(0.30, 0.04, at=(0, 0.6, -2.466), segs=16)
grinder()

finish("tools")
