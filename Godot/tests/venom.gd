extends "res://tests/player.gd"

const BASE := Vector3(20, 700, 10)

func _switch() -> void:
    current_scene.ChooseHero("SpiderMan" if current_scene.HeroName == "Venom" else "Venom")
    await _wait_ticks(2)

func _verify_mount(hero) -> void:
    _verify_tree(hero, 60, 237, 135)
    for state in ["FallZipJump", "LaunchDoubleJump", "FeedCloseStart", "CrawlClaw", "CrawlTentacle"]:
        _check(hero.Motion.ClipFor(state) != null, "Missing Venom state " + state)
    for part in ["UpLeftTent", "UpRightTent", "LowLeftTent", "LowRightTent", "Tongue"]:
        _check(hero.Rig.has_node(part), "Missing animated " + part)
    for cue in ["zip", "whoosh", "tentacle_quick", "tentacle_large", "vn_bigjumpwhoosh",
            "exert_jump", "exert_land", "footstep_l", "wallcrawlstep_r", "landing", "walldebri",
            "vn_jumpland_big", "attach_to_wall_default", "venom_feed_loop", "roar", "exert_feed"]:
        _check(hero.Sounds.HasSamples(cue), "Empty sound group " + cue)
    hero.Sounds.Played.clear()
    hero.Motion.Snap(&"Fidget2")
    hero.Motion.advance(11.0 / 30.0)
    hero.FireSignals()
    _check(hero.Sounds.Count("roar") == 0, "Roar preceded the authored frame")
    hero.Motion.advance(1.0 / 30.0)
    hero.FireSignals()
    _check(hero.Sounds.Count("roar") == 1, "Roar did not fire at frame 12")
    hero.Motion.Snap(&"idle")

func _place(hero, on_wall := false) -> void:
    hero.Respawn()
    hero.position = BASE + Vector3.UP * 0.08
    hero.Facing = Vector3.RIGHT
    await _wait_ticks(14)
    if on_wall:
        hero.position = BASE + Vector3(43.06, 3, 0)
        hero.Wall = Vector3.LEFT
        hero.Facing = Vector3.UP
    hero.Sounds.Stop()
    hero.Sounds.Played.clear()

func _body_axis(rig: Skeleton3D) -> Vector3:
    var head := rig.get_bone_global_pose(rig.find_bone("head")).origin
    var left := rig.get_bone_global_pose(rig.find_bone("l_foot")).origin
    var right := rig.get_bone_global_pose(rig.find_bone("r_foot")).origin
    return (rig.global_basis * (head - (left + right) * 0.5)).normalized()

func _jump_height(hero, button: int, hold: int, on_wall := false) -> float:
    await _place(hero, on_wall)
    _input_button(KEY_W, true)
    _input_button(button, true)
    var peak := 0.0
    var states := {}
    var decal := false
    var launch := false
    for tick in 216:
        if tick == hold:
            _input_button(button, false)
        await _wait_ticks(1)
        states[hero.Motion.Selected] = true
        if on_wall and hero.Motion.Selected in [&"CrawlBigJumpFly", &"BigJumpFlyTransition"]:
            _check(_body_axis(hero.Rig).y > 0.9, "Venom tipped over during " + hero.Motion.Selected)
        peak = maxf(peak, hero.position.y - BASE.y)
        for mark in hero.Web.ActiveMarks:
            decal = decal or mark.mesh == hero.Web.LandModel.mesh
        if button == KEY_C and not on_wall and tick == 2:
            _check(hero.velocity.y > 0 and hero.Motion.Selected == &"SuperJumpLaunch", "Late ground impulse")
        launch = launch or hero.Sounds.Count("walldebri" if on_wall else "vn_bigjumpwhoosh") > 0
    _input_button(button, false)
    _input_button(KEY_W, false)
    _check(hero.is_on_floor(), "Jump failed to land")
    if button == KEY_C:
        _check(decal and launch and states.has(&"BigJmpLandToSlide"), "Missing super jump cues")
        if on_wall:
            _check(states.has(&"SuperWallJumpPreLaunch") and states.has(&"CrawlBigJumpFly")
                and states.has(&"BigJumpFlyTransition") and states.has(&"BigJumpFly"), "Wall launch sequence")
        else:
            _check(states.has(&"SuperJumpLaunch") and states.has(&"BigJumpToFly"), "Ground launch")
    else:
        _check(states.has(&"JumpLaunch") and not decal, "Ordinary jump used super impact")
    return peak

