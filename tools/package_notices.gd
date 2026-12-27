extends SceneTree


func _initialize() -> void:
	var arguments := OS.get_cmdline_user_args()
	if arguments.size() != 1:
		quit(1)
		return
	var output := FileAccess.open(arguments[0], FileAccess.WRITE)
	if output == null:
		quit(1)
		return
	output.store_line("Godot Engine")
	output.store_line(Engine.get_license_text())
	for component in Engine.get_copyright_info():
		output.store_line("\n" + str(component["name"]))
		for part in component["parts"]:
			for notice in part["copyright"]:
				output.store_line(str(notice))
			output.store_line("License: " + str(part["license"]))
	for name in Engine.get_license_info():
		output.store_line("\n" + str(name))
		output.store_line(Engine.get_license_info()[name])
	output.close()
	quit()
