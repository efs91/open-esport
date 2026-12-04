extends CharacterBody3D
## Contrôleur de visite calé sur CharacterController3D (joueur solo de Frontier).

const WALK_SPEED := 10.0
const SPRINT_MULTIPLIER := 1.6
const ACCELERATION := 8.0
const DECELERATION := 10.0
const WALK_FOV := 75.0
const SPRINT_FOV_MULTIPLIER := 1.1
const JUMP_SPEED := 10.0
const GRAVITY := 29.4
const PICKUP_RANGE := 2.8
const START_NAMES := ["Orion", "Delta", "Massif central", "Citadelle", "Nama"]

var view := Camera3D.new()
var overview := Camera3D.new()
var status := Label.new()
var starts := PackedVector3Array()
var crates: Array[Node3D] = []
var checkpoint := 0
var collected := 0
var elapsed := 0.0
var distance := 0.0
var message := ""


func setup(points: PackedVector3Array, loot: Array[Node3D]) -> void:
	starts = points
	crates = loot
	floor_snap_length = 0.8
	floor_constant_speed = true
	var capsule := CapsuleShape3D.new()
	capsule.radius = 0.35
	capsule.height = 1.8
	var body := CollisionShape3D.new()
	body.position.y = 0.9
	body.shape = capsule
	add_child(body)

	view.position.y = 1.6
	view.fov = WALK_FOV
	view.far = 2300.0
	add_child(view)
	view.make_current()
	overview.projection = Camera3D.PROJECTION_ORTHOGONAL
	overview.size = 1350.0
	overview.far = 2400.0
	overview.position = Vector3(0, 1200, 0)
	overview.rotation.x = -PI / 2.0
	add_child(overview)
	overview.top_level = true
	overview.position = Vector3(0, 1200, 0)

	var hud := CanvasLayer.new()
	add_child(hud)
	var help := Label.new()
	help.position = Vector2(18, 12)
	help.text = "FRONTIER V3 · Maquette locale\nZQSD / WASD ou flèches · Maj sprint · Espace saut · E ramasser\n1 Orion · 2 Delta · 3 Massif · 4 Citadelle · 5 Nama\nTab vue de dessus · R remet le chrono à zéro · Échap libère la souris"
	help.add_theme_constant_override("outline_size", 5)
	hud.add_child(help)
	status.position = Vector2(18, 117)
	status.add_theme_constant_override("outline_size", 5)
	hud.add_child(status)
	_spawn(0)
	if DisplayServer.get_name() != "headless":
		Input.mouse_mode = Input.MOUSE_MODE_CAPTURED


func _spawn(index: int) -> void:
	checkpoint = index
	var point := starts[index]
	position = point
	var look_target := Vector3(0, point.y, 0)
	if index == 0:
		look_target = point + Vector3(0, 0, -26)
	elif index == 1:
		look_target = point + Vector3(-12, 0, -62)
	elif index == 2:
		look_target = point + Vector3(0, 0, -37)
	elif index == 3:
		look_target = point + Vector3(-10, 0, -40)
	elif index == 4:
		look_target = point + Vector3(11, 0, -40)
	look_at(look_target)
	view.rotation = Vector3.ZERO
	velocity = Vector3.ZERO
	elapsed = 0.0
	distance = 0.0
	message = "Départ : " + START_NAMES[index]


func _unhandled_input(event: InputEvent) -> void:
	if event is InputEventKey and event.pressed and not event.echo:
		match event.keycode:
			KEY_ESCAPE:
				Input.mouse_mode = Input.MOUSE_MODE_VISIBLE
			KEY_TAB:
				if overview.current:
					view.make_current()
					Input.mouse_mode = Input.MOUSE_MODE_CAPTURED
				else:
					overview.make_current()
					Input.mouse_mode = Input.MOUSE_MODE_VISIBLE
			KEY_R:
				elapsed = 0.0
				distance = 0.0
			KEY_E:
				if view.current:
					var crate := _nearest_crate()
					if crate != null:
						crates.erase(crate)
						collected += 1
						message = "Ramassé : " + str(crate.get_meta("caption"))
						crate.queue_free()
		if event.keycode >= KEY_1 and event.keycode <= KEY_5:
			_spawn(int(event.keycode - KEY_1))
	if event is InputEventMouseButton and event.pressed and view.current:
		Input.mouse_mode = Input.MOUSE_MODE_CAPTURED
	if event is InputEventMouseMotion and Input.mouse_mode == Input.MOUSE_MODE_CAPTURED:
		rotation.y -= event.relative.x * 0.0025
		view.rotation.x = clampf(view.rotation.x - event.relative.y * 0.0025, -1.5, 1.5)


func _physics_process(delta: float) -> void:
	if overview.current:
		return
	var direction := Vector3.ZERO
	if Input.is_physical_key_pressed(KEY_W) or Input.is_key_pressed(KEY_Z) or Input.is_key_pressed(KEY_UP):
		direction.z -= 1
	if Input.is_physical_key_pressed(KEY_S) or Input.is_key_pressed(KEY_DOWN):
		direction.z += 1
	if Input.is_physical_key_pressed(KEY_A) or Input.is_key_pressed(KEY_Q) or Input.is_key_pressed(KEY_LEFT):
		direction.x -= 1
	if Input.is_physical_key_pressed(KEY_D) or Input.is_key_pressed(KEY_RIGHT):
		direction.x += 1
	if Input.mouse_mode != Input.MOUSE_MODE_CAPTURED:
		direction = Vector3.ZERO
	var sprinting := direction != Vector3.ZERO and Input.is_key_pressed(KEY_SHIFT)
	var speed := WALK_SPEED * (SPRINT_MULTIPLIER if sprinting else 1.0)
	var target := basis * direction.normalized() * speed
	var horizontal := Vector3(velocity.x, 0, velocity.z)
	var rate := ACCELERATION if target.dot(horizontal) > 0.0 else DECELERATION
	horizontal = horizontal.lerp(target, minf(rate * delta, 1.0))
	velocity.x = horizontal.x
	velocity.z = horizontal.z
	var target_fov := WALK_FOV * (SPRINT_FOV_MULTIPLIER if sprinting else 1.0)
	view.fov = lerpf(view.fov, target_fov, minf(4.0 * delta, 1.0))
	if is_on_floor():
		velocity.y = JUMP_SPEED if Input.mouse_mode == Input.MOUSE_MODE_CAPTURED and Input.is_key_pressed(KEY_SPACE) else 0.0
	else:
		velocity.y -= GRAVITY * delta
	var previous := position
	move_and_slide()
	distance += Vector2(position.x - previous.x, position.z - previous.z).length()
	if Input.mouse_mode == Input.MOUSE_MODE_CAPTURED:
		elapsed += delta
	if position.y < -12.0:
		_spawn(checkpoint)
		message = "Chute dans un ravin. Retour au secteur de départ."
	var hint := " · E pour ramasser" if _nearest_crate() != null else ""
	status.text = "%s\n%.1f s · %.0f m · %d caisse(s)%s" % [message, elapsed, distance, collected, hint]


func _nearest_crate() -> Node3D:
	var best: Node3D
	var limit := PICKUP_RANGE
	for crate in crates:
		var gap := global_position.distance_to(crate.global_position)
		if gap <= limit:
			best = crate
			limit = gap
	return best