func _tap_check(hero, pad: StaticBody3D, on_wall: bool) -> void:
    await _place(hero, on_wall)
    _input_button(KEY_C, true)
    _input_button(KEY_C, false)
    await _wait_ticks(3)
    if on_wall:
        var out_speed: float = hero.velocity.dot(Vector3.LEFT)
        _check(hero.Wall == Vector3.ZERO and out_speed > 50.0 and hero.velocity.y > 0.0
            and out_speed > 2.0 * hero.velocity.y and absf(hero.velocity.z) < 0.1,
            "Stationary wall super jump should launch outward, got %s" % hero.velocity)
        return
    _check(hero.velocity.y > 0.0, "Dropped super jump tap")
    var web = hero.Web
    var contact := false
    for tick in 180:
        await _wait_ticks(1)
        if hero.Motion.Selected == &"BigJmpLand" and web.Landing.get_node("FX_DEBRIS").emitting:
            contact = true
            break
    _check(contact and absf(web.Landing.global_position.y - BASE.y) < 0.05, "Ground impact on tap")
    _check(web.ActiveMarks.is_empty() == (pad.get_meta("terrain") != "CONCRETE"), "Terrain-specific decal")
    _check(web.Landing.get_node("FX_DEBRIS").amount == 10, "Impact debris count")
    var smoke: CPUParticles3D = web.Landing.get_node("FX_GROUNDSMOKE")
    _check(smoke in web.Delayed, "Missing delayed smoke")
    _check(smoke.emission_points.size() > 0 and is_equal_approx(smoke.emission_points[0].length(), 1.0)
        and is_equal_approx(smoke.initial_velocity_max, 5.0), "Ground smoke distribution")
    await _wait_ticks(11)
    _check(smoke.emitting, "Smoke did not start")

func _wall_directions(hero) -> void:
    var trigger := InputEventJoypadMotion.new()
    trigger.axis = JOY_AXIS_TRIGGER_RIGHT
    for sample in [[KEY_A, Vector3.FORWARD], [KEY_D, Vector3.BACK], [KEY_S, Vector3.DOWN], [KEY_W, Vector3.UP]]:
        await _place(hero, true)
        hero.position.y = BASE.y + 32.0
        _input_button(sample[0], true)
        await _wait_ticks(4)
        trigger.axis_value = 1.0
        hero.Controls.Event(trigger)
        await _wait_ticks(2)
        _input_button(sample[0], false)
        for tick in 40:
            if hero.Wall == Vector3.ZERO:
                break
            await _wait_ticks(1)
        trigger.axis_value = 0.0
        hero.Controls.Event(trigger)
        var along: float = hero.velocity.dot(sample[1])
        var away: float = hero.velocity.dot(Vector3.LEFT)
        _check(hero.Wall == Vector3.ZERO and along > 30.0 and away > 0.0 and along > 2.0 * away,
            "Wall super jump along %s launched at %s" % [sample[1], hero.velocity])
        await _wait_ticks(12)
        _check(_body_axis(hero.Rig).dot(sample[1]) > 0.9, "Wall launch pose lost direction %s" % sample[1])

func _wall_leap(hero, edge: bool) -> void:
    await _place(hero, true)
    if edge:
        hero.position.y = BASE.y + 50.0
    _input_button(KEY_W, true)
    _input_button(KEY_F, not edge)
    await _wait_ticks(5)
    _input_button(KEY_C, true)
    await _wait_ticks(2)
    _input_button(KEY_W, false)
    var start: Vector3 = hero.position
    var away := 0.0
    var rise := 0.0
    var launched := false
    for tick in 180:
        await _wait_ticks(1)
        if hero.Wall == Vector3.ZERO:
            launched = true
        if not launched:
            continue
        away = maxf(away, start.x - hero.position.x)
        rise = maxf(rise, hero.position.y - start.y)
        if hero.Wall != Vector3.ZERO or hero.is_on_floor():
            break
    _input_button(KEY_C, false)
    _input_button(KEY_F, false)
    _check(launched and rise > 18.0 and away < 5.0, "Wall leap drifted %.1f out for %.1f up" % [away, rise])
    if edge:
        _check(hero.is_on_floor() and absf(hero.position.y - BASE.y - 55.0) < 0.1, "Instant leap missed the roof")
    else:
        _check(hero.Wall.x < -0.9 and hero.position.y > start.y + 18.0, "Wall leap failed to reattach above takeoff")

