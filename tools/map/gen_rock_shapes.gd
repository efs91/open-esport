extends SceneTree
## Préparation hors jeu : 46 plans de support au maximum par modèle, partagés par ses instances.
## Godot --headless --path . --script res://tools/map/gen_rock_shapes.gd

func _init() -> void:
	call_deferred("generate")

func collect(node: Node, parent: Transform3D, points: Array[Vector3]) -> void:
	var xf := parent
	if node is Node3D:
		xf = parent * node.transform
	if node is MeshInstance3D and node.mesh:
		for vertex in node.mesh.get_faces():
			points.append(xf * vertex)
	for child in node.get_children():
		collect(child, xf, points)

func generate() -> void:
	var manifest: Array = JSON.parse_string(FileAccess.get_file_as_string("res://maps/frontiere01/data/manifest.json"))
	var models := {}
	var directions: Array[Vector3] = []
	for x in range(-1, 2):
		for y in range(-1, 2):
			for z in range(-1, 2):
				if x != 0 or y != 0 or z != 0:
					directions.append(Vector3(x, y, z).normalized())
	for i in 20:
		var y := 1.0 - 2.0 * (i + 0.5) / 20.0
		var r := sqrt(1.0 - y * y)
		var angle := i * 2.399963229728653
		directions.append(Vector3(cos(angle) * r, y, sin(angle) * r))
	for entry in manifest:
		var name: String = entry.glb
		if not ("rock" in name or "stone" in name or "cliff" in name or "boulder" in name or "pebble" in name):
			continue
		var scene: PackedScene = load("res://maps/frontiere01/models/" + name + ".glb")
		var root_node := scene.instantiate()
		var points: Array[Vector3] = []
		collect(root_node, Transform3D.IDENTITY, points)
		root_node.free()
		assert(not points.is_empty())
		var bounds := AABB(points[0], Vector3.ZERO)
		for p in points:
			bounds = bounds.expand(p)
		var planes := []
		# Normaliser par la taille évite de perdre la précision sur les rochers longs et plats.
		for direction in directions.slice(0, 26) if "pebble" in name else directions:
			var n: Vector3 = (direction / bounds.size.max(Vector3.ONE * 0.01)).normalized()
			var distance := -INF
			for p in points:
				distance = maxf(distance, n.dot(p))
			planes.append([n.x, n.y, n.z, distance + 0.001])
		models[name] = {"bounds": [bounds.position.x, bounds.position.y, bounds.position.z, bounds.end.x, bounds.end.y, bounds.end.z], "planes": planes}
	var output := FileAccess.open("res://maps/frontiere01/data/rock_shapes.json", FileAccess.WRITE)
	output.store_string(JSON.stringify(models))
	output.close()
	print("ROCK_SHAPES_OK models=", models.size(), " planes_per_model=", directions.size())
	quit()
