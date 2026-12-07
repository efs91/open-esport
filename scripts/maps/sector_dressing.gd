@tool
extends Node3D
## Pièces de décor et volumes solides utilisés par les nouveaux secteurs.

const CONCRETE := preload("res://maps/frontiere01/textures/concrete_alb_ht.png")
const ASPHALT := preload("res://maps/frontiere01/textures/asphalt_alb_ht.png")
const ROCK := preload("res://maps/frontiere01/textures/cliff_alb_ht.png")
const METAL_NORMAL := preload("res://maps/frontiere01/textures/metal_nrm_rgh.png")
const CRATE := preload("res://assets/environement/Modular SciFi MegaKit[Standard]/glTF/Props/Prop_Crate4.gltf")
var finishes: Dictionary = {}


func finish(color: Color, texture: Texture2D = null) -> StandardMaterial3D:
	var key := [color, texture]
	if not finishes.has(key):
		var surface := StandardMaterial3D.new()
		surface.albedo_color = color
		surface.albedo_texture = texture
		surface.roughness = 0.88
		if texture != null:
			surface.uv1_triplanar = true
			surface.uv1_world_triplanar = true
			surface.uv1_scale = Vector3.ONE * 0.24
		finishes[key] = surface
	return finishes[key]


func group(parent: Node3D, title: String, at: Vector3) -> Node3D:
	var result := Node3D.new()
	result.name = title
	result.position = at
	parent.add_child(result, true)
	return result


func block(parent: Node3D, at: Vector3, size: Vector3, surface: Material,
		solid := true, angle := Vector3.ZERO) -> MeshInstance3D:
	var shape := BoxMesh.new()
	shape.size = size
	shape.material = surface
	var piece := mesh(parent, shape, at)
	piece.rotation = angle
	if solid:
		var collider := BoxShape3D.new()
		collider.size = size
		collision(piece, collider)
	return piece


func paving(parent: Node3D, at: Vector3, size: Vector2, surface: Material,
		yaw := 0.0) -> void:
	var shape := PlaneMesh.new()
	shape.size = size
	shape.material = surface
	mesh(parent, shape, at).rotation.y = yaw


func barrel(parent: Node3D, at: Vector3, bottom: float, top: float, height: float,
		surface: Material, solid := false, segments := 16) -> MeshInstance3D:
	var shape := CylinderMesh.new()
	shape.bottom_radius = bottom
	shape.top_radius = top
	shape.height = height
	shape.radial_segments = segments
	var part := mesh(parent, shape, at)
	shape.material = surface
	if solid:
		var collider := CylinderShape3D.new()
		collider.height = height
		collider.radius = maxf(bottom, top)
		collision(part, collider)
	return part


func beam(parent: Node3D, a: Vector3, b: Vector3, width: float, surface: Material) -> void:
	var part := barrel(parent, (a + b) * 0.5, width, width, a.distance_to(b), surface, false, 8)
	part.basis = Basis(Quaternion(Vector3.UP, a.direction_to(b)))


func mesh(parent: Node3D, shape: Mesh, at: Vector3) -> MeshInstance3D:
	var result := MeshInstance3D.new()
	result.mesh = shape
	result.position = at
	parent.add_child(result)
	return result


func collision(parent: Node3D, shape: Shape3D) -> void:
	var body := StaticBody3D.new()
	var collider := CollisionShape3D.new()
	collider.shape = shape
	body.add_child(collider)
	parent.add_child(body)


func crate(parent: Node3D, ground: Vector3, size := 1.0, yaw := 0.0) -> void:
	var prop := CRATE.instantiate() as Node3D
	prop.position = ground + Vector3.UP * 0.56 * size
	prop.rotation.y = yaw
	prop.scale = Vector3.ONE * size
	parent.add_child(prop)
	var collider := BoxShape3D.new()
	collider.size = Vector3.ONE * 1.12
	collision(prop, collider)


func lettering(parent: Node3D, words: String, at: Vector3, yaw := 0.0, pixels := 0.013) -> void:
	var sign := Label3D.new()
	sign.text = words
	sign.font_size = 56
	sign.outline_size = 5
	sign.pixel_size = pixels
	sign.double_sided = false      # vue de dos, une enseigne n'apparaît pas à l'envers
	sign.position = at
	sign.rotation.y = yaw
	parent.add_child(sign)


func ramp(parent: Node3D, from: Vector3, to: Vector3, width: float, surface: Material) -> void:
	var direction := from.direction_to(to)
	var right := Vector3.UP.cross(direction).normalized()
	var normal := direction.cross(right).normalized()
	var part := block(parent, (from + to) * 0.5 - normal * 0.15,
		Vector3(width, 0.30, from.distance_to(to)), surface)
	part.basis = Basis(right, normal, direction)


func roof_pair(parent: Node3D, half_width: float, depth: float, eaves: float,
		rise: float, surface: Material) -> void:
	var length := Vector2(half_width, rise).length()
	for side in [-1, 1]:
		block(parent, Vector3(side * half_width * 0.5, eaves + rise * 0.5, 0),
			Vector3(length + 0.42, 0.28, depth), surface, true,
			Vector3(0, 0, -side * atan2(rise, half_width)))
