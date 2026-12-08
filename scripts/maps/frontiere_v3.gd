@tool
extends Node3D
## Maquette locale : coordonnées X/Z en mètres, nord vers -Z.

const Pilot = preload("res://scripts/maps/frontiere_v3_pilot.gd")
const ORION_CAMPUS := preload("res://scenes/maps/frontiere_v3/Orion.tscn")
const ORION_SERVICE_POST := preload("res://scenes/maps/frontiere_v3/Orion_M1.tscn")
const DELTA_TERMINAL := preload("res://scenes/maps/frontiere_v3/Delta.tscn")
const DELTA_WEIGH_STATION := preload("res://scenes/maps/frontiere_v3/Delta_M2.tscn")
const SECTOR_SCENES := [ORION_CAMPUS, DELTA_TERMINAL,
	preload("res://scenes/maps/frontiere_v3/Massif.tscn"),
	preload("res://scenes/maps/frontiere_v3/Citadelle.tscn"),
	preload("res://scenes/maps/frontiere_v3/Nama.tscn")]
const APPROACH_DECOR := preload("res://scripts/maps/approches_v3.gd")
const REINFORCEMENTS := preload("res://scripts/maps/frontiere_v3_reinforcements.gd")
const SECTOR_LABELS := [Vector3(0, 22, 0), Vector3(4, 17, -38), Vector3(0, 26, -11),
	Vector3(-14.1, 23.5, -13), Vector3(17, 15, -5)]
const AFTERNOON_SUN := preload("res://scenes/maps/lighting/afternoon_sun.tscn")
const FRONTIER_LIGHT := preload("res://scenes/maps/lighting/frontiere_daylight.tres")
const LANDSCAPE_SHADER := preload("res://shaders/frontiere_v3_landscape.gdshader")
const FOLIAGE := preload("res://scripts/maps/frontiere_v3_foliage.gd")
const FIR := preload("res://maps/frontiere01/models/fir_c.glb")
const TALL_FIR := preload("res://maps/frontiere01/models/fir_a.glb")
const HIGH_FIR := preload("res://maps/frontiere01/models/fir_b.glb")
const FIR_VARIANTS := [FIR, TALL_FIR, HIGH_FIR]
const FIR_HEIGHTS := [9.0, 13.0, 17.0]
const DRY_TREE := preload("res://maps/frontiere01/models/nama_quiver_01.glb")
const FERN := preload("res://maps/frontiere01/models/pine_fern_b.glb")
const BOULDER := preload("res://maps/frontiere01/models/pine_rock_a.glb")
const DRY_BOULDER := preload("res://maps/frontiere01/models/nama_boulder_03.glb")
const CLIFF := preload("res://maps/frontiere01/models/nama_cliff_01.glb")
const CELL := 6
const HALF := 600
const ZONES := [
	["Orion", Vector2(-380, -350), Vector2(118, 100), Color("#719495")],
	["Delta", Vector2(375, -345), Vector2(125, 102), Color("#909ca7")],
	["Massif central", Vector2(0, 0), Vector2(120, 110), Color("#a59487")],
	["Citadelle", Vector2(-380, 350), Vector2(118, 110), Color("#b4c6cf")],
	["Nama", Vector2(380, 350), Vector2(140, 113), Color("#bb9b69")],
]
# Les chemins partent des centres. Les rayons définissent la largeur des bandes au sol.
const TRACKS := [
	[0, 1, Vector2(-110, -413), Vector2(150, -406), 46.0],
	[1, 4, Vector2(455, -120), Vector2(449, 120), 44.0],
	[3, 0, Vector2(-453, 115), Vector2(-455, -150), 44.0],
	[0, 2, Vector2(-230, -245), Vector2(-117, -105), 40.0],
	[4, 2, Vector2(224, 257), Vector2(136, 129), 42.0],
]
# Les ponts n'occupent que la partie centrale de leur liaison.
const BRIDGES := [[1, 2], [3, 4]]
const BRIDGE_GAP := 42.0
const BRIDGE_SPAN := 114.0
const ZONE_HEIGHTS := [24.0, 15.0, 32.0, 46.0, 4.0]
const BRIDGE_HEIGHTS := [22.0, 18.0]
const SHELTER_OFFSETS := [Vector2(-46, -23), Vector2(48, -12), Vector2(14, 58)]
# Centre, rayon et hauteur ajoutée au terrain voisin.
const HILLS := [
	[Vector2(-130, -405), 105.0, 17.0],
	[Vector2(462, 104), 105.0, 12.0],
	[Vector2(-442, 115), 100.0, 16.0],
	[Vector2(-251, -217), 100.0, 13.0],
	[Vector2(265, 253), 120.0, 18.0],
]
const MINI_ZONES := [
	["M1 · Poste de service", Vector2(15, -410)],
	["M2 · Poste de pesage", Vector2(452, 0)],
	["M3 · Abri technique", Vector2(180, 193)],
	["M4 · Dalle de maintenance", Vector2(-174, -175)],
	["M5 · Refuge de montagne", Vector2(-454, -18)],
]
const CONCRETE := Color("#a49f91")
const BRIDGE := Color("#bb733a")
const LAND_COLOR := -1
const WATER_COLOR := -2
const ROCK_COLOR := -3
const OUTSIDE := -4
const PREVIEW_CHILD := &"_frontiere_v3_generated"
const CELL_CORNERS := [Vector2i.ZERO, Vector2i(CELL, 0), Vector2i(CELL, CELL), Vector2i(0, CELL)]
const CELL_NEIGHBORS := [Vector2i(0, -CELL), Vector2i(CELL, 0), Vector2i(0, CELL), Vector2i(-CELL, 0)]

