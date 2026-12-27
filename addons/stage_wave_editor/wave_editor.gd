@tool
extends ScrollContainer

const SpawnPreview = preload("res://addons/stage_wave_editor/spawn_preview.gd")
const DATA_PATH := "res://assets/stage_waves.json"
const KINDS := {
	1: ["fairy", "spirit", "guard"],
	2: ["fairy", "spirit", "guard", "volley"],
	3: ["fairy", "spirit", "guard", "caster", "volley"],
	4: ["fairy", "spirit", "guard", "caster", "volley", "wraith", "sniper", "skeletor"],
	6: ["husk", "guard", "miner", "wisp", "colossus", "lord"],
}
const MOVES := ["descend", "static", "linear", "sin", "strafe", "none"]
const MOVE_TITLES := ["下降", "静止", "直线", "正弦", "横移", "无"]
const UNDO_LIMIT := 50

var standalone := false
var _document: Dictionary = {}
var _loaded_text := ""
var _dirty := false
var _stage := 1
var _phase := "pre"
var _wave_index := -1
var _enemy_index := -1
var _filling := false
var _valid := false
var _undo: Array[Dictionary] = []
var _redo: Array[Dictionary] = []
var _revision := 0
var _saved_revision := 0
var _next_revision := 0
var _recorded_drag := false
var _renaming := false

var _body: VBoxContainer
var _selection: HBoxContainer
var _stages: OptionButton
var _phase_box: OptionButton
var _enabled: CheckButton
var _save_button: Button
var _remove_wave_button: Button
var _remove_enemy_button: Button
var _copy_wave_button: Button
var _copy_enemy_button: Button
var _undo_button: Button
var _redo_button: Button
var _wave_search: LineEdit
var _status: Label
var _wave_heading: Label
var _preview_heading: Label
var _pointer_coordinates: Label
var _empty_wave: Label
var _waves: ItemList
var _wave_form: VBoxContainer
var _wave_name: LineEdit
var _time: SpinBox
var _enemies: ItemList
var _enemy_form: VBoxContainer
var _kind: OptionButton
var _move: OptionButton
var _x: SpinBox
var _y: SpinBox
var _delay: SpinBox
var _params: LineEdit
var _preview: SpawnPreview
var _reload_dialog: ConfirmationDialog


