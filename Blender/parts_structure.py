"""
Stardust: the structure parts, in the open-works industrial style (PARTSTYLE.md; the kit is part_kit.py). Run headless:
  blender -b --factory-startup --python Blender/parts_structure.py -- <out.fbx or -> [preview folder] [Part,Part: only these]
"""
import os, sys
sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from part_kit import *


# ------------------------------------------------------------------ plating made face by face: the hulls repeat by the hundred, so every triangle counts
def raw(b, points, out=None):
    """One face straight into a piece. out: a direction the face must look towards (else the points run anticlockwise seen from outside)."""
    pts = [Vector(p) for p in points]
    if out is not None and (pts[1] - pts[0]).cross(pts[2] - pts[0]).dot(Vector(out)) < 0: pts.reverse()
    b.bm.faces.new([b.bm.verts.new(p) for p in pts]); b.used = True

SIDES = [(Vector(u), Vector(v), Vector(u).cross(Vector(v))) for u, v in            # (across, up, out) for the six faces
         (((1, 0, 0), (0, 1, 0)), ((-1, 0, 0), (0, 1, 0)), ((0, 0, -1), (0, 1, 0)), ((0, 0, 1), (0, 1, 0)), ((1, 0, 0), (0, 0, -1)), ((1, 0, 0), (0, 0, 1)))]

def square(side, half, depth, turn=0.0):
    u, v, n = side
    return [u * (math.cos(a + turn) * half * 1.41421356) + v * (math.sin(a + turn) * half * 1.41421356) + n * depth for a in around(4, -3 * PI / 4)]

def band(b, outer, inner):
    for i in range(len(outer)):
        j = (i + 1) % len(outer)
        raw(b, (outer[i], outer[j], inner[j], inner[i]))

def chamfers(edges, corners, c):
    """The twelve edge chamfers and eight corners of a 1 m cube whose faces stop c short of each edge."""
    h, a = 0.5, 0.5 - c
    for i in range(3):
        j, k = (i + 1) % 3, (i + 2) % 3
        for sj in (-1, 1):
            for sk in (-1, 1):
                def at(t, on):
                    p = [0.0, 0.0, 0.0]; p[i] = t; p[j] = sj * (h if on == j else a); p[k] = sk * (h if on == k else a); return p
                out = [0.0, 0.0, 0.0]; out[j] = sj; out[k] = sk
                raw(edges, (at(-a, j), at(a, j), at(a, k), at(-a, k)), out)
    for sx in (-1, 1):
        for sy in (-1, 1):
            for sz in (-1, 1):
                raw(corners, ((sx * h, sy * a, sz * a), (sx * a, sy * h, sz * a), (sx * a, sy * a, sz * h)), (sx, sy, sz))

# ------------------------------------------------------------------ Hull: a bevelled armour tile on every face, a shadow seam round it
def hull():
    p = Part("Hull", tint=(0.50, 0.54, 0.60), budget=250)
    chamfers(p.frame, p.dark, 0.035)                                                   # dark corners: a small diamond where eight blocks meet
    for side in SIDES:
        rim = square(side, 0.465, 0.5); lip = square(side, 0.375, 0.5)
        low = square(side, 0.345, 0.465); foot = square(side, 0.315, 0.465)
        top = square(side, 0.265, 0.497)
        band(p.frame, rim, lip)                                                         # the frame that meets the neighbours
        band(p.dark, lip, low); band(p.dark, low, foot)                                 # the seam
        band(p.frame, foot, top); raw(p.frame, top)                                     # the raised tile
hull()

# ------------------------------------------------------------------ ReinforcedHull: a deep trench, a thick bolted slab and a boss in the middle
def reinforced_hull():
    p = Part("ReinforcedHull", tint=(0.22, 0.28, 0.40), budget=700)
    chamfers(p.frame, p.dark, 0.06)
    for side in SIDES:
        u, v, n = side
        rim = square(side, 0.44, 0.5); lip = square(side, 0.39, 0.5)
        low = square(side, 0.37, 0.435); foot = square(side, 0.335, 0.435)
        top = square(side, 0.30, 0.478)
        band(p.frame, rim, lip)
        band(p.dark, lip, low); band(p.dark, low, foot)
        band(p.frame, foot, top); raw(p.frame, top)
        boss = square(side, 0.14, 0.476, PI / 4); cap = square(side, 0.11, 0.498, PI / 4)
        band(p.dark, boss, cap); raw(p.dark, cap)                                       # a diamond of extra armour
        for a in around(4, PI / 4):                                                     # a heavy bolt in each corner of the slab
            c = u * (math.cos(a) * 0.31) + v * (math.sin(a) * 0.31)
            hexa = lambda r, d: [c + u * (math.cos(t) * r) + v * (math.sin(t) * r) + n * d for t in around(6)]
            band(p.steel, hexa(0.052, 0.476), hexa(0.04, 0.499)); raw(p.steel, hexa(0.04, 0.499))
reinforced_hull()

# ------------------------------------------------------------------ Insulation: a quilted gold blanket bulging out of a light cradle, buttoned down
def quilt(b, side, half, depth, puff, cells=3, fine=4):
    u, v, n = side
    size, steps = 2 * half / cells, cells * fine
    swell = lambda i: abs(math.sin(PI * i / fine)) ** 0.6
    pts = [[b.bm.verts.new(u * (-half + i * size / fine) + v * (-half + j * size / fine) + n * (depth + puff * swell(i) * swell(j)))
            for j in range(steps + 1)] for i in range(steps + 1)]
    for i in range(steps):
        for j in range(steps): b.bm.faces.new((pts[i][j], pts[i + 1][j], pts[i + 1][j + 1], pts[i][j + 1]))
    b.used = True

def insulation():
    p = Part("Insulation", tint=(0.66, 0.61, 0.50), paint=(0.93, 0.86, 0.66), budget=4000)
    foil = p.piece("Foil", "foil")
    p.dark.box((0.785, 0.785, 0.785), bevel=0.02)                                          # the packed core
    for side in SIDES:
        u, v, n = side
        quilt(foil, side, 0.39, 0.40, 0.082)
        for a in (-0.13, 0.13):
            for c in (-0.13, 0.13):                                                     # a stud where the stitching crosses
                p.steel.rod(u * a + v * c + n * 0.395, u * a + v * c + n * 0.437, 0.028, 6, radius2=0.018)
    for a in (-0.445, 0.445):                                                            # the cradle: twelve edge bars
        for c in (-0.445, 0.445):
            p.frame.box((0.80, 0.09, 0.09), at=(0, a, c), bevel=0.022)
            p.frame.box((0.09, 0.80, 0.09), at=(a, 0, c), bevel=0.022)
            p.frame.box((0.09, 0.09, 0.80), at=(a, c, 0), bevel=0.022)
    for x in (-0.425, 0.425):
        for y in (-0.425, 0.425):
            for z in (-0.425, 0.425): p.paint.box((0.15, 0.15, 0.15), at=(x, y, z), bevel=0.035)   # padded corners
    for side in SIDES[:4]:                               # a cream strap round the middle, buckled front and back
        u, v, n = side
        turn = Matrix((u, v, n)).transposed()
        p.paint.box((0.80, 0.105, 0.02), at=n * 0.481, bevel=0.006, rot=turn)
    for z in (-1, 1):
        p.steel.box((0.13, 0.135, 0.012), at=(0, 0, z * 0.492), bevel=0.004)
        p.dark.box((0.07, 0.07, 0.004), at=(0, 0, z * 0.4975))
