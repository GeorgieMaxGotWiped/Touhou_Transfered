@tool
extends EditorPlugin

const WaveEditor = preload("res://addons/stage_wave_editor/wave_editor.gd")
var dock: Control


func _enter_tree() -> void:
	dock = WaveEditor.new()
	dock.name = "波次编辑器"
	add_control_to_dock(DOCK_SLOT_RIGHT_UR, dock)


func _exit_tree() -> void:
	remove_control_from_docks(dock)
	dock.queue_free()
