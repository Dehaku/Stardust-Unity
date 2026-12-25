"""
Stardust: the thrusters, gyroscope and drives, in the open-works industrial style (PARTSTYLE.md; the kit is part_kit.py). Run headless:
  blender -b --factory-startup --python Blender/parts_drives.py -- <out.fbx or -> [preview folder] [Part,Part: only these]
"""
import os, sys
sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from part_kit import *

DIAGONALS, SIDES = around(4, PI / 4), around(4)
def turn(a): return Matrix.Rotation(a, 3, 'Z')                                          # round the facing axis

def holed(b, half, hole, depth, at=(0, 0, 0), cut=0.1, bevel=0.025, lip=0.0):
    """A square plate with cut corners and a round hole through it. lip chamfers the hole's edges."""
    corner = [(half, half - cut), (half - cut, half)]
    angles = sorted({round(math.atan2(y, x) + k * PI / 2, 5) for x, y in corner for k in range(4)} | {round(k * PI / 2 + d, 5) for k in range(4) for d in (0, 0.32, PI / 2 - 0.32)})
    def edge(a, h):                                                                    # where a ray at this angle leaves the cut square
        c, s = abs(math.cos(a)), abs(math.sin(a))
        return min(h / max(c, s), (2 * half - cut) * h / half / (c + s))
    z, o = depth / 2, half - bevel
    rows = [(None, hole + lip, -z), (o, None, -z), (half, None, -z + bevel), (half, None, z - bevel), (o, None, z), (None, hole + lip, z)]
    if lip > 0: rows += [(None, hole, z - lip), (None, hole, -z + lip)]
    def fn(bm):
        loops = [[bm.verts.new(polar(a, r if h is None else edge(a, h), t)) for a in angles] for h, r, t in rows]
        for p, q in zip(loops, loops[1:] + loops[:1]):
            for i in range(len(angles)): j = (i + 1) % len(angles); bm.faces.new((p[i], p[j], q[j], q[i]))
    b.add(fn, Matrix.Translation(V(at)))

def slab(b, points, depth, at=(0, 0, 0), axis='Z', bevel=0.02, rot=None):
    """The kit's prism, but only its square edges get a chamfer: slight bends in the outline stay crisp, and it is cheaper."""
    place = {'Z': lambda a, b, t: (a, b, t), 'X': lambda a, b, t: (t, b, a), 'Y': lambda a, b, t: (a, t, b)}[axis]
    def fn(bm):
        f = bm.faces.new([bm.verts.new(place(u, v, -depth / 2)) for u, v in points])
        made = bmesh.ops.extrude_face_region(bm, geom=[f])
        bmesh.ops.translate(bm, vec=place(0, 0, depth), verts=[v for v in made['geom'] if isinstance(v, bmesh.types.BMVert)])
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bm.normal_update()
        if bevel > 0: bmesh.ops.bevel(bm, geom=[e for e in bm.edges if e.calc_face_angle(0) > 1.0], offset=bevel, segments=1, affect='EDGES', profile=0.5)
    b.add(fn, (rot.to_4x4() if rot else Matrix.Identity(4)) @ Matrix.Translation(V(at)))

def arm(b, angle, outline, width, bevel=0.02):
    """A flat outline of (radius, z) points given a width, standing at an angle round the facing axis."""
    slab(b, outline, width, axis='Y', bevel=bevel, rot=turn(angle))

def face_ring(b, inner, outer, z, segs=24, out=1):
    """A thin painted ring lying on a face that looks along +Z (out=1) or -Z (out=-1)."""
    b.lathe([(inner, z), (outer, z), ((inner + outer) / 2, z - out * 0.02)], segs=segs)

def rim(b, inner, outer, low, high, bevel=0.025, segs=18):
    """A ring chamfered only on its outer front edge: cheap, for rings whose back isn't seen."""
    b.lathe([(inner, low), (outer, low), (outer, high - bevel), (outer - bevel, high), (inner, high)], segs=segs)

SIX = [Matrix.Rotation(k * PI / 2, 4, 'Y') for k in range(4)] + [Matrix.Rotation(s * PI / 2, 4, 'X') for s in (-1, 1)]      # turns +Z to each face
CORNERS = [V(x, y, z) for x in (-1, 1) for y in (-1, 1) for z in (-1, 1)]

def six(b, make):
    """Builds something standing on the +Z face, and again on the other five."""
    one = Builder("one", b.look, None)
    make(one)
    me = bpy.data.meshes.new("one"); one.bm.to_mesh(me); one.bm.free()
    for m in SIX: b.add(lambda bm: bm.from_mesh(me), m)
    bpy.data.meshes.remove(me)