insulation()

# ------------------------------------------------------------------ HeatSink: thick slabs with deep slots, a hot copper heart and pipes seen between them
def heat_sink():
    p = Part("HeatSink", tint=(0.27, 0.22, 0.20), paint=(0.52, 0.17, 0.07), budget=4000)
    def slab(b, half, cut, y, thick, bevel=0.018):
        a, c = half, half - cut
        b.prism([(a, -c), (a, c), (c, a), (-c, a), (-a, c), (-a, -c), (-c, -a), (c, -a)], thick, at=(0, y, 0), axis='Y', bevel=bevel)
    slab(p.frame, 0.49, 0.14, -0.435, 0.11, 0.025)                                       # the foot, heaviest
    for k in range(4): slab(p.frame, 0.49, 0.14, -0.262 + k * 0.155, 0.085)
    slab(p.frame, 0.49, 0.14, 0.375, 0.11, 0.025)
    p.paint.box((0.46, 0.80, 0.46), bevel=0.05)                                          # the heart the heat soaks into
    for x, z in ((-0.17, 0.33), (0.17, 0.33), (-0.33, 0.17), (-0.33, -0.17), (0.33, 0.17), (0.33, -0.17), (-0.17, -0.33), (0.17, -0.33)):
        p.paint.cyl(0.042, 0.80, at=(x, 0, z), axis='Y', segs=8)                         # heat pipes through every slab
    for x in (-0.425, 0.425):
        for z in (-0.425, 0.425):
            p.steel.cyl(0.045, 0.93, at=(x, 0.0, z), axis='Y', segs=10)                   # tie rods clamp the stack
            p.steel.cyl(0.062, 0.04, at=(x, 0.455, z), axis='Y', segs=6)
    p.dark.box((0.60, 0.04, 0.60), at=(0, 0.44, 0), bevel=0.012)                          # the top: a ridged spreader
    for k in range(5): p.paint.box((0.075, 0.05, 0.52), at=((k - 2) * 0.115, 0.465, 0), bevel=0.014)
heat_sink()

# ------------------------------------------------------------------ Radiator: thin fins in an open cage, red heat pipes running across their front
def radiator():
    p = Part("Radiator", tint=(0.46, 0.38, 0.39), paint=(0.82, 0.07, 0.05), budget=4000)
    for z in (-0.43, 0.43):                                                              # a ring at the back and one at the front
        for s in (-1, 1):
            p.frame.box((0.98, 0.11, 0.11), at=(0, s * 0.435, z), bevel=0.028)
            p.frame.box((0.11, 0.77, 0.11), at=(s * 0.435, 0, z), bevel=0.028)
    for x in (-0.435, 0.435):
        for y in (-0.435, 0.435): p.frame.box((0.09, 0.09, 0.77), at=(x, y, 0), bevel=0.022)
    p.dark.box((0.84, 0.84, 0.08), at=(0, 0, -0.43), bevel=0.015)                         # the back plate the heat comes in through
    p.dark.box((0.66, 0.86, 0.06), at=(0, 0, -0.34), bevel=0.012)
    for k in range(9):                                                                    # the fins, from the back plate to the pipes
        p.steel.prism([(-0.34, -0.43), (0.29, -0.43), (0.37, -0.35), (0.37, 0.35), (0.29, 0.43), (-0.34, 0.43)], 0.022, at=((k - 4) * 0.066, 0, 0), axis='X')
    for x in (-0.38, 0.38):                                                               # header tanks either side
        p.paint.cyl(0.07, 0.70, at=(x, 0, 0.30), axis='Y', segs=12)
        for y in (-0.36, 0.36): p.dark.cyl(0.085, 0.07, at=(x, y, 0.30), axis='Y', segs=12)
        for y in (-0.12, 0.12): p.steel.cyl(0.078, 0.035, at=(x, y, 0.30), axis='Y', segs=12)
    for y in (-0.255, -0.085, 0.085, 0.255):                                              # heat pipes out of one tank, across the fins, into the other
        p.paint.pipe([(-0.38, y, 0.33), (-0.31, y, 0.425), (0.31, y, 0.425), (0.38, y, 0.33)], 0.036, segs=8)
        for x in (-0.335, 0.335): p.dark.ring(0.03, 0.052, 0.035, at=(x, y, 0.393), segs=10, direction=(-1.0 if x > 0 else 1.0, 0, 1.36))
    p.steel.bolts([(sx * 0.435, sy * 0.435, 0.488) for sx in (-1, 1) for sy in (-1, 1)], 0.032, 0.014)
    p.dark.ring(0.08, 0.17, 0.02, at=(0, 0, -0.475), segs=16)                             # back: power inlet and vents
    p.copper.cyl(0.08, 0.014, at=(0, 0, -0.474), segs=12)
    for x in (-0.27, 0.27): p.steel.louvres((x, 0, -0.475), (0.17, 0, 0), (0, 1, 0), 6, 0.085, thick=0.028, out=0.012)
radiator()

# ------------------------------------------------------------------ The storage bays: three sealed cargo stores that stand outside in the vacuum. What
# they share: an armoured store in a heavy frame with thick corners, a vault door with an amber seal on the front, pressure vessels, and transfer
# couplings in the middle of the other faces, so bays side by side look plumbed together.
BAY = dict(tint=(0.50, 0.45, 0.32), paint=(0.85, 0.52, 0.04), glow=(0.25, 1.0, 0.35))
FRONT, BACK, RIGHT, LEFT, TOP, BOTTOM = SIDES

def on(side):
    """box(piece, (across, up, thick), across, up, out): blocks standing on one face of the part. Their backs are left out (18 triangles, not 44), so each
    must stand on something."""
    u, v, n = side
    def box(piece, size, a, b, d, bevel=0.0, spin=0.0):
        s, c = math.sin(spin), math.cos(spin)
        x, y = size[0] / 2, size[1] / 2
        def loop(cut, out): return [u * (a + i * c - j * s) + v * (b + i * s + j * c) + n * out for i, j in ((cut - x, cut - y), (x - cut, cut - y), (x - cut, y - cut), (cut - x, y - cut))]
        loops = [loop(0, d - size[2] / 2)] + ([loop(0, d + size[2] / 2 - bevel)] if bevel else []) + [loop(bevel, d + size[2] / 2)]
        for p, q in zip(loops, loops[1:]): band(piece, p, q)
        raw(piece, loops[-1])
    return box

def beam(b, axis, length, at, size, bevel):
    """A chamfered bar along an axis (0, 1, 2) without its ends, which run into corner blocks."""
    e, f, g = (Vector([float(i == (axis + k) % 3) for i in range(3)]) for k in range(3))
    h, c = size / 2, size / 2 - bevel
    ring = [(h, -c), (h, c), (c, h), (-c, h), (-h, c), (-h, -c), (-c, -h), (c, -h)]
    for (a, d), (i, j) in zip(ring, ring[1:] + ring[:1]):
        raw(b, [Vector(at) + e * (s * length / 2) + f * p + g * q for s, p, q in ((-1, a, d), (1, a, d), (1, i, j), (-1, i, j))], f * (a + i) + g * (d + j))

