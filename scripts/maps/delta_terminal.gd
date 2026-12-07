@tool
extends Node3D
## Aire de fret et équipements distinctifs du Terminal Delta.

const ASPHALT := preload("res://maps/frontiere01/textures/asphalt_alb_ht.png")
const CONCRETE := preload("res://maps/frontiere01/textures/concrete_alb_ht.png")
const TURF := preload("res://maps/frontiere01/textures/forest_ground_alb_ht.png")
const CRATE := preload("res://assets/environement/Modular SciFi MegaKit[Standard]/glTF/Props/Prop_Crate4.gltf")
const ParkedCar := preload("res://scripts/maps/orion_parked_car.gd")
const FOLIAGE := preload("res://scripts/maps/frontiere_v3_foliage.gd")
const FIR_MODELS := [
	preload("res://maps/frontiere01/models/fir_c.glb"),
	preload("res://maps/frontiere01/models/fir_a.glb"),
]
const FERN := preload("res://maps/frontiere01/models/pine_fern_b.glb")
const AMBER := Color("#d9a64a")
const WHITE := Color("#cbd0c8")
const CHARCOAL := Color("#424b52")
const RUST := Color("#9d5039")
const DUST := Color("#aaa494")

var paints: Dictionary = {}


func _ready() -> void:
	_build_apron()
	_build_satellite()
	_build_crane()
	_style_freight_buildings()
	_build_sorting_hall()
	_build_staff_parking()
	_build_workers_garden()
	_add_freight_cover()
	_sign(self, "DELTA   /   TERMINAL", Vector3(4, 4.7, -31.4), 0.0, 0.018)
	_sign(self, "FRET   /   A", Vector3(45, 4.7, 7.3), PI, 0.015)
	_sign(self, "HALLE   /   TRI", Vector3(46, 5.85, 41.15), PI, 0.015)
	_sign(self, "DOUANE", Vector3(-45, 4.0, 4.85), 0.0, 0.014)


func _build_apron() -> void:
	var yard := _group("Aire de fret", Vector3.ZERO)
	_plane(yard, Vector3(3, 0.024, 9), Vector2(114, 110), _grade(Color("#929795"), CONCRETE))
	_plane(yard, Vector3(6, 0.061, 15), Vector2(21, 94), _grade(Color("#9ca3a4"), ASPHALT))
	_plane(yard, Vector3(-26, 0.075, -15), Vector2(57, 8), _grade(Color("#a6aaa6"), ASPHALT))
	_plane(yard, Vector3(-14, 0.076, 45), Vector2(78, 7.7), _grade(Color("#a6aaa6"), ASPHALT))
	for row in range(-23, 58, 7):
		_plane(yard, Vector3(6, 0.091, row), Vector2(0.17, 3.35), _paint(AMBER))
	for x in [-4.3, 16.3]:
		_plane(yard, Vector3(x, 0.092, 15), Vector2(0.16, 92), _paint(WHITE))
	for x in [34.5, 40.1, 45.7, 51.3, 56.9]:
		for z in [4.1, 38.1]:
			_plane(yard, Vector3(x, 0.095, z), Vector2(0.13, 6), _paint(AMBER))
	# Couverts latéraux et bornes aux extrémités des rangées, hors de l'allée centrale.
	for at: Vector2 in [Vector2(-16, 16), Vector2(-11, 34), Vector2(23, 20), Vector2(23, 32)]:
		_box(yard, Vector3(at.x, 0.52, at.y), Vector3(4.4, 1.04, 0.9), DUST, true)
	for x in [-5.0, 17.0]:
		for z in [-22.0, 28.0, 59.0]:
			_box(yard, Vector3(x, 0.54, z), Vector3(0.22, 1.08, 0.22), AMBER, true)


