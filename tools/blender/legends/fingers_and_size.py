# Ajoute les doigts (3 phalanges par doigt, poids pris sur la main) a un modele Meshy rigge BRUT, met a l echelle et exporte.
# python blender_mcp.py fingers_and_size.py name=vesper scale=1.161 src=C:/.../meshy_rigged.glb out=C:/.../assets/legends/vesper/vesper.glb
import bpy, mathutils, heapq
from mathutils import Vector

NAME = "{{name}}"
SCALE = {{scale}}
SRC = r"{{src}}"
OUT = r"{{out}}"

for o in list(bpy.data.objects): bpy.data.objects.remove(o)
for d in (bpy.data.meshes, bpy.data.armatures, bpy.data.materials, bpy.data.images, bpy.data.cameras):
    for x in list(d): d.remove(x)
with ctx(): bpy.ops.import_scene.gltf(filepath=SRC)
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
me = next(o for o in bpy.data.objects if o.type == 'MESH' and o.parent == arm)
M = me.matrix_world.copy()
AW = arm.matrix_world.copy()
report = {}

verts = me.data.vertices
wpos = [M @ v.co for v in verts]

# graph merged by position (UV seams split vertices)
key_of = {}
node = [0] * len(verts)
for i, p in enumerate(wpos):
    k = (round(p.x, 5), round(p.y, 5), round(p.z, 5))
    node[i] = key_of.setdefault(k, len(key_of))
nn = len(key_of)
npos = [None] * nn
for i in range(len(verts)): npos[node[i]] = wpos[i]
adj = [set() for _ in range(nn)]
for e in me.data.edges:
    a, b = node[e.vertices[0]], node[e.vertices[1]]
    if a != b: adj[a].add(b); adj[b].add(a)


def bone_head(n): return AW @ arm.data.bones[n].head_local


FINGERS = ["Thumb", "Index", "Middle", "Ring", "Pinky"]
new_bones = []  # (name, parent, head, tail, side)
weights = {}    # vertex index -> {bone: w}

