"""
Stardust: the heat parts, in the open-works industrial style (PARTSTYLE.md; the kit is part_kit.py). Run headless:
  blender -b --factory-startup --python Blender/parts_heat.py -- <out.fbx or -> [preview folder] [Part,Part: only these]
"""
import os, sys
sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from part_kit import *

def upright(angle, r, y=0.0): return Vector((math.cos(angle) * r, y, math.sin(angle) * r))      # round the up axis; angle PI/2 is the front
def spin(angle): return Matrix.Rotation(-angle, 3, 'Y')                                             # turns a box's x outwards at that angle round the up axis

def arc(b, profile, start, end, at=(0, 0, 0), segs=16):
    """A closed (radius, height) outline swept part of the way round the up axis, its two ends capped: a cut-open vessel."""
    def fn(bm):
        loops = [[bm.verts.new(upright(start + (end - start) * i / segs, r, y)) for r, y in profile] for i in range(segs + 1)]
        n = len(profile)
        for p, q in zip(loops, loops[1:]):
            for i in range(n): bm.faces.new((p[i], p[(i + 1) % n], q[(i + 1) % n], q[i]))
        bm.faces.new(loops[0]); bm.faces.new(loops[-1])
    b.add(fn, Matrix.Translation(V(at)))

def hood(b, low, high, y0, y1, at=(0, 0, 0)):
    """A square-sided cone standing up: low and high are its (x, z) sizes at y0 and y1."""
    def fn(bm):
        rows = [[bm.verts.new((sx * w / 2, y, sz * d / 2)) for sx, sz in ((-1, -1), (1, -1), (1, 1), (-1, 1))] for (w, d), y in ((low, y0), (high, y1))]
        for i in range(4): bm.faces.new((rows[0][i], rows[0][(i + 1) % 4], rows[1][(i + 1) % 4], rows[1][i]))
        bm.faces.new(rows[0]); bm.faces.new(rows[1])
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=0.016, segments=1, affect='EDGES', profile=0.5)
    b.add(fn, Matrix.Translation(V(at)))

CORNERS = [(sx, sz) for sx in (-1, 1) for sz in (-1, 1)]

# ------------------------------------------------------------------ Thermal generator: a hot plate below, a cold finned block above, thermocouples between
def thermal_generator():
    p = Part("ThermalGenerator", tint=(0.47, 0.41, 0.37), paint=(0.86, 0.42, 0.14), glow=(1.0, 0.36, 0.06), glow_strength=1.1)
    lit = p.piece("Lit", "glow")
    p.frame.box((0.98, 0.11, 0.98), at=(0, -0.44, 0), bevel=0.025)
    lit.box((0.80, 0.13, 0.80), at=(0, -0.33, 0))                                       # the hot plate, glowing behind its ribs
    p.dark.box((0.88, 0.05, 0.88), at=(0, -0.262, 0), bevel=0.012)
    for k in range(6):                                                                  # ribs that carry the plate's weight, on all four sides
        t = (k - 2.5) * 0.128
        for s in (-1, 1):
            p.dark.box((0.035, 0.115, 0.05), at=(t, -0.336, s * 0.405))
            p.dark.box((0.05, 0.115, 0.035), at=(s * 0.405, -0.336, t))
    xs = [(k - 1.5) * 0.215 for k in range(4)]
    for r, z in enumerate((0.31, 0.0, -0.31)):                                          # thermocouples: pairs of unlike legs, joined in a zigzag
        for k, x in enumerate(xs):
            leg = p.copper if (k + r) % 2 == 0 else p.steel
            leg.box((0.115, 0.25, 0.14), at=(x, -0.11, z), bevel=0.012)
        p.copper.box((0.342, 0.035, 0.16), at=(0, -0.22, z))
        for s in (-1, 1): p.copper.box((0.342, 0.04, 0.16), at=(s * 0.215, -0.005, z))
    for s in (-1, 1): p.copper.box((0.142, 0.035, 0.47), at=(s * 0.324, -0.219, -0.155 * s))     # and on to the next row
    p.paint.box((0.92, 0.075, 0.92), at=(0, 0.052, 0), bevel=0.018)                     # the cold plate
    for k in range(9):                                                                  # its fins, taller in the middle
        x = (k - 4) * 0.108
        top = 0.495 - max(0, abs(k - 4) - 2) * 0.055
        if abs(k - 4) in (4, 0): p.frame.box((0.05, top - 0.08, 0.97), at=(x, (top + 0.08) / 2, 0), bevel=0.012)
        else: p.dark.box((0.036, top - 0.08, 0.93), at=(x, (top + 0.08) / 2, 0), bevel=0.008)
    for z in (-0.38, 0.38): p.frame.box((0.90, 0.05, 0.055), at=(0, 0.375, z), bevel=0.012)     # combs that keep them apart
    for z in (-0.30, 0.0, 0.30):                                                        # heat pipes through the fins
        p.steel.rod((-0.475, 0.25, z), (0.475, 0.25, z), 0.034, 10)
        for s in (-1, 1): p.dark.cyl(0.058, 0.03, at=(s * 0.473, 0.25, z), axis='X', segs=10); p.steel.cyl(0.03, 0.012, at=(s * 0.49, 0.25, z), axis='X', segs=8)
    for sx, sz in CORNERS:                                                              # sprung tie rods squeeze the stack together
        p.frame.box((0.13, 0.10, 0.13), at=(sx * 0.42, -0.35, sz * 0.42), bevel=0.02)
        p.frame.box((0.13, 0.07, 0.13), at=(sx * 0.42, -0.018, sz * 0.42), bevel=0.018)
        p.steel.rod((sx * 0.43, -0.34, sz * 0.43), (sx * 0.43, 0.02, sz * 0.43), 0.024, 8)
        for y in (-0.27, -0.21, -0.15): p.dark.ring(0.02, 0.047, 0.028, at=(sx * 0.43, y, sz * 0.43), axis='Y', segs=10)
    p.frame.box((0.50, 0.055, 0.12), at=(0, -0.02, -0.425), bevel=0.012)
    p.dark.box((0.44, 0.215, 0.07), at=(0, -0.135, -0.448), bevel=0.015)                  # the back: where the power leaves
    for s in (-1, 1):
        p.copper.cyl(0.045, 0.03, at=(s * 0.10, -0.11, -0.485), axis='Z', segs=10)
        p.copper.box((0.06, 0.05, 0.10), at=(s * 0.16, -0.11, -0.40))
