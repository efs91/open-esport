@tool
extends "res://scripts/maps/sector_dressing.gd"
## Bâtiments secondaires et couverts. Les emprises restent en dehors des voies principales.

const STATUE_PATH := "res://assets/maps/frontiere_v3/veilleur_des_cimes.glb"
const STEEL := Color("#48555b")
const GRANITE := Color("#8e999f")
const CREAM := Color("#c4c4ae")
const CYAN := Color("#6395a8")
const AMBER := Color("#c29046")
const BRONZE := Color("#917653")
const RUST := Color("#a66047")

# Centre local, emprise au sol et orientation de chaque annexe.
const SITES := [
	[[Vector2(-55, -52), Vector2(18, 12), 0.0], [Vector2(-11, -53), Vector2(14, 11), 0.0],
		[Vector2(12, -65), Vector2(12, 9), 0.0]],
	[[Vector2(-53, -22), Vector2(13, 8), 0.0], [Vector2(72, 17), Vector2(12, 10), PI * 0.5],
		[Vector2(70, 42), Vector2(12, 9), PI * 0.5]],
	[[Vector2(-52, -23), Vector2(14, 11), PI * 0.5], [Vector2(16, -48), Vector2(16, 11), 0.0],
		[Vector2(-51, 35), Vector2(15, 11), 0.0], [Vector2(48, 39), Vector2(14, 10), 0.0],
		[Vector2(-16, 48), Vector2(12, 9), PI]],
	[[Vector2(-51, -19), Vector2(14, 9), -PI * 0.5], [Vector2(50, -19), Vector2(13, 9), PI * 0.5],
		[Vector2(49, 18), Vector2(12, 9), PI * 0.5], [Vector2(-50, 23), Vector2(10, 8), PI * 0.5]],
	[[Vector2(-49, -19), Vector2(14, 11), 0.0], [Vector2(-42, 44), Vector2(14, 10), 0.0],
		[Vector2(28, -45), Vector2(18, 11), 0.0], [Vector2(17, 61), Vector2(13, 9), PI],
		[Vector2(46, 42), Vector2(12, 10), PI * 0.5]],
]
const NAMES := [
	["Annexe de recherche", "Atelier de prototypage", "Local des équipes"],
	["Contrôle des cargaisons", "Atelier chariots", "Magasin de pièces"],
	["Local batteries", "Sous-station", "Atelier télémétrie", "Magasin des câbles", "Cabine technique"],
	["Corps de garde", "Refuge du personnel", "Atelier des antennes", "Abri de ronde"],
	["Atelier des engins", "Magasin de maintenance", "Tri des minerais", "Poste des équipes", "Abri de la carrière"],
]
const COVER_POINTS := [
	[Vector2(-60, -39), Vector2(-32, -40), Vector2(5, -46), Vector2(-36, 1),
		Vector2(38, -7), Vector2(-43, 61), Vector2(63, 1)],
	[Vector2(-65, -12), Vector2(-55, 11), Vector2(-18, -20), Vector2(28, -18),
		Vector2(23, 45), Vector2(71, 29), Vector2(15, 55), Vector2(-27, 38)],
	[Vector2(-57, -6), Vector2(-43, -30), Vector2(-15, -45), Vector2(29, -33),
		Vector2(45, -10), Vector2(49, 15), Vector2(-41, 20), Vector2(-35, 44),
		Vector2(19, 47), Vector2(-11, 34), Vector2(14, 13), Vector2(-13, 17)],
	[Vector2(-44, -33), Vector2(-28, -39), Vector2(17, -40), Vector2(44, -35),
		Vector2(43, -9), Vector2(45, 10), Vector2(16, 37), Vector2(-23, 37),
		Vector2(-43, 11), Vector2(-13, 7), Vector2(12, -8)],
	[Vector2(-56, -4), Vector2(-44, 13), Vector2(-23, 39), Vector2(-18, 54),
		Vector2(22, 53), Vector2(35, 22), Vector2(43, -20), Vector2(17, -34),
		Vector2(-31, -39), Vector2(57, -8), Vector2(58, 14), Vector2(30, 7)],
]


func build(index: int, ground_height: Callable) -> void:
	for i in SITES[index].size():
		var definition: Array = SITES[index][i]
		var point := _ground(definition[0], ground_height)
		_annex(index, NAMES[index][i], point, definition[1], definition[2])
	for i in COVER_POINTS[index].size():
		var at: Vector2 = COVER_POINTS[index][i]
		_cover(index, i, at, ground_height)
	if index == 2:
		_tower("Pylône hertzien", _ground(Vector2(51, -34), ground_height), 24.0, CYAN)
	elif index == 3:
		_tower("Tour de communication des Cimes", _ground(Vector2(-47, -46), ground_height), 29.0, RUST)
		_memorial(_ground(Vector2(8, -17), ground_height))


