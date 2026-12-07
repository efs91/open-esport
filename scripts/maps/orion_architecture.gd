@tool
extends Node3D
## Habillage propre à la V3 par-dessus les bâtiments partagés avec Frontier.

const CONCRETE := preload("res://maps/frontiere01/textures/concrete_alb_ht.png")
const CONCRETE_NORMAL := preload("res://maps/frontiere01/textures/concrete_nrm_rgh.png")
const METAL_NORMAL := preload("res://maps/frontiere01/textures/metal_nrm_rgh.png")


func _ready() -> void:
	var tower := get_node("Tour") as Node3D
	var labs := get_node("Laboratoires") as Node3D
	var server := get_node("CentreDeDonnees") as Node3D
	var hangar := get_node("Hangar") as Node3D
	var clinic := get_node("Infirmerie") as Node3D
	var security := get_node("PosteEntreeNord") as Node3D

	var limestone := _finish(Color("#d1c6b6"), false)
	var graphite := _finish(Color("#323e4a"), true)
	var blue := _finish(Color("#245a93"), true)
	var pale_blue := _finish(Color("#9bc3d5"), true)
	var copper := _finish(Color("#a45433"), true)
	var dark_copper := _finish(Color("#64423b"), true)
	var porcelain := _finish(Color("#dce8df"), false)
	var teal := _finish(Color("#217e74"), true)
	var slate := _finish(Color("#737873"), false)
	var hazard := _finish(Color("#d6954b"), true)

	_facades(tower, limestone, graphite, Color("#6fa3bb"))
	_facades(labs, blue, pale_blue, Color("#7db9ef"))
	_facades(server, graphite, teal, Color("#53aa9d"))
	_facades(hangar, copper, dark_copper, Color("#cfa17c"))
	_facades(clinic, porcelain, teal, Color("#abd6c1"))
	_facades(security, slate, hazard, Color("#d8a866"))

	var tower_skin := _structure(tower, "Couronne")
	for x in [2.4, 17.6]:
		_beam(tower_skin, Vector3(x, 6.4, 20.25), Vector3(1.02, 11.6, 0.6), graphite)
		_beam(tower_skin, Vector3(x, 11.96, 20.45), Vector3(1.4, 0.38, 0.4), pale_blue)
	_sign(tower_skin, "ORION  /  ADMINISTRATION", Vector3(10, 10.1, 20.58))

	var labs_skin := _structure(labs, "Pare-soleil")
	for x in [4.5, 11.0, 17.5, 24.0, 30.5, 37.0, 43.5]:
		_beam(labs_skin, Vector3(x, 6.75, 12.44), Vector3(0.20, 4.4, 0.85), pale_blue)
	_beam(labs_skin, Vector3(24, 8.6, 12.7), Vector3(47, 0.25, 1.15), blue)
	_sign(labs_skin, "LABORATOIRES  /  R&D", Vector3(24, 7.7, 13.0))

	var cooling := _structure(server, "Refroidissement")
	for x in [5, 12, 19]:
		_beam(cooling, Vector3(x, 6.64, 13.8), Vector3(3.35, 1.15, 2.45), graphite)
		for slat in range(5):
			_beam(cooling, Vector3(x, 6.31 + slat * 0.16, 15.06), Vector3(3.05, 0.055, 0.085), teal)
	_sign(cooling, "CENTRE DE DONNÉES", Vector3(12, 5.0, 16.65))

	var roof := _structure(hangar, "Toiture cintrée")
	_barrel_roof(roof, dark_copper, hazard)
	_sign(roof, "HANGAR  /  FRET", Vector3(14, 8.35, -0.78), PI)

	var entrance := _structure(clinic, "Auvent médical")
	_beam(entrance, Vector3(10, 3.28, -1.6), Vector3(10.0, 0.40, 3.8), teal, true)
	_beam(entrance, Vector3(10, 3.09, -3.48), Vector3(9.8, 0.10, 0.14), porcelain)
	_sign(entrance, "INFIRMERIE", Vector3(10, 3.59, -3.62), PI)

	var security_skin := _structure(security, "Signalétique et visière")
	_beam(security_skin, Vector3(8, 3.33, 12.90), Vector3(7.5, 0.4, 1.85), slate, true)
	_beam(security_skin, Vector3(8, 3.35, 13.89), Vector3(7.4, 0.12, 0.13), hazard)
	_sign(security_skin, "POSTE NORD", Vector3(8, 5.04, 12.66))


