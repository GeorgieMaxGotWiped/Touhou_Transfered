@tool
extends Control

signal placed(position_in_arena: Vector2)
signal picked(index: int)
signal coordinates_changed(position_in_arena: Vector2)
signal add_requested(position_in_arena: Vector2)
signal drag_finished

const FIELD := Vector2(576, 670)
const MIN_SPAWN := Vector2(-220, -220)
const MAX_SPAWN := Vector2(796, 790)

var enemies: Array = []
var selected := -1
var detailed := false
var _dragging := false
var _drag_offset := Vector2.ZERO
var _bounds := Rect2(Vector2.ZERO, FIELD).grow(35.0)
var _zoom := 1.0
var _pan := Vector2.ZERO


func _ready() -> void:
	mouse_exited.connect(func(): coordinates_changed.emit(Vector2.INF))
	resized.connect(queue_redraw)
	clip_contents = detailed


func update_enemies(records: Array, selection: int) -> void:
	enemies = records
	selected = selection
	queue_redraw()


func fit_view() -> void:
	_bounds = Rect2(Vector2.ZERO, FIELD)
	for index in enemies.size():
		_bounds = _bounds.expand(_point(index))
	_bounds = _bounds.grow(35.0)
	_zoom = 1.0
	_pan = Vector2.ZERO
	queue_redraw()


func zoom_by(factor: float) -> void:
	_zoom_at(factor, size / 2)


func _zoom_at(factor: float, anchor: Vector2) -> void:
	var scale_factor := _scale()
	if scale_factor <= 0:
		return
	var world := (anchor - _origin(scale_factor)) / scale_factor
	_zoom = clampf(_zoom * factor, 0.45, 5.0)
	_pan += anchor - (_origin(_scale()) + world * _scale())
	queue_redraw()


func _scale() -> float:
	if detailed:
		return minf((size.x - 36) / _bounds.size.x, (size.y - 32) / _bounds.size.y) * _zoom
	var span := MAX_SPAWN - MIN_SPAWN
	return minf((size.x - 16) / span.x, (size.y - 16) / span.y)


func _origin(scale_factor: float) -> Vector2:
	if detailed:
		return size / 2 - _bounds.get_center() * scale_factor + _pan
	return (size - (MAX_SPAWN - MIN_SPAWN) * scale_factor) / 2 - MIN_SPAWN * scale_factor


func _point(index: int) -> Vector2:
	var enemy: Dictionary = enemies[index]
	return Vector2(float(enemy.get("x", 0)), float(enemy.get("y", 0))).clamp(MIN_SPAWN, MAX_SPAWN)


func _draw() -> void:
	var scale_factor := _scale()
	if scale_factor <= 0:
		return
	var origin := _origin(scale_factor)
	draw_rect(Rect2(Vector2.ZERO, size), Color("#0d141f"))
	var arena := Rect2(origin, FIELD * scale_factor)
	draw_rect(arena, Color("#172637"))
	if detailed:
		_draw_grid(arena, scale_factor)
	draw_rect(arena, Color("#547087"), false)
	for index in enemies.size():
		if index != selected:
			_draw_marker(origin + _point(index) * scale_factor, index, false)
	if selected >= 0 and selected < enemies.size():
		_draw_marker(origin + _point(selected) * scale_factor, selected, true)


func _draw_grid(arena: Rect2, scale_factor: float) -> void:
	var font := get_theme_default_font()
	var grid := Color("#273d51")
	var ticks := Color("#8ca5bc")
	for x in range(0, int(FIELD.x) + 1, 96):
		var px := arena.position.x + x * scale_factor
		draw_line(Vector2(px, arena.position.y), Vector2(px, arena.end.y), grid)
		draw_string(font, Vector2(px - 7, arena.position.y - 8), str(x), HORIZONTAL_ALIGNMENT_LEFT, -1, 11, ticks)
	for y in range(0, int(FIELD.y) + 1, 96):
		var py := arena.position.y + y * scale_factor
		draw_line(Vector2(arena.position.x, py), Vector2(arena.end.x, py), grid)
		if y > 0:
			draw_string(font, Vector2(arena.position.x - 27, py + 4), str(y), HORIZONTAL_ALIGNMENT_LEFT, -1, 11, ticks)


func _draw_marker(point: Vector2, index: int, active: bool) -> void:
	var color := Color("#ffcf82") if active else Color("#70c9ee")
	var radius := 8.0 if detailed else 4.0
	draw_circle(point, radius, color, true, -1, true)
	if active:
		draw_circle(point, radius + 4, color, false, 1.5, true)
	if detailed:
		var font := get_theme_default_font()
		var label := str(index + 1)
		var width := font.get_string_size(label, HORIZONTAL_ALIGNMENT_LEFT, -1, 11).x
		draw_string(font, point + Vector2(-width / 2, 4), label, HORIZONTAL_ALIGNMENT_LEFT, -1, 11, Color("#111b26"))


func _marker_at(mouse: Vector2, origin: Vector2, scale_factor: float) -> int:
	var nearest := -1
	var best := 13.0 * 13.0
	for index in enemies.size():
		var distance := mouse.distance_squared_to(origin + _point(index) * scale_factor)
		if distance < best or (index == selected and is_equal_approx(distance, best)):
			nearest = index
			best = distance
	return nearest


func _gui_input(event: InputEvent) -> void:
	if not event is InputEventMouse:
		return
	var scale_factor := _scale()
	if scale_factor <= 0:
		return
	var origin := _origin(scale_factor)
	var world: Vector2 = (event.position - origin) / scale_factor
	if event is InputEventMouseMotion:
		if detailed:
			if event.button_mask & MOUSE_BUTTON_MASK_MIDDLE:
				_pan += event.relative
				queue_redraw()
				accept_event()
				return
			var clamped := world.clamp(MIN_SPAWN, MAX_SPAWN)
			coordinates_changed.emit(world if world == clamped else Vector2.INF)
			if _dragging and event.button_mask & MOUSE_BUTTON_MASK_LEFT:
				_place(world + _drag_offset)
		return
	if not event is InputEventMouseButton:
		return
	if detailed and event.pressed and (event.button_index == MOUSE_BUTTON_WHEEL_UP or event.button_index == MOUSE_BUTTON_WHEEL_DOWN):
		_zoom_at(1.15 if event.button_index == MOUSE_BUTTON_WHEEL_UP else 1.0 / 1.15, event.position)
		accept_event()
		return
	if event.button_index != MOUSE_BUTTON_LEFT:
		return
	if not event.pressed:
		if _dragging:
			drag_finished.emit()
		_dragging = false
		return
	var index := _marker_at(event.position, origin, scale_factor) if detailed else -1
	_drag_offset = Vector2.ZERO
	if index >= 0:
		drag_finished.emit()
		_drag_offset = _point(index) - world
		picked.emit(index)
		_dragging = selected == index
	elif detailed:
		if event.double_click and world == world.clamp(MIN_SPAWN, MAX_SPAWN):
			add_requested.emit(world.snappedf(0.1))
	elif selected >= 0:
		_place(world)
	accept_event()


func _place(world: Vector2) -> void:
	placed.emit(world.clamp(MIN_SPAWN, MAX_SPAWN).snappedf(0.1))