func _build_satellite() -> void:
	var site := _group("Excavation et antenne satellite", Vector3(-44, 0, -38))
	_cylinder(site, Vector3(0, 0.24, 0), 6.8, 6.8, 0.48, DUST, true, 48)
	_cylinder(site, Vector3(0, 1.31, 0), 2.4, 2.1, 1.65, CHARCOAL, true, 24)
	_cylinder(site, Vector3(0, 4.50, 0), 1.4, 0.98, 5.2, WHITE, true, 24)
	_cylinder(site, Vector3(0, 7.16, 0), 1.65, 1.65, 0.65, CHARCOAL)
	var dish := _group("Réflecteur parabolique", Vector3(0, 8.28, 0), site)
	dish.rotation_degrees = Vector3(37, 0, -18)
	dish.scale = Vector3.ONE * 1.14
	var surface := SurfaceTool.new()
	surface.begin(Mesh.PRIMITIVE_TRIANGLES)
	surface.set_smooth_group(0)
	for sector in range(64):
		var a := TAU * sector / 64.0
		var b := TAU * (sector + 1) / 64.0
		for band in range(6):
			var inner := 6.4 * float(band) / 6.0
			var outer := 6.4 * float(band + 1) / 6.0
			var p := _dish_point(inner, a)
			var q := _dish_point(outer, a)
			var r := _dish_point(outer, b)
			var s := _dish_point(inner, b)
			for point in [p, q, r]:
				surface.add_vertex(point)
			if band > 0:
				for point in [p, r, s]:
					surface.add_vertex(point)
	var reflect := _paint(WHITE).duplicate() as StandardMaterial3D
	reflect.cull_mode = BaseMaterial3D.CULL_DISABLED
	reflect.metallic = 0.26
	reflect.roughness = 0.57
	surface.set_material(reflect)
	surface.generate_normals()
	_mesh(dish, surface.commit(), Vector3.ZERO)
	var rim := TorusMesh.new()
	rim.inner_radius = 6.34
	rim.outer_radius = 6.49
	rim.rings = 64
	rim.ring_segments = 8
	rim.material = _paint(CHARCOAL)
	_mesh(dish, rim, Vector3(0, 2.2, 0))
	for i in range(8):
		var radius := TAU * i / 8.0
		_rod(dish, _dish_point(2.4, radius), _dish_point(6.34, radius), 0.042, CHARCOAL)
	for i in range(3):
		_rod(dish, _dish_point(4.75, TAU * i / 3.0), Vector3(0, 5.1, 0), 0.072, CHARCOAL)
	_cylinder(dish, Vector3(0, 5.11, 0), 0.38, 0.32, 0.55, AMBER)


func _dish_point(radius: float, angle: float) -> Vector3:
	return Vector3(cos(angle) * radius, 2.2 * pow(radius / 6.4, 2.0), sin(angle) * radius)


func _build_crane() -> void:
	var crane := _group("Portique de manutention", Vector3(-31, 0, 28))
	for x in [-12.0, 12.0]:
		for z in [-9.0, 9.0]:
			var footing := Vector3(x, 0.25, z)
			_box(crane, footing, Vector3(1.7, 0.5, 1.7), CHARCOAL, true)
			_box(crane, footing + Vector3(0, 4.5, 0), Vector3(0.67, 8.6, 0.7), AMBER, true)
		_box(crane, Vector3(x, 9.2, 0), Vector3(1.05, 0.77, 20.25), AMBER)
	for z in [-7.0, 7.0]:
		_box(crane, Vector3(0, 9.25, z), Vector3(25.3, 0.88, 0.86), AMBER)
	for x in [-7.0, -2.35, 2.35, 7.0]:
		_rod(crane, Vector3(x, 9.7, -7.0), Vector3(x + 2.4, 9.7, 7.0), 0.105, CHARCOAL)
	_box(crane, Vector3(0, 8.62, -5.7), Vector3(2.75, 0.62, 2.2), RUST)
	for x in [-0.8, 0.8]:
		_rod(crane, Vector3(x, 8.34, -5.7), Vector3(x, 5.61, -5.7), 0.036, CHARCOAL)
	_box(crane, Vector3(0, 5.55, -5.7), Vector3(2.12, 0.22, 0.42), AMBER)


func _style_freight_buildings() -> void:
	var hangar_a := get_node("HangarA") as Node3D
	_clad(hangar_a, Color("#6a7475"))
	for x in [1.1, 26.9]:
		_box(hangar_a, Vector3(x, 4.7, -0.22), Vector3(0.82, 2.5, 0.15), AMBER)
	for z in [3.7, 9.8, 15.9]:
		_skylight(hangar_a, z)
	var tower := get_node("TourDeControle") as Node3D
	_box(tower, Vector3(8, 12.26, 12.28), Vector3(16.2, 0.42, 0.20), AMBER)
	var radio := _group("Mât de contrôle", Vector3(13.9, 15.05, 2.1), tower)
	_rod(radio, Vector3.ZERO, Vector3(0, 4.2, 0), 0.095, CHARCOAL)
	_rod(radio, Vector3(-0.88, 3.25, 0), Vector3(0.88, 3.25, 0), 0.05, CHARCOAL)
	_cylinder(radio, Vector3(0, 4.26, 0), 0.15, 0.15, 0.11, RUST)