@export_tool_button("Rafraîchir l’aperçu V3") var refresh_preview := _refresh_editor_preview
## Lancer la scène seule (F6) en mode visite : déplacement libre, téléports, vue de dessus et chrono. Jamais en partie.
@export var visite := false

var materials: Dictionary = {}
var level_pads: Array[Vector2] = []
var ridge_noise := FastNoiseLite.new()
var face_noise := FastNoiseLite.new()
var foliage_materials: Dictionary = {}
var foliage_meshes: Dictionary = {}


func _ready() -> void:
	_build_map()
	# outils de visite (déplacement libre, téléports 1 à 5, vue de dessus, chrono) : seulement si on les demande, jamais en partie
	if Engine.is_editor_hint() or not visite:
		return
	var player := Pilot.new()
	_add_generated_child(player)
	var starts := PackedVector3Array()
	for zone in ZONES:
		var point: Vector2 = zone[1] + Vector2(0, 26)
		starts.append(Vector3(point.x, _ground_height(point) + 0.6, point.y))
	var crates: Array[Node3D] = []
	var folder := get_node_or_null("Loot")
	if folder != null:
		for point in folder.find_children("*", "Marker3D", true, false):
			crates.append(point as Node3D)
	player.setup(starts, crates)


func _refresh_editor_preview() -> void:
	_rebuild_preview.call_deferred()


func _rebuild_preview() -> void:
	for child in get_children():
		if child.has_meta(PREVIEW_CHILD):
			remove_child(child)
			child.queue_free()
	_build_map()


func _add_generated_child(child: Node) -> void:
	child.set_meta(PREVIEW_CHILD, true)
	add_child(child, true)


func _build_map() -> void:
	level_pads.clear()
	materials.clear()
	foliage_materials.clear()
	ridge_noise.seed = 6381
	ridge_noise.frequency = 0.006
	ridge_noise.fractal_octaves = 2
	face_noise.seed = 713
	face_noise.frequency = 0.021
	face_noise.fractal_octaves = 2
	for index in ZONES.size():
		var zone: Array = ZONES[index]
		level_pads.append(zone[1])
		for offset: Vector2 in SHELTER_OFFSETS:
			level_pads.append(zone[1] + offset)
		for definition in REINFORCEMENTS.SITES[index]:
			level_pads.append(zone[1] + definition[0])
	for spot in MINI_ZONES:
		level_pads.append(spot[1])
	_build_light()
	_build_terrain()
	_build_structures()
	_dress_landscape()


func _build_light() -> void:
	var sunlight := AFTERNOON_SUN.instantiate() as DirectionalLight3D
	sunlight.rotation_degrees = Vector3(-37, -40, 0)
	sunlight.directional_shadow_max_distance = 260.0
	sunlight.light_color = Color(1.0, 0.94, 0.85)
	sunlight.light_energy = 1.16
	# ombres nettes : les ombres douces (taille du soleil) sont échantillonnées au hasard et dessinent une trame sous les arbres
	sunlight.light_angular_distance = 0.0
	_add_generated_child(sunlight)
	var world_light := WorldEnvironment.new()
	world_light.name = "Lumière et étalonnage V3"
	var ambient := FRONTIER_LIGHT.duplicate() as Environment
	ambient.tonemap_mode = Environment.TONE_MAPPER_AGX
	ambient.tonemap_exposure = 0.98
	ambient.ambient_light_energy = 0.72
	ambient.adjustment_enabled = true
	ambient.adjustment_brightness = 0.99
	ambient.adjustment_contrast = 1.07
	ambient.adjustment_saturation = 0.86
	ambient.glow_enabled = false
	ambient.ssr_enabled = false
	ambient.volumetric_fog_enabled = false
	ambient.fog_density = 0.00014
	world_light.environment = ambient
	_add_generated_child(world_light)