func _ready() -> void:
	custom_minimum_size.x = 300
	horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	if standalone:
		vertical_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	var margin := MarginContainer.new()
	margin.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	margin.size_flags_vertical = Control.SIZE_EXPAND_FILL
	var inset := 18 if standalone else 6
	margin.add_theme_constant_override("margin_left", inset)
	margin.add_theme_constant_override("margin_right", inset)
	margin.add_theme_constant_override("margin_top", 14 if standalone else 4)
	margin.add_theme_constant_override("margin_bottom", inset)
	add_child(margin)
	_body = VBoxContainer.new()
	_body.add_theme_constant_override("separation", 12 if standalone else 6)
	margin.add_child(_body)
	var toolbar: Control = _row(_body) if standalone else _body
	if standalone:
		_heading(toolbar, "波次编辑器", 25)
		_undo_button = _button(toolbar, "撤销", func(): _navigate_history(_undo, _redo))
		_redo_button = _button(toolbar, "重做", func(): _navigate_history(_redo, _undo))
		_set_shortcut(_undo_button, KEY_Z)
		_set_shortcut(_redo_button, KEY_Y)
		_spacer(toolbar)
	_selection = _row(toolbar)
	_stages = OptionButton.new()
	for number in KINDS:
		_stages.add_item("第 %d 面" % number, number)
	_selection.add_child(_stages)
	_stages.item_selected.connect(func(index: int): _change_stage(_stages.get_item_id(index)))
	_phase_box = OptionButton.new()
	_phase_box.add_item("开场波次")
	_phase_box.add_item("道中 Boss 击破后")
	_selection.add_child(_phase_box)
	_phase_box.item_selected.connect(_change_phase)

	_enabled = CheckButton.new()
	_enabled.text = "进关时使用这份波次"
	toolbar.add_child(_enabled)
	_enabled.toggled.connect(_set_enabled)
	var file_actions := _row(toolbar)
	if standalone:
		_button(file_actions, "从磁盘重读", _request_reload)
		_save_button = _button(file_actions, "保存波次表", _save)
		_save_button.theme_type_variation = &"PrimaryButton"
		_set_shortcut(_save_button, KEY_S)
	else:
		_save_button = _button(file_actions, "保存波次表", _save)
		_button(file_actions, "从磁盘重读", _request_reload)

	var wave_column: Control = _body
	var preview_column: Control
	var detail_column: Control = _body
	if standalone:
		var columns := _row(_body)
		columns.size_flags_vertical = Control.SIZE_EXPAND_FILL
		columns.add_theme_constant_override("separation", 12)
		wave_column = _card(columns, 224)
		preview_column = _card(columns, 288, true)
		detail_column = _card(columns, 328, false, true)

	_status = Label.new()
	if standalone:
		_status.clip_text = true
		_status.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		var footer := _row(_body)
		footer.add_child(_status)
		_label(footer, "assets/stage_waves.json")
	else:
		_status.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
		_body.add_child(_status)

	_wave_heading = _heading(wave_column, "波次", 18 if standalone else 0)
	if standalone:
		_wave_search = LineEdit.new()
		_wave_search.placeholder_text = "按名称筛选波次"
		_wave_search.clear_button_enabled = true
		wave_column.add_child(_wave_search)
		_wave_search.text_changed.connect(func(_value: String): _refresh_wave_list())
	_waves = _list(wave_column, 112)
	if standalone:
		_waves.size_flags_vertical = Control.SIZE_EXPAND_FILL
	_waves.item_selected.connect(_choose_wave)
	var wave_actions := _row(wave_column)
	_button(wave_actions, "新增" if standalone else "新增波次", _add_wave)
	if standalone:
		_copy_wave_button = _button(wave_actions, "复制", _duplicate_wave)
	_remove_wave_button = _button(wave_actions, "移除" if standalone else "移除波次", _remove_wave)
	if standalone:
		_empty_wave = _heading(detail_column, "选择或新增波次", 18)
	_wave_form = VBoxContainer.new()
	detail_column.add_child(_wave_form)
	if standalone:
		_heading(_wave_form, "波次参数", 18)
	_wave_name = _line(_wave_form, "波次名称")
	_wave_name.max_length = 80
	_wave_name.text_changed.connect(func(value: String): _set_wave("name", value))
	_wave_name.focus_exited.connect(func(): _renaming = false)
	_time = _number(_wave_form, "触发秒数", 0, 3600, .001)
	_time.value_changed.connect(func(value: float): _set_wave("time", value))

	_label(_wave_form, "敌机")
	_enemies = _list(_wave_form, 110)
	_enemies.item_selected.connect(_choose_enemy)
	var enemy_actions := _row(_wave_form)
	_button(enemy_actions, "新增敌机", _add_enemy)
	if standalone:
		_copy_enemy_button = _button(enemy_actions, "复制", _duplicate_enemy)
	_remove_enemy_button = _button(enemy_actions, "移除敌机", _remove_enemy)
	var map_header: HBoxContainer
	if standalone:
		map_header = _row(preview_column)
		_preview_heading = _heading(map_header, "战斗区", 18)
		_preview_heading.clip_text = true
		_preview_heading.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	else:
		preview_column = _wave_form
		_label(preview_column, "生成位置  ·  点击设定选中敌机")
	_preview = SpawnPreview.new()
	_preview.custom_minimum_size.y = 210
	_preview.detailed = standalone
	preview_column.add_child(_preview)
	_preview.placed.connect(_set_spawn)
	if standalone:
		_preview.size_flags_vertical = Control.SIZE_EXPAND_FILL
		_preview.picked.connect(_choose_enemy)
		_preview.add_requested.connect(_add_enemy_at)
		_preview.drag_finished.connect(func(): _recorded_drag = false)
		_button(map_header, "−", func(): _preview.zoom_by(1.0 / 1.25))
		_button(map_header, "＋", func(): _preview.zoom_by(1.25))
		_button(map_header, "适配", _preview.fit_view)
		var map_footer := _row(preview_column)
		_heading(map_footer, "拖动编辑 · 双击空白添加", 13).tooltip_text = "滚轮缩放，按住中键平移"
		_spacer(map_footer)
		_pointer_coordinates = _heading(map_footer, "X —    Y —", 13)
		_pointer_coordinates.custom_minimum_size.x = 125
		_preview.coordinates_changed.connect(_show_pointer_coordinates)

	_enemy_form = VBoxContainer.new()
	_wave_form.add_child(_enemy_form)
	if standalone:
		_heading(_enemy_form, "敌机参数", 18)
	_kind = _options(_enemy_form, "兵种")
	_kind.item_selected.connect(func(index: int): _set_enemy("kind", _kind.get_item_text(index)))
	_move = _options(_enemy_form, "移动")
	for index in MOVES.size():
		_move.add_item(MOVE_TITLES[index] if standalone else MOVES[index])
	_move.item_selected.connect(func(index: int): _set_enemy("move", MOVES[index]))
	var position_fields: Control = _row(_enemy_form) if standalone else _enemy_form
	_x = _number(position_fields, "X" if standalone else "生成 X", -220, 796, .1)
	_y = _number(position_fields, "Y" if standalone else "生成 Y", -220, 790, .1)
	_delay = _number(_enemy_form, "延迟秒数", 0, 120, .001)
	_x.value_changed.connect(func(value: float): _set_enemy("x", value))
	_y.value_changed.connect(func(value: float): _set_enemy("y", value))
	_delay.value_changed.connect(func(value: float): _set_enemy("spawn_delay", value))
	var advanced := VBoxContainer.new() if standalone else _enemy_form
	if standalone:
		var advanced_toggle := CheckButton.new()
		advanced_toggle.text = "高级 JSON 参数"
		_enemy_form.add_child(advanced_toggle)
		_enemy_form.add_child(advanced)
		advanced.hide()
		advanced_toggle.toggled.connect(func(open: bool): advanced.visible = open)
	_params = _line(advanced, "参数" if standalone else "附加参数")
	_params.tooltip_text = 'JSON 对象，例如 {"chain_count": 4, "chain_spacing": 40}。按 Enter 应用。'
	_params.text_submitted.connect(_set_params)
	_params.text_changed.connect(func(_value: String):
		_update_save_button()
		if has_unsaved_changes():
			_status.text = "有未保存的编辑"
	)
	_button(advanced, "应用附加参数", func(): _set_params(_params.text))
	_reload_dialog = ConfirmationDialog.new()
	_reload_dialog.dialog_text = "放弃未保存的编辑并重新读取波次表？"
	_reload_dialog.confirmed.connect(_load)
	add_child(_reload_dialog)
	_load()


