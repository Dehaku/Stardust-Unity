"""
Stardust: what the Celestial Engine's camp buildings (site_*.py) share, on top of part_kit.py: the open-works industrial style (PARTSTYLE.md) at building
size. Run a family headless as the parts are:
  blender -b --factory-startup --python Blender/site_survey.py -- <out.fbx or -> [preview folder] [Building,Building: only these]

SPACE: metres, in the section's own frame at the site: y = 0 is the deck and up is +Y, +Z points away from the deck's middle, -Z toward the hole, and the
building stands on (0, 0, 0). The box is SiteLayout.SizeOf's. A Site is a Part, so everything in part_kit works; the helpers below are the details every
building has the same (doors, ladders, railings, flanges), which is what tells how big it is. Each is drawn facing +Z; use `with placed(at, yaw):` to stand
anything somewhere else, turned that many degrees about up (90 turns +Z to +X, as in Unity).

FLICKER: seen from 900 m a browser's depth buffer tells apart only half a metre, from 400 m a tenth. So faces that stand out do so by 0.12 at least.
"""
import math, os, sys
from contextlib import contextmanager
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import part_kit as kit
from part_kit import *
from mathutils import Matrix, Vector

_places = [Matrix.Identity(4)]
_plain_add = kit.Builder.add
def _placed_add(self, fn, matrix=Matrix.Identity(4)): _plain_add(self, fn, _places[-1] @ matrix)
kit.Builder.add = _placed_add

@contextmanager
def placed(at=(0, 0, 0), yaw=0.0, tilt=None):
    """Everything made inside stands at `at`, turned yaw degrees about up. tilt: a rotation Matrix applied first instead of a yaw."""
    turn = tilt.to_4x4() if tilt is not None else Matrix.Rotation(math.radians(yaw), 4, 'Y')
    _places.append(_places[-1] @ Matrix.Translation(Vector(at)) @ turn)
    try: yield
    finally: _places.pop()

class Site(kit.Part):
    """A building. half_x, half_z, height: its box, from SiteLayout.SizeOf. The colours are as a Part's."""
    def __init__(self, name, half_x, half_z, height, tint, paint, glow, budget=8000, glow_strength=1.6):
        super().__init__(name, (half_x * 2, height * 2, half_z * 2), tint, paint, glow, budget=budget, glow_strength=glow_strength)
        self.height = height
    lit = property(lambda s: s.piece("Lit", "glow"))

# ---------------------------------------------------------------------------- the details they share

def plinth(p, wide, deep, tall=0.6, corner=1.2, marks=True):
    """The slab a building stands on: an eight-sided dark pad with a frame lip and yellow marks on the cut corners. Its top is at `tall`."""
    def eight(x, z, c): return [(x - c, z), (x, z - c), (x, -z + c), (x - c, -z), (-x + c, -z), (-x, -z + c), (-x, z - c), (-x + c, z)]
    x, z = wide / 2, deep / 2
    p.frame.prism(eight(x, z, corner), tall * 0.6, (0, tall * 0.3, 0), 'Y', bevel=0.08)
    p.dark.prism(eight(x - 0.3, z - 0.3, corner), tall * 0.9, (0, tall * 0.55, 0), 'Y')
    if marks:
        for sx in (-1, 1):
            for sz in (-1, 1):
                p.piece("Yellow", "yellow").box((corner * 0.95, tall * 0.25, 0.26), (sx * (x - corner / 2), tall * 0.22, sz * (z - corner / 2)), rot=Matrix.Rotation(math.radians(45 * sx * sz), 3, 'Y'))

def door(p, wide=1.5, tall=2.4):
    """A crew door standing out of a wall at z 0, its sill at y 0: frame, dark leaf, a lamp over it."""
    p.frame.box((wide + 0.7, 0.35, 0.5), (0, tall + 0.17, 0.1), 0.05)
    for s in (-1, 1): p.frame.box((0.35, tall, 0.5), (s * (wide / 2 + 0.17), tall / 2, 0.1), 0.05)
    p.dark.box((wide, tall, 0.3), (0, tall / 2, 0.02))
    p.steel.box((0.14, 0.7, 0.2), (wide * 0.3, tall * 0.48, 0.2))
    p.lit.box((wide * 0.6, 0.16, 0.2), (0, tall + 0.17, 0.4))

