"""Construit <legende>_fps_arms.glb : squelette et matrices de liaison de fps_arms.glb, maillage des bras de la légende."""
import json, struct, sys
import numpy as np

repo, name, npz = sys.argv[1], sys.argv[2], sys.argv[3]


def read_glb(p):
    b = open(p, 'rb').read()
    n = struct.unpack('<I', b[12:16])[0]
    j = json.loads(b[20:20 + n])
    off = 20 + n
    blen = struct.unpack('<I', b[off:off + 4])[0]
    return j, b[off + 8:off + 8 + blen]


tpl, tbin = read_glb(repo + '/assets/characters/makehuman_test/fps_arms.glb')
leg, lbin = read_glb(repo + '/assets/legends/%s/%s.glb' % (name, name))
d = np.load(npz)

buf = bytearray(); views = []; accs = []


def add_view(data, target=None):
    while len(buf) % 4: buf.append(0)
    views.append({'buffer': 0, 'byteOffset': len(buf), 'byteLength': len(data), **({'target': target} if target else {})})
    buf.extend(data)
    return len(views) - 1


def add_acc(arr, ctype, typ, target=None, minmax=False):
    v = add_view(arr.tobytes(), target)
    a = {'bufferView': v, 'componentType': ctype, 'count': int(arr.shape[0]), 'type': typ}
    if minmax:
        a['min'] = arr.min(0).tolist(); a['max'] = arr.max(0).tolist()
    accs.append(a)
    return len(accs) - 1


# matrices de liaison : copiées telles quelles
sk = tpl['skins'][0]
ia = tpl['accessors'][sk['inverseBindMatrices']]; iv = tpl['bufferViews'][ia['bufferView']]
ibm = np.frombuffer(tbin[iv.get('byteOffset', 0) + ia.get('byteOffset', 0):][:ia['count'] * 64], dtype='<f4').copy()
ibm_acc = add_acc(ibm.reshape(-1, 16), 5126, 'MAT4')

pos = add_acc(d['pos'].astype('<f4'), 5126, 'VEC3', 34962, True)
nor = add_acc(d['nor'].astype('<f4'), 5126, 'VEC3', 34962)
uv = add_acc(d['uv'].astype('<f4'), 5126, 'VEC2', 34962)
jo = add_acc(d['joints'].astype('<u2'), 5123, 'VEC4', 34962)
we = add_acc(d['weights'].astype('<f4'), 5126, 'VEC4', 34962)
ix = add_acc(d['idx'].astype('<u4'), 5125, 'SCALAR', 34963)

# couleur de base de la légende
tex = leg['materials'][0]['pbrMetallicRoughness']['baseColorTexture']['index']
img = leg['images'][leg['textures'][tex]['source']]
bv = leg['bufferViews'][img['bufferView']]
img_bytes = lbin[bv.get('byteOffset', 0):bv.get('byteOffset', 0) + bv['byteLength']]
img_view = add_view(img_bytes)

out = dict(tpl)
out['skins'] = [dict(sk, inverseBindMatrices=ibm_acc)]
out['meshes'] = [{'name': name + '_arms', 'primitives': [{
    'attributes': {'POSITION': pos, 'NORMAL': nor, 'TEXCOORD_0': uv, 'JOINTS_0': jo, 'WEIGHTS_0': we},
    'indices': ix, 'material': 0}]}]
out['materials'] = [{'name': name + '_arms', 'doubleSided': False,
                     'pbrMetallicRoughness': {'baseColorTexture': {'index': 0}, 'metallicFactor': 0.0, 'roughnessFactor': 0.7}}]
out['images'] = [{'bufferView': img_view, 'mimeType': img['mimeType'], 'name': name + '_arms'}]
out['textures'] = [{'sampler': 0, 'source': 0}]
out['samplers'] = [{'magFilter': 9729, 'minFilter': 9987}]
out['accessors'] = accs
out['bufferViews'] = views
while len(buf) % 4: buf.append(0)
out['buffers'] = [{'byteLength': len(buf)}]
for k in ('animations',):
    out.pop(k, None)
js = json.dumps(out, separators=(',', ':')).encode()
while len(js) % 4: js += b' '
total = 12 + 8 + len(js) + 8 + len(buf)
dst = repo + '/assets/legends/%s/%s_fps_arms.glb' % (name, name)
with open(dst, 'wb') as f:
    f.write(struct.pack('<III', 0x46546C67, 2, total))
    f.write(struct.pack('<I4s', len(js), b'JSON')); f.write(js)
    f.write(struct.pack('<I4s', len(buf), b'BIN\0')); f.write(buf)
print(dst, total)
