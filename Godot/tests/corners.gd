extends "res://tests/player.gd"

const BASE := Vector3(0, 700, 0)

func _face(a: Vector3, b: Vector3) -> StaticBody3D:
    var shape := ConcavePolygonShape3D.new()
    shape.backface_collision = true
    var h := Vector3.UP * 30.0
    shape.set_faces(PackedVector3Array([a - h, b - h, b + h, a - h, b + h, a + h]))
    var node := StaticBody3D.new()
    var collider := CollisionShape3D.new()
    collider.shape = shape
    node.add_child(collider)
    root.add_child(node)
    node.position = BASE
    return node

func _place(hero, surface: Vector3, normal: Vector3) -> void:
    hero._respawn()
    await _wait_ticks(2)
    hero.position = surface + normal * (hero.get_node("Collider").shape.radius + 0.005)
    hero.velocity = Vector3.ZERO
    hero.yaw = Vector3.BACK.signed_angle_to(normal, Vector3.UP)
    hero.wall = normal
    hero.facing = Vector3.UP
    hero.reset_physics_interpolation()

func _turn(hero, expected: Vector3, side: int, rise: int, state: String, info: String) -> void:
    var key := KEY_D if side == 1 else KEY_A
    _input_button(key, true)
    if rise != 0:
        _input_button(KEY_W if rise == 1 else KEY_S, true)
    var frames := 0
    var start_y := 0.0
    for tick in 170:
        await physics_frame
        if hero.vault.has("turn"):
            if frames == 0:
                start_y = hero.position.y
                _check(hero.motion.selected == state, "Wrong clip for " + info)
            frames += 1
        elif frames > 0 or hero.wall == Vector3.ZERO:
            break
    var end: Vector3 = hero.position
    await _wait_ticks(6)
    _input_button(key, false)
    if rise != 0:
        _input_button(KEY_W if rise == 1 else KEY_S, false)
    var onward := Vector3.UP.cross(expected) * side
    _check(frames > 10 and hero.vault.is_empty() and hero.wall.dot(expected) > 0.99, "Lost wall " + info)
    _check((hero.position - end).dot(onward) > 0.1, "Lost lateral movement " + info)
    _check(Vector3.BACK.rotated(Vector3.UP, hero.yaw).dot(expected) > 0.99, "Camera " + info)
    if rise != 0:
        _check((end.y - start_y) * rise > 0.1, "Lost vertical movement " + info)
    await _wait_ticks(6)
    _check(hero.wall.dot(expected) > 0.99, "Lost contact on release " + info)

func _climb(hero, outside: bool, side: int, rise: int, angle: float) -> void:
    var expected := Vector3.BACK.rotated(Vector3.UP, deg_to_rad(angle) * side * (1.0 if outside else -1.0))
    var onward := Vector3.UP.cross(expected) * side
    var parts := [_face(Vector3.LEFT * side * 20, Vector3.ZERO), _face(Vector3.ZERO, onward * 20)]
    await _place(hero, BASE + Vector3.LEFT * side * 6, Vector3.BACK)
    var state := "Crawl_Ext_Trans" if outside else "Crawl_Int_Trans"
    if angle == 45:
        state += "_135"
    if rise != 0:
        state += "_R" if side * rise > 0 else "_L"
    await _turn(hero, expected, side, rise, state, "%s %s side=%d" % [hero.name, state, side])
    for part in parts:
        part.queue_free()

func _open_edge(hero, kind: String) -> void:
    var parts := [_face(Vector3.LEFT * 20, Vector3.ZERO)]
    if kind == "gap":
        parts.append(_face(Vector3.RIGHT, Vector3.RIGHT + Vector3.BACK * 20))
    elif kind == "blocked":
        parts.append(_face(Vector3.ZERO, Vector3.FORWARD * 20))
        parts.append(_box(BASE + Vector3(1, 0, -3.2), Vector3(2, 20, 6)))
    await _place(hero, BASE + Vector3.LEFT * 3, Vector3.BACK)
    _input_button(KEY_D, true)
    await _wait_ticks(75)
    _input_button(KEY_D, false)
    _check(hero.wall.dot(Vector3.BACK) > 0.99 and hero.vault.is_empty()
        and hero.position.x <= 0.0 and hero.position.x > -0.5,
        "%s lost contact at %s edge" % [hero.name, kind])
    _input_button(KEY_W, true)
    var start: float = hero.position.y
    await _wait_ticks(14)
    _input_button(KEY_W, false)
    _check(hero.position.y > start + 0.5 and hero.wall.dot(Vector3.BACK) > 0.99,
        "%s could not climb after stopping at an open edge" % hero.name)
    for part in parts:
        part.queue_free()

func _circuit(hero) -> void:
    var tower := _box(BASE + Vector3(-5, 0, -5), Vector3(10, 60, 10))
    await _place(hero, BASE + Vector3.LEFT * 0.5, Vector3.BACK)
    hero._wall_step(Vector2(0.06, -0.99), false, 1.0 / 60.0)
    _check(hero.vault.is_empty(), "%s turned while aiming up" % hero.name)
    _input_button(KEY_D, true)
    var count := 0
    var turning := false
    for tick in 650:
        await physics_frame
        if hero.wall == Vector3.ZERO:
            break
        if hero.vault.has("turn"):
            if not turning:
                count += 1
                if count == 4:
                    _input_button(KEY_D, false)
            turning = true
        elif count == 4:
            break
        else:
            turning = false
    _input_button(KEY_D, false)
    await _wait_ticks(5)
    _check(count == 4 and hero.wall.dot(Vector3.BACK) > 0.99 and hero.vault.is_empty()
        and hero.motion.selected == &"Crawl_Crouch", "%s did not finish the four-corner circuit" % hero.name)
    tower.queue_free()

func _run() -> void:
    change_scene_to_file("res://NYC.tscn")
    await scene_changed
    var city = current_scene
    while city.LoadError.is_empty() and not (city.Loaded and city.has_node("SpiderMan") and city.get_node("SpiderMan").visible):
        await process_frame
    if not city.LoadError.is_empty():
        push_error(city.LoadError)
        quit(1)
        return
    for who in ["SpiderMan", "Venom"]:
        if who == "Venom":
            _input_button(KEY_F2, true)
            await _wait_ticks(3)
            _input_button(KEY_F2, false)
        var hero = city.get_node(who)
        for outside in [true, false]:
            for side in [1, -1]:
                for rise in [0, 1, -1]:
                    for angle in [45, 90]:
                        await _climb(hero, outside, side, rise, angle)
        await _circuit(hero)
        for kind in ["open", "gap", "blocked"]:
            await _open_edge(hero, kind)
        await _place(hero, Vector3(-200, 46, -31.8), Vector3.LEFT)
        await _turn(hero, Vector3.BACK, 1, 0, "Crawl_Ext_Trans", who + " NYC outward")
        await _turn(hero, Vector3.LEFT, -1, 0, "Crawl_Ext_Trans", who + " NYC return")
    print("Corner crawl failures = ", failures)
    quit(1 if failures else 0)
