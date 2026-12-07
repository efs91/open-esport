extends SceneTree
## Lecture seule : cherche, sur Frontière V3, un emplacement dégagé pour une balise de réanimation dans chaque zone et chaque liaison
## (sol praticable, à plat, sans obstacle autour). Écrit les positions en JSON sur la sortie ; ne modifie aucune scène.
## Godot --headless --path . --script res://tools/map/find_v3_beacons.gd

const MAP := "res://scenes/maps/FrontiereV3.tscn"

var map: Node3D
var space: PhysicsDirectSpaceState3D
var relief: Array[RID] = []


func _init() -> void:
	call_deferred("run")


func run() -> void:
	map = (load(MAP) as PackedScene).instantiate() as Node3D
	root.add_child(map)
	for i in 8:
		await physics_frame
	for child in map.get_node("Relief").get_children():
		if child is StaticBody3D:
			relief.append(child.get_rid())
	space = map.get_world_3d().direct_space_state
	var targets: Array = []
	var zones: Array = map.get_script().get_script_constant_map()["ZONES"]
	for zone in zones:
		targets.append([zone[0], zone[1] + Vector2(0, 26)])
	for group in map.get_node("Couverts").get_children():
		var sum := Vector2.ZERO
		var n := 0
		for node in group.find_children("*", "Node3D", false, false):
			var p := (node as Node3D).global_position
			sum += Vector2(p.x, p.z)
			n += 1
		if n > 0:
			targets.append([String(group.name), sum / n])
	var out: Array = []
	for t in targets:
		var found = _search(t[1])
		if found == null:
			push_error("aucun emplacement pour " + t[0])
			continue
		out.append({"name": t[0], "x": found.x, "y": found.y, "z": found.z})
	print("BEACONS_JSON=" + JSON.stringify(out))
	quit(0)


func _search(center: Vector2):
	var radius := 0.0
	while radius <= 90.0:
		var steps := 1 if radius == 0.0 else int(radius * 2.0)
		for k in steps:
			var a := TAU * k / steps
			var p := center + Vector2(cos(a), sin(a)) * radius
			var ok = _check(p)
			if ok != null:
				return ok
		radius += 3.0
	return null


func _ground(p: Vector2):
	var q := PhysicsRayQueryParameters3D.create(Vector3(p.x, 400, p.y), Vector3(p.x, -100, p.y))
	var hit := space.intersect_ray(q)
	if hit.is_empty():
		return null
	return hit


func _check(p: Vector2):
	var kind: int = map.call("_terrain_kind", p)
	if kind == -2 or kind == -3 or kind == -4:
		return null
	var hit = _ground(p)
	if hit == null or not relief.has(hit["rid"]):
		return null          # sur un objet (toit, caisse…) : non
	var y: float = hit["position"].y
	if y < -30.0:
		return null
	for d in [Vector2(2, 0), Vector2(-2, 0), Vector2(0, 2), Vector2(0, -2)]:
		var h = _ground(p + d)
		if h == null or absf(h["position"].y - y) > 0.5:
			return null      # pente
	var shape := SphereShape3D.new()
	shape.radius = 4.0
	var sq := PhysicsShapeQueryParameters3D.new()
	sq.shape = shape
	sq.transform = Transform3D(Basis(), Vector3(p.x, y + 4.6, p.y))
	sq.exclude = relief
	if not space.intersect_shape(sq, 1).is_empty():
		return null          # obstacle autour
	return Vector3(p.x, y, p.y)