thermal_generator()

# ------------------------------------------------------------------ Combustion heater: fuel bottles behind, flames in a grate, a hood, and a stack to the front
def combustion_heater():
    p = Part("CombustionHeater", tint=(0.46, 0.38, 0.37), paint=(0.58, 0.09, 0.06), glow=(1.0, 0.32, 0.04), glow_strength=1.1)
    lit = p.piece("Lit", "glow")
    MID = 0.10                                                                          # the fire's middle, along z
    p.frame.box((0.98, 0.12, 0.98), at=(0, -0.435, 0), bevel=0.025)
    p.dark.box((0.70, 0.06, 0.64), at=(0, -0.355, MID), bevel=0.015)                    # ash tray
    for r in (0.12, 0.25): p.steel.torus(r, 0.028, at=(0, -0.30, MID), axis='Y', segs=16, rings=5)     # burner rings
    for a in around(4, PI / 4): p.steel.rod(upright(a, 0.0, -0.31) + V(0, 0, MID), upright(a, 0.27, -0.31) + V(0, 0, MID), 0.022, 6)
    flame = [(0, 0), (0.6, 0.06), (1.0, 0.24), (0.72, 0.52), (0.30, 0.82), (0, 1.0)]
    for a, r, wide, high in [(0, 0, 0.12, 0.43)] + [(a, 0.20, 0.075, 0.26 + 0.07 * (k % 2)) for k, a in enumerate(around(6, PI / 6))]:
        lit.lathe([(q * wide, h * high) for q, h in flame], at=upright(a, r, -0.29) + V(0, 0, MID), axis='Y', segs=7)
    p.copper.box((0.09, 0.09, 0.09), at=(0, -0.34, -0.27), bevel=0.012)                 # the igniter's coil
    for sx in (-1, 1):
        for z in (MID - 0.32, MID + 0.32): p.frame.box((0.11, 0.55, 0.11), at=(sx * 0.40, -0.115, z), bevel=0.02)
    p.paint.box((0.95, 0.09, 0.77), at=(0, 0.125, MID), bevel=0.02)                     # the hood's lip
    p.steel.bolts([(x, 0.125, MID + 0.388) for x in (-0.40, -0.133, 0.133, 0.40)], 0.026, 0.02)
    for s in (-1, 1): p.steel.bolts([(s * 0.478, 0.125, MID + z) for z in (-0.30, 0, 0.30)], 0.026, 0.02, axis='X')
    hood(p.frame, (0.86, 0.68), (0.36, 0.34), 0.165, 0.37, at=(0, 0, MID))
    for k in range(5):                                                                  # the grate
        p.dark.rod(((k - 2) * 0.115, -0.38, MID + 0.33), ((k - 2) * 0.115, 0.10, MID + 0.33), 0.022, 6)
        if k < 4:
            for s in (-1, 1): p.dark.rod((s * 0.41, -0.38, MID + (k - 1.5) * 0.115), (s * 0.41, 0.10, MID + (k - 1.5) * 0.115), 0.022, 6)
    p.steel.rod((-0.40, -0.20, MID + 0.33), (0.40, -0.20, MID + 0.33), 0.028, 8)
    for s in (-1, 1): p.steel.rod((s * 0.41, -0.20, MID - 0.32), (s * 0.41, -0.20, MID + 0.32), 0.028, 8)
    for s in (-1, 1):                                                                   # ribs up the hood's slopes
        p.dark.rod((s * 0.40, 0.18, MID + 0.02), (s * 0.17, 0.375, MID + 0.02), 0.032, 6)
        p.dark.rod((s * 0.40, 0.18, MID - 0.20), (s * 0.17, 0.375, MID - 0.10), 0.032, 6)
    p.dark.rod((0, 0.32, -0.02), (0, 0.32, 0.44), 0.135, 16)                            # the stack, turning out of the hood to the front
    p.dark.ball(0.137, (0, 0.32, -0.02), segs=16)
    p.steel.ring(0.12, 0.16, 0.04, at=(0, 0.32, 0.18), segs=16, bevel=0.01)
    p.frame.lathe([(0.10, 0.36), (0.15, 0.36), (0.172, 0.40), (0.172, 0.475), (0.155, 0.495), (0.115, 0.495), (0.10, 0.45)], at=(0, 0.32, 0), segs=16)
    lit.cyl(0.105, 0.02, at=(0, 0.32, 0.452), segs=16)
    p.dark.box((0.74, 0.44, 0.05), at=(0, -0.14, MID - 0.32), bevel=0.012)              # the fire wall behind it
    for y in (-0.22, 0.04): p.frame.box((0.60, 0.055, 0.07), at=(0, y, -0.285), bevel=0.012)
    for k in range(4): p.steel.box((0.09, 0.022, 0.02), at=(0, -0.16 + k * 0.045, -0.25))
    for s in (-1, 1):                                                                   # fuel bottles, piped down to the burner
        p.paint.lathe([(0, -0.385), (0.10, -0.385), (0.13, -0.34), (0.13, 0.12), (0.10, 0.19), (0.045, 0.22), (0, 0.22)], at=(s * 0.20, 0, -0.355), axis='Y', segs=14)
        p.steel.cyl(0.04, 0.08, at=(s * 0.20, 0.25, -0.355), axis='Y', segs=8)
        for y in (-0.22, 0.04): p.dark.ring(0.12, 0.142, 0.044, at=(s * 0.20, y, -0.355), axis='Y', segs=12)
        p.steel.pipe([(s * 0.20, 0.27, -0.355), (s * 0.36, 0.27, -0.355), (s * 0.36, -0.30, -0.355), (s * 0.36, -0.30, -0.10), (s * 0.20, -0.30, MID)], 0.024, 5)
