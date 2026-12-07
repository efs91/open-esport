@tool
extends Node3D
## Voirie d'Orion : circulation de service en bordure, traversées piétonnes vers le campus.

const ParkedCar := preload("res://scripts/maps/orion_parked_car.gd")
const ASPHALT := preload("res://maps/frontiere01/textures/asphalt_alb_ht.png")
const CONCRETE := preload("res://maps/frontiere01/textures/concrete_alb_ht.png")
const DIRT := preload("res://maps/frontiere01/textures/dirt_road_alb_ht.png")
const MARKING := Color("#d0cfc0")
const CURB := Color("#9b9e91")

var asphalt_finish: StandardMaterial3D
var pavement_finish: StandardMaterial3D
var marking_finish: StandardMaterial3D
var curb_finish: StandardMaterial3D


func _ready() -> void:
	asphalt_finish = _finish(Color("#737a80"), ASPHALT)
	pavement_finish = _finish(Color("#a7abac"), CONCRETE)
	marking_finish = _finish(MARKING)
	curb_finish = _finish(CURB)
	_build_service_street()
	_build_walkways()
	_build_parking()


func connect_approaches(height_at: Callable) -> void:
	var links := _group("Raccords aux sentiers de l’île")
	var packed_dirt := _finish(Color("#a69d82"), DIRT)
	packed_dirt.cull_mode = BaseMaterial3D.CULL_DISABLED
	for points in [[Vector2(80, -20), Vector2(102, -24), Vector2(125, -29)],
		[Vector2(-58, 67), Vector2(-43, 82), Vector2(-37, 99)],
		[Vector2(62, 57), Vector2(79, 58), Vector2(101, 71)]]:
		var surface := SurfaceTool.new()
		surface.begin(Mesh.PRIMITIVE_TRIANGLES)
		var sections: Array[PackedVector3Array] = []
		for i in range(13):
			var t := i / 12.0
			var a: Vector2 = points[0].lerp(points[1], t)
			var b: Vector2 = points[1].lerp(points[2], t)
			var center := a.lerp(b, t)
			var across := a.direction_to(b).orthogonal()
			var width := lerpf(3.0, 1.75, t)
			var left := center - across * width
			var right := center + across * width
			sections.append(PackedVector3Array([
				Vector3(left.x, height_at.call(left) + 0.045, left.y),
				Vector3(right.x, height_at.call(right) + 0.045, right.y)]))
		for i in range(sections.size() - 1):
			var a := sections[i]
			var b := sections[i + 1]
			for point in [a[0], a[1], b[1], a[0], b[1], b[0]]:
				surface.add_vertex(point)
		surface.generate_normals()
		surface.set_material(packed_dirt)
		var trail := MeshInstance3D.new()
		trail.mesh = surface.commit()
		links.add_child(trail)


func _build_service_street() -> void:
	var street := _group("Voirie de service")
	_strip(street, Vector2(-73, 39), Vector2(68, 39), 7.0, 0.035, asphalt_finish)
	_strip(street, Vector2(68, 42), Vector2(68, -43), 7.0, 0.038, asphalt_finish)
	_strip(street, Vector2(18, -43), Vector2(71, -43), 7.0, 0.035, asphalt_finish)
	_strip(street, Vector2(68, -20), Vector2(81, -20), 6.0, 0.043, asphalt_finish)
	_strip(street, Vector2(-58, 38), Vector2(-58, 68), 6.6, 0.041, asphalt_finish)
	for z in [-22.0, -13.0, -4.0, 5.0, 14.0, 23.0, 32.0]:
		_tile(street, Vector3(68, 0.065, z), Vector2(0.13, 3.0), marking_finish)
	for x in [-48, -39, -30, -21, -12, -3, 6, 15, 24, 40, 62]:
		_tile(street, Vector3(x, 0.061, 39), Vector2(3.0, 0.13), marking_finish)
	for x in [-67, -63, -51, -46, -41, -36, -31, -26, -21, -16, -11, -6, -1, 4, 9, 14, 19, 24, 28, 34, 39, 44, 49, 54, 59, 64]:
		_tile(street, Vector3(x, 0.105, 35.35), Vector2(4.925, 0.16), curb_finish)
	_crosswalk(street, Vector2(31, 39), true)
	_crosswalk(street, Vector2(-44, 39), true)
	_crosswalk(street, Vector2(68, 14), false)