func _build_terrain() -> void:
	var surface := SurfaceTool.new()
	surface.begin(Mesh.PRIMITIVE_TRIANGLES)
	var kinds: Dictionary = {}
	var ground_vertices: Dictionary = {}
	var path_vertices: Dictionary = {}
	var rock_tops: Dictionary = {}
	for z in range(-HALF, HALF, CELL):
		for x in range(-HALF, HALF, CELL):
			var cell := Vector2i(x, z)
			var point := Vector2(x + CELL / 2.0, z + CELL / 2.0)
			if pow(point.x / 600.0, 4) + pow(point.y / 600.0, 4) > 1.0:
				continue
			var kind := _terrain_kind(point)
			kinds[cell] = kind

	var outline := _smooth_cliff_outline(kinds)
	var rock_depth := _rock_depth_field(kinds)
	for cell: Vector2i in kinds:
		var kind: int = kinds[cell]
		var corners := [cell + CELL_CORNERS[0], cell + CELL_CORNERS[1],
			cell + CELL_CORNERS[2], cell + CELL_CORNERS[3]]
		var tops: Array[Vector3] = []
		for corner: Vector2i in corners:
			var point: Vector2 = outline.get(corner, Vector2(corner))
			if not ground_vertices.has(corner):
				ground_vertices[corner] = _ground_height(point)
			if kind == LAND_COLOR and not path_vertices.has(point):
				path_vertices[point] = _path_distance(point)
			if kind == ROCK_COLOR:
				if not rock_tops.has(corner):
					rock_tops[corner] = _rock_vertex(corner, point, ground_vertices[corner], rock_depth)
				tops.append(rock_tops[corner])
			else:
				tops.append(Vector3(point.x, _surface_height(kind, ground_vertices[corner]), point.y))
		_quad(surface, tops[0], tops[1], tops[2], tops[3], kind, path_vertices)
		for edge in range(4):
			var neighbor: int = kinds.get(cell + CELL_NEIGHBORS[edge], OUTSIDE)
			if neighbor == kind or (neighbor >= LAND_COLOR and kind >= LAND_COLOR):
				continue
			var next := (edge + 1) % 4
			var first := tops[edge]
			var last := tops[next]
			var start: Vector2i = corners[edge]
			var end: Vector2i = corners[next]
			var low_first := _surface_height(neighbor, ground_vertices[start])
			var low_last := _surface_height(neighbor, ground_vertices[end])
			if neighbor == ROCK_COLOR:
				continue
			if low_first < first.y:
				var start_point: Vector2 = outline.get(start, Vector2(start))
				var end_point: Vector2 = outline.get(end, Vector2(end))
				var bottom_first := Vector3(start_point.x, low_first, start_point.y)
				var bottom_last := Vector3(end_point.x, low_last, end_point.y)
				if kind == ROCK_COLOR:
					_cliff_face(surface, first, last, bottom_first, bottom_last)
				else:
					_quad(surface, last, first, bottom_first, bottom_last, ROCK_COLOR, {})

	surface.generate_normals()
	var material := ShaderMaterial.new()
	material.shader = LANDSCAPE_SHADER
	material.set_shader_parameter("forest_texture", preload("res://maps/frontiere01/textures/forest_ground_alb_ht.png"))
	material.set_shader_parameter("earth_texture", preload("res://maps/frontiere01/textures/dirt_road_alb_ht.png"))
	material.set_shader_parameter("sand_texture", preload("res://maps/frontiere01/textures/sand_alb_ht.png"))
	material.set_shader_parameter("rock_texture", preload("res://maps/frontiere01/textures/cliff_alb_ht.png"))
	surface.set_material(material)
	var terrain := MeshInstance3D.new()
	terrain.name = "Relief"
	terrain.mesh = surface.commit()
	_add_generated_child(terrain)
	terrain.create_trimesh_collision()
	for body in terrain.get_children():
		body.add_to_group("relief_surface")
	var sea_material := material.duplicate() as ShaderMaterial
	sea_material.set_shader_parameter("sea_surface", true)
	var sea_mesh := PlaneMesh.new()
	sea_mesh.size = Vector2(10000, 10000)
	sea_mesh.material = sea_material
	var sea := MeshInstance3D.new()
	sea.name = "Mer"
	sea.position.y = -37.5
	sea.mesh = sea_mesh
	sea.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	_add_generated_child(sea)


