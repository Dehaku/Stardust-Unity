"""
Stardust: finds faces that flicker (z-fight) in the part models: two pieces of a part whose faces lie less than 4.5 mm apart in the same plane, facing the
same way, overlapping, and in sight (PARTSTYLE.md, rule 11). Run headless on exported files:
  blender -b --factory-startup --python Blender/flicker_check.py -- Assets/Prefabs/Stardust/Models/Parts_tools.fbx [more.fbx ...]
Prints a FLICK line for each: part, the two pieces, the way they face, area in square metres, gap in metres, and where, in Unity's part space.
The engine site's buildings are seen from much farther: put gap=0.1 before the files (site_kit.py).
A gap of 0 with an area over 0.001 always shows. Slivers of a few square centimetres 2 mm or more apart are fine.
"""
import bpy, sys
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from collections import defaultdict
def clip(sub, tri):
    out = sub
    for i in range(3):
        a, b = tri[i], tri[(i+1)%3]; inp, out = out, []
        if not inp: return []
        side = lambda p: (b[0]-a[0])*(p[1]-a[1])-(b[1]-a[1])*(p[0]-a[0])
        for j in range(len(inp)):
            p, q = inp[j], inp[(j+1)%len(inp)]; sp, sq = side(p), side(q)
            if sp >= 0: out.append(p)
            if (sp >= 0) != (sq >= 0): t = sp/(sp-sq); out.append((p[0]+(q[0]-p[0])*t, p[1]+(q[1]-p[1])*t))
    return out
def area(p): return sum(p[i][0]*p[(i+1)%len(p)][1]-p[(i+1)%len(p)][0]*p[i][1] for i in range(len(p)))/2 if len(p) > 2 else 0
dirs = [Vector((x,y,z)).normalized() for x in (-1,0,1) for y in (-1,0,1) for z in (-1,0,1) if x or y or z]
ARGS = sys.argv[sys.argv.index('--')+1:]
GAP = next((float(a[4:]) for a in ARGS if a.startswith('gap=')), 0.0045)
for path in [a for a in ARGS if not a.startswith('gap=')]:
    for o in list(bpy.data.objects): bpy.data.objects.remove(o, do_unlink=True)
    bpy.ops.import_scene.fbx(filepath=path)
    names = sorted(o.name for o in bpy.data.objects if o.type == 'MESH')
    groups = defaultdict(list)
    for n in names:
        frames = [m[:-5] for m in names if m.endswith('Frame') and n.startswith(m[:-5])]
        groups[max(frames, key=len) if frames else n].append(bpy.data.objects[n])
    for part, obs in groups.items():
        tris = []; V = []; F = []
        for o in obs:
            me = o.data; me.calc_loop_triangles(); mw = o.matrix_world; base = len(V); V += [mw @ v.co for v in me.vertices]
            for t in me.loop_triangles:
                p = [V[base+i] for i in t.vertices]; n = (p[1]-p[0]).cross(p[2]-p[0])
                if n.length < 1e-9: continue
                F.append([base+i for i in t.vertices]); tris.append((o.name, p, n.normalized()))
        size = max(max(v[i] for v in V)-min(v[i] for v in V) for i in range(3)); k = max(1, size)
        bvh = BVHTree.FromPolygons(V, F)
        bins = defaultdict(list)
        for i,(o,p,n) in enumerate(tris): bins[tuple(round(c*20) for c in n)].append(i)
        found = defaultdict(lambda: [0, 9, None])
        for b in bins.values():
            ds = sorted((tris[i][2].dot(tris[i][1][0]), i) for i in b)
            for a in range(len(ds)):
                for c in range(a+1, len(ds)):
                    if ds[c][0]-ds[a][0] > GAP + 0.0155: break
                    i, j = ds[a][1], ds[c][1]
                    if tris[i][0] == tris[j][0] or tris[i][2].dot(tris[j][2]) < 0.9998: continue
                    n = tris[i][2]; gap = abs(n.dot(tris[j][1][0]-tris[i][1][0]))
                    if gap > GAP: continue
                    u = n.orthogonal().normalized(); w = n.cross(u); f = lambda P: [(u.dot(q), w.dot(q)) for q in P]
                    pol = clip(f(tris[i][1]), f(tris[j][1])); A = area(pol)
                    if A < 1e-4*k*k*0.3: continue
                    m = (sum(q[0] for q in pol)/len(pol), sum(q[1] for q in pol)/len(pol))
                    at = u*m[0]+w*m[1]+n*(max(n.dot(tris[i][1][0]), n.dot(tris[j][1][0]))+0.0004*k)
                    if not any(d.dot(n) > 0.3 and bvh.ray_cast(at, d)[0] is None for d in dirs): continue
                    e = found[tuple(sorted((tris[i][0], tris[j][0]))), tuple(round(x,1) for x in n)]; e[0] += A; e[1] = min(e[1], gap); e[2] = e[2] or at
        for (pair, n), (A, g, at) in sorted(found.items()):
            u = lambda v: tuple(round(x, 3) for x in (-v[0], v[2], -v[1]))
            print(f"FLICK {part:20} {pair[0][len(part):]:10} {pair[1][len(part):]:10} facing {u(Vector(n))} area {A:.4f} gap {g:.4f} at {u(at)}")
    print("DONE", path)