def stud(b, side, c, r, low, high):
    """A square bolt head on a face, ten triangles."""
    u, v, n = side
    foot, head = ([c + u * (math.cos(t) * r) + v * (math.sin(t) * r) + n * d for t in around(4)] for d in (low, high))
    band(b, foot, head); raw(b, head)

def stepped(b, side, at, rings, cap=True):
    """An octagonal relief on a face: (half width, out) from its outer edge inwards, the last one filled."""
    u, v, n = side
    c = u * at[0] + v * at[1]
    loops = [[c + u * (math.cos(t) * r * 1.0823922) + v * (math.sin(t) * r * 1.0823922) + n * d for t in around(8, PI / 8)] for r, d in rings]
    for p, q in zip(loops, loops[1:]): band(b, p, q)
    if cap: raw(b, loops[-1])

def vault(p, side, at, k, z, deep=1.0, bolts=True):
    """An octagonal vault door: armoured surround, amber seal, a slab held by four locking bars. k: half its width. z: the wall it stands on."""
    u, v, n = side
    c = u * at[0] + v * at[1]
    d = lambda t: z + t * deep
    stepped(p.frame, side, at, [(k, d(-0.004)), (k, d(0.024)), (k * 0.965, d(0.034)), (k * 0.86, d(0.034))], cap=False)
    stepped(p.dark, side, at, [(k * 0.86, d(0.034)), (k * 0.84, d(0.004)), (k * 0.79, d(0.004))], cap=False)
    stepped(p.paint, side, at, [(k * 0.79, d(0.004)), (k * 0.77, d(0.022)), (k * 0.65, d(0.022)), (k * 0.64, d(0.006))], cap=False)
    stepped(p.dark, side, at, [(k * 0.64, d(0.006)), (k * 0.60, d(0.006))], cap=False)
    stepped(p.frame, side, at, [(k * 0.60, d(0.006)), (k * 0.58, d(0.020)), (k * 0.52, d(0.030))])
    p.dark.lathe([(0, d(0.02)), (k * 0.30, d(0.02)), (k * 0.30, d(0.034)), (k * 0.26, d(0.039)), (0, d(0.039))], at=c, segs=12, direction=n)      # the lock
    p.steel.lathe([(0, d(0.03)), (k * 0.17, d(0.03)), (k * 0.17, d(0.044)), (k * 0.13, d(0.048)), (0, d(0.048))], at=c, segs=8, direction=n)
    box = on(side)
    for t in around(4):                                                                     # its bars, run home into keepers on the surround
        x, y = math.cos(t), math.sin(t)
        long, wide = k * 0.60, k * 0.115
        box(p.steel, (long if abs(x) > 0.5 else wide, wide if abs(x) > 0.5 else long, 0.014 * deep), at[0] + x * k * 0.56, at[1] + y * k * 0.56, d(0.036), 0.003 * deep)
        long, wide = k * 0.17, k * 0.27
        box(p.dark, (long if abs(x) > 0.5 else wide, wide if abs(x) > 0.5 else long, 0.024 * deep), at[0] + x * k * 0.90, at[1] + y * k * 0.90, d(0.036), 0.005 * deep)
    if bolts:
        for t in around(8, PI / 8): stud(p.steel, side, c + u * (math.cos(t) * k * 0.985) + v * (math.sin(t) * k * 0.985), k * 0.05, d(0.03), d(0.043))

def shutter(p, side, at, wide, high, count, z, thick=0.03):
    """An armoured shutter: overlapping slabs closed in steel guides, an amber lip along the last one. z: the wall it stands on."""
    box = on(side)
    u, v, n = side
    pitch = high / count
    for s in (-1, 1): box(p.steel, (wide * 0.07, high, thick * 1.25), at[0] + s * wide * 0.465, at[1], z + thick * 0.6, thick * 0.2)
    for k in range(count):
        y = at[1] + (k - (count - 1) / 2) * pitch
        lap = [(-0.48, 0.0), (-0.48, 0.92), (-0.36, 1.08), (-0.14, 1.08), (0.42, 0.40), (0.42, 0.0)]          # thick at its foot, tucked under the next at its head
        pts = [[u * (at[0] + s * wide * 0.43) + v * (y + a * pitch) + n * (z + d * thick) for a, d in lap] for s in (-1, 1)]
        piece = p.paint if k == 0 else p.frame
        for i in range(1, 5): raw(piece, (pts[0][i], pts[1][i], pts[1][i + 1], pts[0][i + 1]), n if i < 4 else v)
        raw(piece, (pts[0][0], pts[1][0], pts[1][1], pts[0][1]), -v)
        for s, q in ((-1, pts[0]), (1, pts[1])): raw(piece, q, u * s)

def coupling(p, side, at, r, z, top, segs=16):
    """A transfer coupling: a bolted flange with its cap, ending flush with the neighbour's."""
    u, v, n = side
    c = u * at[0] + v * at[1]
    t = top - z
    p.dark.lathe([(0, z), (r, z), (r, z + t * 0.6), (0, z + t * 0.6)], at=c, segs=segs, direction=n)
    p.steel.lathe([(r * 0.42, z + t * 0.4), (r * 0.72, z + t * 0.4), (r * 0.72, top - t * 0.1), (r * 0.66, top), (r * 0.42, top)], at=c, segs=segs, direction=n)
    for a in around(6 if segs > 12 else 4, PI / 4): stud(p.steel, side, c + u * (math.cos(a) * r * 0.84) + v * (math.sin(a) * r * 0.84), r * 0.085, z + t * 0.55, z + t * 0.8)

def bay_frame(p, bar, corner, bevel, posts=True):
    """Twelve edge beams and eight thick corners."""
    a = 0.49 - bar / 2
    for s in (-a, a):
        for t in (-a, a):
            beam(p.frame, 0, 1.0 - corner, (0, s, t), bar, bevel)
            if posts: beam(p.frame, 1, 1.0 - corner, (s, 0, t), bar, bevel)
            beam(p.frame, 2, 1.0 - corner, (s, t, 0), bar, bevel)
    a = 0.498 - corner / 2
    for x in (-a, a):
        for y in (-a, a):
            for z in (-a, a): p.frame.box((corner, corner, corner), at=(x, y, z), bevel=bevel * 1.5)

def beam_studs(p, sides, edges, places, line, r):
    """Bolt heads along the edge beams of some faces. edges: which way the beams run, 0 across and 1 up."""
    for side in sides:
        u, v, n = side
        for along, across in ((u, v), (v, u))[:edges]:
            for s in (-line, line):
                for a in places: stud(p.steel, side, along * a + across * s, r, 0.485, 0.4965)