combustion_heater()

# ------------------------------------------------------------------ Radioisotope heater: a shielded lantern, a stack of warm pellets behind bars, fins all round
def radioisotope_heater():
    p = Part("RadioisotopeHeater", tint=(0.42, 0.44, 0.36), paint=(0.36, 0.42, 0.14), glow=(1.0, 0.62, 0.16), glow_strength=1.1)
    lit = p.piece("Lit", "glow")
    p.frame.box((0.98, 0.09, 0.98), at=(0, -0.45, 0), bevel=0.025)
    p.steel.bolts([(sx * 0.41, -0.395, sz * 0.41) for sx, sz in CORNERS], 0.045, 0.03, axis='Y')
    p.dark.lathe([(0, -0.41), (0.44, -0.41), (0.44, -0.37), (0.36, -0.32), (0, -0.32)], axis='Y', segs=24)
    p.frame.lathe([(0, -0.34), (0.31, -0.34), (0.34, -0.31), (0.34, -0.25), (0.31, -0.22), (0, -0.22)], axis='Y', segs=24)
    for y in (-0.135, 0.015, 0.165):                                                    # the pellets, each in its cup
        lit.cyl(0.185, 0.115, at=(0, y, 0), axis='Y', segs=20)
    for y in (-0.21, -0.06, 0.09, 0.24): p.dark.cyl(0.215, 0.04, at=(0, y, 0), axis='Y', segs=20)
    for a in around(8, PI / 8): p.steel.rod(upright(a, 0.225, -0.24), upright(a, 0.225, 0.27), 0.02, 6)      # the bars
    arc(p.dark, [(0.265, -0.24), (0.33, -0.24), (0.33, 0.27), (0.265, 0.27)], PI * 1.08, PI * 1.92, segs=12)      # the shield, round the back half
    for y in (-0.12, 0.15): arc(p.steel, [(0.32, y - 0.025), (0.348, y - 0.025), (0.348, y + 0.025), (0.32, y + 0.025)], PI * 1.06, PI * 1.94, segs=12)
    p.frame.box((0.12, 0.36, 0.05), at=(0, 0.015, -0.345), bevel=0.012)                 # and its latch
    p.frame.lathe([(0, 0.25), (0.33, 0.25), (0.37, 0.28), (0.37, 0.33), (0, 0.33)], axis='Y', segs=24)            # the lid
    p.paint.lathe([(0, 0.32), (0.345, 0.32), (0.345, 0.37), (0.30, 0.41), (0, 0.41)], axis='Y', segs=24)
    p.dark.cyl(0.16, 0.03, at=(0, 0.42, 0), axis='Y', segs=16)
    p.steel.pipe([(-0.11, 0.42, 0), (-0.11, 0.468, 0), (0.11, 0.468, 0), (0.11, 0.42, 0)], 0.026, 8)              # the lifting eye
    for a in around(8, PI / 8):                                                         # fins, notched at the pellets so the glow gets out
        side = V(-math.sin(a), 0, math.cos(a))
        points = [(0.30, -0.35), (0.47, -0.35), (0.49, -0.31), (0.49, 0.24), (0.42, 0.33), (0.30, 0.33), (0.30, 0.25), (0.36, 0.20), (0.36, -0.17), (0.30, -0.23)]
        def fin(bm):
            f = bm.faces.new([bm.verts.new(upright(a, r, y) - side * 0.022) for r, y in points])
            made = bmesh.ops.extrude_face_region(bm, geom=[f])
            bmesh.ops.translate(bm, vec=side * 0.044, verts=[v for v in made['geom'] if isinstance(v, bmesh.types.BMVert)])
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
            bmesh.ops.bevel(bm, geom=list(bm.edges), offset=0.009, segments=1, affect='EDGES', profile=0.5)
        p.frame.add(fin)
        p.paint.box((0.03, 0.12, 0.052), at=upright(a, 0.478, 0.12), bevel=0.008, rot=spin(a))
    for a in around(3, PI / 2):                                                         # the trefoil on the lid, for whoever lifts it
        arc(p.piece("Yellow", "yellow"), [(0.19, 0.40), (0.28, 0.40), (0.28, 0.418), (0.19, 0.418)], a - PI / 6, a + PI / 6, segs=4)
radioisotope_heater()

# ------------------------------------------------------------------ Coolant pumps: cold in at the back, an impeller in a glass drum, hot out at the front
ARROW = [(-0.5, 0.17), (0.05, 0.17), (0.05, 0.42), (0.5, 0.0), (0.05, -0.42), (0.05, -0.17), (-0.5, -0.17)]     # points along its first axis

