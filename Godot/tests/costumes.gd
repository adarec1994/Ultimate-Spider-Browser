extends "res://tests/player.gd"

const SPIDER := ["ultimate_spiderman", "usm_blacksuit", "usm_wrestling",
    "arachno_man", "peter_parker", "peter_hooded"]
const VENOM := ["venom", "venom_spider"]
const PREVIEW := "PauseMenu/CostumePreview/Model/Skeleton3D/Geometry"

func _tap(button: int) -> void:
    _input_button(button, true)
    _input_button(button, false)

func _gamepad(button: int) -> void:
    var event := InputEventJoypadButton.new()
    event.button_index = button
    event.pressed = true
    root.push_input(event)
    event.pressed = false
    root.push_input(event)

func _outfit(model: MeshInstance3D) -> String:
    return model.mesh.resource_name.to_lower().get_basename()

func _open(gamepad := false) -> MeshInstance3D:
    if gamepad:
        _gamepad(JOY_BUTTON_START)
        for i in 4:
            _gamepad(JOY_BUTTON_DPAD_DOWN)
        _gamepad(JOY_BUTTON_A)
    else:
        _tap(KEY_ESCAPE)
        for i in 4:
            _tap(KEY_DOWN)
        _tap(KEY_ENTER)
    await _wait_ticks(2)
    var preview = current_scene.get_node_or_null(PREVIEW)
    _check(paused and preview != null, "Costume screen did not open")
    return preview

func _verify_outfits(hero, choices: Array) -> void:
    var rig: Skeleton3D = hero.Rig
    var live := rig.get_node("Geometry") as MeshInstance3D
    var original := live.mesh
    var preview := await _open()
    if not preview:
        return
    for expected in choices:
        _check(preview.is_visible_in_tree() and _outfit(preview) == expected, "Preview " + expected)
        _check(preview.mesh.get_surface_count() > 0, "Empty mesh " + expected)
        for i in preview.skin.get_bind_count():
            var bone := preview.skin.get_bind_bone(i)
            _check(bone >= 0 and bone < rig.get_bone_count(), "Invalid binding " + expected)
        _tap(KEY_DOWN)
        await _wait_ticks(1)
    _check(_outfit(preview) == choices[0], "Unexpected costume count")
    _tap(KEY_DOWN)
    var stage := preview.get_parent().get_parent() as Node3D
    var previous := stage.rotation
    _tap(KEY_RIGHT)
    _check(not stage.rotation.is_equal_approx(previous), "Preview did not rotate")
    _tap(KEY_ESCAPE)
    await _wait_ticks(2)
    _check(paused and not current_scene.has_node(PREVIEW), "Cancel did not return to pause")
    _tap(KEY_ESCAPE)
    await _wait_ticks(3)
    _check(not paused and live.mesh == original, "Browsing changed the live model")
    for i in range(1, choices.size() + 1):
        var expected: String = choices[i % choices.size()]
        preview = await _open()
        if not preview:
            return
        _check(_outfit(preview) == _outfit(live), "Menu forgot equipped costume")
        _tap(KEY_DOWN)
        var pos: Vector3 = hero.position
        var speed: Vector3 = hero.velocity
        var state: StringName = hero.Motion.Selected
        _tap(KEY_ENTER)
        _check(not paused and _outfit(live) == expected, "Failed to wear " + expected)
        _check(hero.Rig == rig and hero.position == pos and hero.velocity == speed and
            hero.Motion.Selected == state, "Changed player during swap " + expected)
        await _wait_ticks(3)
        _check(hero.Camera.current and not current_scene.has_node(PREVIEW), "Preview camera leaked")
    preview = await _open(true)
    if preview:
        _gamepad(JOY_BUTTON_DPAD_DOWN)
        _gamepad(JOY_BUTTON_A)
        await _wait_ticks(3)

func _run() -> void:
    change_scene_to_file("res://NYC.tscn")
    await scene_changed
    var city = current_scene
    var deadline := Time.get_ticks_msec() + 120000
    while Time.get_ticks_msec() < deadline and city.LoadError.is_empty():
        await process_frame
        if city.Loaded and city.has_node("SpiderMan") and city.get_node("SpiderMan").visible:
            break
    var spider = city.get_node_or_null("SpiderMan")
    if not spider:
        push_error("Could not load the playable city. " + city.LoadError)
        quit(1)
        return
    await _wait_ticks(20)
    _input_button(KEY_SPACE, true)
    await _wait_ticks(15)
    _input_button(KEY_SPACE, false)
    _check(not spider.is_on_floor(), "Expected an airborne wardrobe test")
    await _verify_outfits(spider, SPIDER)
    _tap(KEY_F2)
    await _wait_ticks(4)
    var venom = city.get_node_or_null("Venom")
    if venom:
        await _verify_outfits(venom, VENOM)
        _check(venom.Rig.has_node("Tongue") and venom.Web.Chains.size() == 2, "Lost symbiote chains")
    else:
        _check(false, "Switch to Venom failed")
    for expected in ["SpiderMan", "Venom"]:
        _check(city.ChooseHero(expected), "Could not choose " + expected)
        await _wait_ticks(4)
        var player = city.get_node_or_null(expected)
        var suit: String = SPIDER[1] if expected == "SpiderMan" else VENOM[1]
        _check(player != null and _outfit(player.Rig.get_node("Geometry")) == suit,
            "Forgot " + expected + " costume")
    print("Costume failures = ", failures)
    quit(1 if failures else 0)