func _card(parent: Control, width: int, expand := false, scroll := false) -> VBoxContainer:
	var panel := PanelContainer.new()
	panel.custom_minimum_size.x = width
	if expand:
		panel.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	parent.add_child(panel)
	var host: Control = panel
	if scroll:
		var pane := ScrollContainer.new()
		pane.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
		panel.add_child(pane)
		host = pane
	var column := VBoxContainer.new()
	column.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	column.add_theme_constant_override("separation", 9)
	host.add_child(column)
	return column


func _spacer(parent: Control) -> void:
	var space := Control.new()
	space.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	parent.add_child(space)


func _row(parent: Control) -> HBoxContainer:
	var row := HBoxContainer.new()
	parent.add_child(row)
	return row


func _label(parent: Control, value: String) -> void:
	_heading(parent, value, 0)


func _heading(parent: Control, value: String, font_size: int) -> Label:
	var label := Label.new()
	label.text = value
	if font_size > 0:
		label.add_theme_font_size_override("font_size", font_size)
	parent.add_child(label)
	return label


func _button(parent: Control, title: String, action: Callable) -> Button:
	var button := Button.new()
	button.text = title
	button.pressed.connect(action)
	parent.add_child(button)
	return button


func _set_shortcut(button: Button, code: Key) -> void:
	var trigger := InputEventKey.new()
	trigger.keycode = code
	trigger.ctrl_pressed = true
	var shortcut := Shortcut.new()
	shortcut.events = [trigger]
	button.shortcut = shortcut


func _list(parent: Control, height: float) -> ItemList:
	var list := ItemList.new()
	list.custom_minimum_size.y = height
	parent.add_child(list)
	return list


func _line(parent: Control, title: String) -> LineEdit:
	var row := _row(parent)
	_label(row, title)
	var input := LineEdit.new()
	input.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	row.add_child(input)
	return input


