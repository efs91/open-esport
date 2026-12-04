extends SceneTree
## Préparation unique de Frontière V3 : des couverts dans les espaces de liaison entre les zones (piles de caisses, rochers,
## plateformes en hauteur avec escalier, abris). Ce sont de vrais nœuds enregistrés dans scenes/maps/FrontiereV3.tscn, sous
## Couverts/<liaison>/ : ensuite tout s'édite dans Godot (déplacer, copier, dupliquer, supprimer).
## Les préfabriqués (scenes/maps/frontiere_v3/couverts/*.tscn) ne sont créés que s'ils manquent.
## Refuse de tourner si la scène a déjà un nœud Couverts : ne jamais relancer ce script sur une carte éditée.
## Godot --headless --path . --script res://tools/map/gen_v3_cover_once.gd

const MAP := "res://scenes/maps/FrontiereV3.tscn"
const DIR := "res://scenes/maps/frontiere_v3/couverts/"
const CRATE_MODEL := "res://maps/frontiere_v3/models/caisse_militaire.glb"
const CRATE := 1.25
const ROCKS := ["pine_rock_a", "pine_rock_b", "pine_rock_c", "pine_rock_d", "pine_rockb_07", "pine_rockb_09"]
const DRY_ROCKS := ["nama_boulder_03", "nama_boulder_04", "nama_boulder_05", "nama_boulder_06"]
const SECTORS := ["Orion", "Delta", "Massif central", "Citadelle", "Nama"]

var map: Node3D
var relief_rid: RID
var space: PhysicsDirectSpaceState3D
var loot_points: Array[Vector3] = []
var placed: Array[Vector3] = []          # x, z, rayon
var folders: Dictionary = {}
var counts: Dictionary = {}
var wood: StandardMaterial3D
var metal: StandardMaterial3D
var concrete: StandardMaterial3D


func _init() -> void:
	call_deferred("generate")


func generate() -> void:
	_materials()
	_make_prefabs()
	var packed := load(MAP) as PackedScene
	map = packed.instantiate() as Node3D
	if map.get_node_or_null("Couverts") != null:
		push_error("FrontiereV3.tscn a déjà ses couverts (nœud Couverts) : rien n'est fait.")
		quit(1)
		return
	root.add_child(map)
	for i in 6:
		await physics_frame
	for child in map.get_node("Relief").get_children():
		if child is StaticBody3D:
			relief_rid = child.get_rid()
	space = map.get_world_3d().direct_space_state
	var loot := map.get_node_or_null("Loot")
	if loot != null:
		for node in loot.find_children("*", "Node3D", true, false):
			if node.scene_file_path != "":
				loot_points.append((node as Node3D).global_position)

	var cover := Node3D.new()
	cover.name = "Couverts"
	map.add_child(cover)
	cover.owner = map
	var rng := RandomNumberGenerator.new()
	rng.seed = 7311

	var candidates: Array[Vector2] = []
	for z in range(-570, 570, 6):
		for x in range(-570, 570, 6):
			candidates.append(Vector2(x + rng.randf_range(0, 6), z + rng.randf_range(0, 6)))
	_shuffle(candidates, rng)

	# 1. structures : plateformes en hauteur avec escalier, abris
	var platforms: Array[Vector2] = []
	var shelters: Array[Vector2] = []
	for p in candidates:
		if _far2(p, platforms, 110.0) and _far2(p, shelters, 50.0) and _try(p, "Plateforme", 6.5, rng):
			platforms.append(p)
		elif _far2(p, shelters, 130.0) and _far2(p, platforms, 50.0) and _try(p, "Abri", 6.0, rng):
			shelters.append(p)
	# 2. caisses et rochers, tous les 22 m environ
	var groups: Array[Vector2] = []
	for p in candidates:
		if not _far2(p, groups, 22.0):
			continue
		var roll := rng.randf()
		var kind := "Pile 5-3-1" if roll < 0.25 else ("Pile 3-2-1" if roll < 0.4 else ("Mur de caisses" if roll < 0.55 else ("Rochers" if roll < 0.85 else "Gros rocher")))
		if _try(p, kind, 4.2 if kind.begins_with("Pile 5") or kind == "Mur de caisses" else 3.2, rng):
			groups.append(p)

	map.scene_file_path = ""
	var out := PackedScene.new()
	var err := out.pack(map)
	if err == OK:
		err = ResourceSaver.save(out, MAP)
	print("[gen_v3_cover] plateformes %d, abris %d, groupes %d, par sorte : %s -> %s" % [platforms.size(), shelters.size(), groups.size(), counts, error_string(err)])
	quit(0 if err == OK else 1)