def coolant_pump(name, strong, **looks):
    """The plain pump stands on a skid with one motor; the strong one hangs in a cage of beams, a motor above and one below."""
    p = Part(name, **looks)
    cy = 0.0 if strong else -0.09
    R = 0.36                                                                            # the drum's glass
    half = 0.135                                                                        # and half its height
    S = 16 if strong else 20                                                            # sides of the motors: the strong one has two
    hot, cold = p.piece("RingHot", "hot"), p.piece("RingCold", "cold")
    for s, ring in ((1, hot), (-1, cold)):                                              # the two flanges: heat comes in at the back, goes out at the front
        at = lambda z: (0, cy, s * z)
        p.dark.ring(0.10, 0.275, 0.07, at=at(0.425), segs=20, bevel=0.018)
        p.dark.cyl(0.13, 0.02, at=at(0.40), segs=16)                                     # the bore
        ring.lathe([(0.115, s * 0.43), (0.125, s * 0.495), (0.185, s * 0.495), (0.205, s * 0.45)], at=(0, cy, 0), segs=20)
        p.steel.bolts([polar(a, 0.238, s * 0.47) + V(0, cy, 0) for a in around(6)], 0.03, 0.03)
        p.steel.rod(at(0.30), at(0.40), 0.155, 16)                                       # the pipe into the drum
    # the drum: two plates and a ring of bars, the coolant between them, the impeller's blades just out of it
    for s in (-1, 1): p.frame.ring(0.05, R + 0.03, 0.05, at=(0, cy + s * (half + 0.025), 0), axis='Y', segs=S + 4, bevel=0.014)
    p.glow.cyl(R - 0.045, half * 2 + 0.01, at=(0, cy, 0), axis='Y', segs=20)
    p.dark.cyl(0.14, half * 2, at=(0, cy, 0), axis='Y', segs=10)                         # its hub, seen when the glow is off
    for a in around(12, 0.13): p.steel.box((0.16, half * 2 - 0.01, 0.024), at=upright(a, R - 0.10, cy), rot=spin(a + 0.35))
    for a in around(4, PI / 4): p.dark.box((0.05, half * 2 + 0.02, 0.07), at=upright(a, R - 0.012, cy), rot=spin(a))
    # the motors: windings between two caps, ribs round them, on a short lantern over the shaft
    M = 0.215 if strong else 0.20
    for s in ((1, -1) if strong else (1,)):
        foot = cy + s * (half + 0.05)
        top = s * 0.445
        y = lambda t: foot + (top - foot) * t
        tall = abs(top - foot)
        for a in around(4, PI / 4): p.steel.rod(upright(a, M - 0.03, foot), upright(a, M - 0.03, y(0.24)), 0.028, 6)
        p.dark.cyl(M + 0.04, tall * 0.10, at=(0, y(0.05), 0), axis='Y', segs=S)
        p.steel.cyl(0.06, tall * 0.3, at=(0, y(0.15), 0), axis='Y', segs=10)
        p.dark.cyl(M, tall * 0.14, at=(0, y(0.27), 0), axis='Y', segs=S)
        p.copper.cyl(M - 0.03, tall * 0.5, at=(0, y(0.56), 0), axis='Y', segs=S)
        p.dark.cyl(M, tall * 0.2, at=(0, y(0.88), 0), axis='Y', segs=S)
        for a in around(8, PI / 8): p.frame.box((0.055, tall * 0.72, 0.036), at=upright(a, M - 0.005, y(0.6)), rot=spin(a))
        p.steel.cyl(M - 0.03, 0.02, at=(0, top + s * 0.008, 0), axis='Y', segs=S)
        p.paint.prism([(x * M * 1.35, z * M * 1.5) for z, x in ARROW], 0.03, at=(0, top + s * 0.028, 0), axis='Y')     # which way it pumps
    if strong:
        for sx in (-1, 1):
            for sy in (-1, 1):
                p.frame.box((0.13, 0.13, 0.98), at=(sx * 0.422, sy * 0.422, 0), bevel=0.024)
                for z in (-0.30, 0.30): p.paint.box((0.146, 0.146, 0.09), at=(sx * 0.420, sy * 0.420, z))
                for s in (-1, 1): p.frame.box((0.26, 0.10, 0.075), at=(sx * 0.30, sy * 0.30, s * 0.425), bevel=0.016, rot=Matrix.Rotation(sx * sy * PI / 4, 3, 'Z'))
            p.frame.box((0.09, 0.74, 0.10), at=(sx * 0.435, 0, 0), bevel=0.018)          # a stay on each side, holding the drum
            p.dark.box((0.05, 0.30, 0.16), at=(sx * 0.468, 0, 0))
            for k in range(4): p.steel.box((0.015, 0.03, 0.11), at=(sx * 0.492, (k - 1.5) * 0.06, 0))
    else:
        for sx in (-1, 1):                                                              # the skid: two runners, and saddles under the drum
            p.frame.box((0.15, 0.11, 0.98), at=(sx * 0.37, -0.435, 0), bevel=0.022)
            p.paint.prism([(z * 0.50, -0.435 + y * 0.10) for z, y in ARROW], 0.03, at=(sx * 0.445, 0, 0), axis='X')
            for s in (-1, 1):
                p.frame.rod((sx * 0.35, -0.42, s * 0.24), (sx * 0.27, cy - half - 0.02, s * 0.17), 0.045, 6)
                p.steel.bolts([(sx * 0.37, -0.375, s * 0.38)], 0.04, 0.03, axis='Y')
        for z in (-0.40, 0.40): p.frame.box((0.66, 0.08, 0.10), at=(0, -0.43, z), bevel=0.018)
        p.dark.cyl(0.20, 0.14, at=(0, -0.34, 0), axis='Y', segs=16)
        p.dark.box((0.62, 0.05, 0.70), at=(0, -0.43, 0), bevel=0.012)