func _build_sorting_hall() -> void:
	var hall := get_node("HalleDeTri") as Node3D
	_box(hall, Vector3(14, -0.09, 10), Vector3(29, 0.25, 20.7), DUST, true)
	for x in [0.7, 27.3]:
		for z in [0.6, 9.9, 19.4]:
			var top: float = 5.4 + z * 0.125
			_box(hall, Vector3(x, 0.3, z), Vector3(1.09, 0.6, 1.09), CHARCOAL, true)
			_box(hall, Vector3(x, top * 0.5, z), Vector3(0.41, top, 0.47), AMBER, true)
			_rod(hall, Vector3(x, top - 1.38, z),
				Vector3(x + (1.7 if x < 14.0 else -1.7), top, z), 0.08, CHARCOAL)
	for z in [0.2, 5.1, 10.0, 14.9, 19.8]:
		_box(hall, Vector3(14, 5.29 + z * 0.125, z), Vector3(28.7, 0.40, 0.22), CHARCOAL)
		for x in range(2, 27, 4):
			_rod(hall, Vector3(x, 4.91 + z * 0.125, z),
				Vector3(x + 2.8, 5.68 + z * 0.125, z), 0.046, CHARCOAL)
	# Deux bandes inclinées alternent avec une bande de lumière au-dessus du tri.
	for part in [[0.35, 7.9], [9.5, 10.2]]:
		var roof := _box(hall, Vector3(14, 5.51 + part[0] * 0.125 + part[1] * 0.0625, part[0] + part[1] * 0.5),
			Vector3(29.3, 0.21, part[1] + 0.08), Color("#66777c"), true)
		roof.rotation.x = -atan(0.125)
	var window := _box(hall, Vector3(14, 6.62, 8.86), Vector3(29.28, 0.15, 1.3), Color("#a5c1c8"), true)
	window.rotation.x = -atan(0.125)
	for x in [7.6, 20.4]:
		_box(hall, Vector3(x, 0.42, 10), Vector3(1.25, 0.84, 6.4), CHARCOAL, true)
		for roller in range(9):
			var z := 7.25 + roller * 0.69
			_rod(hall, Vector3(x - 0.58, 0.87, z), Vector3(x + 0.58, 0.87, z), 0.06, WHITE)
	for x in [4.1, 23.9]:
		_plane(hall, Vector3(x, 0.048, 10), Vector2(0.12, 19.0), _paint(AMBER))


func _build_staff_parking() -> void:
	var parking := _group("Parking du personnel", Vector3(39.5, 0, -11.5))
	_plane(parking, Vector3(0, 0.069, 0), Vector2(32.0, 17.0), _grade(Color("#a4a9a9"), ASPHALT))
	_plane(parking, Vector3(-20.2, 0.072, 1.5), Vector2(10.0, 6.0), _grade(Color("#a4a9a9"), ASPHALT))
	for row in [-5.1, 5.1]:
		for slot in range(9):
			_plane(parking, Vector3(-10.8 + slot * 2.7, 0.088, row), Vector2(0.12, 4.9), _paint(WHITE))
		_plane(parking, Vector3(0, 0.087, row + signf(row) * 2.44), Vector2(21.6, 0.13), _paint(WHITE))
	for entry: Array in [[1, -5.1, 2, 6], [3, -5.1, 0, 1], [6, -5.1, 2, 4],
		[4, 5.1, 1, 5], [7, 5.1, 2, 0]]:
		var car := ParkedCar.new()
		car.name = "Véhicule de service"
		car.position = Vector3(-9.45 + entry[0] * 2.7, 0.075, entry[1])
		car.rotation.y = PI if entry[1] > 0 else 0.0
		parking.add_child(car, true)
		car.build(entry[2], entry[3])
	_sign(parking, "P   /   PERSONNEL", Vector3(-12.0, 2.5, -7.6), 0.0, 0.012)