func _number(parent: Control, title: String, low: float, high: float, step: float) -> SpinBox:
	var row := _row(parent)
	row.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_label(row, title)
	var input := SpinBox.new()
	input.min_value = low
	input.max_value = high
	input.step = step
	input.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	row.add_child(input)
	return input


func _options(parent: Control, title: String) -> OptionButton:
	var row := _row(parent)
	_label(row, title)
	var options := OptionButton.new()
	options.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	row.add_child(options)
	return options


func _load() -> void:
	_loaded_text = FileAccess.get_file_as_string(DATA_PATH)
	var parsed: Variant = JSON.parse_string(_loaded_text)
	_valid = parsed is Dictionary and parsed.get("stages") is Dictionary
	if _valid:
		_document = parsed
	else:
		_document = {}
	_dirty = false
	_undo.clear()
	_redo.clear()
	_revision = 0
	_saved_revision = 0
	_next_revision = 0
	_wave_index = _initial_wave_index()
	_enemy_index = -1
	_refresh_wave()
	if _valid:
		_status.text = "波次表已加载" if standalone else "assets/stage_waves.json"
	else:
		_status.text = "无法读取波次表。修复 JSON 后重读。"


func _request_reload() -> void:
	if has_unsaved_changes():
		_reload_dialog.popup_centered()
	else:
		_load()


func _plan() -> Dictionary:
	var plans: Dictionary = _document.get("stages", {})
	var plan: Variant = plans.get(str(_stage), {})
	return plan if plan is Dictionary else {}


func _records() -> Array:
	var value: Variant = _plan().get(_phase, [])
	return value if value is Array else []


func _wave() -> Dictionary:
	var records := _records()
	if _wave_index < 0 or _wave_index >= records.size() or not records[_wave_index] is Dictionary:
		return {}
	return records[_wave_index]


func _units() -> Array:
	var value: Variant = _wave().get("enemies", [])
	return value if value is Array else []


func _enemy() -> Dictionary:
	var units := _units()
	if _enemy_index < 0 or _enemy_index >= units.size() or not units[_enemy_index] is Dictionary:
		return {}
	return units[_enemy_index]


func _change_stage(number: int) -> void:
	if not _finish_params():
		_stages.select(_stages.get_item_index(_stage))
		return
	_stage = number
	_enemy_index = -1
	if standalone:
		_wave_search.clear()
	_phase_box.select(0)
	_change_phase(0)


func _change_phase(index: int) -> void:
	if not _finish_params():
		_phase_box.select(0 if _phase == "pre" else 1)
		return
	_phase = "pre" if index == 0 else "post"
	_wave_index = _initial_wave_index()
	_enemy_index = -1
	_refresh_wave()


func _initial_wave_index() -> int:
	return 0 if standalone and not _records().is_empty() else -1


func _choose_wave(row: int) -> void:
	var index := int(_waves.get_item_metadata(row))
	if _finish_params():
		_select_wave(index)
	else:
		_refresh_wave_list()


func _choose_enemy(index: int) -> void:
	if index == _enemy_index:
		return
	if _finish_params():
		_select_enemy(index)
	else:
		_refresh_enemy_list()


func _select_wave(index: int) -> void:
	_wave_index = index
	_enemy_index = -1
	_refresh_wave()


func _refresh_wave() -> void:
	_recorded_drag = false
	_renaming = false
	_refresh()
	if standalone:
		_preview.fit_view()


func _select_enemy(index: int) -> void:
	_enemy_index = index
	_refresh()