coolant_pump("CoolantPump", False, tint=(0.38, 0.45, 0.53), paint=(0.35, 0.68, 0.92), glow=(0.06, 0.70, 1.0), glow_strength=1.0)
coolant_pump("CryoniteCoolantPump", True, tint=(0.42, 0.47, 0.54), paint=(0.88, 0.95, 1.0), glow=(0.68, 0.94, 1.0), glow_strength=1.1)

# ------------------------------------------------------------------ Fission generator: hot fuel rods in a cut-open vessel, control rods let down into them from a derrick
def fission_generator():
    p = Part("FissionGenerator", size=(3, 3, 3), tint=(0.41, 0.42, 0.45), paint=(0.66, 0.67, 0.70), glow=(1.0, 0.42, 0.06), budget=9000, glow_strength=1.1)
    CUT = 1.12                                                                          # half the opening's angle
    A, B = PI / 2 + CUT, PI / 2 + 2 * PI - CUT
    p.frame.box((2.96, 0.24, 2.96), at=(0, -1.36, 0), bevel=0.05)
    p.dark.cyl(1.14, 0.10, at=(0, -1.20, 0), axis='Y', segs=28)
    # the vessel: a tub with a thick wall round the back, low at the front
    p.frame.lathe([(0.80, -1.18), (1.02, -1.18), (1.07, -1.12), (1.07, -0.98), (1.02, -0.92), (0.80, -0.92)], axis='Y', segs=28)
    arc(p.frame, [(0.90, -0.95), (1.02, -0.95), (1.02, 0.12), (0.90, 0.12)], A, B, segs=18)
    arc(p.dark, [(0.84, -0.95), (0.904, -0.95), (0.904, 0.10), (0.84, 0.10)], A + 0.02, B - 0.02, segs=18)
    arc(p.steel, [(0.82, 0.10), (1.08, 0.10), (1.10, 0.13), (1.10, 0.20), (1.07, 0.23), (0.82, 0.23)], A - 0.03, B + 0.03, segs=18)
    for k in range(9): p.dark.cyl(0.045, 0.05, at=upright(A + 0.12 + (B - A - 0.24) * k / 8, 0.98, 0.245), axis='Y', segs=6)
    for a in (A + 0.02, B - 0.02): p.steel.box((0.27, 1.06, 0.09), at=upright(a, 0.945, -0.42), bevel=0.02, rot=spin(a))          # the cut edges
    for y in (-0.62, -0.20): arc(p.paint, [(1.0, y - 0.05), (1.05, y - 0.05), (1.05, y + 0.05), (1.0, y + 0.05)], A + 0.08, B - 0.08, segs=18)
    # the core: seven fuel rods standing in a grid
    p.dark.cyl(0.82, 0.12, at=(0, -0.96, 0), axis='Y', segs=24)
    rods = [(0, 0)] + [(a, 0.52) for a in around(6)]
    for a, r in rods:
        p.steel.cyl(0.20, 0.10, at=upright(a, r, -0.86), axis='Y', segs=10)
        p.glow.cyl(0.135, 0.94, at=upright(a, r, -0.36), axis='Y', segs=10)
        p.dark.cyl(0.115, 0.94, at=upright(a, r, -0.36), axis='Y', segs=6)              # seen when the glow is off
        p.steel.cyl(0.165, 0.09, at=upright(a, r, 0.13), axis='Y', segs=10)
        p.steel.cyl(0.165, 0.10, at=upright(a, r, 0.215), axis='Y', segs=10, radius2=0.07)
        for y in (-0.56, -0.16): p.dark.cyl(0.175, 0.07, at=upright(a, r, y), axis='Y', segs=10)
    for y in (-0.56, -0.16):                                                            # spacers tie the rods together
        for a in around(6):
            p.dark.box((0.30, 0.055, 0.06), at=upright(a, 0.26, y), rot=spin(a))
            p.dark.box((0.30, 0.055, 0.06), at=upright(a + PI / 6, 0.45, y), rot=spin(a + PI / 6 + PI / 2))
    # the derrick: four legs leaning in to a square head that carries the control rods' drives
    for sx, sz in CORNERS:
        foot, head = V(sx * 1.30, -1.24, sz * 1.30), V(sx * 0.74, 1.04, sz * 0.74)
        d = (head - foot).normalized()
        out = V(sx, 0, sz).normalized()
        out = (out - d * out.dot(d)).normalized()
        turn = Matrix((d.cross(out), out, d)).transposed()
        p.frame.box((0.23, 0.20, (head - foot).length), at=(foot + head) / 2, bevel=0.035, rot=turn)
        p.frame.box((0.44, 0.16, 0.44), at=(sx * 1.25, -1.18, sz * 1.25), bevel=0.04)
        p.steel.bolts([(sx * 1.38, -1.085, sz * 1.14), (sx * 1.14, -1.085, sz * 1.38)], 0.05, 0.04, axis='Y')
        p.dark.box((0.13, 0.05, 1.0), at=(foot + head) / 2 + out * 0.095 - d * 0.1, rot=turn)
    for s in (-1, 1):
        p.frame.box((1.78, 0.24, 0.24), at=(0, 1.04, s * 0.76), bevel=0.04)
        p.frame.box((0.24, 0.24, 1.40), at=(s * 0.76, 1.04, 0), bevel=0.04)
        p.dark.box((0.80, 0.12, 0.05), at=(0, 1.04, s * 0.875), bevel=0.012)
        p.dark.box((0.05, 0.12, 0.80), at=(s * 0.875, 1.04, 0), bevel=0.012)
    p.dark.cyl(0.70, 0.12, at=(0, 1.02, 0), axis='Y', segs=24)
    for a, r in [(0, 0)] + [(a, 0.44) for a in around(6, PI / 6)]:                      # control rods: black, on bright shafts, half let down
        p.steel.cyl(0.055, 0.75, at=upright(a, r, 0.75), axis='Y', segs=8)
        if r: p.dark.cyl(0.085, 0.62, at=upright(a, r, 0.20), axis='Y', segs=10)
        p.frame.cyl(0.155, 0.10, at=upright(a, r, 1.12), axis='Y', segs=12)
        p.steel.cyl(0.115, 0.24, at=upright(a, r, 1.27), axis='Y', segs=12)
        p.paint.cyl(0.145, 0.09, at=upright(a, r, 1.425), axis='Y', segs=12, radius2=0.115)
    # a steam drum on each side: hot water out of the vessel's rim, cooler water back in at its foot
    for s in (-1, 1):
        x = s * 1.26
        p.steel.lathe([(0, -1.26), (0.17, -1.26), (0.215, -1.18), (0.215, -0.10), (0.16, 0.02), (0, 0.06)], at=(x, 0, 0), axis='Y', segs=16)
        for y in (-0.95, -0.30): p.dark.ring(0.20, 0.235, 0.10, at=(x, y, 0), axis='Y', segs=16)
        p.steel.pipe([(x, 0.0, 0), (x, 0.34, 0), (s * 0.94, 0.34, 0), (s * 0.94, 0.15, 0)], 0.075, 8)
        p.dark.ring(0.06, 0.13, 0.06, at=(s * 0.95, 0.255, 0), axis='Y', segs=12)
    # the back: the dynamo the steam drives, a switch panel and the power outlet
    p.dark.box((1.70, 0.10, 0.42), at=(0, -1.21, -1.22), bevel=0.02)
    for s in (-1, 1):
        p.frame.box((0.16, 0.52, 0.42), at=(s * 0.70, -0.98, -1.23), bevel=0.03)
        p.dark.cyl(0.235, 0.14, at=(s * 0.55, -0.92, -1.22), axis='X', segs=18)
    p.steel.cyl(0.09, 1.60, at=(0, -0.92, -1.22), axis='X', segs=10)
    p.copper.cyl(0.19, 0.98, at=(0, -0.92, -1.22), axis='X', segs=18)
    for k in range(3): p.copper.ring(0.17, 0.235, 0.14, at=((k - 1) * 0.27, -0.92, -1.22), axis='X', segs=18, bevel=0.02)
    p.frame.box((1.24, 0.92, 0.16), at=(0, -0.22, -1.12), bevel=0.035)
    p.dark.box((1.02, 0.72, 0.06), at=(0, -0.22, -1.20), bevel=0.015)
    for k in range(5): p.steel.box((0.34, 0.045, 0.03), at=(-0.27, -0.44 + k * 0.11, -1.235))
    p.frame.ring(0.12, 0.24, 0.10, at=(0.26, -0.22, -1.24), segs=18, bevel=0.02)
    p.copper.cyl(0.13, 0.06, at=(0.26, -0.22, -1.25), segs=16)
    for s in (-1, 1): p.copper.box((0.10, 0.40, 0.05), at=(s * 0.40, -0.68, -1.215), bevel=0.01)