# ------------------------------------------------------------------ Thruster: a combustion chamber braced in an open cage, its bell out of the back
def thruster():
    p = Part("Thruster", tint=(0.44, 0.40, 0.38), paint=(0.85, 0.36, 0.10), glow=(1.0, 0.42, 0.10), reach=(0, 0, 0.24, 0))
    holed(p.frame, 0.49, 0.405, 0.13, at=(0, 0, 0.415), bevel=0.028, cut=0.13)         # the thrust frame at the front, and the one that holds the bell
    holed(p.frame, 0.49, 0.405, 0.13, at=(0, 0, -0.425), bevel=0.028, cut=0.13)
    for a in DIAGONALS:                                                                # four posts between them, and a brace from each to the throat
        p.frame.box((0.14, 0.12, 0.74), at=polar(a, 0.545, 0.0), bevel=0.025, rot=turn(a))
        p.paint.box((0.155, 0.135, 0.13), at=polar(a, 0.545, 0.19), rot=turn(a))
        p.steel.rod(polar(a, 0.52, 0.04), polar(a, 0.16, -0.17), 0.032, 6)
        for z in (0.481, -0.481): p.dark.box((0.10, 0.20, 0.028), at=polar(a, 0.535, z), rot=turn(a))      # armour on the corners, bolted
        p.steel.bolts([polar(a, 0.535, 0.492), polar(a, 0.535, -0.492)], 0.036, 0.016)
    # the front: the injector head in the thrust frame's opening, with its manifold, feeds and the propellant inlet
    p.dark.lathe([(0, 0.27), (0.41, 0.27), (0.41, 0.35), (0.37, 0.35), (0.33, 0.32), (0, 0.32)], segs=20)
    p.steel.lathe([(0, 0.32), (0.22, 0.32), (0.22, 0.36), (0.17, 0.42), (0.10, 0.44), (0, 0.44)], segs=20)
    p.copper.torus(0.285, 0.04, at=(0, 0, 0.36), segs=20, rings=5)
    p.dark.ring(0.055, 0.11, 0.06, at=(0, 0, 0.46), segs=12, bevel=0.015)
    for a in SIDES:
        p.copper.rod(polar(a, 0.27, 0.365), polar(a, 0.10, 0.45), 0.03, 6)
        p.paint.box((0.07, 0.17, 0.09), at=polar(a, 0.39, 0.37), rot=turn(a))      # clamps that hold the head in the frame
    # the chamber, its cooling coils and the throat
    p.steel.lathe([(0, 0.28), (0.24, 0.28), (0.24, 0.02), (0.12, -0.13), (0.12, -0.20), (0, -0.20)], segs=16)
    for z in (0.21, 0.13, 0.05): p.copper.ring(0.23, 0.30, 0.05, at=(0, 0, z), segs=16)
    p.dark.ring(0.11, 0.19, 0.07, at=(0, 0, -0.17), segs=16, bevel=0.015)
    for a in SIDES:                                                                    # feed lines from the plate down to the throat
        p.copper.pipe([polar(a, 0.37, 0.28), polar(a, 0.37, -0.08), polar(a, 0.17, -0.17)], 0.028, segs=6)
    # the bell, with its stiffening bands
    p.dark.lathe([(0.12, -0.19), (0.19, -0.28), (0.28, -0.46), (0.35, -0.735), (0.315, -0.735), (0.245, -0.46), (0.15, -0.28), (0.09, -0.19)], segs=20)
    p.steel.ring(0.32, 0.37, 0.04, at=(0, 0, -0.70), segs=20, bevel=0.012)
    p.steel.ring(0.28, 0.325, 0.03, at=(0, 0, -0.55), segs=20)
    nozzle = p.piece("Nozzle", "glow")                                                 # lit throat ring: the game turns it red when the exhaust is blocked
    nozzle.ring(0.155, 0.225, 0.03, at=(0, 0, -0.39), segs=20)
    p.steel.ring(0.09, 0.16, 0.03, at=(0, 0, -0.34), segs=16)
thruster()