func _terrain_kind(point: Vector2) -> int:
	for i in ZONES.size():
		var zone: Array = ZONES[i]
		if ((point - zone[1]) / zone[2]).length() <= 1.0:
			return i
	for route in TRACKS:
		var points := PackedVector2Array([ZONES[route[0]][1], route[2], route[3], ZONES[route[1]][1]])
		for i in range(points.size() - 1):
			if point.distance_to(Geometry2D.get_closest_point_to_segment(point, points[i], points[i + 1])) <= route[4]:
				return LAND_COLOR
	for bridge in BRIDGES:
		var start: Vector2 = ZONES[bridge[0]][1]
		var end: Vector2 = ZONES[bridge[1]][1]
		var direction := start.direction_to(end)
		var offset := point - (start + end) / 2.0
		if absf(offset.dot(direction)) < BRIDGE_GAP and absf(offset.cross(direction)) < 100.0:
			return WATER_COLOR
		if point.distance_to(Geometry2D.get_closest_point_to_segment(point, start, end)) < 24.0:
			return LAND_COLOR
	return ROCK_COLOR


func _base_height(point: Vector2) -> float:
	var height := 4.0
	for i in ZONES.size():
		var center: Vector2 = ZONES[i][1]
		height += (ZONE_HEIGHTS[i] - 4.0) * (1.0 - smoothstep(97.0, 320.0, point.distance_to(center)))
	for hill in HILLS:
		height += hill[2] * (1.0 - smoothstep(0.0, hill[1], point.distance_to(hill[0])))
	# Cuvette douce de la carrière, à l'écart de la voie centrale et des bâtiments.
	var quarry := (point - Vector2(445, 352)) / Vector2(36, 31)
	height -= 6.1 * (1.0 - smoothstep(0.10, 1.0, quarry.length()))
	return height


func _path_distance(point: Vector2) -> float:
	var distance := 24.0
	for route in TRACKS:
		var points := PackedVector2Array([ZONES[route[0]][1], route[2], route[3], ZONES[route[1]][1]])
		for i in range(3):
			var nearest := Geometry2D.get_closest_point_to_segment(point, points[i], points[i + 1])
			distance = minf(distance, point.distance_to(nearest))
	for bridge in BRIDGES:
		var nearest := Geometry2D.get_closest_point_to_segment(point, ZONES[bridge[0]][1], ZONES[bridge[1]][1])
		distance = minf(distance, point.distance_to(nearest))
	return distance


func _ground_height(point: Vector2) -> float:
	var height := _base_height(point)
	for pad in level_pads:
		var distance := point.distance_to(pad)
		if distance < 33.0:
			height = lerpf(height, _base_height(pad), 1.0 - smoothstep(15.0, 33.0, distance))
	for i in BRIDGES.size():
		var pair: Array = BRIDGES[i]
		var start: Vector2 = ZONES[pair[0]][1]
		var end: Vector2 = ZONES[pair[1]][1]
		var direction := start.direction_to(end)
		var offset := point - (start + end) / 2.0
		var along := 1.0 - smoothstep(BRIDGE_SPAN / 2.0 + CELL, 140.0, absf(offset.dot(direction)))
		var across := 1.0 - smoothstep(18.0, 43.0, absf(offset.cross(direction)))
		height = lerpf(height, BRIDGE_HEIGHTS[i], along * across)
	return height


func _mesh_ground_height(point: Vector2) -> float:
	var corner := (point / CELL).floor() * CELL
	var fraction := (point - corner) / CELL
	var a := _ground_height(corner)
	var c := _ground_height(corner + Vector2(CELL, CELL))
	if fraction.x >= fraction.y:
		var b := _ground_height(corner + Vector2(CELL, 0))
		return a * (1.0 - fraction.x) + b * (fraction.x - fraction.y) + c * fraction.y
	var d := _ground_height(corner + Vector2(0, CELL))
	return a * (1.0 - fraction.y) + d * (fraction.y - fraction.x) + c * fraction.x


func _surface_height(kind: int, ground: float) -> float:
	match kind:
		OUTSIDE:
			return -38.0
		WATER_COLOR:
			return -29.0
	return ground


func _smooth_cliff_outline(kinds: Dictionary) -> Dictionary:
	var links: Dictionary = {}
	for cell: Vector2i in kinds:
		if kinds[cell] != ROCK_COLOR:
			continue
		for edge in range(4):
			if kinds.get(cell + CELL_NEIGHBORS[edge], OUTSIDE) == ROCK_COLOR:
				continue
			var start: Vector2i = cell + CELL_CORNERS[edge]
			var end: Vector2i = cell + CELL_CORNERS[(edge + 1) % 4]
			if not links.has(start):
				links[start] = []
			if not links.has(end):
				links[end] = []
			links[start].append(end)
			links[end].append(start)
	var outline: Dictionary = {}
	for vertex: Vector2i in links:
		outline[vertex] = Vector2(vertex)
	# Les bords qui se touchent à un seul coin restent fixes.
	for pass_index in range(5):
		var next := outline.duplicate()
		for vertex: Vector2i in links:
			var neighbors: Array = links[vertex]
			if neighbors.size() != 2:
				continue
			var middle: Vector2 = (outline[neighbors[0]] + outline[neighbors[1]]) * 0.5
			var current: Vector2 = outline[vertex]
			var offset := (current.lerp(middle, 0.54) - Vector2(vertex)).limit_length(CELL * 0.53)
			next[vertex] = Vector2(vertex) + offset
		outline = next
	return outline


