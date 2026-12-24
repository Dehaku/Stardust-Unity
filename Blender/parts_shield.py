"""
Stardust: the Shield generator (3 x 3 x 3), in the open-works industrial style (PARTSTYLE.md; the kit is part_kit.py). Run headless:
  blender -b --factory-startup --python Blender/parts_shield.py -- <out.fbx or -> [preview folder] [Part,Part: only these]
Its one idea: a bright core inside a globe of coils, with a shell plate held out on each side: the bubble it throws, in small.
"""
import os, sys
sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from part_kit import *

def shell(b, r0, r1, spread, direction, segs=12, rings=3):
    """A bowl-shaped plate cut from a ball round the part's middle: from r0 to r1 thick, spread radians from its centre line to its rim."""
    out = [(r1 * math.sin(spread * k / rings), r1 * math.cos(spread * k / rings)) for k in range(rings + 1)]
    inn = [(r0 * math.sin(spread * k / rings), r0 * math.cos(spread * k / rings)) for k in range(rings + 1)]
    b.lathe([(0, r0)] + inn[1:] + out[:0:-1] + [(0, r1)], segs=segs, direction=direction)

def shield_generator():
    p = Part("ShieldGenerator", size=(3, 3, 3), tint=(0.36, 0.42, 0.52), paint=(0.10, 0.45, 0.80), glow=(0.25, 0.75, 1.0), budget=9000, glow_strength=1.3)
    # the core: a steel ball in a dark cage, its light over it only while the shield is up
    p.steel.ball(0.40, segs=14)
    p.glow.ball(0.47, segs=16)
    for a in range(3):
        axis = 'XYZ'[a]
        p.dark.ring(0.44, 0.53, 0.09, axis=axis, segs=16)
    # the globe: three coils square to each other, copper in steel jackets
    for axis, r in (('X', 0.90), ('Y', 0.90), ('Z', 0.90)):
        p.copper.ring(r - 0.09, r + 0.07, 0.20, axis=axis, segs=24, bevel=0.03)
        for s in (-1, 1):
            at = [0, 0, 0]; at['XYZ'.index(axis)] = s * 0.115
            p.steel.ring(r - 0.105, r + 0.085, 0.045, at=at, axis=axis, segs=24)
    for d in ((1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)):      # where the coils cross: a clamp, and a strut in to the core
        d = V(d)
        p.steel.rod(d * 0.50, d * 0.84, 0.05, 8)
        rot = d.to_track_quat('Z', 'Y').to_matrix()
        p.dark.box((0.36, 0.36, 0.26), at=d * 0.90, bevel=0.05, rot=rot)
        # the shell plate on its post, a dark dish with a painted rim
        p.steel.rod(d * 1.0, d * 1.30, 0.085, 10)
        shell(p.dark, 1.29, 1.36, 0.36, d, segs=16, rings=2)
        c = 1.325 * math.cos(0.36)
        p.paint.ring(1.29 * math.sin(0.36) - 0.02, 1.36 * math.sin(0.36) + 0.045, 0.085, at=d * c, direction=d, segs=16)
        p.glow.dome(0.13, 0.055, at=d * 1.352, direction=d, segs=10, rings=2)
        p.steel.ring(0.12, 0.17, 0.05, at=d * 1.36, direction=d, segs=10)
        p.dark.cyl(0.125, 0.03, at=d * 1.35, axis='XYZ'[max(range(3), key=lambda i: abs(d[i]))], segs=10)
    # the cage: twelve beams and eight heavy corners, open on every side
    E, W = 1.35, 0.27
    for u in (-1, 1):
        for v in (-1, 1):
            p.frame.box((1.94, W, W), at=(0, u * E, v * E), bevel=0.045)
            p.frame.box((W, 1.94, W), at=(u * E, 0, v * E), bevel=0.045)
            p.frame.box((W, W, 1.94), at=(u * E, v * E, 0), bevel=0.045)
            for w in (-1, 1):
                c = V(u, v, w)
                p.frame.box((0.56, 0.56, 0.56), at=c * 1.208, bevel=0.09)
                # a strut from the corner to the globe, with a painted collar and a power lead beside it
                n = c.normalized()
                p.steel.rod(n * 0.90, n * 1.80, 0.07, 8)
                p.paint.rod(n * 1.42, n * 1.56, 0.11, 8)
                p.dark.ball(0.13, n * 0.94, segs=8)
                for a in range(3):                                                      # armour on the corner's three outer sides
                    at = c * 1.208; at[a] = c[a] * 1.489
                    size = [0.34, 0.34, 0.34]; size[a] = 0.02
                    p.dark.box(size, at=at)
    for s in (-1, 1):                                                                   # painted sleeves in the middle of the side beams
        for t in (-1, 1): p.paint.box((0.295, 0.30, 0.295), at=(s * E, 0, t * E), bevel=0.05)
    # the back: a power box across the lower half with its inlet and bus bars, and vents
    p.dark.box((1.90, 0.52, 0.20), at=(0, -0.98, -1.37), bevel=0.04)
    p.frame.ring(0.13, 0.22, 0.07, at=(0, -0.98, -1.455), segs=18, bevel=0.02)
    p.copper.cyl(0.135, 0.05, at=(0, -0.98, -1.46), segs=16)
    for s in (-1, 1):
        for k in range(4): p.steel.box((0.40, 0.04, 0.03), at=(s * 0.58, -0.98 + (k - 1.5) * 0.10, -1.478))
        p.copper.pipe([V(s * 0.42, -0.76, -1.32), V(s * 0.42, -0.55, -1.20), V(s * 0.30, -0.30, -0.98)], 0.055, segs=8)
shield_generator()

finish("Parts_shield")
