extends SceneTree

const WaveEditor = preload("res://addons/stage_wave_editor/wave_editor.gd")
const BACKGROUND := Color("#101721")
const TEXT := Color("#e8f0f8")
const MUTED := Color("#adbdcb")
const BORDER := Color("#304256")
const ACCENT := Color("#84c8ef")
const DESIGN_SIZE := Vector2i(1120, 720)

var _editor: WaveEditor
var _close_dialog: ConfirmationDialog


func _initialize() -> void:
	_open.call_deferred()


func _open() -> void:
	auto_accept_quit = false
	root.title = "东方天空街 · 波次编辑器"
	var usable := DisplayServer.screen_get_usable_rect()
	root.min_size = Vector2i(960, 600)
	root.content_scale_mode = Window.CONTENT_SCALE_MODE_CANVAS_ITEMS
	root.content_scale_aspect = Window.CONTENT_SCALE_ASPECT_EXPAND
	root.content_scale_size = DESIGN_SIZE
	root.size = Vector2i(1320, 850).min(usable.size)
	root.position = usable.position + (usable.size - root.size) / 2
	root.close_requested.connect(_request_close)

	var backdrop := ColorRect.new()
	backdrop.color = BACKGROUND
	backdrop.mouse_filter = Control.MOUSE_FILTER_IGNORE
	root.add_child(backdrop)
	backdrop.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)

	_editor = WaveEditor.new()
	_editor.name = "WaveEditor"
	_editor.standalone = true
	_editor.theme = _theme()
	root.add_child(_editor)
	_editor.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)

	_close_dialog = ConfirmationDialog.new()
	_close_dialog.title = "关闭波次编辑器"
	_close_dialog.dialog_text = "波次表有未保存的更改。"
	_close_dialog.ok_button_text = "保存并退出"
	_close_dialog.cancel_button_text = "继续编辑"
	_close_dialog.add_button("放弃更改", true, "discard")
	_close_dialog.confirmed.connect(_save_and_close)
	_close_dialog.custom_action.connect(func(_action: StringName): quit())
	_editor.add_child(_close_dialog)


func _request_close() -> void:
	if _editor.has_unsaved_changes():
		_close_dialog.popup_centered()
	else:
		quit()


func _save_and_close() -> void:
	_editor.save_changes()
	if not _editor.has_unsaved_changes():
		quit()


func _theme() -> Theme:
	var theme := Theme.new()
	var font := SystemFont.new()
	font.font_names = ["Microsoft YaHei UI", "Microsoft YaHei", "Noto Sans CJK SC", "Segoe UI"]
	theme.default_font = font
	theme.default_font_size = 14
	theme.set_constant("separation", "HBoxContainer", 8)
	theme.set_constant("separation", "VBoxContainer", 7)
	theme.set_color("font_color", "Label", TEXT)

	var card := _surface(Color("#182432"), BORDER)
	card.content_margin_left = 14
	card.content_margin_right = 14
	card.content_margin_top = 13
	card.content_margin_bottom = 13
	theme.set_stylebox("panel", "PanelContainer", card)

	var base := _surface(Color("#233447"), Color("#3a5067"))
	var hover := _surface(Color("#2b4157"), Color("#557895"))
	var pressed := _surface(Color("#314e67"), ACCENT)
	var disabled := _surface(Color("#1e2b3a"), Color("#2c3b4c"))
	var focus := _surface(Color.TRANSPARENT, ACCENT)
	for type in ["Button", "OptionButton"]:
		theme.set_stylebox("normal", type, base)
		theme.set_stylebox("hover", type, hover)
		theme.set_stylebox("pressed", type, pressed)
		theme.set_stylebox("disabled", type, disabled)
		theme.set_stylebox("focus", type, focus)
		theme.set_color("font_color", type, TEXT)
		theme.set_color("font_disabled_color", type, MUTED)
	theme.set_type_variation(&"PrimaryButton", &"Button")
	theme.set_stylebox("normal", &"PrimaryButton", _surface(Color("#377ca9"), ACCENT))
	theme.set_stylebox("hover", &"PrimaryButton", _surface(Color("#438eba"), Color("#b6ddf2")))
	theme.set_color("font_color", "CheckButton", TEXT)

	var field := _surface(Color("#101b28"), BORDER)
	theme.set_stylebox("normal", "LineEdit", field)
	theme.set_stylebox("focus", "LineEdit", focus)
	theme.set_color("font_color", "LineEdit", TEXT)
	theme.set_color("caret_color", "LineEdit", ACCENT)
	theme.set_stylebox("panel", "ItemList", field)
	theme.set_stylebox("selected", "ItemList", pressed)
	theme.set_stylebox("selected_focus", "ItemList", pressed)
	theme.set_stylebox("hovered", "ItemList", hover)
	theme.set_stylebox("focus", "ItemList", focus)
	theme.set_color("font_color", "ItemList", TEXT)
	theme.set_color("font_selected_color", "ItemList", Color.WHITE)
	theme.set_constant("v_separation", "ItemList", 5)
	theme.set_stylebox("panel", "PopupMenu", base)
	theme.set_stylebox("hover", "PopupMenu", pressed)
	theme.set_color("font_color", "PopupMenu", TEXT)
	theme.set_color("font_disabled_color", "PopupMenu", MUTED)
	return theme


func _surface(fill: Color, border: Color) -> StyleBoxFlat:
	var box := StyleBoxFlat.new()
	box.bg_color = fill
	box.border_color = border
	box.set_border_width_all(1)
	box.set_corner_radius_all(5)
	box.content_margin_left = 9
	box.content_margin_right = 9
	box.content_margin_top = 6
	box.content_margin_bottom = 6
	return box
