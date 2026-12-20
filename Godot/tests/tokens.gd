extends SceneTree

var hero
var activity
var failures := 0
var visited := {}
var gates := 0

func _initialize() -> void:
    if not "--fresh-tokens" in OS.get_cmdline_user_args():
        push_error("Use --fresh-tokens to isolate the progress test.")
        quit(1)
        return
    _run.call_deferred()

func _check(ok: bool, message: String) -> void:
    if not ok:
        failures += 1
        if failures <= 12:
            push_error(message)

func _step(frames: int) -> void:
    for i in frames:
        await physics_frame

func _key(code: Key) -> void:
    var event := InputEventKey.new()
    event.physical_keycode = code
    event.keycode = code
    event.pressed = true
    root.push_input(event)
    event.pressed = false
    root.push_input(event)

func _site(id: int) -> Node3D:
    return activity.get_node("Site_%d" % id)

func _complete(id: int) -> void:
    hero.position = _site(id).position - Vector3.UP * 0.81
    await _step(2)
    _key(KEY_Q)
    _check(activity.Racing and hero.race_locked, "Race prompt %d" % id)
    if not activity.Racing:
        return
    await _step(124)
    if id == 280:
        var flight: AnimationPlayer = activity.get_node("Storm/AnimationPlayer")
        _check(flight.current_animation.to_lower().contains("js_flyfd"), "Storm flight clip")
        var rival: Node3D = activity.get_node("Storm")
        var start := rival.position
        await _step(2)
        var speed := rival.position.distance_to(start) * 30.0
        print("Rival speed ",speed)
        _check(absf(speed - [19, 22, 27, 32, 38][activity.StormWins]) < 0.04, "Stage speed")
    if visited.is_empty():
        var clock: float = activity.RaceTime
        _key(KEY_ESCAPE)
        await _step(8)
        _check(paused and activity.RaceTime == clock, "Race clock advanced in pause")
        _key(KEY_ESCAPE)
        _key(KEY_R)
        await _step(3)
        _check(hero.race_locked and activity.RaceTime == 0.0, "Retry countdown")
        await _step(124)
    while activity.Racing and not activity.Finished:
        var n: int = activity.GateIndex
        var gate: Node3D = activity.get_node("Gate_%d" % n)
        var kind: int = activity.CurrentGate
        hero.position = gate.position - Vector3.UP * 0.81
        match kind:
            2, 4:
                await _step(2)
                _check(activity.GateIndex == n, "Entered without a wall move")
                if kind == 2:
                    hero.get_parent().RaceWallJump(gate.position)
                else:
                    hero.wall = Vector3.RIGHT
            6:
                hero.position += gate.basis.z
                await _step(2)
                _check(activity.GateIndex == n, "Hoop credited without crossing")
                hero.position -= gate.basis.z * 2.0
        await _step(2)
        hero.wall = Vector3.ZERO
        if activity.GateIndex == n:
            _check(false, "Blocked at site %d gate %d type %d" % [id, n, kind])
            _key(KEY_BACKSPACE)
            return
        if id != 280:
            gates += 1
    _check(activity.Finished and activity.Grade > 0, "Race result %d" % id)
    _key(KEY_E)
    await _step(2)
    _check(not activity.Racing and not hero.race_locked, "Race exit %d" % id)

func _run() -> void:
    change_scene_to_file("res://NYC.tscn")
    await scene_changed
    var city = current_scene
    var deadline := Time.get_ticks_msec() + 120000
    while Time.get_ticks_msec() < deadline and city.LoadError.is_empty():
        await process_frame
        if city.Loaded and city.has_node("SpiderMan") and city.get_node("SpiderMan").visible:
            hero = city.get_node("SpiderMan")
            break
    if not hero:
        push_error("Failed to load NYC. " + city.LoadError)
        quit(1)
        return
    activity = city.get_node("Tokens/Mounted/Activity")
    _check(activity.RaceCount == 55 and activity.Challenges == 5, "Missing course definitions")
    for sound in ["Pickup", "Waypoint", "Countdown"]:
        _check(activity.get_node(sound).stream != null, "Missing " + sound)
    await _step(12)
    hero.position = Vector3(-400, city.WaterLevel - 0.4, 100)
    await _step(3)
    _check(hero.position.distance_to(hero.spawn) < 1.0, "Ocean rescue")
    for id in [187, 244, 245, 207, 189]:
        hero.position = _site(id).position - Vector3.UP * 0.81
        hero.velocity = Vector3.ZERO
        await _step(50)
        _check(hero.is_on_floor() and hero.position.distance_to(_site(id).position) < 3, "Floor %d" % id)
    hero.set_physics_process(false)
    _check(activity.Collected == 5, "Ground pickups")
    for id in 281:
        if id < 100 or (id >= 174 and id < 264):
            hero.position = _site(id).position - Vector3.UP * 0.81
            await _step(2)
            _check(not _site(id).visible, "Pickup %d" % id)
        elif id >= 264 and id < 280:
            _check(not _site(id).visible, "Combat token active")
    _check(activity.Collected == 190, "Pickup totals")
    for stage in 5:
        _check(_site(280).visible, "Storm unavailable at stage %d" % stage)
        if not _site(280).visible:
            break
        await _complete(280)
        _check(activity.StormWins == stage + 1 and hero.swing.speed_level == mini(3, stage + 1), "Storm upgrade")
        if stage == 4:
            break
        var tier_count := 0
        for id in range(100, 155):
            if visited.has(id) or not _site(id).visible:
                continue
            await _complete(id)
            visited[id] = true
            tier_count += 1
            _check(_site(280).visible == (tier_count >= 5), "Storm medal threshold")
        _check(tier_count == [13, 13, 14, 15][stage], "Difficulty unlock %d" % stage)
    _check(activity.Medals == 55 and gates == 701 and not _site(280).visible, "Progression")
    await _complete(140)
    _check(activity.Medals == 55, "Replaying counted twice")
    print("Tokens ", activity.Collected, " medals ", activity.Medals, " Storm ", activity.StormWins, " failures ", failures)
    quit(1 if failures else 0)