func _rock_vertex(corner: Vector2i, point: Vector2, ground: float, rock_depth: Dictionary) -> Vector3:
	var ridge := ridge_noise.get_noise_2d(corner.x, corner.y)
	var split := face_noise.get_noise_2d(corner.x + 825, corner.y - 340)
	var distance := 0.0
	for move: Vector2i in CELL_CORNERS:
		distance += float(rock_depth.get(corner - move, 0.0)) * 0.25
	var interior := smoothstep(3.0, 60.0, distance)
	var slope_height := 18.0 + interior * (41.0 + 29.0 * ridge)
	return Vector3(point.x, ground + slope_height + ridge * 12.0 + split * 2.0, point.y)


func _rock_depth_field(kinds: Dictionary) -> Dictionary:
	var depth: Dictionary = {}
	var rock_cells: Array[Vector2i] = []
	for cell: Vector2i in kinds:
		if kinds[cell] == ROCK_COLOR:
			rock_cells.append(cell)
			depth[cell] = 60.0
	# kinds est construit ligne par ligne. Deux passes mesurent la distance aux bords.
	for spread in [1, -1]:
		for i in range(rock_cells.size()):
			var index := i if spread == 1 else rock_cells.size() - i - 1
			var cell := rock_cells[index]
			var nearest: float = depth[cell]
			for previous: Vector2i in [Vector2i.LEFT, Vector2i.UP, Vector2i(-1, -1), Vector2i(1, -1)]:
				var offset: Vector2i = previous * CELL * spread
				var from_neighbor := float(depth.get(cell + offset, 0.0)) + Vector2(offset).length()
				nearest = minf(nearest, from_neighbor)
			depth[cell] = nearest
	return depth


func _cliff_face(surface: SurfaceTool, top_first: Vector3, top_last: Vector3,
		bottom_first: Vector3, bottom_last: Vector3) -> void:
	var previous_first := bottom_first
	var previous_last := bottom_last
	for fraction in [0.30, 0.67, 1.0]:
		var first := _cliff_break(bottom_first, top_first, fraction)
		var last := _cliff_break(bottom_last, top_last, fraction)
		_quad(surface, last, first, previous_first, previous_last, ROCK_COLOR, {})
		previous_first = first
		previous_last = last


func _cliff_break(bottom: Vector3, top: Vector3, fraction: float) -> Vector3:
	var point := bottom.lerp(top, fraction)
	var bulge := sin(fraction * PI)
	var grain := face_noise.get_noise_2d(bottom.x + fraction * 135.0, bottom.z)
	point.x += grain * bulge * 3.6
	point.z += grain * bulge * 2.8
	point.y += grain * bulge * 1.6
	return point


func _quad(surface: SurfaceTool, a: Vector3, b: Vector3, c: Vector3, d: Vector3,
		kind: int, path_vertices: Dictionary) -> void:
	surface.set_smooth_group(0)
	var layer := 2.0 if kind == WATER_COLOR else (1.0 if kind == ROCK_COLOR else 0.0)
	for vertex: Vector3 in [a, b, c, a, c, d]:
		var distance := 20.0 if kind != LAND_COLOR else float(path_vertices[Vector2(vertex.x, vertex.z)])
		surface.set_uv(Vector2(layer, distance))
		surface.add_vertex(vertex)