# ------------------------------------------------------------------ Photon thruster: a laser on an optical bench, a bright crystal in the middle. A square mount
# bolts it to the ship and four corner beams fill the block out, so it sits flat on its front or its side; only the end the light leaves by is round.
def photon_thruster():
    p = Part("PhotonThruster", tint=(0.42, 0.41, 0.36), paint=(0.96, 0.78, 0.26), glow=(0.35, 0.68, 1.0), glow_strength=1.2)
    lit = p.piece("Lit", "glow")
    # the mount: a thick square plate, its mating face bolted at the corners round the power inlet
    holed(p.frame, 0.484, 0.31, 0.17, at=(0, 0, 0.407), cut=0.10, bevel=0.028, lip=0.02)
    p.dark.cyl(0.32, 0.13, at=(0, 0, 0.39), segs=16)
    p.steel.bolts([polar(a, 0.52, 0.490) for a in DIAGONALS], 0.05, 0.018)
    p.steel.ring(0.09, 0.16, 0.04, at=(0, 0, 0.455), segs=16)
    p.copper.cyl(0.095, 0.03, at=(0, 0, 0.45), segs=12)
    for a in SIDES: p.paint.box((0.02, 0.50, 0.055), at=polar(a, 0.484, 0.40), rot=turn(a))      # a painted bar on each side of it
    for a in DIAGONALS:                                                                # the corner beams, bending in to the round end
        arm(p.frame, a, [(0.45, 0.36), (0.615, 0.36), (0.615, -0.12), (0.49, -0.37), (0.37, -0.37), (0.37, -0.31), (0.49, -0.07)], 0.14, bevel=0.022)
        p.dark.box((0.02, 0.075, 0.30), at=polar(a, 0.612, 0.09), rot=turn(a))
    p.frame.ring(0.35, 0.49, 0.14, at=(0, 0, -0.42), segs=24, bevel=0.03)              # the round end, with its painted band
    p.paint.lathe([(0.498, -0.45), (0.498, -0.39), (0.46, -0.42)], segs=24)
    face_ring(p.paint, 0.345, 0.39, -0.496, out=-1)
    p.steel.bolts([polar(a, 0.44, -0.492) for a in DIAGONALS], 0.036, 0.015)
    for a in DIAGONALS: p.steel.rod(polar(a, 0.36, 0.34), polar(a, 0.36, -0.36), 0.036, 8)      # the optical bench's rods
    for z in (0.20, -0.20):                                                            # two holders ride on them
        p.frame.ring(0.12, 0.25, 0.09, at=(0, 0, z), segs=16, bevel=0.02)
        for a in DIAGONALS: p.dark.box((0.20, 0.12, 0.10), at=polar(a, 0.33, z), rot=turn(a))
    # the crystal between the holders, with its flash tubes
    lit.cyl(0.13, 0.36, segs=6)
    for a in DIAGONALS: p.steel.rod(polar(a, 0.20, 0.17), polar(a, 0.20, -0.17), 0.02, 6)
    p.steel.cyl(0.14, 0.12, at=(0, 0, 0.28), segs=12)
    # the back: painted cooling discs, and the aperture the beam leaves by
    for z, r in ((-0.265, 0.24), (-0.315, 0.28)): p.paint.ring(0.10, r, 0.036, at=(0, 0, z), segs=20)
    p.dark.lathe([(0, -0.33), (0.36, -0.33), (0.36, -0.45), (0.33, -0.45), (0.26, -0.42), (0, -0.40)], segs=24)
    nozzle = p.piece("Nozzle", "dark")                                                 # turns red when blocked
    nozzle.lathe([(0.155, -0.40), (0.26, -0.40), (0.26, -0.48), (0.24, -0.50), (0.21, -0.50), (0.155, -0.44)], segs=20)
    for a in around(8): p.steel.box((0.07, 0.035, 0.05), at=polar(a, 0.29, -0.445), rot=turn(a))
    lit.dome(0.15, -0.05, at=(0, 0, -0.405), segs=20, rings=3)
photon_thruster()

