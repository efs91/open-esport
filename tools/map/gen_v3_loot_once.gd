extends SceneTree
## Préparation unique de Frontière V3 : pose le butin (coffres et objets) en vrais nœuds LootPoint dans scenes/maps/FrontiereV3.tscn,
## sous Loot/<secteur>/, et le point d'apparition « SpawnPoint ». Ensuite tout s'édite dans Godot (déplacer, copier, dupliquer).
## Refuse de tourner si la scène a déjà un nœud Loot : ne jamais relancer ce script sur une carte éditée.
## Godot --headless --path . --script res://tools/map/gen_v3_loot_once.gd

const MAP := "res://scenes/maps/FrontiereV3.tscn"
const CHEST := preload("res://scenes/loot/CoffreButin.tscn")
const ITEM := preload("res://scenes/loot/ObjetButin.tscn")
const SECTORS := ["Orion", "Delta", "Massif central", "Citadelle", "Nama"]

var map: Node3D
var relief_rid: RID
var space: PhysicsDirectSpaceState3D
var placed_chests: Array[Vector3] = []
var placed_items: Array[Vector3] = []
var folders: Dictionary = {}
var counts: Dictionary = {}


func _init() -> void:
	call_deferred("generate")


func generate() -> void:
	var packed := load(MAP) as PackedScene
	map = packed.instantiate() as Node3D
	if map.get_node_or_null("Loot") != null:
		push_error("FrontiereV3.tscn a déjà son butin (nœud Loot) : rien n'est fait.")
		quit(1)
		return
	root.add_child(map)
	for i in 6:
		await physics_frame
	var relief := map.get_node("Relief")
	for child in relief.get_children():
		if child is StaticBody3D:
			relief_rid = child.get_rid()
	space = map.get_world_3d().direct_space_state

	var loot := Node3D.new()
	loot.name = "Loot"
	map.add_child(loot)
	loot.owner = map
	var rng := RandomNumberGenerator.new()
	rng.seed = 3303
	var S: GDScript = map.get_script()

	# 1. coffres posés à la main dans les secteurs (anciens repères « Butin ») et sur les mini-zones
	for crate in map.loot:
		var caption: String = crate.get_meta("caption", "")
		var g: Vector3 = crate.global_position
		var sector: String = _sector_of(Vector2(g.x, g.z))
		if caption.begins_with("Caisse") or not _place(true, sector, Vector2(g.x, g.z), rng):
			_place(true, sector, Vector2(g.x, g.z), rng, g.y, true)
		if caption.begins_with("M"):
			for k in 4:
				var a := TAU * k / 4.0 + 0.4
				_place(k % 2 == 0, "Mini-zones", Vector2(g.x, g.z) + Vector2(cos(a), sin(a)) * 8.0, rng)

	# 2. chaque secteur : annexes, abris, couverts
	for i in S.ZONES.size():
		var center: Vector2 = S.ZONES[i][1]
		var name: String = SECTORS[i]
		for site in S.REINFORCEMENTS.SITES[i]:
			_place(true, name, center + site[0], rng)
			_place(false, name, center + site[0] + Vector2(site[1].x * 0.5 + 2.0, 0), rng)
		for offset: Vector2 in S.SHELTER_OFFSETS:
			_place(true, name, center + offset + Vector2(4, 0), rng)
		for cover: Vector2 in S.REINFORCEMENTS.COVER_POINTS[i]:
			_place(false, name, center + cover + Vector2(1.8, 1.2), rng)
	# 3. collines (les « coins » entre les secteurs)
	for hill in S.HILLS:
		_place(true, "Chemins et collines", hill[0], rng)

	# 4. semis régulier : dense dans les secteurs, plus clair sur les chemins
	var candidates: Array[Vector2] = []
	for z in range(-600, 600, 5):
		for x in range(-600, 600, 5):
			candidates.append(Vector2(x + rng.randf_range(0, 5), z + rng.randf_range(0, 5)))
	_shuffle(candidates, rng)
	for p in candidates:
		var kind: int = map._terrain_kind(p)
		if kind >= 0:
			if _far(p, placed_chests, 52.0) and _far(p, placed_items, 6.0):
				_place(true, SECTORS[kind], p, rng)
			elif _far(p, placed_items, 14.0) and _far(p, placed_chests, 4.0):
				_place(false, SECTORS[kind], p, rng)
		elif kind == -1:
			if _far(p, placed_chests, 110.0) and _far(p, placed_items, 6.0):
				_place(true, "Chemins et collines", p, rng)
			elif _far(p, placed_items, 25.0) and _far(p, placed_chests, 4.0):
				_place(false, "Chemins et collines", p, rng)

	# point d'apparition (hors battle royale) : le centre du Massif central
	var spawn := Marker3D.new()
	spawn.name = "SpawnPoint"
	var c := Vector2(0, 30)
	spawn.position = Vector3(c.x, map._mesh_ground_height(c) + 1.0, c.y)
	map.add_child(spawn)
	spawn.owner = map

	map.scene_file_path = ""
	var out := PackedScene.new()
	var err := out.pack(map)
	if err == OK:
		err = ResourceSaver.save(out, MAP)
	print("[gen_v3_loot] coffres : %d, objets : %d, par dossier : %s -> %s" % [placed_chests.size(), placed_items.size(), counts, error_string(err)])
	quit(0 if err == OK else 1)