def ladder(p, height, wide=0.8, off=0.35, step=0.6):
    """A ladder up a wall at z 0, from y 0."""
    for s in (-1, 1): p.steel.box((0.12, height, 0.12), (s * wide / 2, height / 2, off))
    for k in range(int(height / step)): p.steel.box((wide, 0.09, 0.09), (0, (k + 0.6) * step, off))
    for y in (0.4, height - 0.4):
        for s in (-1, 1): p.dark.box((0.16, 0.16, off - 0.05), (s * wide / 2, y, (off - 0.05) / 2))

def railing(p, points, tall=1.1, every=2.0, closed=False):
    """A handrail along points (on the floor it stands on): square posts and two rails."""
    pts = [V(q) for q in points]
    runs = list(zip(pts, pts[1:] + pts[:1])) if closed else list(zip(pts, pts[1:]))
    for a, b in runs:
        n = max(1, round((b - a).length / every))
        for k in range(n + (0 if closed or b is not pts[-1] else 1)): p.steel.box((0.12, tall, 0.12), a + (b - a) * (k / n) + Vector((0, tall / 2, 0)))
        for h in (tall, tall * 0.55): p.steel.rod(a + Vector((0, h, 0)), b + Vector((0, h, 0)), 0.07, segs=4)

def flanged_pipe(p, points, radius=0.35, segs=10, look=None, collar=None):
    """A process pipe with a dark collar at each end and a ball at each bend."""
    b = look or p.steel
    b.pipe(points, radius, segs)
    pts = [V(q) for q in points]
    for end, nxt in ((pts[0], pts[1]), (pts[-1], pts[-2])):
        d = (nxt - end).normalized()
        (collar or p.dark).rod(end - d * 0.13, end + d * max(0.25, radius * 0.9), max(radius * 1.45, radius + 0.16), segs)          # past the pipe's end and clear of its side, or they flicker

def beam(b, a, c, wide, bevel=0.06):
    """A square beam from a to c."""
    a, c = V(a), V(c)
    b.box((wide, wide, (c - a).length), (a + c) / 2, bevel, (c - a).to_track_quat('Z', 'Y').to_matrix())

def truss(p, a, c, across, up, bays, chord=0.3, web=0.16, builder=None):
    """A flat lattice girder from a to c: two chords `up` apart (a vector), zigzag webs between them; `across` (a vector) makes it a box girder of two."""
    b = builder or p.frame
    a, c, up = V(a), V(c), V(up)
    for side in ([V(across) * -0.5, V(across) * 0.5] if across is not None else [Vector()]):
        lo, hi = a + side - up / 2, a + side + up / 2
        run = c - a
        beam(b, lo, lo + run, chord); beam(b, hi, hi + run, chord)
        for k in range(bays):
            f, l = run * (k / bays), run * ((k + 1) / bays)
            b.rod(*((lo + f, hi + l) if k % 2 == 0 else (hi + f, lo + l)), web, segs=4)
    if across is not None:
        for k in range(bays + 1):
            f = (c - a) * (k / bays)
            for u in (-0.5, 0.5): b.rod(a + f + up * u - V(across) / 2, a + f + up * u + V(across) / 2, web, segs=4)

def hazard(p, wide, tall, count, at=(0, 0, 0)):
    """A dark strip with slanted yellow bars, standing out of a wall at z 0."""
    x, y, z = at
    p.dark.box((wide, tall, 0.24), (x, y, z))
    s = wide / count
    for k in range(count):
        c = -wide / 2 + (k + 0.5) * s
        q = min(s * 0.25, tall * 0.5)
        p.piece("Yellow", "yellow").prism([(c - q - q / 2, -tall * 0.45), (c + q - q / 2, -tall * 0.45), (c + q + q / 2, tall * 0.45), (c - q + q / 2, tall * 0.45)], 0.16, (x, y, z + 0.18))

def finish(family):
    """The kit's finish, and nothing under the deck."""
    for part in kit.PARTS:
        for piece in part.pieces:
            if part.wanted and piece.used and min(v.co.y for v in piece.bm.verts) < -1e-3: print(f"[site] {piece.name} GOES UNDER THE DECK")
    kit.finish(family)