func _refresh() -> void:
	_filling = true
	var plan := _plan()
	_selection.visible = _valid
	_enabled.visible = _valid
	_enabled.set_pressed_no_signal(bool(plan.get("enabled", false)))
	_phase_box.set_item_disabled(1, _stage == 6)
	_refresh_lists()
	var wave := _wave()
	_wave_form.visible = not wave.is_empty()
	_remove_wave_button.disabled = _wave_index < 0
	_remove_enemy_button.disabled = _enemy_index < 0
	if standalone:
		_empty_wave.visible = wave.is_empty()
		_copy_wave_button.disabled = wave.is_empty()
		_copy_enemy_button.disabled = _enemy_index < 0
		var name := str(wave.get("name", "")).strip_edges()
		_preview_heading.text = "战斗区 · " + name if not name.is_empty() else "战斗区"
	if _wave_form.visible:
		_wave_name.text = str(wave.get("name", ""))
		_time.set_value_no_signal(float(wave.get("time", 0)))
	var enemy := _enemy()
	_enemy_form.visible = not enemy.is_empty()
	if _enemy_form.visible:
		_kind.clear()
		for kind in KINDS[_stage]:
			_kind.add_item(kind)
		_kind.select(KINDS[_stage].find(str(enemy.get("kind", ""))))
		_move.select(MOVES.find(str(enemy.get("move", "descend"))))
		_x.set_value_no_signal(float(enemy.get("x", 0)))
		_y.set_value_no_signal(float(enemy.get("y", 0)))
		_delay.set_value_no_signal(float(enemy.get("spawn_delay", 0)))
		_params.text = JSON.stringify(enemy.get("params", {}))
	_filling = false
	_update_save_button()


func _refresh_lists() -> void:
	_refresh_wave_list()
	_refresh_enemy_list()


func _refresh_wave_list() -> void:
	_waves.clear()
	var records := _records()
	var query := _wave_search.text.strip_edges().to_lower() if standalone else ""
	_wave_heading.text = "波次  %d" % records.size() if standalone else "波次"
	for record_index in records.size():
		var record: Variant = records[record_index]
		var item := "无效波次"
		if record is Dictionary:
			item = "%6.2f s   %s" % [float(record.get("time", 0)), record.get("name", "Wave")]
		if not query.is_empty() and not item.to_lower().contains(query):
			continue
		var index := _waves.add_item(item)
		_waves.set_item_tooltip(index, item)
		_waves.set_item_metadata(index, record_index)
		if record_index == _wave_index:
			_waves.select(index)
			_waves.ensure_current_is_visible()


func _refresh_enemy_list() -> void:
	_enemies.clear()
	var markers: Array = []
	for unit in _units():
		if unit is Dictionary:
			var item := "%s   (%.1f, %.1f)   +%.2f s" % [
				unit.get("kind", ""), float(unit.get("x", 0)), float(unit.get("y", 0)),
				float(unit.get("spawn_delay", 0)),
			]
			if standalone:
				item = "%d  %s" % [markers.size() + 1, item]
			_enemies.add_item(item)
			markers.append(unit)
		else:
			_enemies.add_item("无效敌机")
			markers.append({})
	if _enemy_index >= 0 and _enemy_index < _enemies.item_count:
		_enemies.select(_enemy_index)
		_enemies.ensure_current_is_visible()
	_preview.update_enemies(markers, _enemy_index)


func _editable_plan() -> Dictionary:
	var plans: Dictionary = _document["stages"]
	var key := str(_stage)
	if not plans.has(key):
		plans[key] = {"version": 1, "stageId": _stage, "enabled": false, "pre": [], "post": []}
	return _plan()


func _set_enabled(value: bool) -> void:
	if not _filling and _valid:
		_begin_edit()
		_editable_plan()["enabled"] = value
		_changed()


func _add_wave() -> void:
	if not _valid or not _finish_params():
		return
	_begin_edit()
	var plan := _editable_plan()
	if not plan.get(_phase) is Array:
		plan[_phase] = []
	var records := _records()
	var time := 0.0
	if _wave_index >= 0:
		time = float(_wave().get("time", 0)) + 1.0
	records.append({"name": "Wave %d" % (records.size() + 1), "time": time, "enemies": []})
	if standalone:
		_wave_search.clear()
	_changed()
	_select_wave(records.size() - 1)


func _remove_wave() -> void:
	if _wave_index < 0 or not _finish_params():
		return
	_begin_edit()
	var records := _records()
	records.remove_at(_wave_index)
	_changed()
	_select_wave(mini(_wave_index, records.size() - 1))


func _duplicate_wave() -> void:
	if _wave().is_empty() or not _finish_params():
		return
	_begin_edit()
	var copy := _wave().duplicate(true)
	copy["name"] = (str(copy.get("name", "Wave")) + " 副本").left(80)
	var records := _records()
	records.insert(_wave_index + 1, copy)
	_wave_search.clear()
	_changed()
	_select_wave(_wave_index + 1)