func _sector_of(p: Vector2) -> String:
	var kind: int = map._terrain_kind(p)
	return SECTORS[kind] if kind >= 0 else "Mini-zones"


func _far(p: Vector2, list: Array[Vector3], spacing: float) -> bool:
	for q in list:
		if absf(q.x - p.x) < spacing and absf(q.z - p.y) < spacing and Vector2(q.x, q.z).distance_to(p) < spacing:
			return false
	return true


func _shuffle(list: Array[Vector2], rng: RandomNumberGenerator) -> void:
	for i in range(list.size() - 1, 0, -1):
		var j := rng.randi_range(0, i)
		var t := list[i]
		list[i] = list[j]
		list[j] = t


## Sol praticable sous le point : le relief (en plein air) ou le plancher d'un bâtiment, sans obstacle autour ni plafond bas.
func _probe(p: Vector2, chest: bool) -> Dictionary:
	for edge: Vector2 in [Vector2.ZERO, Vector2(3, 0), Vector2(-3, 0), Vector2(0, 3), Vector2(0, -3)]:
		if map._terrain_kind(p + edge) < -1:
			return {}
	var ground: float = map._mesh_ground_height(p)
	var down := PhysicsRayQueryParameters3D.create(Vector3(p.x, ground + 2.4, p.y), Vector3(p.x, ground - 1.5, p.y))
	var hit := space.intersect_ray(down)
	var y := ground
	var outdoor := true
	if not hit.is_empty():
		y = hit.position.y
		outdoor = hit.rid == relief_rid
	if outdoor:
		var slope := absf(map._mesh_ground_height(p + Vector2(1.5, 0)) - map._mesh_ground_height(p - Vector2(1.5, 0))) / 3.0 \
			+ absf(map._mesh_ground_height(p + Vector2(0, 1.5)) - map._mesh_ground_height(p - Vector2(0, 1.5))) / 3.0
		if slope > 0.45:
			return {}
	var up := PhysicsRayQueryParameters3D.create(Vector3(p.x, y + 0.15, p.y), Vector3(p.x, y + 2.3, p.y))
	if not space.intersect_ray(up).is_empty():
		return {}
	var ball := SphereShape3D.new()
	ball.radius = 1.0 if chest else 0.5
	var query := PhysicsShapeQueryParameters3D.new()
	query.shape = ball
	query.transform = Transform3D(Basis.IDENTITY, Vector3(p.x, y + ball.radius + 0.12, p.y))
	query.exclude = [relief_rid]
	if not space.intersect_shape(query, 1).is_empty():
		return {}
	return {"y": y, "outdoor": outdoor}


func _place(chest: bool, folder: String, p: Vector2, rng: RandomNumberGenerator, fixed_y := 0.0, use_fixed := false) -> bool:
	var y := fixed_y
	var outdoor := false
	if not use_fixed:
		var probe := _probe(p, chest)
		if probe.is_empty():
			return false
		y = probe.y
		outdoor = probe.outdoor
	if not folders.has(folder):
		var node := Node3D.new()
		node.name = folder
		map.get_node("Loot").add_child(node)
		node.owner = map
		folders[folder] = node
	var parent: Node3D = folders[folder]
	var point := (CHEST if chest else ITEM).instantiate() as Node3D
	var key := folder + (" coffres" if chest else " objets")
	counts[key] = int(counts.get(key, 0)) + 1
	point.name = ("Coffre_%03d" if chest else "Objet_%03d") % counts[key]
	parent.add_child(point)
	point.owner = map
	point.global_position = Vector3(p.x, y, p.y)
	if chest:
		point.rotation.y = rng.randi_range(0, 3) * PI * 0.5
	point.set("SnapToTerrain", outdoor)
	(placed_chests if chest else placed_items).append(point.global_position)
	return true