func _build_structures() -> void:
	for i in ZONES.size():
		var zone: Array = ZONES[i]
		var sector := _group(zone[0], zone[1])
		var layout := (SECTOR_SCENES[i] as PackedScene).instantiate()
		sector.add_child(layout)
		var center: Vector2 = zone[1]
		var sector_altitude := sector.position.y
		var local_ground := func(point: Vector2) -> float:
			return _mesh_ground_height(center + point) - sector_altitude
		var extra := REINFORCEMENTS.new()
		extra.name = "Annexes et couverts"
		sector.add_child(extra)
		extra.build(i, local_ground)
		if i == 0:
			layout.get_node("RuesEtParking").connect_approaches(local_ground)
		_sign(zone[0], SECTOR_LABELS[i], sector, 0.06)
	for i in TRACKS.size():
		var spot: Array = MINI_ZONES[i]
		var stop := _group(spot[0], spot[1])
		_box("Dalle", Vector3(0, 0.05, 0), Vector3(18, 0.1, 13), CONCRETE, stop)
		if i == 0:
			stop.add_child(ORION_SERVICE_POST.instantiate())
		elif i == 1:
			stop.add_child(DELTA_WEIGH_STATION.instantiate())
		else:
			var decor := APPROACH_DECOR.new()
			stop.add_child(decor)
			decor.dress(i)
		_sign(spot[0], Vector3(0, 5, 0), stop, 0.035)

	for i in BRIDGES.size():
		var pair: Array = BRIDGES[i]
		var start: Vector2 = ZONES[pair[0]][1]
		var end: Vector2 = ZONES[pair[1]][1]
		var direction := start.direction_to(end)
		var bridge := _group("Pont %d" % (i + 1), (start + end) / 2.0)
		bridge.position.y = BRIDGE_HEIGHTS[i]
		bridge.rotation.y = atan2(direction.x, direction.y)
		var length := BRIDGE_SPAN
		_box("Tablier", Vector3(0, -0.5, 0), Vector3(10, 1, length), BRIDGE, bridge)
		for side in [-1, 1]:
			_box("Garde-corps", Vector3(side * 4.8, 0.55, 0), Vector3(0.35, 1.1, length), BRIDGE.darkened(0.22), bridge)
		_box("Couvert", Vector3(2.6, 0.65, 10), Vector3(2, 1.3, 3), CONCRETE, bridge)
		_sign(["B1 · Pont du ravin", "B2 · Pont sud"][i], Vector3(0, 4, 0), bridge, 0.045)


func _dress_landscape() -> void:
	var landscape := Node3D.new()
	landscape.name = "Végétation et formations rocheuses"
	_add_generated_child(landscape)
	var rng := RandomNumberGenerator.new()
	rng.seed = 38073
	_dress_orion_edges(landscape, rng)
	_dress_new_sector_edges(landscape, rng)
	for z in range(-530, 531, 23):
		for x in range(-535, 536, 23):
			var point := Vector2(x, z) + Vector2(rng.randf_range(-6, 6), rng.randf_range(-6, 6))
			var kind := _terrain_kind(point)
			if kind < LAND_COLOR or _path_distance(point) < 14.0:
				continue
			if _near_turf_structure(point):
				continue
			var skirt := kind == LAND_COLOR or ((point - Vector2(ZONES[kind][1])) / Vector2(ZONES[kind][2])).length() > 0.74
			if not skirt or rng.randf() > 0.70:
				continue
			var dry := point.distance_to(Vector2(380, 350)) < 290.0
			var alpine := point.distance_to(Vector2(-380, 350)) < 190.0
			var rocky := rng.randf() < (0.72 if alpine else 0.32)
			var fir_index := rng.randi_range(0, FIR_VARIANTS.size() - 1)
			var prefab: PackedScene = (DRY_BOULDER if dry else BOULDER) if rocky else (DRY_TREE if dry else FIR_VARIANTS[fir_index])
			var scale_factor := rng.randf_range(1.35, 2.25) if rocky else rng.randf_range(0.75, 1.38)
			var y := _mesh_ground_height(point) - (0.24 if rocky else 0.18)
			var prop := _landscape_prop(prefab, point, y, scale_factor, rng.randf_range(0.0, TAU), landscape)
			if not rocky:
				prop.add_to_group("hook_tree")
				if not dry:
					_apply_foliage_cutout(prop)
					_add_fir_crown(prop, FIR_HEIGHTS[fir_index])
				_tree_collision(point, y, scale_factor, landscape)
			else:
				# les rochers dispersés n'avaient aucune collision : on les traversait
				for mesh in prop.find_children("*", "MeshInstance3D", true, false):
					(mesh as MeshInstance3D).create_trimesh_collision()
	for route in TRACKS:
		for point: Vector2 in [route[2] + Vector2(-13, 14), route[3] + Vector2(12, -16)]:
			var dry := point.distance_to(Vector2(380, 350)) < 290.0
			var rock := _landscape_prop(DRY_BOULDER if dry else BOULDER, point, _ground_height(point) - 0.18,
				1.8 if dry else 3.2, rng.randf_range(0.0, TAU), landscape)
			for mesh in rock.find_children("*", "MeshInstance3D", true, false):
				(mesh as MeshInstance3D).create_trimesh_collision()
	for pair in BRIDGES:
		var start: Vector2 = ZONES[pair[0]][1]
		var end: Vector2 = ZONES[pair[1]][1]
		var direction := start.direction_to(end)
		var midpoint := (start + end) / 2.0
		for side in [-1, 1]:
			for offset in [-1, 1]:
				var point: Vector2 = midpoint + direction.orthogonal() * side * 66 + direction * offset * 29
				_landscape_prop(CLIFF, point, -30.0, rng.randf_range(1.8, 2.7),
					atan2(direction.x, direction.y) + rng.randf_range(-0.4, 0.4), landscape)