func _set_wave(key: String, value: Variant) -> void:
	if not _filling and not _wave().is_empty():
		if _wave().get(key) == value:
			return
		if key != "name" or not _renaming:
			_begin_edit()
		if key == "name":
			_renaming = standalone and _wave_name.has_focus()
		_wave()[key] = value
		_changed()
		_refresh_wave_list()
		if standalone and key == "name":
			_preview_heading.text = "战斗区 · " + str(value) if value != "" else "战斗区"


func _add_enemy() -> void:
	_add_enemy_at(Vector2(288, -30))


func _add_enemy_at(point: Vector2) -> void:
	var wave := _wave()
	if wave.is_empty():
		_status.text = "请先选择或新增波次"
		return
	if not _finish_params():
		return
	_begin_edit()
	if not wave.get("enemies") is Array:
		wave["enemies"] = []
	var units := _units()
	units.append({"kind": KINDS[_stage][0], "x": point.x, "y": point.y, "move": "descend", "spawn_delay": 0.0})
	_changed()
	_select_enemy(units.size() - 1)


func _remove_enemy() -> void:
	if _enemy_index < 0 or not _finish_params():
		return
	_begin_edit()
	var units := _units()
	units.remove_at(_enemy_index)
	_changed()
	_select_enemy(mini(_enemy_index, units.size() - 1))


func _duplicate_enemy() -> void:
	if _enemy().is_empty() or not _finish_params():
		return
	_begin_edit()
	var copy := _enemy().duplicate(true)
	copy["x"] = clampf(float(copy.get("x", 288)) + 12, -220, 796)
	var units := _units()
	units.insert(_enemy_index + 1, copy)
	_changed()
	_select_enemy(_enemy_index + 1)


func _set_enemy(key: String, value: Variant) -> void:
	if not _filling and not _enemy().is_empty():
		if _enemy().get(key) == value:
			return
		_begin_edit()
		_enemy()[key] = value
		_changed()
		_refresh_enemy_list()


func _set_spawn(point: Vector2) -> void:
	var enemy := _enemy()
	if enemy.is_empty() or Vector2(float(enemy.get("x", 0)), float(enemy.get("y", 0))).is_equal_approx(point):
		return
	if not _recorded_drag:
		_begin_edit()
		_recorded_drag = standalone
	_enemy()["x"] = point.x
	_enemy()["y"] = point.y
	_x.set_value_no_signal(point.x)
	_y.set_value_no_signal(point.y)
	_changed()
	_refresh_enemy_list()


func _show_pointer_coordinates(point: Vector2) -> void:
	_pointer_coordinates.text = "X %.0f    Y %.0f" % [point.x, point.y] if point.is_finite() else "X —    Y —"


func _set_params(value: String) -> bool:
	var parsed: Dictionary = {}
	if not value.strip_edges().is_empty():
		var parser := JSON.new()
		if parser.parse(value) != OK or not parser.data is Dictionary:
			_status.text = "附加参数需要一个 JSON 对象。"
			return false
		parsed = parser.data
	_set_enemy("params", parsed)
	_params.text = JSON.stringify(parsed)
	_update_save_button()
	return true


func _changed() -> void:
	_dirty = true
	_status.text = "有未保存的编辑"
	_update_save_button()


func _snapshot() -> Dictionary:
	var plans: Dictionary = _document["stages"]
	var key := str(_stage)
	return {
		"stage": _stage, "phase": _phase, "wave": _wave_index, "enemy": _enemy_index,
		"plan": plans.get(key), "revision": _revision,
	}.duplicate(true)


func _begin_edit() -> void:
	if not standalone:
		return
	_undo.append(_snapshot())
	if _undo.size() > UNDO_LIMIT:
		_undo.pop_front()
	_redo.clear()
	_next_revision += 1
	_revision = _next_revision


