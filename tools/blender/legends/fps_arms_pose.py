# Pose les bras de la legende (son .glb du depot) sur les articulations du squelette des armes FPS et sauve le maillage cuit.
# python blender_mcp.py fps_arms_pose.py name=vesper repo=C:/.../open-esport-2025 npz=C:/tmp/vesper_fps.npz
# puis : python fps_arms_glb.py C:/.../open-esport-2025 vesper C:/tmp/vesper_fps.npz
import bpy, json, struct, math
import numpy as np
from mathutils import Vector, Matrix

NAME = "{{name}}"
REPO = r"{{repo}}"
OUTNPZ = r"{{npz}}"

for o in list(bpy.data.objects): bpy.data.objects.remove(o)
for d in (bpy.data.meshes, bpy.data.armatures, bpy.data.materials, bpy.data.images, bpy.data.cameras):
    for x in list(d): d.remove(x)
with ctx(): bpy.ops.import_scene.gltf(filepath=REPO + r"\assets\legends\%s\%s.glb" % (NAME, NAME))
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
me = next(o for o in bpy.data.objects if o.type == 'MESH' and o.parent == arm)

# --- fps rig joints (bind space, glTF, cm) ---
b = open(REPO + r"\assets\characters\makehuman_test\fps_arms.glb", 'rb').read()
n = struct.unpack('<I', b[12:16])[0]; j = json.loads(b[20:20 + n]); bin_ = b[20 + n + 8:]
sk = j['skins'][0]; acc = j['accessors'][sk['inverseBindMatrices']]; bv = j['bufferViews'][acc['bufferView']]
ibm = np.frombuffer(bin_[bv.get('byteOffset', 0) + acc.get('byteOffset', 0):][:acc['count'] * 64], dtype='<f4').reshape(-1, 4, 4).transpose(0, 2, 1)
jnames = [j['nodes'][i]['name'] for i in sk['joints']]
def strip(nm):
    import re
    return re.sub(r'_\d+$', '', nm)
JP = {}
for k, nm in enumerate(jnames):
    JP[strip(nm)] = np.linalg.inv(ibm[k])[:3, 3]
def to_bl(p):  # glTF cm -> Blender m
    return Vector((p[0], -p[2], p[1])) * 0.01
def J(nm): return to_bl(JP[nm])

FMAP = {"Thumb": "thumb", "Index": "point", "Middle": "middle", "Ring": "ring", "Pinky": "pink"}
chains = {}  # legend bone -> (head target, tail target)
for side, s in (("Left", "L"), ("Right", "R")):
    chains[side + "Arm"] = (J(s + "_arm"), J(s + "_elbow"))
    chains[side + "ForeArm"] = (J(s + "_elbow"), J(s + "_wrist"))
    chains[side + "Hand"] = (J(s + "_wrist"), J(s + "_middle1"))
    for f, g in FMAP.items():
        pts = [J("%s_%s%d" % (s, g, k)) for k in (1, 2, 3)]
        pts.append(pts[2] + (pts[2] - pts[1]) * 0.85)
        for k in range(3):
            chains["%sHand%s%d" % (side, f, k + 1)] = (pts[k], pts[k + 1])

# --- pose: matrices computed directly (parent delta rotation, then minimal rotation; Y scale = length ratio) ---
inv = arm.matrix_world.inverted(); inv3 = inv.to_3x3()
for nm in chains: arm.data.bones[nm].inherit_scale = 'NONE'
def depth(nm):
    d = 0; bb = arm.data.bones[nm]
    while bb.parent: d += 1; bb = bb.parent
    return d
delta = {}
for nm in sorted(chains, key=depth):
    bone = arm.data.bones[nm]; pb = arm.pose.bones[nm]
    h, t = chains[nm]
    h = inv @ h; t = inv @ t; d = (t - h)
    R = bone.matrix_local.to_3x3().normalized()
    pd = delta.get(bone.parent.name, Matrix.Identity(3)) if bone.parent else Matrix.Identity(3)
    R1 = pd @ R
    q = R1.col[1].normalized().rotation_difference(d.normalized())
    rot = q.to_matrix() @ R1
    if nm.endswith("Hand"):
        side = nm[:-4]; s_ = "L" if side == "Left" else "R"
        across_rest = (arm.data.bones[side + "HandPinky1"].head_local - arm.data.bones[side + "HandIndex1"].head_local)
        cur = rot @ (R.inverted() @ across_rest)
        want = inv3 @ (J(s_ + "_pink1") - J(s_ + "_point1"))
        ax = d.normalized()
        c1 = (cur - ax * cur.dot(ax)).normalized(); w1 = (want - ax * want.dot(ax)).normalized()
        ang = math.atan2(ax.dot(c1.cross(w1)), c1.dot(w1))
        rot = Matrix.Rotation(ang, 3, ax) @ rot
    delta[nm] = rot @ R.inverted()
    sy = d.length / bone.length
    pb.matrix = Matrix.Translation(h) @ rot.to_4x4() @ Matrix.Diagonal((1, sy, 1, 1))
    bpy.context.view_layer.update()