func _near_turf_structure(point: Vector2) -> bool:
	for pad in level_pads:
		if point.distance_to(pad) < 20.0:
			return true
	var orion: Vector2 = ZONES[0][1]
	# Laisse les jardins, les trottoirs et les voies du campus libres de décor dispersé.
	var offset := point - orion
	if offset.x > -77 and offset.x < 83 and offset.y > -63 and offset.y < 71:
		return true
	var delta := point - Vector2(ZONES[1][1])
	if delta.x > -65 and delta.x < 66 and delta.y > -54 and delta.y < 65:
		return true
	var massif := (point - Vector2(ZONES[2][1])).abs()
	var citadel := (point - Vector2(ZONES[3][1])).abs()
	var nama := point - Vector2(ZONES[4][1])
	return (
		(massif.x < 52 and massif.y < 38)
		or (citadel.x < 38 and citadel.y < 34)
		or (nama.x > -44 and nama.x < 52 and nama.y > -33 and nama.y < 52)
	)


func _dress_new_sector_edges(parent: Node3D, rng: RandomNumberGenerator) -> void:
	var scatter := [
		[Vector2(0, 0), BOULDER, [Vector2(-55, 0), Vector2(-49, 22), Vector2(-39, 36),
			Vector2(33, 39), Vector2(48, 14), Vector2(45, -21), Vector2(-42, -26)]],
		[Vector2(-380, 350), BOULDER, [Vector2(-41, -21), Vector2(-42, 16), Vector2(-19, -36),
			Vector2(14, -38), Vector2(43, -18), Vector2(40, 20), Vector2(13, 37)]],
		[Vector2(380, 350), DRY_BOULDER, [Vector2(45, -12), Vector2(52, 16), Vector2(65, -12),
			Vector2(66, 14), Vector2(79, -1), Vector2(-40, 16), Vector2(-29, 42)]],
	]
	for area in scatter:
		for offset: Vector2 in area[2]:
			var point: Vector2 = area[0] + offset
			var prop := _landscape_prop(area[1], point, _mesh_ground_height(point) - 0.34,
				rng.randf_range(2.15, 3.2), rng.randf_range(0, TAU), parent)
			for child in prop.find_children("*", "MeshInstance3D", true, false):
				(child as MeshInstance3D).create_trimesh_collision()


func _dress_orion_edges(parent: Node3D, rng: RandomNumberGenerator) -> void:
	var center: Vector2 = ZONES[0][1]
	var groves := [
		Vector2(-55, 3), Vector2(-62, 16), Vector2(-64, 30), Vector2(-66, 52),
		Vector2(76, 5), Vector2(77, 18), Vector2(78, 28), Vector2(71, 51),
		Vector2(-7, 51), Vector2(-30, 64),
	]
	for index in groves.size():
		var offset: Vector2 = groves[index]
		var point := center + offset
		var height := _mesh_ground_height(point) - 0.18
		var size := rng.randf_range(0.65, 0.88)
		var variant := index % FIR_VARIANTS.size()
		var tree := _landscape_prop(FIR_VARIANTS[variant], point, height, size, rng.randf_range(0.0, TAU), parent)
		tree.add_to_group("hook_tree")
		_apply_foliage_cutout(tree)
		_add_fir_crown(tree, FIR_HEIGHTS[variant])
		_tree_collision(point, height, size, parent)
		for i in range(3):
			var tuft := point + Vector2(rng.randf_range(-2.2, 2.2), rng.randf_range(-2.2, 2.2))
			_landscape_prop(FERN, tuft, _mesh_ground_height(tuft) - 0.10, rng.randf_range(0.9, 1.4),
				rng.randf_range(0.0, TAU), parent)


func _landscape_prop(prefab: PackedScene, point: Vector2, height: float, size: float,
		yaw: float, parent: Node3D) -> Node3D:
	var prop := prefab.instantiate() as Node3D
	prop.position = Vector3(point.x, height, point.y)
	prop.rotation.y = yaw
	prop.scale = Vector3.ONE * size
	parent.add_child(prop, true)
	return prop


func _apply_foliage_cutout(tree: Node3D) -> void:
	for child in tree.find_children("*", "MeshInstance3D", true, false):
		var mesh := child as MeshInstance3D
		for slot in mesh.mesh.get_surface_count():
			var original := mesh.get_active_material(slot) as BaseMaterial3D
			if original == null or original.transparency == BaseMaterial3D.TRANSPARENCY_DISABLED:
				continue
			if not foliage_materials.has(original):
				var cutout := original.duplicate() as BaseMaterial3D
				cutout.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA_SCISSOR
				cutout.alpha_scissor_threshold = 0.13
				cutout.cull_mode = BaseMaterial3D.CULL_DISABLED
				foliage_materials[original] = cutout
			mesh.set_surface_override_material(slot, foliage_materials[original])


