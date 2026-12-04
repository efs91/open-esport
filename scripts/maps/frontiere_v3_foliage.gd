@tool
extends RefCounted
## Ramures partagées par les sapins. Le tronc détaillé vient de Frontier.

const DEEP_GREEN := Color("#26452c")
const MID_GREEN := Color("#416340")
const TIP_GREEN := Color("#648454")


static func build(height: float, seed_value: int) -> ArrayMesh:
	var rng := RandomNumberGenerator.new()
	rng.seed = seed_value
	var surface := SurfaceTool.new()
	surface.begin(Mesh.PRIMITIVE_TRIANGLES)
	surface.set_smooth_group(-1)
	var spread_factor := lerpf(0.28, 0.19, inverse_lerp(9.0, 17.0, height))
	for ring in range(24):
		var rise := float(ring) / 24.0
		var length := height * (spread_factor * pow(1.0 - rise, 0.85) + 0.022)
		var y := height * (0.17 + rise * 0.82)
		var angle := rng.randf_range(0.0, TAU)
		for branch in range(6):
			var heading := angle + TAU * branch / 6.0 + rng.randf_range(-0.2, 0.2)
			var forward := Vector3(cos(heading), 0.0, sin(heading))
			var sideways := Vector3(-forward.z, 0.0, forward.x)
			var span := length * rng.randf_range(0.72, 1.17)
			var root := Vector3(0, y + rng.randf_range(-0.14, 0.14), 0)
			for twig in range(7):
				var progress := 0.12 + twig * 0.12
				var start := root + forward * span * progress + Vector3.DOWN * span * progress * 0.12
				for side in [-1, 1]:
					var direction: Vector3 = (forward * 0.61 + sideways * 0.73 * side
						+ Vector3.DOWN * rng.randf_range(0.12, 0.43)).normalized()
					var end := start + direction * span * (0.54 - progress * 0.33) * rng.randf_range(0.76, 1.18)
					var spread := span * (0.105 - progress * 0.055)
					var edge := direction.cross(Vector3.UP).normalized()
					var green := DEEP_GREEN.lerp(MID_GREEN, rng.randf())
					_needles(surface, start, end, edge, spread, green)
					_needles(surface, start, end, direction.cross(edge), spread * 0.76, green)
	var material := StandardMaterial3D.new()
	material.vertex_color_use_as_albedo = true
	material.vertex_color_is_srgb = true
	material.cull_mode = BaseMaterial3D.CULL_DISABLED
	material.roughness = 0.92
	surface.set_material(material)
	surface.generate_normals()
	return surface.commit()


static func _needles(surface: SurfaceTool, start: Vector3, end: Vector3, edge: Vector3,
		spread: float, green: Color) -> void:
	for i in range(6):
		var t := float(i) / 6.0
		var base := start.lerp(end, t)
		var mid := start.lerp(end, t + 0.13)
		var tip := start.lerp(end, t + 0.24)
		var breadth := spread * sin((0.2 + t * 0.75) * PI)
		var color := green.lerp(TIP_GREEN, t * 0.52)
		_triangle(surface, base, mid + edge * breadth, tip, color)
		_triangle(surface, tip, mid - edge * breadth, base, color.darkened(0.12))


static func _triangle(surface: SurfaceTool, a: Vector3, b: Vector3, c: Vector3, color: Color) -> void:
	surface.set_color(color)
	surface.add_vertex(a)
	surface.add_vertex(b)
	surface.add_vertex(c)