fission_generator()

# ------------------------------------------------------------------ Fusion generator: a ring of plasma facing front, threaded through big coils round a central solenoid
def fusion_generator():
    p = Part("FusionGenerator", size=(3, 3, 3), tint=(0.42, 0.47, 0.54), paint=(0.50, 0.64, 0.82), glow=(0.45, 0.78, 1.0), budget=9000, glow_strength=1.1)
    Z = 0.62                                                                            # the ring's plane
    def loop(b, angle, inner, outer, width):
        """A closed coil standing at an angle round the facing axis: inner and outer are matching outlines of (radius, z)."""
        side = V(-math.sin(angle), math.cos(angle), 0) * (width / 2)
        def fn(bm):
            rows = [[bm.verts.new(polar(angle, r, z) + side * s) for r, z in pts] for pts, s in ((inner, -1), (outer, -1), (outer, 1), (inner, 1))]
            n = len(inner)
            for u, w in zip(rows, rows[1:] + rows[:1]):
                for i in range(n): bm.faces.new((u[i], u[(i + 1) % n], w[(i + 1) % n], w[i]))
        b.add(fn)
    def ell(r0, r1, h, cut_in, cut_out):                                                # a D: straight inside, well rounded outside
        return [(r0, Z - h + cut_in), (r0 + cut_in, Z - h), (r1 - cut_out, Z - h), (r1 - cut_out * 0.3, Z - h + cut_out * 0.3), (r1, Z - h + cut_out),
                (r1, Z + h - cut_out), (r1 - cut_out * 0.3, Z + h - cut_out * 0.3), (r1 - cut_out, Z + h), (r0 + cut_in, Z + h), (r0, Z + h - cut_in)]
    p.glow.torus(0.93, 0.155, at=(0, 0, Z), segs=40, rings=8)
    p.dark.torus(0.93, 0.10, at=(0, 0, Z), segs=32, rings=5)                             # the liner, seen when the plasma is off
    for a in around(8):
        loop(p.copper, a, ell(0.66, 1.20, 0.27, 0.05, 0.18), ell(0.45, 1.41, 0.49, 0.08, 0.34), 0.27)
        loop(p.steel, a, ell(0.68, 1.18, 0.25, 0.05, 0.17), ell(0.43, 1.44, 0.52, 0.09, 0.35), 0.09)
    # the solenoid through the middle
    p.steel.cyl(0.20, 2.18, at=(0, 0, 0.19), segs=20)
    for k in range(5): p.copper.ring(0.18, 0.37, 0.13, at=(0, 0, Z + (k - 2) * 0.175), segs=16, bevel=0.025)
    p.dark.ring(0.18, 0.47, 0.12, at=(0, 0, Z + 0.53), segs=24, bevel=0.03)
    p.paint.ring(0.18, 0.34, 0.12, at=(0, 0, Z + 0.62), segs=24, bevel=0.03)
    p.steel.dome(0.20, 0.10, at=(0, 0, 1.29), segs=20, rings=3)
    # two eight-sided bulkheads and the four beams between: the ring hangs on the front one
    def eight(e, c): return [(-e, -c), (-c, -e), (c, -e), (e, -c), (e, c), (c, e), (-c, e), (-e, c)]
    p.frame.prism(eight(1.36, 0.74), 0.20, at=(0, 0, -0.06), bevel=0.04)
    p.dark.cyl(1.16, 0.06, at=(0, 0, 0.06), segs=32)
    p.frame.prism(eight(1.46, 0.80), 0.20, at=(0, 0, -1.33), bevel=0.04)
    for a in around(4, PI / 4):
        c = polar(a, 1.80)
        p.frame.box((0.30, 0.30, 2.74), at=(c.x, c.y, -0.10), bevel=0.05)
        for s in (0, 1):                                                                # armour on its two outer sides
            out = V(math.copysign(0.152, c.x), 0, 0) if s else V(0, math.copysign(0.152, c.y), 0)
            p.dark.box((0.02, 0.15, 1.30) if s else (0.15, 0.02, 1.30), at=V(c.x, c.y, 0.20) + out)
        p.frame.box((0.34, 0.30, 0.22), at=polar(a, 1.55, Z + 0.20), bevel=0.04, rot=Matrix.Rotation(a, 3, 'Z'))       # the arm from the beam to its coil
        p.frame.box((0.34, 0.30, 0.22), at=polar(a, 1.55, Z - 0.20), bevel=0.04, rot=Matrix.Rotation(a, 3, 'Z'))
        p.frame.box((0.50, 0.30, 0.16), at=polar(a, 1.55, -1.33), bevel=0.03, rot=Matrix.Rotation(a, 3, 'Z'))
        p.frame.box((0.50, 0.30, 0.16), at=polar(a, 1.55, -0.06), bevel=0.03, rot=Matrix.Rotation(a, 3, 'Z'))
        for z in (1.06, -0.70): p.paint.box((0.325, 0.325, 0.16), at=(c.x * 0.997, c.y * 0.997, z), bevel=0.05)
        p.steel.cyl(0.075, 0.03, at=(c.x, c.y, 1.275), segs=6)
    # behind: the capacitor drum, and cold bottles that feed the coils
    p.dark.cyl(0.74, 1.10, at=(0, 0, -0.70), segs=20)
    for z in (-0.40, -0.70, -1.00): p.copper.ring(0.70, 0.86, 0.16, at=(0, 0, z), segs=20, bevel=0.03)
    for a in around(4):
        side = V(-math.sin(a), math.cos(a), 0)
        for s in (-1, 1):
            c = polar(a, 1.18) + side * (s * 0.30)
            p.paint.lathe([(0, -1.25), (0.16, -1.25), (0.20, -1.17), (0.20, -0.36), (0.13, -0.24), (0, -0.22)], at=(c.x, c.y, 0), segs=12)
            p.steel.cyl(0.05, 0.14, at=(c.x, c.y, -0.20), segs=8)
            p.dark.ring(0.18, 0.215, 0.09, at=(c.x, c.y, -0.72), segs=12)
    # the back
    p.dark.prism(eight(1.10, 0.60), 0.05, at=(0, 0, -1.44), bevel=0.014)
    for s in (-1, 1):
        for k in range(6): p.steel.box((0.46, 0.06, 0.03), at=(s * 0.70, (k - 2.5) * 0.15, -1.475))
        p.copper.box((0.12, 0.62, 0.035), at=(0, s * 0.62, -1.472), bevel=0.01)
    p.frame.ring(0.17, 0.34, 0.08, at=(0, 0, -1.455), segs=24, bevel=0.02)
    p.copper.cyl(0.18, 0.04, at=(0, 0, -1.47), segs=20)