func _ground(point: Vector2, height_at: Callable) -> Vector3:
	return Vector3(point.x, height_at.call(point), point.y)


func _annex(style: int, title: String, origin: Vector3, size: Vector2, yaw: float) -> void:
	var annex := group(self, title, origin)
	annex.rotation.y = yaw
	var frame := finish(STEEL)
	var frontage := finish([CYAN, AMBER, CYAN, RUST, AMBER][style])
	var wall := finish([CREAM, Color("#a8a899"), GRANITE, GRANITE, Color("#a87d5c")][style],
		ROCK if style == 3 else CONCRETE)
	var eaves := [4.1, 4.65, 3.5, 3.25, 4.0][style] as float
	var slab := finish(CREAM if style == 0 else GRANITE, CONCRETE)
	var entry := 3.9 if style == 1 or style == 4 else 3.05
	block(annex, Vector3(0, -0.07, 0), Vector3(size.x + 0.5, 0.23, size.y + 0.45), slab)
	var wall_thickness := 0.64 if style == 2 or style == 3 else 0.32
	for side in [-1, 1]:
		block(annex, Vector3(side * (size.x * 0.5 - wall_thickness * 0.5), eaves * 0.5, 0),
			Vector3(wall_thickness, eaves, size.y), wall)
		var panel := (size.x - entry) * 0.5
		for end in [-1, 1]:
			block(annex, Vector3(side * (entry * 0.5 + panel * 0.5), eaves * 0.5, end * size.y * 0.5),
				Vector3(panel, eaves, wall_thickness), wall)
		var accent_x: float = side * (entry * 0.5 + 0.22)
		block(annex, Vector3(accent_x, 1.62, size.y * 0.5 + wall_thickness * 0.65),
			Vector3(0.22, 2.92, 0.17), frontage, false)
	for end in [-1, 1]:
		block(annex, Vector3(0, (eaves + 2.62) * 0.5, end * size.y * 0.5),
			Vector3(entry + 0.14, eaves - 2.62, wall_thickness), wall)
	if style == 3:
		roof_pair(annex, size.x * 0.52, size.y + 0.75, eaves, 2.05, finish(Color("#c0cbd1"), CONCRETE))
	elif style == 4:
		block(annex, Vector3(0, eaves + 0.46, 0), Vector3(size.x + 0.95, 0.32, size.y + 0.9),
			finish(RUST), true, Vector3(-0.15, 0, 0))
		for ridge in range(-2, 3):
			block(annex, Vector3(ridge * size.x * 0.19, eaves + 0.68, 0),
				Vector3(0.08, 0.06, size.y + 0.8), frontage, false, Vector3(-0.15, 0, 0))
	else:
		block(annex, Vector3(0, eaves + 0.07, 0), Vector3(size.x + 0.67, 0.43, size.y + 0.63), frame)
		var canopy_depth := 2.4 if style == 0 or style == 1 else 1.1
		block(annex, Vector3(0, 2.81, size.y * 0.5 + canopy_depth * 0.32),
			Vector3(entry + 2.1, 0.27, canopy_depth), frontage)
	lettering(annex, title.to_upper(), Vector3(0, eaves - 0.50, size.y * 0.5 + wall_thickness * 0.73), 0, 0.007)
	for x in [-1.0, 1.0]:
		var offset: float = x * (size.x * 0.5 - 1.53)
		block(annex, Vector3(offset, 0.79, 0.75 * x), Vector3(1.25, 1.58, 2.15), frame)
		crate(annex, Vector3(offset, 0.05, -2.0 * x), 1.05)


func _cover(style: int, index: int, at: Vector2, height_at: Callable) -> void:
	var rack := group(self, "Couvert", _ground(at, height_at))
	rack.rotation.y = (index % 4) * PI / 5.0
	var solid := finish(GRANITE if style == 3 else CREAM, ROCK if style == 3 else CONCRETE)
	var metal := finish(AMBER if style == 1 or style == 4 else STEEL)
	if index % 3 == 0:
		block(rack, Vector3(0, 0.57, 0), Vector3(4.0, 1.14, 0.78), solid)
		block(rack, Vector3(1.62, 0.57, 0.87), Vector3(0.76, 1.14, 1.82), solid)
		block(rack, Vector3(0, 1.15, 0), Vector3(4.1, 0.12, 0.82), metal, false)
	elif index % 3 == 1:
		crate(rack, Vector3(-0.82, -0.06, 0), 1.40, 0.06)
		crate(rack, Vector3(0.84, -0.06, 0.28), 1.30, -0.08)
		crate(rack, Vector3(-0.82, 1.50, 0), 1.13)
	else:
		block(rack, Vector3(0, 0.84, 0), Vector3(2.8, 1.68, 1.13), metal)
		for x in [-0.95, 0.0, 0.95]:
			block(rack, Vector3(x, 0.84, 0.59), Vector3(0.09, 1.40, 0.11), solid, false)


