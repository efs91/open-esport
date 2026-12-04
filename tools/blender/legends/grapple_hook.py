# Modele du crochet de Tether (pointe vers -Z dans Godot, anneau de la corde a l origine).
# python blender_mcp.py grapple_hook.py out=C:/.../assets/legends/tether/grapple_hook.glb
import bpy, math, bmesh
from mathutils import Vector, Matrix

OUT = r"{{out}}"
for o in list(bpy.data.objects): bpy.data.objects.remove(o)
for d in (bpy.data.meshes, bpy.data.armatures, bpy.data.materials, bpy.data.curves, bpy.data.cameras):
    for x in list(d): d.remove(x)


def mat(name, color, metal, rough, emit=None):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*color, 1)
    b.inputs["Metallic"].default_value = metal
    b.inputs["Roughness"].default_value = rough
    if emit:
        b.inputs["Emission Color"].default_value = (*emit, 1)
        b.inputs["Emission Strength"].default_value = 2.0
    return m


steel = mat("HookSteel", (0.32, 0.33, 0.35), 1.0, 0.32)
dark = mat("HookDark", (0.06, 0.06, 0.07), 0.6, 0.5)
yellow = mat("HookYellow", (0.96, 0.72, 0.05), 0.2, 0.45)
light = mat("HookLight", (0.2, 0.6, 1.0), 0.0, 0.3, emit=(0.2, 0.6, 1.0))
parts = []


def add(obj, m):
    obj.data.materials.append(m)
    parts.append(obj)
    return obj


# hook points toward +Y (Blender) = -Z in Godot after export: the rope eye is at the origin
def cyl(r, y0, y1, m, verts=16, r2=None):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, segments=verts, radius1=r, radius2=r if r2 is None else r2, depth=y1 - y0)
    me = bpy.data.meshes.new("c"); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new("c", me); bpy.context.scene.collection.objects.link(o)
    o.matrix_world = Matrix.Translation((0, (y0 + y1) / 2, 0)) @ Matrix.Rotation(-math.pi / 2, 4, 'X')
    return add(o, m)


cyl(0.016, 0.03, 0.27, steel)                 # shaft
cyl(0.021, 0.08, 0.13, yellow)                # Tether band
cyl(0.0215, 0.155, 0.17, dark)                # grip ring
cyl(0.024, 0.255, 0.285, dark)                # crown
cyl(0.024, 0.285, 0.345, steel, r2=0.002)     # nose spike
cyl(0.0105, 0.19, 0.205, light, verts=12)     # small light (radius slightly larger than shaft in a thin band)
# rope eye: torus around the X axis at the back
bpy.ops.mesh.primitive_torus_add(major_radius=0.026, minor_radius=0.0075, major_segments=24, minor_segments=8, location=(0, -0.002, 0), rotation=(0, math.pi / 2, 0))
add(bpy.context.active_object, steel)
cyl(0.012, -0.005, 0.035, dark)               # eye collar

# three claws curving back toward the eye
for k in range(3):
    a = k * 2 * math.pi / 3 + math.pi / 6
    dr = Vector((math.cos(a), 0, math.sin(a)))
    cu = bpy.data.curves.new("claw", 'CURVE'); cu.dimensions = '3D'
    sp = cu.splines.new('BEZIER'); sp.bezier_points.add(3)
    pts = [(0.018, 0.265), (0.075, 0.25), (0.11, 0.19), (0.095, 0.125)]
    for i, (r, y) in enumerate(pts):
        bp = sp.bezier_points[i]
        bp.co = dr * r + Vector((0, y, 0))
        bp.handle_left_type = bp.handle_right_type = 'AUTO'
        bp.radius = [1.0, 0.95, 0.7, 0.12][i]
    cu.bevel_depth = 0.011; cu.bevel_resolution = 3; cu.resolution_u = 10; cu.use_fill_caps = True
    o = bpy.data.objects.new("claw", cu); bpy.context.scene.collection.objects.link(o)
    bpy.context.view_layer.update()
    me = bpy.data.meshes.new_from_object(o.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    bpy.data.objects.remove(o)
    o = bpy.data.objects.new("claw", me); bpy.context.scene.collection.objects.link(o)
    add(o, steel)

# join
for o in bpy.context.scene.objects: o.select_set(False)
for o in parts: o.select_set(True)
bpy.context.view_layer.objects.active = parts[0]
with ctx(): bpy.ops.object.join()
hook = bpy.context.view_layer.objects.active
hook.name = "GrappleHook"; hook.data.name = "GrappleHook"
with ctx():
    bpy.ops.object.shade_smooth()
for o in list(bpy.context.scene.objects):
    if o != hook and o.type == 'MESH': bpy.data.objects.remove(o)
with ctx():
    bpy.ops.export_scene.gltf(filepath=OUT, export_format='GLB', use_selection=False, export_animations=False, export_cameras=False, export_lights=False)
result = {"verts": len(hook.data.vertices), "dims": [round(x, 3) for x in hook.dimensions]}