func _build_walkways() -> void:
	var paths := _group("Cheminements piétons")
	_strip(paths, Vector2(-70, 34), Vector2(64, 34), 2.45, 0.058, pavement_finish)
	_strip(paths, Vector2(64, 35), Vector2(64, -40), 2.35, 0.058, pavement_finish)
	_strip(paths, Vector2(10, -38), Vector2(63, -38), 2.8, 0.058, pavement_finish)
	_strip(paths, Vector2(-47, -17), Vector2(-47, 33), 2.95, 0.058, pavement_finish)
	_strip(paths, Vector2(-44, 42.6), Vector2(-44, 47), 3.1, 0.059, pavement_finish)
	_strip(paths, Vector2(21, 43), Vector2(44, 43), 2.0, 0.060, pavement_finish)
	_strip(paths, Vector2(31, 42.6), Vector2(31, 47), 3.1, 0.063, pavement_finish)
	_strip(paths, Vector2(47, 14), Vector2(64, 14), 2.6, 0.058, pavement_finish)
	_strip(paths, Vector2(48, -5), Vector2(48, 14), 2.8, 0.058, pavement_finish)
	_strip(paths, Vector2(29, -38), Vector2(29, -46.7), 2.4, 0.060, pavement_finish)


func _build_parking() -> void:
	var parking := _group("Parking du campus")
	_strip(parking, Vector2(56, 38), Vector2(56, 57), 6.2, 0.047, asphalt_finish)
	_tile(parking, Vector3(48.7, 0.047, 57), Vector2(27.4, 22.0), asphalt_finish)
	for row in [51.0, 63.0]:
		for i in range(9):
			var x := 36.0 + i * 2.67
			_tile(parking, Vector3(x, 0.072, row), Vector2(0.10, 4.9), marking_finish)
		_tile(parking, Vector3(46.68, 0.071, row + (-2.45 if row < 57.0 else 2.45)),
			Vector2(21.36, 0.13), marking_finish)
	_tile(parking, Vector3(34.85, 0.087, 56.9), Vector2(1.7, 21.7), pavement_finish)
	_strip(parking, Vector2(34.85, 46), Vector2(34.85, 42.75), 1.7, 0.082, pavement_finish)
	var cars := [[0, 0, 51, 0.0], [1, 2, 51, 0.0], [0, 4, 51, 0.0],
		[2, 1, 63, PI], [0, 3, 63, PI], [1, 5, 63, PI], [2, 7, 63, PI]]
	for i in cars.size():
		var details: Array = cars[i]
		var vehicle := ParkedCar.new()
		vehicle.name = "Véhicule %02d" % (i + 1)
		vehicle.position = Vector3(37.335 + details[1] * 2.67, 0.054, details[2])
		vehicle.rotation.y = details[3]
		parking.add_child(vehicle)
		vehicle.build(details[0], i)
	var sign := Label3D.new()
	sign.double_sided = false      # vue de dos, une enseigne n'apparaît pas à l'envers
	sign.text = "P  /  CAMPUS"
	sign.outline_size = 8
	sign.font_size = 48
	sign.pixel_size = 0.013
	sign.position = Vector3(53, 2.1, 45)
	sign.rotation.y = PI
	parking.add_child(sign)


func _crosswalk(parent: Node3D, at: Vector2, north_south: bool) -> void:
	for lane in range(-3, 4):
		var offset := Vector2(0, lane * 0.92) if north_south else Vector2(lane * 0.92, 0)
		var point := at + offset
		var dimensions := Vector2(2.8, 0.46) if north_south else Vector2(0.46, 2.8)
		_tile(parent, Vector3(point.x, 0.071, point.y), dimensions, marking_finish)


func _group(title: String) -> Node3D:
	var section := Node3D.new()
	section.name = title
	add_child(section)
	return section


func _strip(parent: Node3D, a: Vector2, b: Vector2, width: float, y: float,
		finish: Material) -> void:
	var middle := (a + b) * 0.5
	var direction := a.direction_to(b)
	var segment := _tile(parent, Vector3(middle.x, y, middle.y), Vector2(width, a.distance_to(b)), finish)
	segment.rotation.y = atan2(direction.x, direction.y)


func _tile(parent: Node3D, at: Vector3, dimensions: Vector2, finish: Material) -> MeshInstance3D:
	var panel := PlaneMesh.new()
	panel.size = dimensions
	panel.material = finish
	var instance := MeshInstance3D.new()
	instance.mesh = panel
	instance.position = at
	parent.add_child(instance)
	return instance


func _finish(color: Color, texture: Texture2D = null) -> StandardMaterial3D:
	var finish := StandardMaterial3D.new()
	finish.albedo_color = color
	finish.albedo_texture = texture
	finish.uv1_triplanar = true
	finish.uv1_world_triplanar = true
	finish.uv1_scale = Vector3.ONE * 0.23
	finish.roughness = 0.9
	return finish