func _navigate_history(from: Array[Dictionary], to: Array[Dictionary]) -> void:
	if from.is_empty():
		return
	if _pending_params():
		_status.text = "请先应用或清除高级参数里的输入"
		return
	var state: Dictionary = from.pop_back()
	var previous_stage := _stage
	var previous_phase := _phase
	var previous_wave := _wave_index
	_stage = state["stage"]
	_phase = state["phase"]
	if previous_stage != _stage or previous_phase != _phase:
		_wave_index = state["wave"]
		_enemy_index = state["enemy"]
	to.append(_snapshot())
	var plans: Dictionary = _document["stages"]
	var key := str(_stage)
	if state["plan"] == null:
		plans.erase(key)
	else:
		plans[key] = state["plan"]
	_wave_index = mini(int(state["wave"]), _records().size() - 1)
	_enemy_index = mini(int(state["enemy"]), _units().size() - 1)
	_revision = state["revision"]
	_dirty = _revision != _saved_revision
	_stages.select(_stages.get_item_index(_stage))
	_phase_box.select(0 if _phase == "pre" else 1)
	_wave_search.clear()
	_recorded_drag = false
	_renaming = false
	_refresh()
	if previous_stage != _stage or previous_phase != _phase or previous_wave != _wave_index:
		_preview.fit_view()
	_status.text = "有未保存的编辑" if _dirty else "与已保存版本一致"


func _pending_params() -> bool:
	return is_instance_valid(_params) and not _enemy().is_empty() and _params.text != JSON.stringify(_enemy().get("params", {}))


func _finish_params() -> bool:
	return not _pending_params() or _set_params(_params.text)


func has_unsaved_changes() -> bool:
	return _dirty or _pending_params()


func _update_save_button() -> void:
	_save_button.disabled = not _valid or not has_unsaved_changes()
	if standalone:
		_undo_button.disabled = _undo.is_empty()
		_redo_button.disabled = _redo.is_empty()


func save_changes() -> void:
	_save()


func _validate() -> String:
	var plans: Dictionary = _document["stages"]
	for number in KINDS:
		var plan: Variant = plans.get(str(number), {})
		if not plan is Dictionary or not bool(plan.get("enabled", false)):
			continue
		if int(plan.get("version", 1)) != 1:
			return "第 %d 面的版本字段必须为 1。" % number
		for group in ["pre", "post"]:
			var waves: Variant = plan.get(group, [])
			if not waves is Array or (number == 6 and group == "post" and not waves.is_empty()):
				return "第 %d 面的 %s 波次格式无效。" % [number, group]
			for wave in waves:
				if not wave is Dictionary or not wave.get("enemies") is Array:
					return "第 %d 面有无效波次。" % number
				for enemy in wave["enemies"]:
					if not enemy is Dictionary or not enemy.get("kind", "") in KINDS[number]:
						return "第 %d 面有不支持的兵种。" % number
	return ""


func _save() -> void:
	if not _valid or not has_unsaved_changes():
		return
	if not _finish_params():
		return
	var error := _validate()
	if not error.is_empty():
		_status.text = error
		return
	var temporary := "%s.%d.tmp" % [DATA_PATH, OS.get_process_id()]
	var file := FileAccess.open(temporary, FileAccess.WRITE)
	if file == null:
		_status.text = "无法写入波次表。"
		return
	var content := JSON.stringify(_document, "\t", false, true) + "\n"
	file.store_string(content)
	file.flush()
	var write_error := file.get_error()
	file.close()
	if write_error != OK:
		DirAccess.remove_absolute(temporary)
		_status.text = "写入波次表失败（%s）。" % error_string(write_error)
		return
	var lock := DATA_PATH + ".lock"
	var lock_error := DirAccess.make_dir_absolute(lock)
	if lock_error != OK:
		DirAccess.remove_absolute(temporary)
		_status.text = "波次表正在保存，请稍后重试。" if lock_error == ERR_ALREADY_EXISTS else "无法锁定波次表（%s）。" % error_string(lock_error)
		return
	error = _commit_file(temporary)
	DirAccess.remove_absolute(lock)
	if not error.is_empty():
		DirAccess.remove_absolute(temporary)
		_status.text = error
		return
	_loaded_text = content
	_saved_revision = _revision
	_recorded_drag = false
	_renaming = false
	_dirty = false
	_save_button.disabled = true
	_status.text = "已保存。下次进关时读取。"


func _commit_file(temporary: String) -> String:
	if FileAccess.get_file_as_string(DATA_PATH) != _loaded_text:
		return "磁盘波次表已变更。重读前请确认是否放弃本次编辑。"
	var rename_error := DirAccess.rename_absolute(temporary, DATA_PATH)
	if rename_error != OK:
		return "替换波次表失败（%s）。" % error_string(rename_error)
	return ""
