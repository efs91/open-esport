@tool
extends Node3D
## Véhicule de décor. Les trois profils partagent les roues et les détails.

const BODY_PAINTS := [Color("#63788a"), Color("#c8c0ab"), Color("#934439"),
	Color("#3b4e43"), Color("#a58857"), Color("#55606e"), Color("#e0d9ce")]
var tyre := StandardMaterial3D.new()
var trim := StandardMaterial3D.new()
var glass := StandardMaterial3D.new()


func build(profile: int, paint_index: int) -> void:
	tyre.albedo_color = Color("#171a1c")
	tyre.roughness = 0.94
	trim.albedo_color = Color("#9ea4a4")
	trim.metallic = 0.4
	glass.albedo_color = Color("#273f4a")
	glass.roughness = 0.29
	glass.metallic = 0.16
	var enamel := StandardMaterial3D.new()
	enamel.albedo_color = BODY_PAINTS[paint_index]
	enamel.roughness = 0.39
	enamel.metallic = 0.19
	var van := profile == 2
	var half_length := [2.08, 2.26, 2.38][profile] as float
	var half_width := [0.87, 0.94, 0.94][profile] as float
	var belt := [0.92, 1.07, 1.15][profile] as float
	var roof := [1.50, 1.71, 2.03][profile] as float
	var wheel_radius := 0.35 if van else 0.32
	_shell([[-half_length, half_width * 0.78, 0.32, belt - 0.16],
		[-half_length + 0.28, half_width, 0.24, belt], [half_length - 0.29, half_width, 0.24, belt],
		[half_length, half_width * 0.79, 0.33, belt - 0.16]], enamel)
	_shell([[-1.42 if van else -0.98, half_width * 0.91, belt, belt + 0.02],
		[-1.28 if van else -0.60, half_width * 0.75, belt, roof],
		[0.60 if van else 0.57, half_width * 0.74, belt, roof],
		[1.38 if van else 1.09, half_width * 0.91, belt, belt + 0.02]], glass, enamel)
	for side in [-1, 1]:
		for end in [-1, 1]:
			_wheel(Vector3(side * (half_width - 0.01), wheel_radius, end * (half_length - 0.72)), wheel_radius)
		_box(Vector3(0.65 * side, belt - 0.15, -half_length + 0.035), Vector3(0.29, 0.11, 0.08), Color("#e8e1c4"))
		_box(Vector3(0.65 * side, belt - 0.15, half_length - 0.035), Vector3(0.26, 0.13, 0.08), Color("#a43128"))
		_box(Vector3(side * (half_width + 0.045), belt + 0.10, -0.57), Vector3(0.19, 0.12, 0.26), BODY_PAINTS[paint_index])
	_box(Vector3(0, belt - 0.30, -half_length + 0.03), Vector3(0.77, 0.13, 0.1), Color("#232b2e"))
	_box(Vector3(0, belt - 0.28, half_length - 0.03), Vector3(0.35, 0.11, 0.10), Color("#bfc3bd"))
	# Collision qui suit la silhouette : la caisse (jusqu'à la ceinture) et l'habitacle en trapèze,
	# pour ne plus buter sur du vide au-dessus du capot et du coffre.
	var body := StaticBody3D.new()
	var lower := CollisionShape3D.new()
	var lower_shape := BoxShape3D.new()
	lower_shape.size = Vector3(half_width * 2.0, belt, half_length * 2.0)
	lower.shape = lower_shape
	lower.position.y = belt * 0.5
	body.add_child(lower)
	var cabin := CollisionShape3D.new()
	var cabin_shape := ConvexPolygonShape3D.new()
	var base_back := -1.42 if van else -0.98
	var base_front := 1.38 if van else 1.09
	var top_back := -1.28 if van else -0.60
	var top_front := 0.60 if van else 0.57
	var points := PackedVector3Array()
	for side in [-1.0, 1.0]:
		points.append(Vector3(side * half_width * 0.91, belt, base_back))
		points.append(Vector3(side * half_width * 0.91, belt, base_front))
		points.append(Vector3(side * half_width * 0.74, roof, top_back))
		points.append(Vector3(side * half_width * 0.74, roof, top_front))
	cabin_shape.points = points
	cabin.shape = cabin_shape
	body.add_child(cabin)
	add_child(body)


func _shell(stations: Array, sides: Material, top: Material = null) -> void:
	var shell := SurfaceTool.new()
	shell.begin(Mesh.PRIMITIVE_TRIANGLES)
	shell.set_smooth_group(-1)
	var rings: Array[PackedVector3Array] = []
	for section: Array in stations:
		var z: float = section[0]
		var width: float = section[1]
		var low: float = section[2]
		var high: float = section[3]
		var bevel := minf(0.15, (high - low) * 0.65)
		rings.append(PackedVector3Array([Vector3(-width, low, z), Vector3(-width, high - bevel, z),
			Vector3(-width + 0.13, high, z), Vector3(width - 0.13, high, z),
			Vector3(width, high - bevel, z), Vector3(width, low, z)]))
	for i in range(rings.size() - 1):
		for side in range(5):
			# La bande horizontale du pavillon est peinte, les pentes restent vitrées.
			if side == 2 and top != null:
				continue
			_quad(shell, rings[i][side], rings[i + 1][side], rings[i + 1][side + 1], rings[i][side + 1])
	for cap in [rings[0], rings[-1]]:
		for corner in range(1, cap.size() - 1):
			for point in [cap[0], cap[corner], cap[corner + 1]]:
				shell.add_vertex(point)
	_add_surface(shell, sides)
	if top == null:
		return
	var roof := SurfaceTool.new()
	roof.begin(Mesh.PRIMITIVE_TRIANGLES)
	for i in range(rings.size() - 1):
		_quad(roof, rings[i][2], rings[i + 1][2], rings[i + 1][3], rings[i][3])
	_add_surface(roof, top)


func _quad(surface: SurfaceTool, a: Vector3, b: Vector3, c: Vector3, d: Vector3) -> void:
	for point in [a, b, c, a, c, d]:
		surface.add_vertex(point)


func _add_surface(surface: SurfaceTool, finish: Material) -> void:
	finish.cull_mode = BaseMaterial3D.CULL_DISABLED
	surface.set_material(finish)
	surface.generate_normals()
	_mesh(surface.commit(), Vector3.ZERO)


func _wheel(at: Vector3, radius: float) -> void:
	var rubber := CylinderMesh.new()
	rubber.top_radius = radius
	rubber.bottom_radius = radius
	rubber.height = 0.25
	rubber.radial_segments = 24
	rubber.material = tyre
	var wheel := _mesh(rubber, at)
	wheel.rotation.z = PI / 2.0
	var alloy := CylinderMesh.new()
	alloy.top_radius = radius * 0.62
	alloy.bottom_radius = radius * 0.62
	alloy.height = 0.035
	alloy.radial_segments = 16
	alloy.material = trim
	_mesh(alloy, at + Vector3(signf(at.x) * 0.135, 0, 0)).rotation.z = PI / 2.0


func _box(at: Vector3, size: Vector3, color: Color) -> void:
	var shape := BoxMesh.new()
	shape.size = size
	var material := StandardMaterial3D.new()
	material.albedo_color = color
	shape.material = material
	_mesh(shape, at)


func _mesh(model: Mesh, at: Vector3) -> MeshInstance3D:
	var node := MeshInstance3D.new()
	node.mesh = model
	node.position = at
	add_child(node)
	return node
