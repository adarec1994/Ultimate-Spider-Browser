extends "res://tests/story_base.gd"

var map

func _hold(code: Key, down: bool) -> void:
    var press := InputEventKey.new()
    press.physical_keycode = code
    press.pressed = down
    Input.parse_input_event(press)
    Input.flush_buffered_events()

func _tap(code: Key) -> void:
    _hold(code, true)
    await physics_frame
    _hold(code, false)
    await physics_frame

func _at(x: float, y: float) -> Vector2:
    var size: Vector2 = map.size
    var zoom := minf(size.x / 640.0, size.y / 480.0)
    return (size - Vector2(640, 480) * zoom) * 0.5 + Vector2(x, y) * zoom

func _mouse(to: Vector2) -> void:
    var move := InputEventMouseMotion.new()
    move.position = to
    move.global_position = to
    root.push_input(move)
    await physics_frame

func _press(at: Vector2, down: bool) -> void:
    var press := InputEventMouseButton.new()
    press.position = at
    press.global_position = at
    press.button_index = MOUSE_BUTTON_LEFT
    press.pressed = down
    root.push_input(press)
    await physics_frame

func _click(x: float, y: float) -> void:
    await _mouse(_at(x, y))
    await _press(_at(x, y), true)
    await _press(_at(x, y), false)

func _list() -> Array:
    return Array(map.Legend())

func _arrives() -> bool:
    return await _until(func(): return map.Arrived, 3)

func _play() -> void:
    story.Answer = 0
    root.disable_3d = true
    story.Only = "-"
    for k in 40:
        await _step(5)
        if story.has_node("Film"):
            _key(KEY_ENTER)
    if story.MissionName != "":
        story.Abort()
        await _until(func(): return story.MissionName == "", 20)
    await _step(120)
    _check(story.Shortcut("start progression before V01_FEEDING_TIME"), "the city between two chapters")
    await _step(400)
    hero = city.Hero
    map = city.Map
    var camera = root.get_camera_3d()
    var from: Vector3 = hero.global_position

    print("Up")
    await _tap(KEY_M)
    _check(map.Up and paused, "M opens it, and the world stands still")
    _check(not city.Hud.is_visible_in_tree(), "the gauges are put away")
    _check(await _arrives() and absf(map.Eye.y - 500.0) < 0.01, "to five hundred metres: %.1f" % map.Eye.y)
    _check(Vector2(map.Eye.x - camera.global_position.x, map.Eye.z - camera.global_position.z).length() < 0.1, "straight up")
    var marks := Array(map.Marks())
    _check(marks.any(func(m): return m.begins_with("mission_start")), "the next chapter is marked")
    _check(marks.filter(func(m): return m.begins_with("race_start")).size() >= 3, "and the races")
    _check(_list().size() == 6, "six lines in the list: %s" % [_list()])

    print("About")
    for level in [2, 3, 4, 4]:
        await _tap(KEY_F)
        await _arrives()
        _check(map.Level == level and absf(map.Eye.y - 500.0 * level) < 0.01, "F takes it up to %d m" % map.Eye.y)
    for level in [3, 2, 1, 1]:
        await _tap(KEY_SPACE)
        await _arrives()
        _check(map.Level == level, "SPACE takes it down to %d m" % map.Eye.y)
    var right: Vector3 = root.get_camera_3d().global_basis.x
    var was: Vector3 = map.Eye
    _hold(KEY_D, true)
    await _step(20)
    _hold(KEY_D, false)
    var moved: Vector3 = map.Eye - was
    _check(absf(moved.dot(right) - 100.0) <= 5.01 and absf(moved.y) < 0.01, "D moves it five metres a frame: %.1f" % moved.dot(right))
    was = map.Eye
    _hold(KEY_W, true)
    await _step(20)
    _hold(KEY_W, false)
    moved = map.Eye - was
    _check(moved.dot(root.get_camera_3d().global_basis.y) > 90.0 and absf(moved.dot(right)) < 0.1, "W moves it up the screen")
    _hold(KEY_A, true)
    _hold(KEY_S, true)
    await _step(600)
    _hold(KEY_A, false)
    _hold(KEY_S, false)
    _check(map.Eye.x >= -1300.0 and map.Eye.x <= 600.0 and absf(map.Eye.z) <= 1600.0, "but not beyond the coast: %s" % map.Eye)

    print("Mouse")
    await _click(576, 63)
    await _arrives()
    _check(map.Level == 2, "the arrow up")
    await _click(576, 277)
    await _arrives()
    _check(map.Level == 1, "the arrow down")
    was = map.Eye
    await _mouse(_at(200, 200))
    await _press(_at(200, 200), true)
    await _mouse(_at(150, 200))
    await _press(_at(150, 200), false)
    await _step(2)
    moved = map.Eye - was
    _check(absf(moved.dot(right) - 50.0) < 0.5, "pulls it along: %.1f" % moved.dot(right))
    await _click(276, 430)
    _check(map.Listing, "LEGEND opens the list")

    print("List")
    await _tap(KEY_S)
    await _tap(KEY_SPACE)
    _check(not _list().any(func(l): return l.begins_with("-")), "he himself is always there")
    await _step(2)
    await _tap(KEY_S)
    await _tap(KEY_SPACE)
    _check(_list().filter(func(l): return l.begins_with("-")).size() == 1, "one kind less: %s" % [_list()])
    await _click(120, 52)
    _check(_list().filter(func(l): return l.begins_with("-")).size() == 5, "ALL ICONS takes them all: %s" % [_list()])
    await _tap(KEY_SPACE)
    _check(not _list().any(func(l): return l.begins_with("-")), "and brings them all back")
    await _tap(KEY_Q)
    _check(not map.Listing, "Q closes the list")

    print("Down")
    await _tap(KEY_ESCAPE)
    _check(map.Up and paused, "there is no pause menu over it")
    await _click(345, 430)
    _check(await _until(func(): return not map.Up, 6), "RESUME takes him back")
    _check(not paused and root.get_camera_3d() == camera and city.Hud.is_visible_in_tree(), "to where he was")
    _check(hero.global_position.distance_to(from) < 0.5, "and he has not moved")
    await _tap(KEY_M)
    await _step(5)
    await _tap(KEY_M)
    _check(await _until(func(): return not map.Up, 6) and not paused, "it can be closed on the way up")
    await _tap(KEY_M)
    await _tap(KEY_E)
    _check(await _until(func(): return not map.Up, 6) and not paused, "E closes it as well")
