extends SceneTree
## Capture d'un écran de menu (classe C#) : Godot --path . --script res://tools/menus/screen_shot.gd -- --script=res://scripts/menus/ModeScreen.cs --size=1280x720 --out=C:/x.png
func _init() -> void:
	_run.call_deferred()


func _run() -> void:
	var path := "res://scripts/menus/ModeScreen.cs"
	var out := OS.get_environment("TEMP") + "/screen.png"
	var size := Vector2i(1280, 720)
	var frames := 30
	for a in OS.get_cmdline_user_args():
		if a.begins_with("--script="): path = a.substr(9)
		elif a.begins_with("--out="): out = a.substr(6)
		elif a.begins_with("--frames="): frames = int(a.substr(9))
		elif a.begins_with("--size="):
			var p := a.substr(7).split("x")
			size = Vector2i(int(p[0]), int(p[1]))
	get_root().size = size
	get_root().add_child(load(path).new())
	for k in frames: await process_frame
	await RenderingServer.frame_post_draw
	get_root().get_texture().get_image().save_png(out)
	quit()