for side, sgn in (("Left", 1), ("Right", -1)):
    hand = bone_head(side + "Hand"); fore = bone_head(side + "ForeArm")
    u = (hand - fore); u.z = 0; u.normalize()
    gi = me.vertex_groups[side + "Hand"].index
    hw = {}
    for v in verts:
        for g in v.groups:
            if g.group == gi and g.weight > 0.05: hw[v.index] = g.weight
    region = {node[i] for i, w in hw.items() if w > 0.2}
    # geodesic distance from the wrist
    D = {}
    pq = []
    # seeds: the wrist end of each connected piece of the hand
    seen = set(); comps_ = []
    rmin = min((npos[n] - hand).dot(u) for n in region)
    for n0 in region:
        if n0 in seen: continue
        comp = []; st = [n0]; seen.add(n0)
        while st:
            x = st.pop(); comp.append(x)
            for y in adj[x]:
                if y in region and y not in seen: seen.add(y); st.append(y)
        comps_.append(comp)
    comp = max(comps_, key=len)
    cmin = min((npos[n] - hand).dot(u) for n in comp)
    for n in comp:
        if (npos[n] - hand).dot(u) < cmin + 0.012:
            D[n] = 0.0; pq.append((0.0, n))
    heapq.heapify(pq)
    while pq:
        d, n = heapq.heappop(pq)
        if d > D.get(n, 1e9): continue
        for m in adj[n]:
            if m not in region: continue
            nd = d + (npos[n] - npos[m]).length
            if nd < D.get(m, 1e9): D[m] = nd; heapq.heappush(pq, (nd, m))
    # merge tree (persistence)
    order = sorted(D, key=lambda n: -D[n])
    parent = {}; members = {}; top = {}; done = {}
    def find(x):
        while parent[x] != x:
            parent[x] = parent[parent[x]]; x = parent[x]
        return x
    snaps = []
    def significant(r, level):
        return len(members[r]) >= 20 and top[r] - level >= 0.022
    for n in order:
        roots = {find(m) for m in adj[n] if m in parent}
        parent[n] = n; members[n] = [n]; top[n] = D[n]; done[n] = False
        if not roots: continue
        sig = [r for r in roots if significant(r, D[n])]
        if len(sig) >= 2:
            for r in sig:
                if not done[r]:
                    snaps.append((top[r] - D[n], list(members[r]), D[n]))
        rs = list(roots) + [n]
        big = max(rs, key=lambda r: len(members[r]))
        for r in rs:
            if r == big: continue
            parent[r] = big; members[big].extend(members[r]); top[big] = max(top[big], top[r])
            done[big] = done[big] or done[r]
        if len(sig) >= 2: done[big] = True
    snaps.sort(key=lambda s: -s[0])
    report[side + "_snaps"] = [(round(s[0], 3), len(s[1])) for s in snaps[:8]]
    infos = []
    for pers, mem, level in snaps[:10]:
        pts = [npos[n] for n in mem]
        c = sum(pts, Vector()) / len(pts)
        # direction: from lowest geodesic to highest
        lo = min(mem, key=lambda n: D[n]); hi = max(mem, key=lambda n: D[n])
        a = (npos[hi] - npos[lo]).normalized()
        # refine with PCA-like power iteration
        for _ in range(8):
            acc = Vector()
            for p in pts:
                d = p - c; acc += d * d.dot(a)
            if acc.length > 0: a = acc.normalized()
        if a.dot(npos[hi] - npos[lo]) < 0: a = -a
        proj = [(p - c).dot(a) for p in pts]
        pmin, pmax = min(proj), max(proj)
        L = pmax - pmin
        def slab(t0, t1):
            sel = [p for p, s in zip(pts, proj) if t0 <= s <= t1]
            return sum(sel, Vector()) / len(sel)
        base = slab(pmin, pmin + 0.15 * L)
        tipc = slab(pmax - 0.15 * L, pmax)
        a = (tipc - base).normalized()
        tip = base + a * ((c + a * pmax - base).dot(a))
        cand = dict(mem=set(mem), base=base, tip=tip, a=a, L=(tip - base).length, ualong=(tip - hand).dot(u), lateral=(c - hand).y, pers=pers)
        ok = a.dot(u) > 0.25 and cand["ualong"] > 0.07 and len(mem) >= 22
        report.setdefault(side + "_cands", []).append((round(pers, 3), len(mem), round(a.dot(u), 2), round(cand["ualong"], 3), ok))
        if ok: infos.append(cand)
    infos = infos[:5]
    if len(infos) < 5:
        raise RuntimeError("%s %s: %d doigts trouves %s" % (NAME, side, len(infos), report[side + "_cands"]))
    thumb = min(infos, key=lambda f: f["ualong"])
    rest = sorted([f for f in infos if f is not thumb], key=lambda f: f["lateral"])  # -y = front = index side
    named = [("Thumb", thumb)] + list(zip(["Index", "Middle", "Ring", "Pinky"], rest))
    for fname, f in named:
        a = f["a"]
        if fname == "Thumb":
            knuckle = f["base"] - a * 0.10 * f["L"]
            meta0 = hand + (knuckle - hand) * 0.25
            joints = [meta0, knuckle, knuckle + (f["tip"] - knuckle) * 0.55, f["tip"]]
        else:
            T = 1.25 * f["L"]
            knuckle = f["base"] - a * 0.25 * f["L"]
            joints = [knuckle, knuckle + a * 0.45 * T, knuckle + a * 0.75 * T, f["tip"]]
        names = ["%sHand%s%d" % (side, fname, k + 1) for k in range(3)]
        par = side + "Hand"
        for k in range(3):
            new_bones.append((names[k], par, joints[k], joints[k + 1], side))
            par = names[k]
        report["%s%s" % (side, fname)] = [round(f["L"], 3), len(f["mem"])]
        # weights
        segs = [(joints[k], joints[k + 1]) for k in range(3)]
        web = f["base"]
        for vi, wH in hw.items():
            p = wpos[vi]
            s = (p - joints[0]).dot(a)
            inside = node[vi] in f["mem"]
            if fname == "Thumb":
                # thumb set covers metacarpal area; palm near the metacarpal gets a share
                ax = (joints[1] - joints[0]).normalized(); L0 = (joints[1] - joints[0]).length
                t = (p - joints[0]).dot(ax)
                lat = ((p - joints[0]) - ax * t).length
                if inside:
                    frac = 1.0
                elif 0 <= t <= L0 * 1.1 and lat < 0.022:
                    frac = 0.55 * max(0.0, min(1.0, t / L0)) * max(0.0, 1 - lat / 0.022)
                else:
                    continue
            else:
                sw = (web - joints[0]).dot(a)
                lat = ((p - joints[0]) - a * s).length
                if inside:
                    frac = max(0.5, min(1.0, 0.5 + (s - sw) / 0.02))
                elif 0 < s < sw + 0.005 and lat < 0.013:
                    frac = 0.5 * max(0.0, min(1.0, s / max(sw, 1e-3)))
                else:
                    continue
            # segment by projection on the chain, with cross-fade around the joints
            ws = {}
            for k, (h, tl) in enumerate(segs):
                ax = (tl - h); ln = ax.length; ax /= ln
                t = (p - h).dot(ax)
                ws[k] = max(0.0, min(1.0, 0.5 + t / 0.012)) * max(0.0, min(1.0, 0.5 + (ln - t) / 0.012)) if k not in (0, 2) else 0
            # simple: pick by t along joints
            tt = [(p - segs[k][0]).dot((segs[k][1] - segs[k][0]).normalized()) for k in range(3)]
            lens = [(segs[k][1] - segs[k][0]).length for k in range(3)]
            w3 = [0.0, 0.0, 0.0]
            fade = 0.008
            for k in range(3):
                lo_ = 1.0 if k == 0 else max(0.0, min(1.0, 0.5 + tt[k] / (2 * fade)))
                hi_ = 1.0 if k == 2 else max(0.0, min(1.0, 0.5 + (lens[k] - tt[k]) / (2 * fade)))
                w3[k] = lo_ * hi_
            tot = sum(w3) or 1.0
            cur = weights.setdefault(vi, {})
            if cur.get("_taken", 0) + frac > 1.0: frac = max(0.0, 1.0 - cur.get("_taken", 0))
            cur["_taken"] = cur.get("_taken", 0) + frac
            for k in range(3):
                if w3[k] > 0: cur[names[k]] = cur.get(names[k], 0) + wH * frac * w3[k] / tot
            cur[side + "Hand"] = cur.get(side + "Hand", wH) - wH * frac