# ---------------------------------------------------------------- pose

func _try(p: Vector2, kind: String, radius: float, rng: RandomNumberGenerator) -> bool:
	for k in 9:
		var a := TAU * k / 8.0
		var q := p + (Vector2(cos(a), sin(a)) * radius if k > 0 else Vector2.ZERO)
		if not _open_ground(q):
			return false
	for q in loot_points:
		if absf(q.x - p.x) < radius + 1.5 and absf(q.z - p.y) < radius + 1.5 and Vector2(q.x, q.z).distance_to(p) < radius + 1.5:
			return false
	for q in placed:
		if Vector2(q.x, q.y).distance_to(p) < radius + q.z + 2.0:
			return false
	var lo := INF
	var hi := -INF
	for k in 9:
		var a := TAU * k / 8.0
		var q := p + (Vector2(cos(a), sin(a)) * radius if k > 0 else Vector2.ZERO)
		var h: float = map._mesh_ground_height(q)
		lo = minf(lo, h)
		hi = maxf(hi, h)
	if hi - lo > radius * 0.35:
		return false
	# rien autour (bâtiments, arbres, ponts, autres couverts)
	var probe := PhysicsShapeQueryParameters3D.new()
	var box := BoxShape3D.new()
	box.size = Vector3(radius * 2.0, 3.0, radius * 2.0)
	probe.shape = box
	probe.transform = Transform3D(Basis(), Vector3(p.x, hi + 1.8, p.y))
	probe.exclude = [relief_rid]
	if not space.intersect_shape(probe, 1).is_empty():
		return false

	var folder := _folder(p)
	var yaw := rng.randf_range(0, TAU)
	var base := Vector3(p.x, lo - 0.08, p.y)
	match kind:
		"Plateforme":
			_instance("Plateforme", folder, base, yaw, 1.0)
		"Abri":
			_instance("Abri", folder, base, yaw, 1.0)
		"Pile 5-3-1":
			_pile(folder, base, yaw, [5, 3, 1], rng, kind)
		"Pile 3-2-1":
			_pile(folder, base, yaw, [3, 2, 1], rng, kind)
		"Mur de caisses":
			_pile(folder, base, yaw, [4, 4], rng, kind)
			var side := Basis(Vector3.UP, yaw) * Vector3(rng.randf_range(-2.0, 2.0), 0, 2.2)
			_instance("Caisse", folder, base + side, yaw + rng.randf_range(-0.4, 0.4), 1.0)
		"Rochers":
			var dry := p.distance_to(Vector2(380, 350)) < 290.0
			for i in rng.randi_range(2, 3):
				var off := Vector2(rng.randf_range(-2.2, 2.2), rng.randf_range(-2.2, 2.2))
				var g: float = map._mesh_ground_height(p + off)
				_instance(_rock_name(dry, rng), folder, Vector3(p.x + off.x, g - 0.25, p.y + off.y), rng.randf_range(0, TAU), rng.randf_range(1.3, 2.1))
		"Gros rocher":
			var dry2 := p.distance_to(Vector2(380, 350)) < 290.0
			_instance(_rock_name(dry2, rng), folder, Vector3(p.x, lo - 0.35, p.y), rng.randf_range(0, TAU), rng.randf_range(2.4, 3.4))
	placed.append(Vector3(p.x, p.y, radius))
	counts[kind] = counts.get(kind, 0) + 1
	return true


## Espace de liaison : la terre entre les zones (hors chemin), ou la lisière d'un secteur.
func _open_ground(q: Vector2) -> bool:
	var S: GDScript = map.get_script()
	var kind: int = map._terrain_kind(q)
	if kind == -1:
		return map.path_distance_at(q) >= 4.5
	if kind >= 0:
		return ((q - Vector2(S.ZONES[kind][1])) / Vector2(S.ZONES[kind][2])).length() > 0.78
	return false