# ------------------------------------------------------------------ StorageBay (tier 1): one armoured pressure drum clamped in its frame, a round hatch with a locking wheel
def storage_bay():
    p = Part("StorageBay", budget=4000, **BAY)
    bay_frame(p, 0.10, 0.17, 0.022)
    for z in (-0.40, 0.375): on(FRONT if z > 0 else BACK)(p.dark, (0.80, 0.80, 0.03), 0, 0, abs(z))      # bulkheads: nothing shows through the corners
    drum = []                                                                                # the pressure drum: three armour hoops, a steel clamp in each groove
    for low, high in ((-0.365, -0.195), (-0.135, 0.135), (0.195, 0.365)): drum += [(0.43, low), (0.466, low + 0.02), (0.466, high - 0.02), (0.43, high)]
    p.frame.lathe([(0, -0.365)] + drum + [(0, 0.365)], segs=24)
    for z in (-0.165, 0.165): p.steel.cyl(0.448, 0.036, at=(0, 0, z), segs=24)
    for x in (-1, 1):
        for y in (-1, 1):
            for z in (-0.27, 0.27): p.frame.box((0.17, 0.15, 0.09), at=(x * 0.352, y * 0.352, z), rot=Matrix.Rotation(x * y * PI / 4, 3, 'Z'))      # saddles to the frame
    for side in (RIGHT, LEFT, TOP, BOTTOM): coupling(p, side, (0, 0), 0.115, 0.45, 0.496, 12)
    # the hatch
    p.frame.lathe([(0.30, 0.38), (0.385, 0.38), (0.385, 0.442), (0.365, 0.460), (0.30, 0.460)], segs=24)
    p.paint.lathe([(0.235, 0.38), (0.305, 0.38), (0.300, 0.449), (0.247, 0.449), (0.235, 0.437)], segs=24)
    p.dark.cyl(0.24, 0.03, at=(0, 0, 0.40), segs=16)
    p.frame.lathe([(0, 0.40), (0.215, 0.40), (0.215, 0.43), (0.18, 0.448), (0, 0.455)], segs=24)
    for t in around(8, PI / 8):                                                              # dogs
        on(FRONT)(p.steel, (0.125, 0.055, 0.04), math.cos(t) * 0.30, math.sin(t) * 0.30, 0.466, 0.009, t)
    p.steel.torus(0.135, 0.019, at=(0, 0, 0.476), segs=18, rings=5)                            # the wheel
    for t in around(3, PI / 2): p.steel.rod((0, 0, 0.474), (math.cos(t) * 0.135, math.sin(t) * 0.135, 0.474), 0.014, 6)
    p.dark.cyl(0.045, 0.055, at=(0, 0, 0.468), segs=10)
    on(FRONT)(p.dark, (0.11, 0.07, 0.02), 0, 0.44, 0.4855, 0.006)                              # its lamp, on the beam above
    on(FRONT)(p.piece("Lit", "glow"), (0.07, 0.034, 0.01), 0, 0.44, 0.4945, 0.003)
    # the back
    p.frame.lathe([(0.24, -0.41), (0.35, -0.41), (0.35, -0.453), (0.338, -0.465), (0.24, -0.465)], segs=24)
    for t in around(8, PI / 8): stud(p.steel, BACK, polar(t, 0.295), 0.03, 0.46, 0.477)
    coupling(p, BACK, (0, 0), 0.17, 0.43, 0.496, 14)
storage_bay()

# ------------------------------------------------------------------ StorageBayMedium (tiers 2 and 3): an armoured hold behind one great vault door, pressure bottles set into its edges
def storage_bay_medium():
    p = Part("StorageBayMedium", budget=8000, **BAY)
    lit = p.piece("Lit", "glow")
    a, c = 0.445, 0.255
    p.dark.prism([(a, -c), (a, c), (c, a), (-c, a), (-a, c), (-a, -c), (-c, -a), (c, -a)], 0.86, axis='Y', bevel=0.012)      # the hold
    for s in (-0.45, 0.45):                                                                  # beams round its head and foot
        for t in (-0.45, 0.45):
            beam(p.frame, 0, 0.80, (0, s, t), 0.08, 0.014)
            beam(p.frame, 2, 0.80, (t, s, 0), 0.08, 0.014)
    for x in (-0.42, 0.42):
        for z in (-0.42, 0.42):
            for y in (-1, 1):
                p.frame.box((0.155, 0.13, 0.155), at=(x, y * 0.432, z), bevel=0.024)
                p.dark.cyl(0.05, 0.05, at=(x, y * 0.355, z), axis='Y', segs=10)
            p.steel.lathe([(0, -0.35), (0.045, -0.35), (0.074, -0.31), (0.074, 0.31), (0.045, 0.35), (0, 0.35)], at=(x, 0, z), axis='Y', segs=14)   # a bottle in each edge
            for y in (-0.21, 0.21): p.dark.cyl(0.0785, 0.045, at=(x, y, z), axis='Y', segs=14)
            p.paint.cyl(0.0775, 0.05, at=(x, 0.0, z), axis='Y', segs=14)
    for side in SIDES[:4]:                                                                    # posts either side of each face
        box = on(side)
        for s in (-1, 1):
            box(p.frame, (0.055, 0.80, 0.055), s * 0.31, 0, 0.462, 0.012)
            for y in (-0.21, 0.21): box(p.dark, (0.075, 0.06, 0.05), s * 0.325, y, 0.47, 0.01)
    beam_studs(p, SIDES[:4], 1, (-0.31, -0.155, 0.155, 0.31), 0.45, 0.014)
    beam_studs(p, (TOP, BOTTOM), 2, (-0.31, -0.155, 0.155, 0.31), 0.45, 0.014)
    # the vault
    box = on(FRONT)
    p.dark.box((0.60, 0.80, 0.03), at=(0, 0, 0.44))
    vault(p, FRONT, (0, 0), 0.295, 0.450)
    for s in (-1, 1):                                                                         # rams that swing it, and the plates they push on
        for y in (-0.345, 0.345):
            p.dark.rod((s * 0.02, y, 0.470), (s * 0.15, y, 0.470), 0.025, 8)
            p.steel.rod((s * 0.14, y, 0.470), (s * 0.24, y, 0.470), 0.015, 8)
            box(p.frame, (0.05, 0.06, 0.04), s * 0.25, y, 0.468, 0.008)
    for y in (-0.345, 0.345): box(p.frame, (0.055, 0.07, 0.042), 0, y, 0.471, 0.008)
    box(p.dark, (0.09, 0.045, 0.02), 0, 0.45, 0.488, 0.005)
    for x in (-0.02, 0.02): box(lit, (0.026, 0.022, 0.008), x, 0.45, 0.4955, 0.002)
    # shutters on both sides
    for side in (RIGHT, LEFT):
        shutter(p, side, (0, 0), 0.52, 0.66, 5, 0.446, 0.043)
        for y in (-0.37, 0.37): on(side)(p.dark, (0.50, 0.045, 0.04), 0, y, 0.46, 0.01)
    # the back: the manifold from the bottles
    box = on(BACK)
    for y in (-0.27, 0.27):
        box(p.frame, (0.56, 0.20, 0.03), 0, y, 0.452, 0.01)
        p.steel.louvres((0, y, -0.468), (0.24, 0, 0), (0, 1, 0), 4, 0.04, thick=0.018, out=0.012)
    coupling(p, BACK, (0, 0), 0.115, 0.44, 0.496)
    for s in (-1, 1):
        p.steel.pipe([(s * 0.09, 0, -0.462), (s * 0.23, 0, -0.462), (s * 0.23, 0.12, -0.462), (s * 0.23, 0.38, -0.462)], 0.018, segs=8)
        p.steel.rod((s * 0.23, 0, -0.462), (s * 0.23, -0.38, -0.462), 0.018, 8)
        for y in (-0.12, 0.12): box(p.dark, (0.06, 0.035, 0.045), s * 0.23, y, 0.465, 0.008)
    # head and foot
    for side in (TOP, BOTTOM):
        box = on(side)
        for t in (-1, 1):
            for s in (-1, 1): box(p.frame, (0.34, 0.34, 0.035), s * 0.20, t * 0.20, 0.44, 0.012)       # four armour plates, a trench between
        coupling(p, side, (0, 0), 0.125, 0.43, 0.496)
        for t in around(4, PI / 4):
            u, v, n = side
            d = u * math.cos(t) + v * math.sin(t)
            p.steel.rod(d * 0.12 + n * 0.468, d * 0.53 + n * 0.468, 0.017, 8)
            box(p.dark, (0.05, 0.07, 0.035), math.cos(t) * 0.35, math.sin(t) * 0.35, 0.468, 0.008, t)