fusion_generator()

# ------------------------------------------------------------------ Scoop: a wide funnel on an open frame, swirl vanes, a compressor wound in copper behind
def scoop():
    p = Part("Scoop", size=(3, 3, 1), tint=(0.44, 0.46, 0.49), paint=(0.62, 0.65, 0.68), glow=(0.50, 0.88, 1.0), budget=7000, glow_strength=1.1)
    p.frame.lathe([(1.24, 0.30), (1.44, 0.30), (1.47, 0.34), (1.47, 0.44), (1.42, 0.49), (1.34, 0.49), (1.24, 0.42)], segs=36)     # the lip
    p.dark.lathe([(1.27, 0.38), (1.08, 0.22), (0.90, 0.06), (0.78, -0.10), (0.78, -0.20), (0.86, -0.20), (0.86, -0.10), (0.98, 0.03), (1.15, 0.15), (1.30, 0.30)], segs=36)
    p.steel.torus(1.225, 0.036, at=(0, 0, 0.385), segs=36, rings=4)                        # under the light
    p.glow.torus(1.225, 0.042, at=(0, 0, 0.392), segs=36, rings=5)
    p.glow.torus(0.775, 0.04, at=(0, 0, -0.08), segs=32, rings=5)
    for a in around(8, PI / 8):                                                         # ribs down the funnel
        q = Matrix.Rotation(a, 3, 'Z') @ Matrix.Rotation(-math.atan2(0.38, 0.40), 3, 'Y')
        p.frame.box((0.50, 0.10, 0.06), at=polar(a, 1.01, 0.155), bevel=0.012, rot=q)
    # the compressor's first stage: swept vanes round a nose
    def vane(bm):
        rows = []
        for r, turn, z0, z1 in ((0.18, 0.0, 0.16, -0.16), (0.48, 0.10, 0.12, -0.17), (0.755, 0.24, 0.02, -0.18)):
            rows.append([bm.verts.new(polar(turn + t / r * 0.5, r, z)) for t, z in ((-0.17, z0), (-0.13, z0), (0.19, z1), (0.15, z1))])
        for u, w in zip(rows, rows[1:]):
            for i in range(4): bm.faces.new((u[i], u[(i + 1) % 4], w[(i + 1) % 4], w[i]))
        bm.faces.new(rows[0]); bm.faces.new(rows[-1])
    for a in around(12): p.steel.add(vane, Matrix.Rotation(a, 4, 'Z'))
    p.paint.lathe([(0, 0.38), (0.10, 0.33), (0.20, 0.18), (0.24, 0.0), (0.24, -0.16), (0, -0.16)], segs=16)
    p.dark.cyl(0.80, 0.05, at=(0, 0, -0.20), segs=24)
    # the frame: a front and a back gusset at each corner, tied by rods, open between
    for sx in (-1, 1):
        for sy in (-1, 1):
            pts = [(1.49, 0.60), (1.49, 1.38), (1.38, 1.49), (0.60, 1.49), (0.60, 1.27), (1.0, 1.0), (1.27, 0.60)]
            pts = [(sx * x, sy * y) for x, y in pts]
            p.frame.prism(pts, 0.12, at=(0, 0, 0.37), bevel=0.03)
            p.dark.prism([(sx * x, sy * y) for x, y in ((1.42, 0.82), (1.42, 1.35), (1.35, 1.42), (0.82, 1.42), (1.15, 1.15))], 0.02, at=(0, 0, 0.434))
            for x, y in ((1.32, 1.32), (1.38, 0.95), (0.95, 1.38)): p.steel.rod((sx * x, sy * y, -0.30), (sx * x, sy * y, 0.32), 0.055, 8)
            p.steel.bolts([(sx * 1.33, sy * 1.33, z) for z in (0.455, -0.42)], 0.07, 0.04)
            p.frame.prism([(sx * x, sy * y) for x, y in ((1.40, 0.95), (1.40, 1.40), (0.95, 1.40))], 0.11, at=(0, 0, -0.36), bevel=0.02)
    for s in (-1, 1):                                                                   # the square back frame, flush with whatever stands beside it
        p.frame.box((2.98, 0.20, 0.18), at=(0, s * 1.39, -0.36), bevel=0.035)
        p.frame.box((0.20, 2.60, 0.18), at=(s * 1.39, 0, -0.36), bevel=0.035)
        for t in (-0.62, 0.62):
            p.paint.box((0.34, 0.212, 0.192), at=(t, s * 1.39, -0.36))
            p.paint.box((0.212, 0.34, 0.192), at=(s * 1.39, t, -0.36))
    for a in around(4, PI / 4): p.frame.box((0.80, 0.24, 0.13), at=polar(a, 1.32, -0.35), bevel=0.03, rot=Matrix.Rotation(a, 3, 'Z'))
    # behind the funnel: windings, the drum, and four pipes out to the edges
    for ro, z in ((1.08, -0.10), (1.02, -0.225)): p.copper.ring(0.84, ro, 0.10, at=(0, 0, z), segs=28, bevel=0.022)
    p.frame.ring(0.30, 0.96, 0.13, at=(0, 0, -0.355), segs=28, bevel=0.03)
    p.dark.ring(0.12, 0.72, 0.05, at=(0, 0, -0.44), segs=24, bevel=0.015)
    for k in range(8): p.steel.box((0.40, 0.06, 0.03), at=polar(k * PI / 4 + PI / 8, 0.44, -0.47), rot=Matrix.Rotation(k * PI / 4 + PI / 8, 3, 'Z'))
    p.copper.cyl(0.15, 0.10, at=(0, 0, -0.44), segs=16)
    for a in around(4):
        turn = Matrix.Rotation(a, 3, 'Z')
        p.steel.rod(polar(a, 0.90, -0.35), polar(a, 1.40, -0.35), 0.095, 12)
        p.dark.box((0.10, 0.34, 0.215), at=polar(a, 1.445, -0.36), bevel=0.02, rot=turn)
        p.dark.box((0.16, 0.30, 0.20), at=polar(a, 0.98, -0.35), bevel=0.025, rot=turn)
scoop()

finish("heat")