func _build_workers_garden() -> void:
	var garden := _group("Jardin de pause", Vector3(-23, 0, 3))
	_plane(garden, Vector3(0, 0.066, 0), Vector2(21.0, 13.0), _grade(Color("#b1b2a1"), CONCRETE))
	var soil := _grade(Color("#98b586"), TURF)
	for side in [-1, 1]:
		_box(garden, Vector3(side * 5.95, 0.22, 0), Vector3(7.7, 0.44, 9.8), CHARCOAL, true)
		_plane(garden, Vector3(side * 5.95, 0.445, 0), Vector2(7.35, 9.45), soil)
		_box(garden, Vector3(side * 1.85, 0.48, 0), Vector3(0.55, 0.11, 3.2), DUST)
		for z in [-1.25, 1.25]:
			_box(garden, Vector3(side * 1.85, 0.24, z), Vector3(0.19, 0.48, 0.30), CHARCOAL)
		var tree := FIR_MODELS[0 if side == -1 else 1].instantiate() as Node3D
		tree.position = Vector3(side * 6.2, 0.444, 0)
		tree.scale *= 0.69 if side == -1 else 0.64
		tree.rotation.y = side * 0.64
		garden.add_child(tree)
		var foliage := FOLIAGE.build(9.0 if side == -1 else 13.0, 740 + side)
		_mesh(tree, foliage, Vector3.ZERO)
		_cylinder(garden, tree.position + Vector3.UP, 0.24, 0.24, 2.0, CHARCOAL, true).hide()
		for z: float in [-3.6, -2.35, 2.35, 3.6]:
			var fern := FERN.instantiate() as Node3D
			fern.position = Vector3(side * (6.2 + 0.25 * z), 0.446, z)
			fern.rotation.y = z
			garden.add_child(fern)


func _add_freight_cover() -> void:
	var storage := _group("Couverts de fret", Vector3.ZERO)
	for at: Vector2 in [Vector2(22, 2.6), Vector2(25, 24), Vector2(27.5, 47),
		Vector2(-11, 25), Vector2(-24, 44), Vector2(-34, 45), Vector2(66, 27)]:
		_crate(storage, Vector3(at.x, 0.06, at.y), 1.45)
		_crate(storage, Vector3(at.x + 1.75, 0.06, at.y + 0.33), 1.2)
		_crate(storage, Vector3(at.x, 1.69, at.y), 1.03)
		_box(storage, Vector3(at.x + 0.76, 0.055, at.y), Vector3(3.28, 0.11, 1.72), RUST)
	for at: Vector2 in [Vector2(22, -6.5), Vector2(-9, 13), Vector2(24, 58)]:
		_box(storage, Vector3(at.x, 0.50, at.y), Vector3(3.7, 1.0, 1.05), DUST, true)
		for x in [-1.35, 1.35]:
			_box(storage, Vector3(at.x + x, 0.73, at.y), Vector3(0.21, 0.18, 1.08), AMBER)


func _crate(parent: Node3D, at: Vector3, size: float) -> void:
	var crate := CRATE.instantiate() as Node3D
	crate.position = at + Vector3.UP * 0.56 * size
	crate.scale = Vector3.ONE * size
	parent.add_child(crate)
	var body := StaticBody3D.new()
	body.position = crate.position
	var collider := CollisionShape3D.new()
	var shape := BoxShape3D.new()
	shape.size = Vector3.ONE * 1.12 * size
	collider.shape = shape
	body.add_child(collider)
	parent.add_child(body)


func _clad(building: Node3D, finish: Color) -> void:
	var coat := _paint(finish).duplicate() as StandardMaterial3D
	coat.cull_mode = BaseMaterial3D.CULL_DISABLED
	coat.normal_texture = preload("res://maps/frontiere01/textures/metal_nrm_rgh.png")
	coat.normal_enabled = true
	coat.normal_scale = 0.52
	coat.uv1_triplanar = true
	coat.uv1_scale = Vector3.ONE * 0.31
	for node in building.get_node("Murs").find_children("*", "MeshInstance3D", true, false):
		var panel := node as MeshInstance3D
		for slot in panel.mesh.get_surface_count():
			var original := panel.get_active_material(slot) as BaseMaterial3D
			if panel.name != &"Glass" and (original == null or original.albedo_color.a >= 0.9):
				panel.set_surface_override_material(slot, coat)