storage_bay_medium()

# ------------------------------------------------------------------ StorageBayLarge (tiers 4 to 10): four silos in a truss, a spine of vault doors between them
def storage_bay_large():
    p = Part("StorageBayLarge", budget=12000, **BAY)
    lit = p.piece("Lit", "glow")
    S, R = 0.322, 0.155
    bay_frame(p, 0.062, 0.105, 0.011)
    beam_studs(p, SIDES, 2, (-0.35, 0.35), 0.459, 0.010)
    for x in (-S, S):
        for z in (-S, S):                                                                     # the silos
            p.steel.lathe([(0, -0.47), (0.08, -0.465), (0.135, -0.43), (R, -0.385), (R, 0.385), (0.135, 0.43), (0.08, 0.465), (0, 0.47)], at=(x, 0, z), axis='Y', segs=20)
            for y in (-0.36, -0.12, 0.12, 0.36): p.dark.cyl(R + 0.007, 0.03, at=(x, y, z), axis='Y', segs=20)
            p.paint.cyl(R + 0.005, 0.05, at=(x, 0.24, z), axis='Y', segs=20)
            for y in (-0.24, 0.0): p.frame.cyl(R + 0.005, 0.17, at=(x, y, z), axis='Y', segs=20)       # armour jackets
    p.dark.box((0.34, 0.90, 0.86), at=(0, 0, 0), bevel=0.01)                                    # the spine, a cross in plan
    p.dark.box((0.86, 0.90, 0.34), at=(0, 0, 0), bevel=0.01)
    for side in SIDES[:4]:
        u, v, n = side
        turn = Matrix((u, v, n)).transposed()
        for s in (-1, 1):
            on(side)(p.frame, (0.032, 0.88, 0.05), s * 0.175, 0, 0.460, 0.008)                   # its edges
            for y in (-0.12, 0.12): p.frame.box((0.26, 0.028, 0.026), at=u * (s * 0.31) + v * y + n * 0.480, bevel=0.006, rot=turn)   # belts that hold the silos in
            if side is not BACK: p.frame.rod(u * (s * 0.185) + v * -0.115 + n * 0.484, u * (s * 0.44) + v * 0.115 + n * 0.484, 0.010, 6)        # and a brace between them
    # front: three vaults, lamps over them
    for y in (-0.29, 0.0, 0.29): vault(p, FRONT, (0, y), 0.139, 0.436)
    box = on(FRONT)
    box(p.dark, (0.10, 0.036, 0.016), 0, 0.464, 0.490, 0.004)
    for x in (-0.024, 0.024): box(lit, (0.03, 0.018, 0.008), x, 0.464, 0.4955, 0.002)
    # sides: armoured shutters two high, and a ladder past them
    for side in (RIGHT, LEFT):
        box = on(side)
        u, v, n = side
        for y in (-0.215, 0.215):
            shutter(p, side, (-0.035, y), 0.225, 0.33, 5, 0.431, 0.05)
            for s in (-1, 1): box(p.frame, (0.24, 0.028, 0.045), -0.035, y + s * 0.187, 0.452, 0.008)
        for x in (0.098, 0.146): p.steel.rod(u * x + v * -0.43 + n * 0.462, u * x + v * 0.43 + n * 0.462, 0.0065, 6)
        for k in range(21): p.steel.rod(u * 0.098 + v * (k - 10) * 0.041 + n * 0.462, u * 0.146 + v * (k - 10) * 0.041 + n * 0.462, 0.005, 4)
        for y in (-0.36, -0.12, 0.12, 0.36): box(p.dark, (0.064, 0.018, 0.034), 0.122, y, 0.445)
    # back: the manifold, two headers feeding every silo
    box = on(BACK)
    u, v, n = BACK
    on_back = lambda x, y, d=0.462: u * x + v * y + n * d
    coupling(p, BACK, (0, 0), 0.095, 0.43, 0.496)
    for s in (-1, 1):
        p.steel.rod(on_back(s * 0.115, -0.42), on_back(s * 0.115, 0.42), 0.020, 10)
        p.steel.rod(on_back(s * 0.07, 0), on_back(s * 0.115, 0), 0.020, 8)
        for y in (-0.30, 0.0, 0.30):
            p.steel.pipe([on_back(s * 0.115, y), on_back(s * 0.20, y, 0.470), on_back(s * 0.28, y, 0.470)], 0.016, segs=8)
            p.dark.lathe([(0, 0.45), (0.034, 0.45), (0.034, 0.486), (0.024, 0.494), (0, 0.494)], at=on_back(s * 0.29, y, 0), segs=10, direction=n)
            box(p.dark, (0.055, 0.05, 0.05), s * 0.115, y, 0.462, 0.009)
            p.paint.lathe([(0, 0.48), (0.017, 0.48), (0.017, 0.494), (0, 0.494)], at=on_back(s * 0.115, y, 0), segs=8, direction=n)      # valve wheels
    for y in (-0.25, 0.25):
        box(p.frame, (0.15, 0.24, 0.024), 0, y, 0.436, 0.007)
        p.steel.louvres(on_back(0, y, 0.450), (0.10, 0, 0), (0, 1, 0), 7, 0.028, thick=0.012, out=0.010)
    # head and foot: a feed from each silo's crown to the coupling
    for side in (TOP, BOTTOM):
        box = on(side)
        u, v, n = side
        coupling(p, side, (0, 0), 0.105, 0.44, 0.496)
        for t in around(4):
            x, y = math.cos(t), math.sin(t)
            box(p.frame, (0.24, 0.24, 0.03), x * 0.27, y * 0.27, 0.456, 0.010)
            box(p.dark, (0.13, 0.13, 0.02), x * 0.27, y * 0.27, 0.468, 0.006)
            stud(p.steel, side, u * (x * 0.27) + v * (y * 0.27), 0.035, 0.47, 0.484)
        for t in around(4, PI / 4):
            d = u * math.cos(t) + v * math.sin(t)
            p.steel.rod(d * 0.09 + n * 0.474, d * 0.455 + n * 0.474, 0.016, 8)
            p.dark.lathe([(0, 0.45), (0.045, 0.45), (0.045, 0.485), (0.03, 0.494), (0, 0.494)], at=d * 0.455, segs=10, direction=n)
            box(p.dark, (0.03, 0.055, 0.035), math.cos(t) * 0.20, math.sin(t) * 0.20, 0.474, 0.007, t)
storage_bay_large()

