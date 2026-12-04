extends SceneTree
## Capture de l'écran de choix des légendes (voir LegendPickPreview.cs).
func _init() -> void:
	_run.call_deferred()


func _run() -> void:
	get_root().size = Vector2i(1600, 900)
	var node: Node = load("res://tools/legends/LegendPickPreview.cs").new()
	for a in OS.get_cmdline_user_args():
		if a.begins_with("--out="): node.set("Out", a.substr(6))
		elif a.begins_with("--frames="): node.set("Frames", int(a.substr(9)))
	get_root().add_child(node)
