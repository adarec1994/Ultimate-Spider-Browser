extends "res://tests/story_base.gd"

func _tap(code: Key) -> void:
    for down in [true, false]:
        var press := InputEventKey.new()
        press.physical_keycode = code
        press.keycode = code
        press.pressed = down
        Input.parse_input_event(press)
        Input.flush_buffered_events()
        for k in 3: await physics_frame

func _play() -> void:
    story.Answer = 0
    for k in 40:
        await _step(5)
        if story.has_node("Film"): _key(KEY_ENTER)
    story.Only = "-"
    if story.MissionName != "":
        story.Abort()
        await _until(func(): return story.MissionName == "", 20)
    await _step(120)

    var screen = story.Screen
    screen.Announce()
    await physics_frame
    _check(paused and city.Hud.Holding, "nothing moves while READY, SET, GO! is on the screen")
    for k in 115: await physics_frame
    _check(screen.Announcing, "it takes two seconds")
    for k in 20: await physics_frame
    _check(not screen.Announcing and not paused, "and then it goes on")
    screen.Award(2)
    for k in 30: await physics_frame
    screen.Accept()
    for k in 20: await physics_frame
    _check(screen.Medal == 2 and paused, "a medal stays for a second at least")
    for k in 30: await physics_frame
    await _tap(KEY_SPACE)
    for k in 20: await physics_frame
    _check(screen.Medal == -1 and not paused, "and goes when he has seen it")

    story.Shortcut("start progression before S03_RHINO_CHASE")
    await _step(300)
    story.Only = "S03_RHINO_RAMPAGE_ENC"
    for i in 40:
        if story.MissionName != "": break
        if story.Marks().size() > 0: _put(story.Marks()[0] + Vector3.UP)
        await _step(60)
    _check(story.MissionName != "", "the chapter begins at its beacon")
    _check(not screen.Pointing, "there is no arrow to a beacon")
    await _until(func(): return screen.Pointing and story.Scene == "", 90)
    _check(screen.Pointing, "there is an arrow to where the Rhino is")
    var clock := false
    for i in 40:
        hero = city.Hero
        if screen.Pointing and i % 4 == 0: _put(screen.Aimed + Vector3(3, 1, 0))
        await _step(60)
        clock = screen.Times().size() > 0 and story.Scene == ""
        if clock: break
    _check(clock, "somebody in danger has a clock")
    if clock:
        await _step(40)
        var left: float = screen.Times()[0]
        await _step(120)
        _check(screen.Times().size() > 0 and screen.Times()[0] < left, "his time runs out")
    story.Abort()
    await _until(func(): return story.MissionName == "", 20)
    await _step(30)
    _check(screen.Times().size() == 0 and not screen.Pointing, "with the chapter all of that is gone")