# ------------------------------------------------------------------ Battery: six big cells standing in a rack, bus bars over their terminals
def battery():
    p = Part("Battery", tint=(0.33, 0.45, 0.36), paint=(0.10, 0.62, 0.16), glow=(0.15, 1.0, 0.3), budget=4000)
    p.frame.box((0.98, 0.17, 0.98), at=(0, -0.405, 0), bevel=0.028)                        # the tray
    for x in (-0.44, 0.44):
        for z in (-0.44, 0.44): p.frame.box((0.09, 0.82, 0.09), at=(x, 0.075, z), bevel=0.022)
        p.frame.box((0.09, 0.09, 0.79), at=(x, 0.44, 0), bevel=0.022)
        p.frame.box((0.06, 0.07, 0.80), at=(x, 0.00, 0), bevel=0.015)                      # side rails that hold the cells in
    for z in (-0.44, 0.44): p.frame.box((0.79, 0.09, 0.09), at=(0, 0.44, z), bevel=0.022)
    for x in (-0.265, 0.0, 0.265):
        for z in (-0.19, 0.21):
            c = lambda y: (x, y, z)
            p.dark.cyl(0.125, 0.55, at=c(-0.05), axis='Y', segs=12)                         # a cell
            p.paint.ring(0.11, 0.132, 0.13, at=c(-0.14), axis='Y', segs=12)
            p.paint.ring(0.11, 0.132, 0.035, at=c(0.13), axis='Y', segs=12)
            p.steel.lathe([(0, 0.215), (0.134, 0.215), (0.134, 0.235), (0.118, 0.255), (0, 0.255)], at=c(0), axis='Y', segs=12)     # its cap
            p.copper.cyl(0.04, 0.12, at=c(0.28), axis='Y', segs=8)                          # its terminal
    for z, o in ((-0.19, 1), (0.21, -1)):
        p.copper.box((0.61, 0.035, 0.085), at=(0, 0.335, z), bevel=0.01)                    # bus bars
        p.steel.bolts([(x, 0.362, z) for x in (-0.265, 0.0, 0.265)], 0.028, 0.026, axis='Y')
    p.copper.pipe([(0.29, 0.335, 0.21), (0.36, 0.335, 0.14), (0.36, 0.335, -0.14), (0.29, 0.335, -0.19)], 0.025, segs=8)
    for z in (-0.33, 0.35): p.frame.box((0.82, 0.07, 0.05), at=(0, 0.04, z), bevel=0.012)   # the clamp bars
    p.dark.box((0.66, 0.115, 0.03), at=(0, -0.405, 0.482), bevel=0.008)                     # charge strip, on the front of the tray
    lit = p.piece("Lit", "glow")
    for k in range(5): lit.box((0.095, 0.06, 0.012), at=((k - 2) * 0.12, -0.405, 0.4935), bevel=0.003)
    p.dark.box((0.80, 0.56, 0.05), at=(0, -0.04, -0.455), bevel=0.012)                      # back: plate, power inlet, vents
    p.dark.ring(0.09, 0.17, 0.02, at=(0, 0.03, -0.487), segs=16)
    p.copper.cyl(0.09, 0.016, at=(0, 0.03, -0.486), segs=12)
    for x in (-0.28, 0.28): p.steel.louvres((x, -0.03, -0.486), (0.15, 0, 0), (0, 1, 0), 5, 0.085, thick=0.028, out=0.012)
    for x in (-0.3, 0.3): p.dark.box((0.20, 0.09, 0.02), at=(x, -0.405, -0.488), bevel=0.006)
battery()

# ------------------------------------------------------------------ SolarGenerator: nine framed panels in front, a trussed power hub behind them
def solar_generator():
    p = Part("SolarGenerator", size=(3, 3, 1), tint=(0.36, 0.43, 0.56), paint=(0.06, 0.24, 0.85), budget=9000)
    cells = p.piece("Solar", "solar")
    for s in (-1, 1):                                                                       # the outer frame
        p.frame.box((2.98, 0.17, 0.26), at=(0, s * 1.405, 0.345), bevel=0.04)
        p.frame.box((0.17, 2.66, 0.26), at=(s * 1.405, 0, 0.345), bevel=0.04)
        p.frame.box((2.66, 0.08, 0.13), at=(0, s * 0.44, 0.41), bevel=0.02)                  # and its mullions
        p.frame.box((0.08, 2.66, 0.14), at=(s * 0.44, 0, 0.41), bevel=0.02)
    p.dark.box((2.68, 2.68, 0.07), at=(0, 0, 0.365))
    for i in (-1, 0, 1):
        for j in (-1, 0, 1):
            x, y = i * 0.875, j * 0.875
            for a in (-0.193, 0.193):
                for b in (-0.193, 0.193): cells.box((0.368, 0.368, 0.04), at=(x + a, y + b, 0.415), bevel=0.012)
            for a in (-0.193, 0.193): p.steel.box((0.018, 0.77, 0.008), at=(x + a, y, 0.437))   # the thin collector bars
    for sx in (-1, 1):
        for sy in (-1, 1):
            p.paint.box((0.27, 0.27, 0.10), at=(sx * 1.36, sy * 1.36, 0.45), bevel=0.035)    # blue corner clamps
            p.steel.cyl(0.05, 0.012, at=(sx * 1.36, sy * 1.36, 0.492), segs=6)
            p.steel.cyl(0.035, 0.016, at=(sx * 0.44, sy * 0.44, 0.482), segs=6)
    # the workings on the back
    for s in (-1, 1):
        p.frame.box((2.66, 0.13, 0.11), at=(0, s * 0.44, 0.28), bevel=0.025)                 # ribs behind the panels
        p.frame.box((0.13, 2.66, 0.10), at=(s * 0.44, 0, 0.275), bevel=0.025)
    for sx in (-1, 1):
        for sy in (-1, 1):
            p.frame.rod((sx * 1.33, sy * 1.33, 0.26), (sx * 0.46, sy * 0.46, -0.36), 0.065, 8)   # struts from the corners to the hub
            p.dark.box((0.24, 0.24, 0.07), at=(sx * 1.33, sy * 1.33, 0.20), bevel=0.02)
    p.frame.box((1.14, 1.14, 0.13), at=(0, 0, -0.425), bevel=0.04)                           # the hub: an open cradle
    for sx in (-1, 1):
        for sy in (-1, 1): p.frame.box((0.14, 0.14, 0.58), at=(sx * 0.47, sy * 0.47, -0.08), bevel=0.03)
    p.dark.box((0.72, 0.72, 0.10), at=(0, 0, 0.275), bevel=0.03)
    p.steel.cyl(0.19, 0.60, at=(0, 0, -0.07), segs=16)                                       # the transformer and its windings
    for z in (-0.25, -0.12, 0.01, 0.14): p.copper.ring(0.18, 0.29, 0.075, at=(0, 0, z), segs=20, bevel=0.015)
    for d in ((1, 0), (-1, 0), (0, 1), (0, -1)):
        dx, dy = d
        p.copper.pipe([(dx * 1.20, dy * 1.20, 0.30), (dx * 1.20, dy * 1.20, 0.14), (dx * 0.56, dy * 0.56, -0.12), (dx * 0.24, dy * 0.24, -0.12)], 0.045, segs=8)   # feeds from the panels
        p.dark.box((0.22, 0.22, 0.09), at=(dx * 1.20, dy * 1.20, 0.29), bevel=0.02)
    for x in (-0.82, 0.82):                                                                   # capacitor cans either side
        for y in (-0.21, 0.21):
            p.steel.cyl(0.15, 0.50, at=(x, y, 0.01), segs=14)
            p.paint.ring(0.13, 0.165, 0.11, at=(x, y, -0.07), segs=14)
            p.dark.cyl(0.10, 0.05, at=(x, y, -0.26), segs=14)
        p.dark.box((0.40, 0.84, 0.07), at=(x, 0, 0.27), bevel=0.02)
    p.dark.ring(0.20, 0.36, 0.02, at=(0, 0, -0.488), segs=20)                                 # power outlet
    p.copper.cyl(0.20, 0.016, at=(0, 0, -0.486), segs=16)
    p.steel.bolts([(sx * 0.45, sy * 0.45, -0.49) for sx in (-1, 1) for sy in (-1, 1)], 0.055, 0.018)
    p.paint.box((0.70, 0.11, 0.015), at=(0, 0.47, -0.49)); p.paint.box((0.70, 0.11, 0.015), at=(0, -0.47, -0.49))