# ------------------------------------------------------------------ Moovium thruster: a pearl squeezed between two magnet cones, in four heavy yokes
def moovium_thruster():
    p = Part("MooviumThruster", tint=(0.47, 0.38, 0.42), paint=(0.97, 0.84, 0.90), glow=(1.0, 0.48, 0.78), glow_strength=1.2)
    lit = p.piece("Lit", "glow")
    YOKE = [(0.34, 0.482), (0.48, 0.482), (0.595, 0.36), (0.595, -0.36), (0.48, -0.482), (0.34, -0.482), (0.34, -0.36), (0.42, -0.27), (0.42, 0.27), (0.34, 0.36)]
    for a in DIAGONALS:                                                                # the yokes: thick C-shaped clamps from the front collar to the back one
        arm(p.frame, a, YOKE, 0.20, bevel=0.028)
        p.paint.box((0.03, 0.11, 0.44), at=polar(a, 0.594, 0), rot=turn(a))            # a pearly plate down each back
        for s in (-1, 1): p.dark.box((0.20, 0.23, 0.07), at=polar(a, 0.485, s * 0.29), bevel=0.012, rot=turn(a))      # and dark straps round it
    for s in (-1, 1):
        p.frame.ring(0.29, 0.43, 0.14, at=(0, 0, s * 0.42), segs=20, bevel=0.03)       # the collars
        face_ring(p.paint, 0.31, 0.35, s * 0.494, segs=20, out=s)
        # two magnet cones, thick windings on each, their tips on the pearl
        p.dark.lathe([(0, s * 0.37), (0.35, s * 0.37), (0.35, s * 0.33), (0.12, s * 0.15), (0, s * 0.15)], segs=20)
        for d, r in ((0.305, 0.38), (0.225, 0.29)): p.copper.ring(0.14, r, 0.065, at=(0, 0, s * d), segs=20, bevel=0.015)
    lit.ball(0.175, segs=12)                                                           # the pearl, in its cage of hoops
    for a in (0, PI / 2): p.dark.ring(0.185, 0.225, 0.04, segs=14, direction=(math.cos(a), math.sin(a), 0))
    # the front: a great milky lens in a stepped collar
    p.dark.lathe([(0, 0.36), (0.31, 0.36), (0.31, 0.46), (0.28, 0.46), (0.23, 0.40), (0, 0.40)], segs=20)
    p.frame.ring(0.19, 0.24, 0.07, at=(0, 0, 0.43), segs=20, bevel=0.015)
    lit.dome(0.195, 0.085, at=(0, 0, 0.41), segs=20, rings=3)
    # the back: the aperture, heavy, with three focusing vanes
    nozzle = p.piece("Nozzle", "dark")                                                 # turns red when blocked
    nozzle.lathe([(0.15, -0.38), (0.31, -0.38), (0.31, -0.46), (0.27, -0.50), (0.22, -0.50), (0.15, -0.42)], segs=20)
    lit.dome(0.155, -0.06, at=(0, 0, -0.385), segs=20, rings=3)
    for a in around(3, PI / 2): p.frame.box((0.17, 0.05, 0.05), at=polar(a, 0.19, -0.465), rot=turn(a))
moovium_thruster()

# ------------------------------------------------------------------ Propellant omni-thruster: one chamber feeding six small bells, in a cube of beams
def propellant_omni():
    p = Part("PropellantOmniThruster", tint=(0.44, 0.40, 0.38), paint=(0.85, 0.36, 0.10), glow=(1.0, 0.42, 0.10))
    e, h, c = 0.435, 0.05, 0.02                                                        # the twelve beams: chamfered, between the corner blocks
    beam = [(e - h, e - h + c), (e - h, e + h - c), (e - h + c, e + h), (e + h - c, e + h), (e + h, e + h - c), (e + h, e - h + c), (e + h - c, e - h), (e - h + c, e - h)]
    for axis in 'XYZ':
        for sa in (-1, 1):
            for sb in (-1, 1): p.frame.prism([(a * sa, b * sb) for a, b in beam], 0.76, axis=axis)
    for q in CORNERS:
        p.paint.box((0.17, 0.17, 0.17), at=q * 0.41, bevel=0.035)
        p.steel.rod(q * 0.09, q * 0.37, 0.03, 6)                                       # braces that hold the chamber
    p.steel.ball(0.20, segs=12)
    six(p.copper, lambda b: b.ring(0.08, 0.15, 0.05, at=(0, 0, 0.205), segs=10))
    def bell(b):
        b.lathe([(0.075, 0.18), (0.10, 0.27), (0.19, 0.46), (0.155, 0.46), (0.07, 0.27)], segs=14)
        for a in SIDES: b.box((0.24, 0.06, 0.05), at=polar(a, 0.30, 0.435), rot=turn(a))          # held in its face by four arms
    six(p.dark, bell)
    six(p.steel, lambda b: b.lathe([(0.16, 0.44), (0.21, 0.44), (0.205, 0.49), (0.155, 0.49)], segs=14))
    nozzle = p.piece("Nozzle", "glow")                                                 # lit rings: turn red when blocked
    six(nozzle, lambda b: b.lathe([(0.055, 0.33), (0.118, 0.33), (0.09, 0.31)], segs=14))
propellant_omni()