# create bones
inv = AW.inverted()
bpy.context.view_layer.objects.active = arm
with ctx():
    bpy.ops.object.mode_set(mode='EDIT')
eb = arm.data.edit_bones
for name, par, h, t, side in new_bones:
    b = eb.new(name)
    b.head = inv @ h; b.tail = inv @ t
    b.parent = eb[par]; b.use_connect = False
    b.align_roll(inv.to_3x3() @ Vector((0, 0, 1)))
with ctx():
    bpy.ops.object.mode_set(mode='OBJECT')

for name, *_ in new_bones:
    if name not in me.vertex_groups: me.vertex_groups.new(name=name)
for vi, d in weights.items():
    for bn, w in d.items():
        if bn == "_taken": continue
        me.vertex_groups[bn].add([vi], max(0.0, w), 'REPLACE')

arm.scale = arm.scale * SCALE
bpy.context.view_layer.update()
zs = [(me.matrix_world @ v.co).z for v in verts]
report["height"] = round(max(zs) - min(zs), 3)
report["minz"] = round(min(zs), 3)
report["head"] = round((arm.matrix_world @ arm.data.bones["Head"].head_local).z, 3)
report["bones"] = len(arm.data.bones)

if OUT:
    with ctx():
        bpy.ops.export_scene.gltf(filepath=OUT, export_format='GLB', use_selection=False, export_animations=False,
                                  export_skins=True, export_yup=True, export_apply=False, export_cameras=False, export_lights=False)
result = report