solar_generator()

# ------------------------------------------------------------------ Cockpit: a faceted canopy in a heavy roll cage on an open chassis, the beacon on its roof
def cockpit():
    p = Part("Cockpit", tint=(0.66, 0.69, 0.74), paint=(0.86, 0.88, 0.92), glow=(0.1, 0.95, 1.0), budget=4000)
    window = p.piece("Window", "window")
    p.frame.prism([(0.49, -0.30), (0.49, 0.30), (0.30, 0.49), (-0.30, 0.49), (-0.49, 0.30), (-0.49, -0.30), (-0.30, -0.49), (0.30, -0.49)], 0.13, at=(0, 0, -0.43), bevel=0.028)   # the bulkhead against the ship
    p.frame.box((0.86, 0.12, 0.74), at=(0, -0.43, 0.0), bevel=0.03)                          # the skid under it
    # the cab: dark inside, glazed on the slope and the front quarters
    top, brow, chin, nose = (-0.30, 0.31), (0.07, 0.31), (0.43, -0.13), (-0.30, -0.13)
    p.dark.prism([(z, y) for z, y in (nose, (0.38, -0.13), (0.04, 0.27), (-0.30, 0.27))], 0.66, axis='X', bevel=0.02)
    for x, w in ((-0.242, 0.175), (0.0, 0.265), (0.242, 0.175)):                              # three panes
        a, b = Vector((x, -0.115, 0.425)), Vector((x, 0.295, 0.09))
        d = (b - a).normalized(); n = Vector((0, -d.z, d.y))
        if n.z < 0: n = -n
        window.box((w, (b - a).length - 0.05, 0.03), at=(a + b) / 2 - n * 0.012, bevel=0.01, rot=Matrix((Vector((1, 0, 0)), d, n)).transposed())
    for x in (-0.36, -0.13, 0.13, 0.36):                                                      # pillars
        r = 0.042 if abs(x) > 0.2 else 0.022
        p.frame.rod((x, -0.13, 0.43), (x, 0.31, 0.07), r, 8)
    p.frame.box((0.84, 0.09, 0.09), at=(0, -0.145, 0.43), bevel=0.022)                        # sill
    p.frame.box((0.84, 0.09, 0.12), at=(0, 0.32, 0.06), bevel=0.022)                          # brow
    p.paint.box((0.80, 0.035, 0.11), at=(0, 0.368, 0.115), bevel=0.012)                       # its sun visor
    p.paint.box((0.66, 0.06, 0.40), at=(0, 0.32, -0.18), bevel=0.02)                          # the roof plate
    for x in (-0.38, 0.38):
        p.frame.box((0.10, 0.10, 0.44), at=(x, 0.32, -0.18), bevel=0.024)                     # roof rails
        p.frame.box((0.10, 0.10, 0.82), at=(x, -0.15, 0.03), bevel=0.024)                     # belt rails
        p.frame.rod((x, -0.40, 0.30), (x, -0.17, 0.40), 0.036, 8)                             # legs down to the skid
        p.frame.rod((x, -0.40, -0.15), (x, -0.17, 0.05), 0.032, 8)
        sx = 1 if x > 0 else -1
        glass = [(-0.04, -0.075), (0.31, -0.075), (0.035, 0.245), (-0.04, 0.245)]             # quarter windows
        window.prism(glass, 0.02, at=(sx * 0.338, 0, 0), axis='X')
        p.frame.rod((sx * 0.36, -0.13, -0.075), (sx * 0.36, 0.30, -0.075), 0.033, 8)
        p.dark.box((0.04, 0.30, 0.20), at=(sx * 0.345, 0.07, -0.23), bevel=0.01)              # a hatch plate
        p.steel.louvres((sx * 0.37, 0.07, -0.23), (0, 0, 0.14), (0, 1, 0), 4, 0.055, thick=0.02, out=0.014)
    # under the cab, in the open: air bottles, cables and a nose sensor
    for x in (-0.18, 0.18):
        p.steel.lathe([(0, -0.34), (0.06, -0.34), (0.10, -0.29), (0.10, 0.11), (0.06, 0.16), (0, 0.16)], at=(x, -0.27, 0), segs=12)
        for z in (-0.20, 0.02): p.dark.ring(0.09, 0.115, 0.05, at=(x, -0.27, z), segs=12)
        p.steel.pipe([(x, -0.27, 0.14), (x, -0.27, 0.24), (x * 0.35, -0.24, 0.30)], 0.022, segs=8)
    p.dark.cyl(0.085, 0.14, at=(0, -0.265, 0.33), segs=14)
    p.steel.ring(0.05, 0.095, 0.04, at=(0, -0.265, 0.41), segs=14, bevel=0.008)
    p.dark.dome(0.052, 0.035, at=(0, -0.265, 0.40), segs=14, rings=3)
    # the beacon
    p.dark.cyl(0.115, 0.045, at=(0, 0.36, -0.20), axis='Y', segs=14)
    lit = p.piece("Lit", "glow")
    lit.cyl(0.062, 0.07, at=(0, 0.41, -0.20), axis='Y', segs=12)
    lit.dome(0.062, 0.035, at=(0, 0.445, -0.20), axis='Y', segs=12, rings=3)
    p.steel.ring(0.06, 0.088, 0.02, at=(0, 0.452, -0.20), axis='Y', segs=14)
    for a in around(4, PI / 4): p.steel.rod((math.cos(a) * 0.078, 0.38, -0.20 + math.sin(a) * 0.078), (math.cos(a) * 0.078, 0.452, -0.20 + math.sin(a) * 0.078), 0.012, 6)
    # the back of the bulkhead: a round hatch and vents
    p.dark.ring(0.0 + 0.19, 0.28, 0.02, at=(0, 0, -0.488), segs=20)
    p.steel.cyl(0.19, 0.012, at=(0, 0, -0.489), segs=20)
    p.dark.box((0.26, 0.04, 0.006), at=(0, 0, -0.497))
    for x in (-0.38, 0.38): p.dark.louvres((x, 0, -0.493), (0.12, 0, 0), (0, 1, 0), 6, 0.09, thick=0.035, out=0.012)
    p.steel.cyl(0.06, 0.012, at=(0, -0.37, -0.49), segs=10)
cockpit()

