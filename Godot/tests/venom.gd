extends "res://tests/player.gd"

const BASE := Vector3(20, 700, 10)

func _switch() -> void:
    _input_button(KEY_F2, true)
    await _wait_ticks(2)
    _input_button(KEY_F2, false)

func _verify_mount(hero) -> void:
    _verify_tree(hero, 60, 237, 135)
    for state in ["FallZipJump", "LaunchDoubleJump", "FeedCloseStart", "CrawlClaw", "CrawlTentacle"]:
        _check(hero.motion.clip_for(state) != null, "Missing Venom state " + state)
    for part in ["UpLeftTent", "UpRightTent", "LowLeftTent", "LowRightTent", "Tongue"]:
        _check(hero.rig.has_node(part), "Missing animated " + part)
    for cue in ["zip", "whoosh", "tentacle_quick", "tentacle_large", "vn_bigjumpwhoosh",
            "exert_jump", "exert_land", "footstep_l", "wallcrawlstep_r", "landing", "walldebri",
            "vn_jumpland_big", "attach_to_wall_default", "venom_feed_loop", "roar", "exert_feed"]:
        var player = hero.foley.get_node_or_null(cue)
        _check(player != null and player.stream.streams_count > 0 and
            player.stream.get_stream(0).get_length() > 0.0, "Empty sound group " + cue)
    var roar = hero.foley.get_node_or_null("roar")
    if roar:
        hero.motion.snap(&"Fidget2")
        hero.motion.advance(11.0 / 30.0)
        hero.web._events(hero)
        _check(not roar.playing, "Roar preceded the authored frame")
        hero.motion.advance(1.0 / 30.0)
        hero.web._events(hero)
        _check(roar.playing, "Roar did not fire at frame 12")
        hero.motion.snap(&"idle")
    print("Venom sound groups = ", hero.foley.get_child_count())

func _place(hero, on_wall := false) -> void:
    hero._respawn()
    hero.position = BASE + Vector3.UP * 0.08
    hero.facing = Vector3.RIGHT
    await _wait_ticks(14)
    if on_wall:
        hero.position = BASE + Vector3(43.06, 3, 0)
        hero.wall = Vector3.LEFT
        hero.facing = Vector3.UP
    for sound in hero.foley.get_children():
        sound.stop()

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
        states[hero.motion.selected] = true
        peak = maxf(peak, hero.position.y - BASE.y)
        for mark in hero.web._active_marks:
            decal = decal or mark.mesh == hero.web._land_model.mesh
        if button == KEY_C and not on_wall and tick == 2:
            _check(hero.velocity.y > 0 and hero.motion.selected == &"SuperJumpLaunch", "Late ground impulse")
        launch = launch or hero.foley.get_node("vn_bigjumpwhoosh").playing
    _input_button(button, false)
    _input_button(KEY_W, false)
    _check(hero.is_on_floor(), "Jump failed to land")
    if button == KEY_C:
        _check(decal and launch and states.has(&"BigJmpLandToSlide"), "Missing super jump cues")
        if on_wall:
            _check(states.has(&"SuperWallJumpPreLaunch") and states.has(&"CrawlBigJumpFly"), "Wall launch")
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
        _check(hero.velocity.x < -1.0 and hero.wall == Vector3.ZERO, "Late stationary wall impulse")
        return
    _check(hero.velocity.y > 0.0, "Dropped super jump tap")
    var web = hero.web
    var contact := false
    for tick in 180:
        await _wait_ticks(1)
        if hero.motion.selected == &"BigJmpLand" and web._landing.get_node("FX_DEBRIS").emitting:
            contact = true
            break
    _check(contact and absf(web._landing.global_position.y - BASE.y) < 0.05, "Ground impact on tap")
    _check(web._active_marks.is_empty() == (pad.get_meta("terrain") != "CONCRETE"), "Terrain-specific decal")
    _check(web._landing.get_node("FX_DEBRIS").amount == 10, "Impact debris count")
    var smoke: CPUParticles3D = web._landing.get_node("FX_GROUNDSMOKE")
    _check(smoke in web._delayed, "Missing delayed smoke")
    _check(smoke.emission_points.size() > 0 and is_equal_approx(smoke.emission_points[0].length(), 1.0)
        and is_equal_approx(smoke.initial_velocity_max, 5.0), "Ground smoke distribution")
    await _wait_ticks(11)
    _check(smoke.emitting, "Smoke did not start")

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
    for tick in 90:
        await _wait_ticks(1)
        cast = cast or hero.motion.selected == entry
        if not reached and hero.web._extension == 1.0:
            reached = true
            for chain in hero.web._chains:
                _check(chain.mesh.get_surface_count() == 1, "Missing zip geometry")
                var vertices: PackedVector3Array = chain.mesh.surface_get_arrays(0)[Mesh.ARRAY_VERTEX]
                var tip := Vector3.ZERO
                for i in range(1, 9):
                    tip += vertices[-i]
                _check(chain.to_global(tip / 8.0).distance_to(hero.anchor) < 0.05, "Zip missed target")
    _input_button(KEY_C, false)
    _input_button(KEY_V, false)
    _check(reached and cast and hero.web._extension == 0.0, "Cast or retraction failed for " + entry)
    if entry == &"CrawlToZip":
        _check(hero.position.y > BASE.y + 18 and hero.wall.x < -0.9, "Wall zip lost contact")

