@tool
extends Node3D
## Mobilier du campus Orion. Les dimensions et les positions sont en mètres.

const STONE := Color("#65717a")
const WOOD := Color("#916b48")
const METAL := Color("#294954")
const BRONZE := Color("#ab784e")
const LIGHT := Color("#9fe4f1")
const LEAVES := [Color("#4f6638"), Color("#648049"), Color("#7d894b")]
const AUTUMN_LEAVES := [Color("#774131"), Color("#a65c3a"), Color("#b17a44")]
const TURF := preload("res://maps/frontiere01/textures/forest_ground_alb_ht.png")

var paints: Dictionary = {}
var garden_crowns: Dictionary = {}


func _ready() -> void:
	_build_monument()
	_build_park()
	_green_square("Square des laboratoires", Vector3(-29, 0, -6), Vector2(17, 11), 0)
	_green_square("Jardin de l’infirmerie", Vector3(-18, 0, 53), Vector2(13, 12), 2)
	_green_square("Cour nord", Vector3(44, 0, -29), Vector2(15, 9), 1)
	for spot: Vector3 in [Vector3(-31, 0, 10.5), Vector3(20, 0, 10.5),
			Vector3(-31, 0, 33.5), Vector3(20, 0, 33.5)]:
		_build_lamp(spot)


func _build_monument() -> void:
	var monument := Node3D.new()
	monument.name = "Monument des orbites"
	monument.position = Vector3(0, 0.045, 16.8)
	add_child(monument)
	_box(monument, Vector3(0, 0.28, 0), Vector3(4.5, 0.56, 4.5), STONE, true)
	_box(monument, Vector3(0, 0.95, 0), Vector3(1.35, 0.85, 1.35), METAL, true)
	var ring := TorusMesh.new()
	ring.inner_radius = 1.15
	ring.outer_radius = 1.36
	ring.rings = 36
	ring.ring_segments = 12
	ring.material = _paint(BRONZE)
	for tilt: Vector3 in [Vector3(0.96, 0.35, 0.30), Vector3(1.34, -0.65, -0.54)]:
		var orbit := MeshInstance3D.new()
		orbit.mesh = ring
		orbit.position.y = 2.37
		orbit.rotation = tilt
		monument.add_child(orbit)
		orbit.create_trimesh_collision()
	var sphere := SphereMesh.new()
	sphere.radius = 0.37
	sphere.height = 0.74
	sphere.material = _paint(LIGHT)
	var center := MeshInstance3D.new()
	center.mesh = sphere
	center.position.y = 2.37
	monument.add_child(center)


func _build_park() -> void:
	var park := Node3D.new()
	park.name = "Jardin du campus"
	park.position = Vector3(30, 0.045, 22)
	add_child(park)
	_box(park, Vector3(0, 0.024, 0), Vector3(31, 0.048, 3.2), STONE)
	_box(park, Vector3(0, 0.026, 0), Vector3(3.35, 0.052, 23), STONE)
	for x in [-8.0, 8.0]:
		for z in [-5.5, 5.5]:
			var plot := Vector3(x, 0, z)
			_planter(park, plot, Vector2(10.3, 6.3))
			var variant := 1 if x * z > 0 else 2
			_broadleaf(park, plot + Vector3(-0.9, 0.42, 0), 1.07 if variant == 1 else 0.96, variant)
	for x in [-8.0, 8.0]:
		_bench(park, Vector3(x, 0, 9.4), PI)
		_bench(park, Vector3(x, 0, -9.4), 0.0)


func _green_square(title: String, at: Vector3, size: Vector2, variant: int) -> void:
	var square := Node3D.new()
	square.name = title
	square.position = at
	add_child(square)
	_planter(square, Vector3.ZERO, size)
	_broadleaf(square, Vector3(-size.x * 0.21, 0.42, -0.5), 1.07, variant)
	_broadleaf(square, Vector3(size.x * 0.23, 0.42, 1.2), 0.89, (variant + 1) % 3)
	_bench(square, Vector3(0, 0, size.y * 0.5 + 0.95), 0.0)


func _planter(parent: Node3D, at: Vector3, size: Vector2) -> void:
	var grass := _paint(Color("#789856"))
	grass.albedo_texture = TURF
	grass.uv1_triplanar = true
	grass.uv1_scale = Vector3.ONE * 0.37
	_box(parent, at + Vector3(0, 0.20, 0), Vector3(size.x, 0.40, size.y), STONE, true)
	var lawn := BoxMesh.new()
	lawn.size = Vector3(size.x - 0.28, 0.038, size.y - 0.28)
	lawn.material = grass
	_mesh(parent, lawn, at + Vector3(0, 0.407, 0))


func _bench(parent: Node3D, at: Vector3, yaw: float) -> void:
	var bench := Node3D.new()
	bench.name = "Banc"
	bench.position = at
	bench.rotation.y = yaw
	parent.add_child(bench, true)
	for x in [-0.86, 0.86]:
		_box(bench, Vector3(x, 0.24, 0), Vector3(0.10, 0.48, 0.44), METAL)
		_box(bench, Vector3(x, 0.63, 0.23), Vector3(0.09, 0.70, 0.09), METAL)
	for z in [-0.145, 0.0, 0.145]:
		_box(bench, Vector3(0, 0.49, z), Vector3(2.05, 0.09, 0.12), WOOD)
	for y in [0.71, 0.86]:
		_box(bench, Vector3(0, y, 0.235), Vector3(2.05, 0.12, 0.075), WOOD)
	_solid_box(bench, Vector3(0, 0.46, 0.03), Vector3(2.05, 0.92, 0.49))