# ------------------------------------------------------------------ Photon omni-thruster: six round lenses on rods round one crystal
def photon_omni():
    p = Part("PhotonOmniThruster", tint=(0.42, 0.41, 0.36), paint=(0.96, 0.78, 0.26), glow=(0.35, 0.68, 1.0), glow_strength=1.2)
    lit = p.piece("Lit", "glow")
    six(p.frame, lambda b: rim(b, 0.21, 0.335, 0.38, 0.49, 0.035))      # a lens ring on every face
    six(p.paint, lambda b: face_ring(b, 0.215, 0.255, 0.4945, segs=18))
    def holder(b):
        b.lathe([(0, 0.17), (0.10, 0.17), (0.22, 0.39), (0.22, 0.45), (0, 0.425)], segs=14)      # the cone its light comes up
    six(p.dark, holder)
    six(p.steel, lambda b: b.ring(0.13, 0.175, 0.06, at=(0, 0, 0.445), segs=14))
    six(lit, lambda b: b.dome(0.135, 0.06, at=(0, 0, 0.43), segs=14, rings=2))
    for a in range(3):                                                                 # rods between neighbouring rings
        for sa in (-1, 1):
            for sb in (-1, 1):
                for t in (-0.12, 0.12):
                    u, v = [0, 0, 0], [0, 0, 0]
                    u[a], u[(a + 1) % 3], u[(a + 2) % 3] = t, sa * 0.42, sb * 0.24
                    v[a], v[(a + 1) % 3], v[(a + 2) % 3] = t, sa * 0.24, sb * 0.42
                    p.steel.rod(u, v, 0.028, 6)
    lit.add(lambda bm: bmesh.ops.create_icosphere(bm, subdivisions=1, radius=0.17))      # the crystal, seen through the eight corners
photon_omni()

# ------------------------------------------------------------------ Moovium omni-thruster: a pearl in a heavy cage of slanted yokes, six wound lens barrels
def moovium_omni():
    p = Part("MooviumOmniThruster", tint=(0.47, 0.38, 0.42), paint=(0.97, 0.84, 0.90), glow=(1.0, 0.48, 0.78), glow_strength=1.2)
    lit = p.piece("Lit", "glow")
    OUTER, INNER, W, C = 0.59, 0.46, 0.09, 0.022                                       # the yokes lie along the cube's edges, turned to face out
    section = [(INNER, -W), (OUTER - C, -W), (OUTER, -W + C), (OUTER, W - C), (OUTER - C, W), (INNER, W)]
    far, near = (OUTER + W) * math.sqrt(0.5) - 0.012, (OUTER - W) * math.sqrt(0.5)
    for axis in 'XYZ':
        for a in DIAGONALS:
            c, s = math.cos(a), math.sin(a)
            p.frame.prism([(r * c - t * s, r * s + t * c) for r, t in section], 2 * near + 0.02, axis=axis)
            p.paint.prism([(r * c - t * s, r * s + t * c) for r, t in ((0.57, -0.045), (0.602, -0.045), (0.602, 0.045), (0.57, 0.045))], 0.36, axis=axis)      # a pearly plate on each
    for q in CORNERS:                                                                  # the knuckle where three meet, and an arm from it to the pearl
        out = [V(far, near, near), V(near, far, near), V(near, near, far)]
        def knuckle(bm):
            for k in (1.0, 0.72):
                for o in out: bm.verts.new((o.x * q.x * k, o.y * q.y * k, o.z * q.z * k))
            bmesh.ops.convex_hull(bm, input=bm.verts)
        p.frame.add(knuckle)
        p.dark.rod(q * 0.10, q * 0.31, 0.05, 6)
        p.steel.lathe([(0, -0.02), (0.05, -0.02), (0.05, 0.012), (0, 0.012)], at=q * ((far + 2 * near) / 3), segs=6, direction=q)          # its bolt
    six(p.frame, lambda b: rim(b, 0.18, 0.265, 0.40, 0.496))
    def barrel(b):
        b.lathe([(0, 0.18), (0.15, 0.18), (0.15, 0.39), (0.185, 0.45), (0, 0.42)], segs=14)
        for a in SIDES: b.box((0.12, 0.11, 0.055), at=polar(a, 0.305, 0.4325), rot=turn(a))          # clamps that hold it to the yokes
    six(p.dark, barrel)
    six(p.copper, lambda b: b.lathe([(0.14, 0.225), (0.205, 0.225), (0.205, 0.29), (0.245, 0.30), (0.245, 0.37), (0.14, 0.37)], segs=12))      # windings
    six(lit, lambda b: b.dome(0.15, 0.062, at=(0, 0, 0.43), segs=14, rings=2))
    lit.ball(0.20, segs=12)