func _add_fir_crown(tree: Node3D, height: float) -> void:
	if not foliage_meshes.has(height):
		foliage_meshes[height] = FOLIAGE.build(height, int(height) * 317)
	var needles := MeshInstance3D.new()
	needles.name = "Couronne de rameaux"
	needles.mesh = foliage_meshes[height]
	tree.add_child(needles)


func _tree_collision(point: Vector2, height: float, size: float, parent: Node3D) -> void:
	var trunk := StaticBody3D.new()
	trunk.name = "Tronc"
	trunk.position = Vector3(point.x, height + 1.5 * size, point.y)
	var collision := CollisionShape3D.new()
	var shape := CylinderShape3D.new()
	shape.radius = 0.34 * size      # tronc des sapins : environ 0,4 m de rayon au pied (modèle à l'échelle 1)
	shape.height = 3.0 * size
	collision.shape = shape
	trunk.add_child(collision)
	parent.add_child(trunk, true)


func _group(title: String, at: Vector2, parent: Node3D = null) -> Node3D:
	var item := Node3D.new()
	item.name = title.replace(".", " ")
	item.position = Vector3(at.x, _ground_height(at) if parent == null else 0.0, at.y)
	if parent == null:
		_add_generated_child(item)
	else:
		parent.add_child(item, true)
	return item


func _sign(title: String, at: Vector3, parent: Node3D, scale_px: float) -> void:
	# repères de zone pour l'éditeur seulement : en jeu, ces grands textes flottaient devant la vue
	if not Engine.is_editor_hint():
		return
	var sign := Label3D.new()
	sign.text = title
	sign.font_size = 32
	sign.pixel_size = scale_px
	sign.position = at
	sign.billboard = BaseMaterial3D.BILLBOARD_ENABLED
	parent.add_child(sign)


func _box(title: String, at: Vector3, size: Vector3, color: Color, parent: Node3D, solid := true) -> void:
	var shape := BoxMesh.new()
	shape.size = size
	if not materials.has(color):
		var material := StandardMaterial3D.new()
		material.albedo_color = color
		materials[color] = material
	shape.material = materials[color]
	var model := MeshInstance3D.new()
	model.name = title
	model.position = at
	model.mesh = shape
	parent.add_child(model, true)
	if solid:
		model.create_trimesh_collision()


## Pour l'export serveur (scripts/online/WorldExporter.cs) : étendue du relief, hauteur sous laquelle on meurt (ravins, mer),
## et zones praticables où la zone du battle royale peut se refermer (secteurs, mini-zones, chemins), en Vector3(x, z, rayon).
func export_info() -> Dictionary:
	var areas: Array[Vector3] = []
	for zone in ZONES:
		areas.append(Vector3(zone[1].x, zone[1].y, minf(zone[2].x, zone[2].y) * 0.8))
	for spot in MINI_ZONES:
		areas.append(Vector3(spot[1].x, spot[1].y, 22.0))
	for route in TRACKS:
		var points := PackedVector2Array([ZONES[route[0]][1], route[2], route[3], ZONES[route[1]][1]])
		for i in range(points.size() - 1):
			var length := points[i].distance_to(points[i + 1])
			var steps := maxi(1, int(length / 45.0))
			for k in range(1, steps):
				var p := points[i].lerp(points[i + 1], float(k) / steps)
				if _terrain_kind(p) == LAND_COLOR:
					areas.append(Vector3(p.x, p.y, route[4] * 0.6))
	var bridges: Array[Vector4] = []
	for pair in BRIDGES:
		var start: Vector2 = ZONES[pair[0]][1]
		var end: Vector2 = ZONES[pair[1]][1]
		var middle := (start + end) / 2.0
		var direction := start.direction_to(end)
		var a := middle - direction * BRIDGE_SPAN / 2.0
		var b := middle + direction * BRIDGE_SPAN / 2.0
		bridges.append(Vector4(a.x, a.y, b.x, b.y))
	return {"half": HALF, "death_floor": -15.0, "sea": -38.0, "play_areas": areas, "bridges": bridges,
		"colors": ZONES.map(func(z): return z[3])}


## Nature du sol en un point (pour le dessin de la carte) : 0 à 4 = secteur, -1 = chemin, -2 = ravin (eau), -3 = rocher, -4 = hors carte.
func terrain_kind_at(point: Vector2) -> int:
	if pow(point.x / 600.0, 4) + pow(point.y / 600.0, 4) > 1.0:
		return OUTSIDE
	return _terrain_kind(point)


## Hauteur du sol praticable (sans les falaises) : pour l'export, le relief plus haut de quelques mètres est interdit (montagnes).
func ground_height_at(point: Vector2) -> float:
	return _mesh_ground_height(point)


func path_distance_at(point: Vector2) -> float:
	return _path_distance(point)