func _tower(title: String, at: Vector3, height: float, accent: Color) -> void:
	var tower := group(self, title, at)
	var steel := finish(STEEL)
	var highlight := finish(accent)
	var foundation := finish(GRANITE, CONCRETE)
	for side in [-1, 1]:
		for cross in [-1, 1]:
			var start := Vector3(side * 2.3, 0, cross * 2.3)
			var end := Vector3(side * 0.76, height, cross * 0.76)
			block(tower, start + Vector3.UP * 0.38, Vector3(1.72, 0.76, 1.72), foundation)
			beam(tower, start, end, 0.12, steel)
			for section in range(6):
				var a := start.lerp(end, section / 6.0)
				var b := start.lerp(end, (section + 1.0) / 6.0)
				var opposite := Vector3(-b.x, b.y, b.z)
				beam(tower, a, opposite, 0.076, highlight if section >= 4 else steel)
				if side == 1:
					beam(tower, b, opposite, 0.086, steel)
	block(tower, Vector3(0, height - 2.5, 0), Vector3(2.45, 0.27, 2.45), steel, false)
	for angle in [0.0, TAU / 3.0, TAU * 2.0 / 3.0]:
		var normal := Vector3(cos(angle), 0, sin(angle))
		beam(tower, Vector3.UP * (height - 1.25), normal * 1.7 + Vector3.UP * (height - 1.25), 0.082, steel)
		block(tower, normal * 1.75 + Vector3.UP * (height - 1.45), Vector3(0.75, 2.6, 0.22),
			finish(CREAM), false, Vector3(0, -angle, 0))
	beam(tower, Vector3.UP * height, Vector3.UP * (height + 3.2), 0.073, steel)
	barrel(tower, Vector3.UP * (height + 3.2), 0.18, 0.18, 0.25, highlight)


func _memorial(at: Vector3) -> void:
	var memorial := group(self, "Veilleur des Cimes", at)
	var stone := finish(GRANITE, ROCK)
	barrel(memorial, Vector3(0, 0.23, 0), 2.95, 2.95, 0.46, stone, true, 12)
	block(memorial, Vector3(0, 0.90, 0), Vector3(2.65, 0.96, 2.30), stone)
	lettering(memorial, "VEILLEUR DES CIMES", Vector3(0, 0.99, 1.16), 0.0, 0.0065)
	if ResourceLoader.exists(STATUE_PATH):
		var asset := load(STATUE_PATH) as PackedScene
		if asset != null:
			var statue := asset.instantiate() as Node3D
			memorial.add_child(statue)
			if _fit_statue(statue):
				return
			statue.queue_free()
	var figure := finish(BRONZE)
	for x in [-0.28, 0.28]:
		beam(memorial, Vector3(x, 1.38, 0), Vector3(x * 0.78, 2.57, 0), 0.20, figure)
	barrel(memorial, Vector3(0, 2.98, 0), 0.38, 0.52, 0.86, figure, false, 8)
	barrel(memorial, Vector3(0, 3.63, 0), 0.24, 0.23, 0.52, figure, false, 8)
	beam(memorial, Vector3(-0.43, 3.25, 0), Vector3(-0.32, 2.72, 0.44), 0.125, figure)
	beam(memorial, Vector3(0.44, 3.25, 0), Vector3(0.28, 2.97, 0.44), 0.125, figure)
	block(memorial, Vector3(0.05, 2.88, 0.41), Vector3(0.43, 0.51, 0.30), finish(STEEL), false)


func _fit_statue(statue: Node3D) -> bool:
	var bounds := AABB()
	var found := false
	for node in statue.find_children("*", "MeshInstance3D", true, false):
		var part := node as MeshInstance3D
		var box := (statue.global_transform.affine_inverse() * part.global_transform) * part.get_aabb()
		bounds = bounds.merge(box) if found else box
		found = true
	if not found or bounds.size.y < 0.01:
		return false
	var multiplier := 2.72 / bounds.size.y
	var center := bounds.get_center()
	statue.scale = Vector3.ONE * multiplier
	statue.position = Vector3(-center.x * multiplier, 1.37 - bounds.position.y * multiplier, -center.z * multiplier)
	return true