func _build_lamp(at: Vector3) -> void:
	_box(self, at + Vector3(0, 0.14, 0), Vector3(0.46, 0.28, 0.46), STONE)
	_box(self, at + Vector3(0, 1.8, 0), Vector3(0.14, 3.6, 0.14), METAL)
	_box(self, at + Vector3(0, 3.58, 0.24), Vector3(0.18, 0.18, 0.68), METAL)
	_box(self, at + Vector3(0, 3.48, 0.48), Vector3(0.22, 0.065, 0.29), LIGHT)


func _broadleaf(parent: Node3D, at: Vector3, size: float, variant: int) -> void:
	var tree := Node3D.new()
	tree.name = "Feuillu de jardin"
	tree.position = at
	tree.scale = Vector3.ONE * size
	tree.rotation.y = at.x * 0.28 + at.z * 0.45
	parent.add_child(tree, true)
	var trunk := CylinderMesh.new()
	trunk.bottom_radius = 0.17
	trunk.top_radius = 0.085
	trunk.height = 3.5
	trunk.radial_segments = 10
	trunk.material = _paint(WOOD.darkened(0.42))
	_mesh(tree, trunk, Vector3(0, 1.75, 0))
	for i in range(4):
		var angle := i * TAU / 4.0
		var end := Vector3(cos(angle), 3.42, sin(angle))
		var base := Vector3(0, 2.2, 0)
		var branch := CylinderMesh.new()
		branch.bottom_radius = 0.075
		branch.top_radius = 0.022
		branch.height = base.distance_to(end)
		branch.radial_segments = 7
		branch.material = trunk.material
		var instance := MeshInstance3D.new()
		instance.mesh = branch
		instance.transform = Transform3D(Basis(Quaternion(Vector3.UP, base.direction_to(end))),
			(base + end) / 2.0)
		tree.add_child(instance)
	if not garden_crowns.has(variant):
		garden_crowns[variant] = _garden_crown(variant)
	_mesh(tree, garden_crowns[variant], Vector3.ZERO)
	_solid_box(tree, Vector3(0, 1.1, 0), Vector3(0.31, 2.2, 0.31))


func _garden_crown(variant: int) -> ArrayMesh:
	var rng := RandomNumberGenerator.new()
	rng.seed = 702 + variant * 61
	var faces := SurfaceTool.new()
	faces.begin(Mesh.PRIMITIVE_TRIANGLES)
	faces.set_smooth_group(-1)
	var width := [1.12, 0.67, 1.05][variant] as float
	var height := [0.94, 1.4, 0.92][variant] as float
	var palette := AUTUMN_LEAVES if variant == 2 else LEAVES
	for cluster in range(9):
		var angle := cluster * TAU / 9.0
		var radius := rng.randf_range(0.69, 1.17)
		var center := Vector3(cos(angle) * radius * width, 3.1 + rng.randf_range(0.0, 0.88) * height, sin(angle) * radius * width)
		for i in range(390):
			var outward := Vector3(rng.randfn(), rng.randfn(), rng.randfn()).normalized()
			var point := center + outward * Vector3(width, height, width) * rng.randf_range(0.28, 1.0)
			var normal := (outward + Vector3.UP * 0.45).normalized()
			var axis := normal.cross(Vector3.FORWARD).normalized() * rng.randf_range(0.065, 0.12)
			var tip := normal.cross(axis).normalized() * rng.randf_range(0.115, 0.22)
			var color: Color = palette[rng.randi_range(0, palette.size() - 1)]
			faces.set_color(color)
			for vertex: Vector3 in [point - tip, point + axis, point + tip,
				point + tip, point - axis, point - tip]:
				faces.add_vertex(vertex)
	var material := StandardMaterial3D.new()
	material.vertex_color_use_as_albedo = true
	material.vertex_color_is_srgb = true
	material.cull_mode = BaseMaterial3D.CULL_DISABLED
	material.roughness = 0.9
	faces.set_material(material)
	faces.generate_normals()
	return faces.commit()


func _paint(color: Color) -> StandardMaterial3D:
	if not paints.has(color):
		var finish := StandardMaterial3D.new()
		finish.albedo_color = color
		finish.roughness = 0.86
		if color == LIGHT:
			finish.emission_enabled = true
			finish.emission = color
			finish.emission_energy_multiplier = 0.7
		paints[color] = finish
	return paints[color]


func _box(parent: Node3D, at: Vector3, size: Vector3, color: Color, solid := false) -> void:
	var box := BoxMesh.new()
	box.size = size
	box.material = _paint(color)
	_mesh(parent, box, at)
	if solid:
		_solid_box(parent, at, size)


func _mesh(parent: Node3D, model: Mesh, at: Vector3) -> void:
	var instance := MeshInstance3D.new()
	instance.mesh = model
	instance.position = at
	parent.add_child(instance)


func _solid_box(parent: Node3D, at: Vector3, size: Vector3) -> void:
	var body := StaticBody3D.new()
	body.position = at
	var shape := BoxShape3D.new()
	shape.size = size
	var collider := CollisionShape3D.new()
	collider.shape = shape
	body.add_child(collider)
	parent.add_child(body)