# --- arm vertices: drop the weights of the other bones (unposed), or they pull the vertex back toward the body ---
gname0 = {g.index: g.name for g in me.vertex_groups}
ARMSET = set(chains)
strip_groups = {}
for v in me.data.vertices:
    tot = sum(g.weight for g in v.groups); armw = sum(g.weight for g in v.groups if gname0[g.group] in ARMSET)
    if tot > 0 and armw / tot >= 0.6:
        for g in v.groups:
            if gname0[g.group] not in ARMSET: strip_groups.setdefault(g.group, []).append(v.index)
for gi, vs in strip_groups.items(): me.vertex_groups[gi].remove(vs)
bpy.context.view_layer.update()

# --- bake ---
dg = bpy.context.evaluated_depsgraph_get()
ev = me.evaluated_get(dg)
m = ev.to_mesh()
M = me.matrix_world
P = np.array([tuple(M @ v.co) for v in m.vertices], dtype=np.float64)
mesh0 = me.data
# weights per vertex (original groups)
gname = {g.index: g.name for g in me.vertex_groups}
ARMBONES = set(chains)
def fps_joint(bn):
    side = "L" if bn.startswith("Left") else "R"
    side_name = "Left" if side == "L" else "Right"
    if bn in (side_name + "Shoulder", side_name + "Arm"): return side + "_arm"
    if bn == side_name + "ForeArm": return side + "_elbow"
    if bn == side_name + "Hand": return side + "_wrist"
    for f, g in FMAP.items():
        if bn.startswith(side_name + "Hand" + f): return "%s_%s%s" % (side, g, bn[-1])
    return None
jindex = {strip(nm): k for k, nm in enumerate(jnames)}
keep = np.zeros(len(mesh0.vertices), bool)
VJ = np.zeros((len(mesh0.vertices), 4), np.uint16); VW = np.zeros((len(mesh0.vertices), 4), np.float32)
for v in mesh0.vertices:
    tot = 0.0; armw = 0.0; acc_ = {}
    for g in v.groups:
        bn = gname[g.group]; tot += g.weight
        if bn in ARMBONES:
            armw += g.weight
            jn = fps_joint(bn)
            acc_[jn] = acc_.get(jn, 0) + g.weight
    if tot <= 0 or armw / tot < 0.75: continue
    if any(g2 for g2 in acc_ if g2.endswith("_arm")) and acc_.get(("L" if P[v.index][0] > 0 else "R") + "_arm", 0) / armw > 0.85:
        pass
    keep[v.index] = True
    items = sorted(acc_.items(), key=lambda kv: -kv[1])[:4]
    s = sum(w for _, w in items)
    for k, (jn, w) in enumerate(items):
        VJ[v.index, k] = jindex[jn]; VW[v.index, k] = w / s
# triangles kept when all corners are arm vertices; split by (vertex, uv)
uvl = m.uv_layers.active.data
m.calc_loop_triangles()
corner_n = m.corner_normals
key_index = {}; pos = []; nor = []; uvs = []; jj = []; ww = []; idx = []
for tri in m.loop_triangles:
    vs = tri.vertices
    if not (keep[vs[0]] and keep[vs[1]] and keep[vs[2]]): continue
    for li, vi in zip(tri.loops, vs):
        uv = uvl[li].uv
        k = (vi, round(uv.x, 5), round(uv.y, 5))
        if k not in key_index:
            key_index[k] = len(pos)
            pos.append(P[vi]); nrm = (M.to_3x3() @ Vector(corner_n[li].vector)).normalized(); nor.append(tuple(nrm))
            uvs.append((uv.x, 1.0 - uv.y)); jj.append(VJ[vi]); ww.append(VW[vi])
        idx.append(key_index[k])
pos = np.array(pos); nor = np.array(nor)
# Blender (x,y,z) m -> glTF fps bind space (x, z, -y) cm
posg = np.stack([pos[:, 0], pos[:, 2], -pos[:, 1]], 1) * 100.0
norg = np.stack([nor[:, 0], nor[:, 2], -nor[:, 1]], 1)
np.savez(OUTNPZ, pos=posg.astype(np.float32), nor=norg.astype(np.float32), uv=np.array(uvs, np.float32),
         joints=np.array(jj, np.uint16), weights=np.array(ww, np.float32), idx=np.array(idx, np.uint32))
ev.to_mesh_clear()
result = {"verts": len(pos), "tris": len(idx) // 3, "min": posg.min(0).round(1).tolist(), "max": posg.max(0).round(1).tolist()}
