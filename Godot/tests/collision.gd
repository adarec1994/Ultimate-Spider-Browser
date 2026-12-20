extends "res://tests/player.gd"

const BASE := Vector3(0, 600, 0)

func _probe(hero, model: String, center: Vector3, reach: Vector3) -> void:
    var hit: Dictionary = hero._ray(center + reach, center - reach)
    var name := ""
    if not hit.is_empty():
        name = hit.collider.get_child(0).shape.resource_name
    _check(name == model, "Expected %s at %s, hit %s" % [model, center, name])

func _props(hero) -> void:
    _probe(hero, "BILLBOARDA", Vector3(-211.65, 10.1, 1156.597), Vector3.RIGHT * 0.4)
    _probe(hero, "FIREESCA", Vector3(91.5, 16.73, -635.06), Vector3.UP * 2)
    _probe(hero, "BENCHB", Vector3(62.19, 0.5, -602.8), Vector3.UP)
    _probe(hero, "FENCEB", Vector3(-24.07, 2.02, -422.08), Vector3.BACK)
    _probe(hero, "HYDRANTA", Vector3(38.42, 0.7, -615.25), Vector3.BACK)
    _probe(hero, "MAILBOXA", Vector3(61.85, 0.95, -589.88), Vector3.RIGHT)
    _probe(hero, "DUMPSTERB", Vector3(27.36, 1.7, -629.01), Vector3.BACK * 2)
    _probe(hero, "TREEB", Vector3(308.58, 7.52, -805.95), Vector3.BACK * 2)
    _probe(hero, "RFVENTB", Vector3(-12.86, 81.31, -598.31), Vector3.UP * 2)
    _probe(hero, "CANOPYD", Vector3(35.6, 3.12, -576.08), Vector3.UP * 2)

func _move(hero, start: Vector3, dir: Vector3, ticks: int) -> int:
    hero._respawn()
    await _wait_ticks(2)
    hero.global_position = start + Vector3.UP * 0.03
    hero.velocity = Vector3.ZERO
    hero.facing = dir
    hero.yaw = Vector3.FORWARD.signed_angle_to(dir, Vector3.UP)
    hero.reset_physics_interpolation()
    await _wait_ticks(6)
    _input_button(KEY_W, true)
    var airborne := 0
    for i in ticks:
        await physics_frame
        if not hero.is_on_floor():
            airborne += 1
    _input_button(KEY_W, false)
    return airborne

func _cross(hero, start: Vector3, dir: Vector3, ticks: int, rise: float) -> void:
    var airborne := await _move(hero, start, dir, ticks)
    _check(airborne == 0 and absf(hero.position.y - start.y - rise) < 0.02,
        "%s step from %s ended at %s with %d frames airborne" % [hero.name, start, hero.position, airborne])

func _steps(hero) -> void:
    var floor_part := _box(BASE + Vector3.DOWN, Vector3(30, 2, 30))
    var curb := _box(BASE + Vector3(0, -0.8, -5), Vector3(30, 2, 10))
    var speed: float = hero._run_speed
    for angle in [0, 45, 70]:
        var dir := Vector3.FORWARD.rotated(Vector3.UP, deg_to_rad(angle))
        for rate in [speed, 2.0]:
            hero._run_speed = rate
            await _cross(hero, BASE - dir / absf(dir.z), dir, int(120 / rate / absf(dir.z)) + 13, 0.2)
    hero._run_speed = speed
    var roof: float = hero.get_node("Collider").shape.height + 0.6
    var ceiling := _box(BASE + Vector3(0, roof, -1), Vector3(25, 1, 6))
    await _move(hero, BASE + Vector3.BACK * 1.4, Vector3.FORWARD, 40)
    _check(hero.position.z > 0 and hero.position.y < BASE.y + 0.03, "%s stepped through ceiling" % hero.name)
    ceiling.queue_free()
    curb.queue_free()
    var high := _box(BASE + Vector3(0, -0.48, -5), Vector3(30, 2, 10))
    await _move(hero, BASE + Vector3.BACK * 1.4, Vector3.FORWARD, 40)
    _check(hero.position.z > 0 and hero.position.y < BASE.y + 0.03, "%s scaled a high barrier" % hero.name)
    high.queue_free()
    var stairs := []
    for i in 5:
        stairs.append(_box(BASE + Vector3(0, 0.2 * (i+1) - 1, -0.33 * i - 5), Vector3(30, 2, 10)))
    await _cross(hero, BASE + Vector3.BACK * 1.4, Vector3.FORWARD, 55, 1.0)
    for stair in stairs:
        stair.queue_free()
    floor_part.queue_free()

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
    _props(city.get_node("SpiderMan"))
    for who in ["SpiderMan", "Venom"]:
        if who == "Venom":
            _input_button(KEY_F2, true)
            await _wait_ticks(3)
            _input_button(KEY_F2, false)
        var hero = city.get_node(who)
        await _steps(hero)
        await _cross(hero, Vector3(-32, 0, -625), Vector3.RIGHT, 27, 0.2)
        await _cross(hero, Vector3(41, 0, -635), Vector3.LEFT, 27, 0.2)
        for pos in [Vector3(38.42, 0.2, -617.5), Vector3(61.85, 0.2, -592.25), Vector3(38.42, 0.2, -641.1)]:
            await _move(hero, pos, Vector3.BACK, 34)
            var dz: float = hero.position.z - pos.z
            _check(dz > 0.8 and dz < 2.0, "%s failed street obstacle at %s" % [hero.name, pos])
        await _move(hero, Vector3(-26.2, 0.2, -422.08), Vector3.RIGHT, 34)
        _check(hero.position.x > -25.2 and hero.position.x < -24.2, "%s missed chain link at %s" % [hero.name, hero.position])
    print("Collision failures = ", failures)
    quit(1 if failures else 0)