# ------------------------------------------------------------------ CargoBay: a ribbed container on a heavy frame, lined inside, two sliding door halves
def cargo_bay():
    p = Part("CargoBay", size=(9, 9, 9), tint=(0.40, 0.43, 0.32), paint=(0.90, 0.66, 0.08), budget=12000)
    yellow = p.piece("Yellow", "yellow")
    ribs = (-2.4, -1.2, 0.0, 1.2, 2.4)                                                      # evenly spaced: bigger bays stretch this middle
    # one wall at a time: (across, along, out) turned to each of the four sides. 3.5 is the hold, 4.5 the outside.
    for out, across in (((1, 0, 0), (0, 1, 0)), ((-1, 0, 0), (0, -1, 0)), ((0, 1, 0), (-1, 0, 0)), ((0, -1, 0), (1, 0, 0))):
        n, u, w = Vector(out), Vector(across), Vector((0, 0, 1))
        turn = Matrix((u, w, n)).transposed()
        def box(piece, size, a, z, d, bevel=0.0): piece.box(size, at=u * a + w * z + n * d, bevel=bevel, rot=turn)
        box(p.dark, (7.3, 8.0, 0.20), 0, 0, 4.00)                                          # the wall sheet
        for z in ribs: box(p.frame, (7.4, 0.42, 0.34), 0, z, 4.25, 0.09)                    # ribs outside
        for a in (-1.55, 1.55):                                                            # pipe runs threaded over them
            p.steel.rod(u * a + w * -3.6 + n * 4.40, u * a + w * 3.6 + n * 4.40, 0.095, 8)
            for z in (-3.45, 3.45): box(p.dark, (0.40, 0.34, 0.34), a, z, 4.26, 0.06)
        for a in (-3.25, 3.25):                                                            # door rams near the mouth
            p.dark.rod(u * a + w * 1.9 + n * 4.27, u * a + w * 3.05 + n * 4.27, 0.17, 10)
            p.steel.rod(u * a + w * 3.0 + n * 4.27, u * a + w * 3.65 + n * 4.27, 0.09, 8)
            yellow.ring(0.15, 0.22, 0.18, at=u * a + w * 2.95 + n * 4.27, segs=10)
        for z in (-3.5, -1.75, 0.0, 1.75, 3.5): box(p.frame, (7.1, 0.24, 0.08), 0, z, 3.54, 0.02)   # inside: the lining's ribs
        for a in (-2.35, 0.0, 2.35): box(p.frame, (0.20, 7.9, 0.06), a, 0.0, 3.535, 0.015)
        box(p.dark, (7.12, 8.0, 0.07), 0, 0, 3.60)                                         # and its plates
        for a in (-1.17, 1.17): box(p.steel, (0.12, 7.6, 0.035), a, 0.0, 3.565)              # tie-down rails
    # the back wall
    p.dark.box((7.3, 7.3, 0.22), at=(0, 0, -4.03))
    for x in ribs: p.frame.box((0.42, 7.4, 0.34), at=(x, 0, -4.27), bevel=0.09)
    for y in (-1.55, 1.55):
        p.steel.rod((-3.6, y, -4.40), (3.6, y, -4.40), 0.095, 8)
        for x in (-3.45, 3.45): p.dark.box((0.34, 0.40, 0.34), at=(x, y, -4.28), bevel=0.06)
    p.dark.box((7.1, 7.1, 0.07), at=(0, 0, -3.60))
    for x in (-3.5, -1.75, 0.0, 1.75, 3.5): p.frame.box((0.22, 7.1, 0.07), at=(x, 0, -3.535), bevel=0.02)
    p.frame.box((7.05, 0.20, 0.05), at=(0, 0, -3.527), bevel=0.014)
    p.dark.ring(0.13, 0.27, 0.16, at=(-3.3, -3.3, -4.38), segs=16, bevel=0.03)              # power inlet and a vent, in the corners
    p.steel.cyl(0.13, 0.08, at=(-3.3, -3.3, -4.38), segs=12)
    p.dark.box((0.52, 0.52, 0.16), at=(3.3, -3.3, -4.36), bevel=0.04)
    p.steel.louvres((3.3, -3.3, -4.455), (0.38, 0, 0), (0, 1, 0), 4, 0.11, thick=0.05, out=0.05)
    # the frame: twelve beams and eight corner blocks, all within 1.5 m of an edge
    for a in (-4.02, 4.02):
        for b in (-4.02, 4.02):
            p.frame.box((0.88, 0.88, 7.4), at=(a, b, 0), bevel=0.16)
        for z in (-4.02, 4.02):
            p.frame.box((7.4, 0.88, 0.88), at=(0, a, z), bevel=0.16)
            p.frame.box((0.88, 7.4, 0.88), at=(a, 0, z), bevel=0.16)
    for sx in (-1, 1):
        for sy in (-1, 1):
            for sz in (-1, 1):
                c = Vector((sx * 4.01, sy * 4.01, sz * 3.995))
                p.dark.box((0.98, 0.98, 0.97), at=c, bevel=0.14)
                p.steel.cyl(0.17, 0.02, at=(sx * 4.01, sy * 4.01, sz * 4.488), segs=6)
                p.steel.cyl(0.17, 0.02, at=(sx * 4.01, sy * 4.49, sz * 3.995), axis='Y', segs=6)
                p.steel.cyl(0.17, 0.02, at=(sx * 4.49, sy * 4.01, sz * 3.995), axis='X', segs=6)
            for z in (-3.2, 3.2):                                                             # yellow handling marks on the long beams
                yellow.box((0.90, 0.90, 0.46), at=(sx * 4.02, sy * 4.02, z), bevel=0.165)
    # the doorway: a yellow frame, dark-striped
    for s in (-1, 1):
        yellow.box((7.50, 0.27, 0.12), at=(0, s * 3.636, 4.42), bevel=0.035)
        yellow.box((0.27, 7.0, 0.12), at=(s * 3.636, 0, 4.42), bevel=0.035)
        for k in (-2.4, -1.2, 0.0, 1.2, 2.4):
            p.dark.box((0.26, 0.262, 0.008), at=(k, s * 3.636, 4.484))
            p.dark.box((0.262, 0.26, 0.008), at=(s * 3.636, k, 4.484))
    # the doors: two halves that squash toward their walls
    for name, s in (("DoorLeft", -1), ("DoorRight", 1)):
        pivot = (s * 3.5, 0, 4)
        f = p.piece(name + "Frame", "frame", pivot); d = p.piece(name + "Dark", "dark", pivot); y = p.piece(name + "Yellow", "yellow", pivot)
        at = lambda x, yy, z: (s * x, yy, z)                                                   # x counts out from the middle
        d.box((3.40, 6.90, 0.14), at=at(1.75, 0, 4.02))
        for x in (0.20, 3.32): f.box((0.34, 6.99, 0.36), at=at(x, 0, 4.08), bevel=0.07)
        for yy in (-3.30, -1.65, 0.0, 1.65, 3.30): f.box((2.90, 0.36, 0.30), at=at(1.76, yy, 4.08), bevel=0.07)
        for x in (1.20, 2.35):                                                                 # locking bars with their keepers
            y.rod(at(x, -3.1, 4.33), at(x, 3.1, 4.33), 0.07, 8)
            for yy in (-2.5, -0.8, 0.8, 2.5): d.box((0.30, 0.24, 0.20), at=at(x, yy, 4.27), bevel=0.04)
            y.box((0.62, 0.15, 0.11), at=at(x + 0.22, -0.35, 4.40), bevel=0.03)                  # its handle
        for k in range(8):                                                                     # hazard stripes where they meet
            yy = -2.9 + k * 0.82
            y.prism([(s * 0.06, yy), (s * 0.34, yy + 0.28), (s * 0.34, yy + 0.62), (s * 0.06, yy + 0.34)], 0.05, at=(0, 0, 4.278), axis='Z')
cargo_bay()
finish("structure")