func _zip_check(hero, entry: StringName) -> void:
    await _place(hero, entry == &"CrawlToZip")
    if entry == &"FallZipJump":
        hero.position.y += 13
        await _wait_ticks(3)
    _input_button(KEY_C, true)
    if entry != &"FallZipJump":
        await _wait_ticks(2)
    _input_button(KEY_V, true)
    var reached := false
    var cast := false
    var transition := false
    var clip := "vencrlzipline" if entry == &"CrawlToZip" else "venidlzipline"
    for tick in 90:
        await _wait_ticks(1)
        var playing: StringName = hero.Motion.Playback.get_current_node()
        cast = cast or (playing == entry and hero.Motion.Clips[playing] == clip)
        transition = transition or hero.Motion.Clips[playing] == "venidlzipline2fly"
        if not reached and hero.Web.Extension > 0.9:
            reached = true
            var chain = hero.Rig.get_node("UpRightTent")
            _check(chain.mesh.get_surface_count() == 1, "Missing zip geometry")
            _check(hero.Rig.get_node("UpLeftTent").mesh.get_surface_count() == 0, "The other tentacle is not part of it")
            var vertices: PackedVector3Array = chain.mesh.surface_get_arrays(0)[Mesh.ARRAY_VERTEX]
            var tip := Vector3.ZERO
            for i in range(1, 6):
                tip += vertices[-i]
            _check(chain.to_global(tip / 5.0).distance_to(hero.Anchor) < 0.25 * hero.global_position.distance_to(hero.Anchor), "Zip missed target")
    _input_button(KEY_C, false)
    _input_button(KEY_V, false)
    _check(reached == (entry != &"CrawlToZip") and cast and hero.Web.Extension == 0.0, "Cast or retraction failed for " + entry)
    _check(hero.Sounds.Count("zip") == 1, "Zip sound count for " + entry)
    if entry == &"FallZipJump":
        _check(not hero.WebZip.Grounded and transition and is_equal_approx(hero.WebZip.ReleaseTime, 13.0 / 30.0),
            "Air zip missed Venom's release or flight transition")
    if entry == &"CrawlToZip":
        _check(hero.position.y > BASE.y + 18 and hero.Wall.x < -0.9, "Wall zip lost contact")

func _combo(hero, key: int, family: String, length: int) -> void:
    await _place(hero)
    if family == "Claw":
        hero.position = BASE + Vector3(41.5, 0.01, 0)
        await _wait_ticks(2)
    var seen := {}
    var effect := false
    var asked := 1
    _tap(key)
    for tick in 500:
        await _wait_ticks(1)
        var state: StringName = hero.Motion.Selected
        if String(state).begins_with(family):
            seen[state] = true
            var hits: PackedFloat32Array = hero.Motion.ClipFor(state).get_meta("attack_times", PackedFloat32Array())
            if asked < length and asked == seen.size() and (hits.is_empty() or hero.Motion.Playback.get_current_play_position() >= hits[-1]):
                _tap(key)
                asked += 1
        elif not seen.is_empty():
            break
        if family == "Claw":
            effect = effect or not hero.Web.ActiveMarks.is_empty()
        else:
            effect = effect or hero.Rig.get_node("UpRightTent").Profile.x > 0.2
    for i in length:
        _check(seen.has(StringName(family + str(i + 1))), "Broken combo " + family)
    _check(effect and hero.Assaulting == "", "Effect or recovery failed for " + family)

func _check_attack(hero, from_wall: bool, key: int, expected: StringName) -> void:
    await _place(hero, from_wall)
    if not from_wall:
        hero.position.y += 13.0
    await _wait_ticks(3)
    _input_button(key, true)
    await _wait_ticks(5)
    _input_button(key, false)
    _check(hero.Motion.Selected == expected and hero.Wall == Vector3.ZERO, "Missing attack " + expected)

func _check_rooftops(hero) -> void:
    for i in 2:
        hero.Respawn()
        await _wait_ticks(8)
        var normal := Vector3.LEFT if i == 0 else Vector3(0.232407, 0, 0.972619).normalized()
        hero.position = Vector3(-200.328, 57.552, -31.8) if i == 0 else Vector3(-238.0779, 23.35002, -126.6839)
        hero.Wall = normal
        hero.Facing = Vector3.UP
        hero.Yaw = atan2(normal.x, normal.z)
        _input_button(KEY_W, true)
        var crossed := false
        for tick in 160:
            await physics_frame
            crossed = crossed or hero.Rounding
            if crossed and not hero.Rounding and hero.is_on_floor():
                break
        _input_button(KEY_W, false)
        await _wait_ticks(8)
        var roof := 62.202 if i == 0 else 28.2
        _check(crossed and hero.Wall == Vector3.ZERO and hero.is_on_floor()
            and absf(hero.position.y - roof) < 0.08, "Venom fell off roof %d" % i)