func _rock_name(dry: bool, rng: RandomNumberGenerator) -> String:
	var list: Array = DRY_ROCKS if dry else ROCKS
	return "Rocher_" + list[rng.randi_range(0, list.size() - 1)]


## Pile de caisses : rangées de bas en haut (5, 3, 1 : pyramide), chaque rangée centrée sur la précédente.
func _pile(folder: Node3D, base: Vector3, yaw: float, rows: Array, rng: RandomNumberGenerator, title: String) -> void:
	var pile := Node3D.new()
	pile.name = title
	folder.add_child(pile, true)
	pile.owner = map
	pile.global_position = base
	pile.rotation.y = yaw
	for level in rows.size():
		var n: int = rows[level]
		for i in n:
			var x := (i - (n - 1) / 2.0) * (CRATE + 0.04)
			var crate := (load(DIR + "Caisse.tscn") as PackedScene).instantiate() as Node3D
			pile.add_child(crate, true)
			crate.owner = map
			crate.position = Vector3(x + rng.randf_range(-0.06, 0.06), level * float(crate.get_meta("height", CRATE)), rng.randf_range(-0.08, 0.08))
			crate.rotation.y = rng.randf_range(-0.06, 0.06) + (PI / 2.0 if rng.randf() < 0.5 else 0.0)


func _instance(prefab: String, folder: Node3D, at: Vector3, yaw: float, size: float) -> void:
	var node := (load(DIR + prefab + ".tscn") as PackedScene).instantiate() as Node3D
	folder.add_child(node, true)
	node.owner = map
	node.global_position = at
	node.rotation.y = yaw
	node.scale = Vector3.ONE * size


func _folder(p: Vector2) -> Node3D:
	var S: GDScript = map.get_script()
	var dists: Array = []
	for i in S.ZONES.size():
		dists.append([p.distance_to(S.ZONES[i][1]), i])
	dists.sort_custom(func(a, b): return a[0] < b[0])
	var a: int = mini(dists[0][1], dists[1][1])
	var b: int = maxi(dists[0][1], dists[1][1])
	var title := "Liaison %s - %s" % [SECTORS[a], SECTORS[b]]
	if not folders.has(title):
		var f := Node3D.new()
		f.name = title
		map.get_node("Couverts").add_child(f)
		f.owner = map
		folders[title] = f
	return folders[title]


func _far2(p: Vector2, list: Array[Vector2], spacing: float) -> bool:
	for q in list:
		if absf(q.x - p.x) < spacing and absf(q.y - p.y) < spacing and q.distance_to(p) < spacing:
			return false
	return true


func _shuffle(list: Array[Vector2], rng: RandomNumberGenerator) -> void:
	for i in range(list.size() - 1, 0, -1):
		var j := rng.randi_range(0, i)
		var t := list[i]
		list[i] = list[j]
		list[j] = t


# ---------------------------------------------------------------- préfabriqués

func _materials() -> void:
	wood = StandardMaterial3D.new()
	wood.albedo_color = Color("#7a5b3c")
	wood.roughness = 0.9
	metal = StandardMaterial3D.new()
	metal.albedo_color = Color("#4b5057")
	metal.metallic = 0.6
	metal.roughness = 0.5
	concrete = StandardMaterial3D.new()
	concrete.albedo_color = Color("#a49f91")
	concrete.roughness = 0.95


func _make_prefabs() -> void:
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(DIR))
	if not FileAccess.file_exists(DIR + "Caisse.tscn"):
		_save(_crate(), "Caisse")
	for name in ROCKS + DRY_ROCKS:
		if not FileAccess.file_exists(DIR + "Rocher_" + name + ".tscn"):
			_save(_rock(name), "Rocher_" + name)
	if not FileAccess.file_exists(DIR + "Plateforme.tscn"):
		_save(_platform(), "Plateforme")
	if not FileAccess.file_exists(DIR + "Abri.tscn"):
		_save(_shelter(), "Abri")