moovium_omni()

# ------------------------------------------------------------------ Gyroscope: a heavy flywheel in nested gimbal rings, in a cradle
def gyroscope():
    p = Part("Gyroscope", tint=(0.39, 0.35, 0.50), paint=(0.46, 0.20, 0.88), glow=(0.62, 0.38, 1.0), glow_strength=1.2)
    C = V(0, 0.06, 0)
    # the cradle: a base, and two uprights that carry the outer ring
    p.dark.box((0.98, 0.09, 0.98), at=(0, -0.453, 0), bevel=0.025)
    p.frame.ring(0.24, 0.40, 0.05, at=(0, -0.40, 0), axis='Y', segs=16, bevel=0.015)
    p.steel.bolts([(sx * 0.41, -0.40, sz * 0.41) for sx in (-1, 1) for sz in (-1, 1)], 0.045, 0.03, axis='Y')
    for s in (-1, 1):
        slab(p.frame, [(-0.40, -0.42), (0.40, -0.42), (0.40, -0.33), (0.15, 0.0), (0.15, 0.13), (0.08, 0.20), (-0.08, 0.20), (-0.15, 0.13), (-0.15, 0.0), (-0.40, -0.33)], 0.085, at=(s * 0.444, 0, 0), axis='X', bevel=0.022)
        slab(p.dark, [(-0.27, -0.34), (0.27, -0.34), (0.11, -0.12), (-0.11, -0.12)], 0.02, at=(s * 0.481, 0, 0), axis='X', bevel=0)
        for z in (-0.11, 0, 0.11): p.steel.box((0.02, 0.10, 0.035), at=(s * 0.4875, -0.26, z))                                # vents
        p.steel.cyl(0.085, 0.10, at=(s * 0.445, C.y, 0), axis='X', segs=12)            # the bearing, and the motor that turns it
        p.dark.ring(0.085, 0.115, 0.11, at=(s * 0.444, C.y, 0), axis='X', segs=12)
        for z in (-0.32, 0.32): p.paint.box((0.09, 0.05, 0.10), at=(s * 0.452, -0.375, z))
    for s in (-1, 1):                                                                  # power inlets, front and back
        p.dark.box((0.30, 0.09, 0.05), at=(0, -0.40, s * 0.44), bevel=0.012)
        p.copper.box((0.18, 0.045, 0.02), at=(0, -0.40, s * 0.468))
    # three rings, each turned on the pins of the one before
    M1 = Matrix.Rotation(math.radians(20), 3, 'X')
    n1, u1 = M1 @ V(0, 0, 1), M1 @ V(0, 1, 0)                                          # the outer ring's axis, and the pins it carries
    M2 = Matrix.Rotation(math.radians(38), 3, u1) @ M1
    n2, x2 = M2 @ V(0, 0, 1), M2 @ V(1, 0, 0)
    p.frame.ring(0.355, 0.415, 0.13, at=C, segs=28, bevel=0.018, direction=n1)
    p.paint.lathe([(0.424, -0.032), (0.424, 0.032), (0.40, 0)], at=C, segs=28, direction=n1)
    p.steel.ring(0.285, 0.335, 0.09, at=C, segs=24, bevel=0.012, direction=n2)
    for s in (-1, 1):
        p.steel.rod(C + u1 * s * 0.30, C + u1 * s * 0.37, 0.04, 8)
        p.dark.rod(C + u1 * s * 0.40, C + u1 * s * 0.432, 0.055, 8)
        p.steel.rod(C + x2 * s * 0.05, C + x2 * s * 0.30, 0.032, 8)                     # the flywheel's axle
        p.copper.rod(C + x2 * s * 0.13, C + x2 * s * 0.20, 0.065, 12)                   # its spin motors
    # the flywheel: a thick steel rim on a dark web
    p.steel.lathe([(0.165, -0.07), (0.19, -0.10), (0.24, -0.10), (0.26, -0.075), (0.26, 0.075), (0.24, 0.10), (0.19, 0.10), (0.165, 0.07)], at=C, segs=24, direction=x2)
    p.paint.ring(0.25, 0.268, 0.06, at=C, segs=24, direction=x2)
    p.dark.lathe([(0, -0.09), (0.09, -0.09), (0.11, -0.05), (0.18, -0.05), (0.18, 0.05), (0.11, 0.05), (0.09, 0.09), (0, 0.09)], at=C, segs=24, direction=x2)
    lit = p.piece("Lit", "glow")
    for s in (-1, 1): lit.ring(0.12, 0.155, 0.02, at=C + x2 * s * 0.05, segs=20, direction=x2)      # shows it is spinning