func _skylight(parent: Node3D, z: float) -> void:
	var wedge := SurfaceTool.new()
	wedge.begin(Mesh.PRIMITIVE_TRIANGLES)
	var a := Vector3(2.0, 6.05, z + 2.9)
	var b := Vector3(26.0, 6.05, z + 2.9)
	var c := Vector3(26.0, 7.65, z)
	var d := Vector3(2.0, 7.65, z)
	for vertex: Vector3 in [a, d, c, a, c, b]:
		wedge.add_vertex(vertex)
	wedge.generate_normals()
	var cover := _paint(CHARCOAL).duplicate() as StandardMaterial3D
	cover.cull_mode = BaseMaterial3D.CULL_DISABLED
	wedge.set_material(cover)
	var slope := _mesh(parent, wedge.commit(), Vector3.ZERO)
	slope.create_trimesh_collision()
	_box(parent, Vector3(14, 6.86, z), Vector3(24.05, 1.61, 0.12), Color("#839fa8"), true)
	_box(parent, Vector3(14, 7.67, z), Vector3(24.2, 0.14, 0.21), AMBER)


func _sign(parent: Node3D, words: String, at: Vector3, yaw: float, pixel_size: float) -> void:
	var face := _group("Signalétique", at, parent)
	face.rotation.y = yaw
	_box(face, Vector3.ZERO, Vector3(words.length() * pixel_size * 35.0, 1.22, 0.17), CHARCOAL)
	var sign := Label3D.new()
	sign.double_sided = false      # vue de dos, une enseigne n'apparaît pas à l'envers
	sign.text = words
	sign.font_size = 54
	sign.outline_size = 2
	sign.pixel_size = pixel_size
	sign.position.z = 0.095
	sign.modulate = WHITE
	face.add_child(sign)


func _paint(color: Color) -> StandardMaterial3D:
	if not paints.has(color):
		var result := StandardMaterial3D.new()
		result.albedo_color = color
		result.roughness = 0.74
		paints[color] = result
	return paints[color]


func _grade(color: Color, texture: Texture2D) -> StandardMaterial3D:
	var result := StandardMaterial3D.new()
	result.albedo_color = color
	result.albedo_texture = texture
	result.uv1_triplanar = true
	result.uv1_world_triplanar = true
	result.uv1_scale = Vector3.ONE * 0.22
	result.roughness = 0.93
	return result


func _group(title: String, at: Vector3, parent: Node3D = null) -> Node3D:
	var result := Node3D.new()
	result.name = title
	result.position = at
	(self if parent == null else parent).add_child(result, true)
	return result


func _box(parent: Node3D, at: Vector3, size: Vector3, color: Color, solid := false) -> MeshInstance3D:
	var shape := BoxMesh.new()
	shape.size = size
	shape.material = _paint(color)
	var part := _mesh(parent, shape, at)
	if solid:
		part.create_trimesh_collision()
	return part


func _plane(parent: Node3D, at: Vector3, size: Vector2, material: Material) -> void:
	var shape := PlaneMesh.new()
	shape.size = size
	shape.material = material
	_mesh(parent, shape, at)


func _cylinder(parent: Node3D, at: Vector3, bottom: float, top: float, height: float,
		color: Color, solid := false, sides := 12) -> MeshInstance3D:
	var shape := CylinderMesh.new()
	shape.bottom_radius = bottom
	shape.top_radius = top
	shape.height = height
	shape.radial_segments = sides
	shape.material = _paint(color)
	var part := _mesh(parent, shape, at)
	if solid:
		part.create_trimesh_collision()
	return part


func _rod(parent: Node3D, a: Vector3, b: Vector3, width: float, color: Color) -> void:
	var strut := _cylinder(parent, (a + b) * 0.5, width, width, a.distance_to(b), color)
	strut.basis = Basis(Quaternion(Vector3.UP, a.direction_to(b)))


func _mesh(parent: Node3D, model: Mesh, at: Vector3) -> MeshInstance3D:
	var part := MeshInstance3D.new()
	part.mesh = model
	part.position = at
	parent.add_child(part)
	return part