func _run() -> void:
    change_scene_to_file("res://NYC.tscn")
    await scene_changed
    var city = current_scene
    var deadline := Time.get_ticks_msec() + 120000
    while Time.get_ticks_msec() < deadline and city.LoadError.is_empty():
        await process_frame
        if city.Loaded and city.has_node("SpiderMan") and city.get_node("SpiderMan").visible:
            break
    await _switch()
    var hero = city.get_node_or_null("Venom")
    if not hero:
        push_error("Could not switch to Venom. " + city.LoadError)
        quit(1)
        return
    _verify_mount(hero)
    var pad := _box(BASE - Vector3.UP * 0.5, Vector3(220, 1, 220))
    pad.set_meta("terrain", "CONCRETE")
    _box(BASE + Vector3(58.5, 25, 0), Vector3(30, 60, 30))
    await _place(hero)
    _input_button(KEY_W, true)
    await _wait_ticks(50)
    for model in [hero.Web.ClawModel, hero.Web.LandModel]:
        var parts := range(model.mesh.get_surface_count()).map(func(i): return model.mesh.surface_get_name(i))
        _check(parts.size() == 3 and "1cap" in parts and "bounding_box" in parts and "2stomp_bottom" in parts, "Parts of a hole")
        for part in 3:
            var way: int = model.mesh.surface_get_material(part).render_priority
            _check(way == {"1cap": -6, "bounding_box": -5, "2stomp_bottom": -4}[parts[part]], "Order of a hole's parts")
    var before: float = hero.Motion.Playback.get_current_play_position()
    await _wait_ticks(6)
    var after: float = hero.Motion.Playback.get_current_play_position()
    _check(absf(fposmod(after - before, hero.Motion.Duration("RUN")) - 0.1) < 0.005, "Run stride timing")
    _input_button(KEY_W, false)
    pad.set_meta("terrain", "WOOD")
    await _tap_check(hero, pad, false)
    pad.set_meta("terrain", "CONCRETE")
    await _tap_check(hero, pad, false)
    await _tap_check(hero, pad, true)
    var normal := await _jump_height(hero, KEY_SPACE, 120)
    var short := await _jump_height(hero, KEY_C, 5)
    var full := await _jump_height(hero, KEY_C, 200)
    _check(normal > 0.0 and short > normal and full > short, "Super jump hold time")
    await _jump_height(hero, KEY_C, 200, true)
    await _wall_directions(hero)
    await _wall_leap(hero, false)
    await _wall_leap(hero, true)
    for entry in [&"ZipJumpPull", &"FallZipJump", &"CrawlToZip"]:
        await _zip_check(hero, entry)
    await _place(hero, true)
    _input_button(KEY_W, true)
    await _wait_ticks(32)
    _check(hero.position.y > BASE.y + 7 and not hero.Web.ActiveMarks.is_empty(), "Crawl effects")
    _check(hero.Web.Puffs.size() == 7 and hero.Web.Puffs[0].get_child_count() == 2, "Wall effect layers")
    _check(hero.Web.NextPuff >= 2 and hero.Web.NextPuff % 2 == 0, "Lost simultaneous hand debris")
    _check(hero.Web.Landing.get_child_count() == 4, "Landing effect layers")
    for mark in hero.Web.ActiveMarks:
        _check(mark.mesh == hero.Web.ClawModel.mesh and mark.global_basis.y.normalized().x < -0.99
            and mark.global_basis.z.y > 0.6,
            "Wall scratch orientation")
    _input_button(KEY_W, false)
    await _check_rooftops(hero)
    await _check_attack(hero, false, KEY_Q, &"JPunch")
    await _check_attack(hero, false, KEY_E, &"JTentacle")
    await _check_attack(hero, true, KEY_Q, &"CrawlClaw")
    await _check_attack(hero, true, KEY_E, &"CrawlTentacle")
    await _combo(hero, KEY_Q, "Claw", 3)
    await _combo(hero, KEY_E, "Tentacle", 5)
    var last: Vector3 = hero.position
    _check(city.ChooseHero("SpiderMan"), "Could not choose SpiderMan")
    await _wait_ticks(2)
    var spider = city.get_node_or_null("SpiderMan")
    _check(spider != null and not city.has_node("Venom") and spider.position.distance_to(last) < 0.2
        and spider.Camera.current, "Failed to switch back in place")
    print("Venom failures = ", failures)
    quit(1 if failures else 0)