gyroscope()

# ------------------------------------------------------------------ Hyperdrive: three field coils opening like a horn round a bright spindle, the emitter in front
def hyperdrive():
    p = Part("Hyperdrive", tint=(0.085, 0.115, 0.23), paint=(0.03, 0.12, 0.60), glow=(0.08, 0.75, 1.0), glow_strength=1.2)
    lit = p.piece("Lit", "glow")
    # the engine block at the back
    holed(p.frame, 0.485, 0.30, 0.17, at=(0, 0, -0.40), cut=0.12, bevel=0.03)
    p.dark.cyl(0.31, 0.12, at=(0, 0, -0.38), segs=20)
    # three coils, wider towards the front: a casing, windings proud of it, and a lit ring on its front face
    for z, r, n in ((-0.17, 0.29, 20), (0.09, 0.37, 22), (0.36, 0.45, 26)):
        p.dark.ring(r - 0.12, r, 0.12, at=(0, 0, z), segs=n, bevel=0.02)
        p.copper.ring(r - 0.05, r + 0.025, 0.055, at=(0, 0, z), segs=n)
        lit.ring(r - 0.085, r - 0.05, 0.02, at=(0, 0, z + 0.056), segs=n)
    # four slanted spars that hold them
    for a in DIAGONALS:
        arm(p.frame, a, [(0.40, -0.36), (0.58, -0.36), (0.63, -0.16), (0.63, 0.42), (0.57, 0.488), (0.46, 0.488), (0.44, 0.44), (0.44, 0.28), (0.36, 0.0), (0.29, -0.16)], 0.10, bevel=0.02)
        p.paint.box((0.03, 0.06, 0.44), at=polar(a, 0.627, 0.13), rot=turn(a))
        for z in (0.32, 0.05): p.steel.box((0.06, 0.13, 0.06), at=polar(a, 0.545 if z > 0.2 else 0.50, z), rot=turn(a))      # clamp pins through the spar
        p.steel.bolts([polar(a, 0.53, 0.49), polar(a, 0.53, -0.487)], 0.035, 0.014)
    # the spindle: a lit core in steel collars, out to the emitter
    lit.cyl(0.08, 0.52, at=(0, 0, 0.0), segs=12)
    for z, r in ((-0.27, 0.17), (-0.04, 0.115)): p.steel.ring(0.07, r, 0.06, at=(0, 0, z), segs=14)
    p.steel.lathe([(0, 0.22), (0.10, 0.22), (0.22, 0.43), (0.25, 0.48), (0.21, 0.48), (0.12, 0.38), (0, 0.36)], segs=20)      # the emitter dish
    lit.dome(0.085, 0.09, at=(0, 0, 0.375), segs=14, rings=3)
    for a in SIDES: p.dark.box((0.13, 0.055, 0.055), at=polar(a, 0.29, 0.43), rot=turn(a))
    # the back: a round power coupling with bus bars, and a vent in each side of it
    p.copper.cyl(0.10, 0.05, at=(0, 0, -0.45), segs=14)
    p.steel.ring(0.10, 0.155, 0.06, at=(0, 0, -0.455), segs=16)
    for a in SIDES:
        p.copper.box((0.15, 0.06, 0.03), at=polar(a, 0.22, -0.445), rot=turn(a))
        p.dark.box((0.10, 0.34, 0.012), at=polar(a, 0.40, -0.487), rot=turn(a))
        for k in (-0.095, 0, 0.095): p.steel.box((0.075, 0.04, 0.01), at=polar(a, 0.40, -0.4935) + turn(a) @ V(0, k, 0), rot=turn(a))
hyperdrive()