func _save(node: Node3D, name: String) -> void:
	for child in node.find_children("*", "", true, false):
		if child.owner == null:
			child.owner = node
	var scene := PackedScene.new()
	scene.pack(node)
	var err := ResourceSaver.save(scene, DIR + name + ".tscn")
	print("[gen_v3_cover] préfabriqué %s -> %s" % [name, error_string(err)])
	node.free()


## Une caisse : le modèle (Meshy) à 1,25 m de côté, posé au sol, et sa boîte de collision.
func _crate() -> Node3D:
	var body := StaticBody3D.new()
	body.name = "Caisse"
	var height := CRATE
	if ResourceLoader.exists(CRATE_MODEL):
		var model := (load(CRATE_MODEL) as PackedScene).instantiate() as Node3D
		model.name = "Modele"
		body.add_child(model)
		var bounds := _bounds(model)
		var k := CRATE / maxf(bounds.size.x, bounds.size.z)
		height = bounds.size.y * k
		model.scale = Vector3.ONE * k
		model.position = -Vector3(bounds.get_center().x, bounds.position.y, bounds.get_center().z) * k
	else:
		_part(body, "Planches", Vector3(CRATE, CRATE, CRATE), Vector3(0, CRATE / 2.0, 0), wood, false)
	body.set_meta("height", height)
	var shape := CollisionShape3D.new()
	shape.name = "Collision"
	var box := BoxShape3D.new()
	box.size = Vector3(CRATE, height, CRATE)
	shape.shape = box
	shape.position = Vector3(0, height / 2.0, 0)
	body.add_child(shape)
	return body


## Un rocher du projet, ramené à 1 m de haut (on l'agrandit à la pose), avec son enveloppe convexe.
func _rock(name: String) -> Node3D:
	var body := StaticBody3D.new()
	body.name = "Rocher"
	var model := (load("res://maps/frontiere01/models/%s.glb" % name) as PackedScene).instantiate() as Node3D
	model.name = "Modele"
	body.add_child(model)
	var bounds := _bounds(model)
	var k := 1.0 / maxf(bounds.size.y, 0.01)
	model.scale = Vector3.ONE * k
	model.position = -Vector3(bounds.get_center().x, bounds.position.y, bounds.get_center().z) * k
	var points := PackedVector3Array()
	for mesh in model.find_children("*", "MeshInstance3D", true, false):
		var mi := mesh as MeshInstance3D
		var xf := _relative(mi, body)
		for v in mi.mesh.get_faces():
			points.append(xf * v)
	var hull := ConvexPolygonShape3D.new()
	hull.points = _decimate(points)
	var shape := CollisionShape3D.new()
	shape.name = "Collision"
	shape.shape = hull
	body.add_child(shape)
	return body


## Plateforme de guet : plancher à 3,2 m sur quatre poteaux, parapet sur trois côtés (s'y abriter), escalier sur le quatrième.
func _platform() -> Node3D:
	var body := StaticBody3D.new()
	body.name = "Plateforme"
	var h := 3.2
	var w := 5.0
	for sx in [-1, 1]:
		for sz in [-1, 1]:
			_part(body, "Poteau", Vector3(0.3, h, 0.3), Vector3(sx * (w / 2 - 0.2), h / 2, sz * (w / 2 - 0.2)), metal)
	_part(body, "Plancher", Vector3(w, 0.25, w), Vector3(0, h - 0.125, 0), wood)
	_part(body, "Parapet arrière", Vector3(w, 1.05, 0.15), Vector3(0, h + 0.525, -w / 2 + 0.075), wood)
	_part(body, "Parapet gauche", Vector3(0.15, 1.05, w), Vector3(-w / 2 + 0.075, h + 0.525, 0), wood)
	_part(body, "Parapet droit", Vector3(0.15, 1.05, w), Vector3(w / 2 - 0.075, h + 0.525, 0), wood)
	_part(body, "Parapet avant", Vector3(w - 1.6, 1.05, 0.15), Vector3(-0.8, h + 0.525, w / 2 - 0.075), wood)
	# escalier : marches pleines de 0,4 m (on les monte en marchant), vers l'avant, côté droit
	var steps := int(ceil(h / 0.4))
	for i in steps:
		var top := minf(h, (i + 1) * 0.4)
		_part(body, "Marche", Vector3(1.4, top, 0.5), Vector3(w / 2 - 0.8, top / 2, w / 2 + 0.25 + (steps - 1 - i) * 0.5), wood)
	return body