func _facades(building: Node3D, base: StandardMaterial3D, trim: StandardMaterial3D, glazing: Color) -> void:
	var glass := StandardMaterial3D.new()
	glass.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	glass.albedo_color = Color(glazing, 0.35)
	glass.roughness = 0.29
	var walls := building.get_node("Murs")
	for bay in walls.get_children():
		# L'étage bas et les travées du haut alternent avec le même système de panneaux.
		var main_finish := base if bay.position.y < 5.9 else trim
		for node in bay.find_children("*", "MeshInstance3D", true, false):
			_color_panel(node, main_finish, trim, glass)
		if bay is MeshInstance3D:
			_color_panel(bay, main_finish, trim, glass)


func _color_panel(panel: MeshInstance3D, base: Material, trim: Material, glass: Material) -> void:
	if panel.mesh == null:
		return
	for slot in panel.mesh.get_surface_count():
		var original := panel.get_active_material(slot) as BaseMaterial3D
		if panel.name == &"Glass" or (original != null and original.albedo_color.a < 0.9
				and original.transparency == BaseMaterial3D.TRANSPARENCY_ALPHA):
			panel.set_surface_override_material(slot, glass)
		elif panel.name in [&"Sill", &"Header", &"Rail", &"Post"]:
			panel.set_surface_override_material(slot, trim)
		else:
			panel.set_surface_override_material(slot, base)


func _finish(tint: Color, steel: bool) -> StandardMaterial3D:
	var coat := StandardMaterial3D.new()
	coat.albedo_color = tint
	if not steel:
		coat.albedo_texture = CONCRETE
	coat.normal_enabled = true
	coat.normal_texture = METAL_NORMAL if steel else CONCRETE_NORMAL
	coat.normal_scale = 0.55 if steel else 0.64
	coat.roughness_texture = coat.normal_texture
	coat.roughness_texture_channel = BaseMaterial3D.TEXTURE_CHANNEL_ALPHA
	coat.uv1_triplanar = true
	coat.uv1_scale = Vector3.ONE * (0.32 if steel else 0.38)
	coat.roughness = 0.68 if steel else 0.87
	coat.metallic = 0.12 if steel else 0.0
	coat.cull_mode = BaseMaterial3D.CULL_DISABLED
	return coat


func _structure(building: Node3D, title: String) -> Node3D:
	var skin := Node3D.new()
	skin.name = title
	building.add_child(skin)
	return skin


func _beam(parent: Node3D, at: Vector3, size: Vector3, material: Material, solid := false) -> void:
	var box := BoxMesh.new()
	box.size = size
	box.material = material
	var piece := MeshInstance3D.new()
	piece.mesh = box
	piece.position = at
	parent.add_child(piece)
	if solid:
		piece.create_trimesh_collision()


func _sign(parent: Node3D, wording: String, at: Vector3, yaw := 0.0) -> void:
	var sign := Label3D.new()
	sign.double_sided = false      # vue de dos, une enseigne n'apparaît pas à l'envers
	sign.text = wording
	sign.font_size = 54
	sign.outline_size = 8
	sign.pixel_size = 0.014
	sign.position = at
	sign.rotation.y = yaw
	parent.add_child(sign)


func _barrel_roof(parent: Node3D, sheet: StandardMaterial3D, edge: StandardMaterial3D) -> void:
	var panels := SurfaceTool.new()
	panels.begin(Mesh.PRIMITIVE_TRIANGLES)
	panels.set_smooth_group(0)
	for i in range(18):
		var a := _arch_point(i / 18.0)
		var b := _arch_point((i + 1) / 18.0)
		var north_a := Vector3(a.x, a.y, -0.62)
		var north_b := Vector3(b.x, b.y, -0.62)
		var south_a := Vector3(a.x, a.y, 20.62)
		var south_b := Vector3(b.x, b.y, 20.62)
		for vertex: Vector3 in [north_a, north_b, south_b, north_a, south_b, south_a]:
			panels.add_vertex(vertex)
		for end in [-0.62, 20.62]:
			var left := Vector3(a.x, 6.13, end)
			var right := Vector3(b.x, 6.13, end)
			for vertex: Vector3 in [left, right, Vector3(b.x, b.y, end),
				left, Vector3(b.x, b.y, end), Vector3(a.x, a.y, end)]:
				panels.add_vertex(vertex)
	panels.set_material(sheet)
	panels.generate_normals()
	var roof := MeshInstance3D.new()
	roof.mesh = panels.commit()
	parent.add_child(roof)
	roof.create_trimesh_collision()
	for x in [0.0, 28.0]:
		_beam(parent, Vector3(x, 6.2, 10), Vector3(0.32, 0.22, 21.3), edge)


func _arch_point(progress: float) -> Vector2:
	return Vector2(lerpf(-0.45, 28.45, progress), 6.17 + sin(progress * PI) * 3.6)