func _combo(hero, key: int, family: String, length: int) -> void:
    await _place(hero)
    if family == "Claw":
        hero.position = BASE + Vector3(41.5, 0.01, 0)
        await _wait_ticks(2)
    var seen := {}
    var effect := false
    for tick in 150:
        if tick in [0, 7, 21, 39, 59] and seen.size() < length:
            _input_button(key, false)
            _input_button(key, true)
        await _wait_ticks(1)
        if String(hero.motion.selected).begins_with(family):
            seen[hero.motion.selected] = true
        if family == "Claw":
            effect = effect or not hero.web._active_marks.is_empty()
        else:
            effect = effect or hero.rig.get_node("UpRightTent").Profile.x > 0.2
    _input_button(key, false)
    for i in length:
        _check(seen.has(StringName(family + str(i + 1))), "Broken combo " + family)
    _check(effect and hero.melee.state == &"", "Effect or recovery failed for " + family)

func _check_attack(hero, from_wall: bool, key: int, expected: StringName) -> void:
    await _place(hero, from_wall)
    if not from_wall:
        hero.position.y += 13.0
    await _wait_ticks(3)
    _input_button(key, true)
    await _wait_ticks(5)
    _input_button(key, false)
    _check(hero.motion.selected == expected and hero.wall == Vector3.ZERO, "Missing attack " + expected)

func _check_rooftops(hero) -> void:
    for i in 2:
        hero._respawn()
        await _wait_ticks(8)
        var normal := Vector3.LEFT if i == 0 else Vector3(0.232407, 0, 0.972619).normalized()
        hero.position = Vector3(-200.328, 57.552, -31.8) if i == 0 else Vector3(-238.0779, 23.35002, -126.6839)
        hero.wall = normal
        hero.facing = Vector3.UP
        hero.yaw = atan2(normal.x, normal.z)
        _input_button(KEY_W, true)
        var expected := &"Crawl_Ext_Trans_Hop_Fence_To_Floor" if i == 0 else &"Crawl_Ext_Trans_To_Floor"
        var crossed := false
        for tick in 110:
            await physics_frame
            if hero.vault.get("state") == expected:
                crossed = true
                _check(hero.vault.corner.y >= hero.vault.grip.y, "Vault clips the parapet")
            if crossed and hero.vault.is_empty() and hero.is_on_floor():
                break
        _input_button(KEY_W, false)
        await _wait_ticks(8)
        var roof := 62.202 if i == 0 else 28.0
        _check(crossed and hero.wall == Vector3.ZERO and hero.is_on_floor()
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
    _box(BASE + Vector3(44, 25, 0), Vector3(1, 60, 30))
    await _place(hero)
    _input_button(KEY_W, true)
    await _wait_ticks(50)
    for model in [hero.web._claw_model, hero.web._land_model]:
        _check(model.mesh.get_surface_count() == 1 and model.mesh.surface_get_name(0) == "2stomp_bottom",
            "Visible stencil geometry")
    var before: float = hero.motion.playback.get_current_play_position()
    await _wait_ticks(6)
    var after: float = hero.motion.playback.get_current_play_position()
    _check(absf(fposmod(after - before, hero.motion.duration("RUN")) - 0.1) < 0.005, "Run stride timing")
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
    for entry in [&"ZipJumpPull", &"FallZipJump", &"CrawlToZip"]:
        await _zip_check(hero, entry)
    await _place(hero, true)
    _input_button(KEY_W, true)
    await _wait_ticks(32)
    _check(hero.position.y > BASE.y + 7 and not hero.web._active_marks.is_empty(), "Crawl effects")
    _check(hero.web._puffs.size() == 7 and hero.web._puffs[0].get_child_count() == 2, "Wall effect layers")
    _check(hero.web._next_puff >= 2 and hero.web._next_puff % 2 == 0, "Lost simultaneous hand debris")
    _check(hero.web._landing.get_child_count() == 4, "Landing effect layers")
    for mark in hero.web._active_marks:
        _check(mark.mesh == hero.web._claw_model.mesh and mark.global_basis.y.normalized().x < -0.99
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
    await _switch()
    var spider = city.get_node_or_null("SpiderMan")
    _check(spider != null and not city.has_node("Venom") and spider.position.distance_to(last) < 0.2
        and spider.camera.current, "Failed to switch back in place")
    print("Venom failures = ", failures)
    quit(1 if failures else 0)
