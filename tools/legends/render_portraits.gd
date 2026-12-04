extends SceneTree
## Portraits des légendes (icônes de l'écran de choix) : la légende dans sa pose de repos, cadrée tête et épaules, fond transparent.
## Godot --path . --script res://tools/legends/render_portraits.gd   →   res://assets/legends/<clé>/<clé>_portrait.png
const KEYS := ["vesper", "halden", "kestrel", "tether", "solace"]
const SIZE := 256


func _init() -> void:
	_run.call_deferred()


func _run() -> void:
	var animator_script = load("res://scripts/modules/character/CharacterAnimator.cs")
	for i in KEYS.size():
		var vp := SubViewport.new()
		vp.size = Vector2i(SIZE, SIZE)
		vp.transparent_bg = true
		vp.own_world_3d = true
		vp.msaa_3d = Viewport.MSAA_4X
		vp.render_target_update_mode = SubViewport.UPDATE_ALWAYS
		get_root().add_child(vp)
		var env := WorldEnvironment.new()
		var e := Environment.new()
		e.background_mode = Environment.BG_CLEAR_COLOR
		e.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
		e.ambient_light_color = Color.WHITE
		e.ambient_light_energy = 0.7
		env.environment = e
		vp.add_child(env)
		var key_light := DirectionalLight3D.new()
		key_light.rotation_degrees = Vector3(-30, 30, 0)
		key_light.light_energy = 1.2
		vp.add_child(key_light)
		var rim := DirectionalLight3D.new()
		rim.rotation_degrees = Vector3(-15, -150, 0)
		rim.light_energy = 0.5
		vp.add_child(rim)
		var turntable := Node3D.new()
		turntable.rotation = Vector3(0, PI, 0)
		vp.add_child(turntable)
		var animator: Node3D = animator_script.new()
		animator.set("Legend", i + 1)
		animator.set("UseNinjaIdle", true)
		turntable.add_child(animator)
		var cam := Camera3D.new()
		cam.fov = 26.0
		vp.add_child(cam)
		cam.current = true
		for k in 40:
			animator.call("Tick", Vector3.ZERO, true, false, 1.0 / 60.0)
			await process_frame
		var skeleton: Skeleton3D = animator.get("Skeleton")
		var head := Vector3(0, 1.75, 0)
		if skeleton != null:
			var b := skeleton.find_bone("Head")
			if b >= 0: head = skeleton.global_transform * skeleton.get_bone_global_pose(b).origin
		var target := head + Vector3(0, 0.07, 0.05)
		cam.position = target + Vector3(0, 0.02, 1.15)
		cam.look_at(target)
		for k in 4:
			animator.call("Tick", Vector3.ZERO, true, false, 1.0 / 60.0)
			await process_frame
		await RenderingServer.frame_post_draw
		var out := "res://assets/legends/%s/%s_portrait.png" % [KEYS[i], KEYS[i]]
		vp.get_texture().get_image().save_png(out)
		print("portrait : ", out, " tête ", head)
		vp.queue_free()
	quit()