# ------------------------------------------------------------------ Warp drive (5 x 5 x 5): four great coils round a caged green core, red nodes on the corners
def warp_drive():
    p = Part("WarpDrive", size=(5, 5, 5), tint=(0.045, 0.08, 0.06), paint=(0.05, 0.42, 0.18), glow=(0.12, 1.0, 0.38), budget=12000, glow_strength=1.2)
    lit, spark = p.piece("Lit", "glow"), p.piece("Spark", "hot")
    # two end frames and four beams between them
    for s in (-1, 1): holed(p.frame, 2.46, 1.92, 0.5, at=(0, 0, s * 2.20), cut=1.2, bevel=0.09)
    for a in DIAGONALS:
        p.frame.box((0.50, 0.70, 4.1), at=polar(a, 2.34, 0), bevel=0.09, rot=turn(a))
        p.dark.box((0.10, 0.44, 3.5), at=polar(a, 2.57, 0), bevel=0.03, rot=turn(a))              # armour down its back
        for z in (-1.5, -0.5, 0.5, 1.5):
            p.dark.box((0.40, 0.90, 0.50), at=polar(a, 2.02, z), bevel=0.05, rot=turn(a))         # a clamp round each coil
        for s in (-1, 1):                                                                         # a node on each corner, in a steel socket
            d = polar(a, 1)
            p.steel.lathe([(0, 0), (0.29, 0), (0.29, 0.14), (0.22, 0.24), (0, 0.24)], at=polar(a, 2.55, s * 2.2), segs=12, direction=d)
            spark.add(lambda bm: bmesh.ops.create_icosphere(bm, subdivisions=2, radius=0.27), Matrix.Translation(polar(a, 2.93, s * 2.2)))
            p.paint.box((0.12, 0.74, 0.30), at=polar(a, 2.55, s * 1.62), bevel=0.03, rot=turn(a))
    for a in SIDES:                                                                    # armour on the end frames, bolted, with a painted stripe
        for s in (-1, 1):
            p.dark.box((0.34, 1.60, 0.10), at=polar(a, 2.19, s * 2.425), bevel=0.03, rot=turn(a))
            p.paint.box((0.12, 0.56, 0.06), at=polar(a, 2.19, s * 2.46), rot=turn(a))
            p.steel.bolts([polar(a, 2.19, s * 2.485) + turn(a) @ V(0, k, 0) for k in (-0.6, 0.6)], 0.09, 0.025)
    # the coils: a dark casing, copper saddles round it, a lit band inside
    for z in (-1.5, -0.5, 0.5, 1.5):
        p.dark.ring(1.52, 1.90, 0.40, at=(0, 0, z), segs=32, bevel=0.07)
        lit.lathe([(1.49, z - 0.10), (1.49, z + 0.10), (1.56, z + 0.10), (1.56, z - 0.10)], segs=32)
        for k in range(4):
            for d in (-0.40, 0, 0.40):
                a = k * PI / 2 + d
                p.copper.box((0.54, 0.46, 0.50), at=polar(a, 1.77, z), bevel=0.05, rot=turn(a))
    # the core: a bright ball in a steel cage, held by prongs from the front frame and a pedestal from the back
    lit.ball(0.72, segs=20)
    for a in (0, PI / 2): p.steel.ring(0.80, 0.93, 0.13, segs=24, direction=(math.cos(a), math.sin(a), 0))
    for z, r in ((0.55, 0.78), (-0.55, 0.78)): p.steel.torus(r, 0.075, at=(0, 0, z), segs=24, rings=5)
    for a in DIAGONALS:
        arm(p.frame, a, [(2.05, 2.40), (2.05, 1.98), (1.35, 0.62), (0.92, 0.42), (0.84, 0.58), (1.12, 0.86), (1.62, 2.02), (1.80, 2.40)], 0.30, bevel=0.05)
        p.steel.ball(0.15, at=polar(a, 0.86, 0.50), segs=8)
    p.dark.lathe([(0, -0.72), (0.40, -0.72), (0.52, -0.95), (0.52, -1.3), (0.95, -2.1), (0, -2.1)], segs=24)
    for z in (-1.0, -1.18): p.copper.ring(0.40, 0.66, 0.11, at=(0, 0, z), segs=24, bevel=0.025)
    # the back: a closed plate with a power coupling, bus bars and vents
    p.dark.cyl(1.95, 0.24, at=(0, 0, -2.2), segs=36)
    p.steel.ring(0.42, 0.66, 0.20, at=(0, 0, -2.38), segs=24, bevel=0.05)
    p.copper.cyl(0.43, 0.12, at=(0, 0, -2.36), segs=24)
    for a in DIAGONALS: p.copper.box((1.15, 0.22, 0.12), at=polar(a, 1.22, -2.35), bevel=0.03, rot=turn(a))
    for a in SIDES:
        for k in range(4): p.steel.box((0.12, 0.95 - abs(k - 1.5) * 0.1, 0.08), at=polar(a, 0.95 + k * 0.24, -2.34), bevel=0.0, rot=turn(a))
warp_drive()

finish("drives")