## Abri en béton : 6 x 4,5 m, porte devant, fenêtre sur le côté, toit plat.
func _shelter() -> Node3D:
	var body := StaticBody3D.new()
	body.name = "Abri"
	var w := 6.0
	var d := 4.5
	var h := 2.8
	var t := 0.25
	_part(body, "Mur arrière", Vector3(w, h, t), Vector3(0, h / 2, -d / 2 + t / 2), concrete)
	_part(body, "Mur avant gauche", Vector3(2.3, h, t), Vector3(-w / 2 + 1.15, h / 2, d / 2 - t / 2), concrete)
	_part(body, "Mur avant droit", Vector3(2.3, h, t), Vector3(w / 2 - 1.15, h / 2, d / 2 - t / 2), concrete)
	_part(body, "Linteau", Vector3(1.4, 0.6, t), Vector3(0, h - 0.3, d / 2 - t / 2), concrete)
	_part(body, "Mur gauche", Vector3(t, h, d), Vector3(-w / 2 + t / 2, h / 2, 0), concrete)
	# mur droit avec une fenêtre (allège à 1 m, ouverture de 1,2 m)
	_part(body, "Mur droit bas", Vector3(t, 1.0, d), Vector3(w / 2 - t / 2, 0.5, 0), concrete)
	_part(body, "Mur droit haut", Vector3(t, 0.6, d), Vector3(w / 2 - t / 2, h - 0.3, 0), concrete)
	_part(body, "Mur droit côté 1", Vector3(t, 1.2, 1.4), Vector3(w / 2 - t / 2, 1.6, -d / 2 + 0.7), concrete)
	_part(body, "Mur droit côté 2", Vector3(t, 1.2, 1.4), Vector3(w / 2 - t / 2, 1.6, d / 2 - 0.7), concrete)
	_part(body, "Toit", Vector3(w + 0.4, 0.25, d + 0.4), Vector3(0, h + 0.125, 0), concrete)
	_part(body, "Sol", Vector3(w, 0.1, d), Vector3(0, 0.05, 0), concrete, false)
	return body


func _part(body: StaticBody3D, title: String, size: Vector3, at: Vector3, material: Material, solid := true) -> void:
	var mesh := BoxMesh.new()
	mesh.size = size
	mesh.material = material
	var model := MeshInstance3D.new()
	model.name = title
	model.mesh = mesh
	model.position = at
	body.add_child(model, true)
	if solid:
		var shape := CollisionShape3D.new()
		shape.name = title + " (collision)"
		var box := BoxShape3D.new()
		box.size = size
		shape.shape = box
		shape.position = at
		body.add_child(shape, true)


func _bounds(node: Node3D) -> AABB:
	var all := AABB()
	var first := true
	for mesh in node.find_children("*", "MeshInstance3D", true, false):
		var mi := mesh as MeshInstance3D
		var bb := _relative(mi, node) * mi.get_aabb()
		all = bb if first else all.merge(bb)
		first = false
	return all


## Transformation de <node> dans le repère de <top> (hors arbre de scène : on remonte les parents à la main).
func _relative(node: Node3D, top: Node) -> Transform3D:
	var xf := Transform3D()
	var n: Node = node
	while n != null and n != top:
		if n is Node3D:
			xf = (n as Node3D).transform * xf
		n = n.get_parent()
	return xf


## Enveloppe convexe : au plus ~200 points (les extrêmes dans des directions régulières).
func _decimate(points: PackedVector3Array) -> PackedVector3Array:
	if points.size() <= 200:
		return points
	var out := PackedVector3Array()
	var seen := {}
	for i in 200:
		var y := 1.0 - 2.0 * (i + 0.5) / 200.0
		var r := sqrt(1.0 - y * y)
		var a := i * 2.39996
		var dir := Vector3(cos(a) * r, y, sin(a) * r)
		var best := 0
		var best_dot := -INF
		for k in points.size():
			var dot := points[k].dot(dir)
			if dot > best_dot:
				best_dot = dot
				best = k
		if not seen.has(best):
			seen[best] = true
			out.append(points[best])
	return out
