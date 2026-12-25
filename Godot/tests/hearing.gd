extends "res://tests/story_base.gd"

func _run() -> void:
    var made = load("res://NYC.tscn").instantiate()
    made.StoryMode = true
    var pack := PackedScene.new()
    pack.pack(made)
    made.free()
    change_scene_to_packed(pack)
    await process_frame
    await process_frame
    city = current_scene
    while not city.Loaded and city.LoadError == "":
        await process_frame
    await _step(60)
    life = city.Life
    story = city.Story
    hero = city.Hero
    await _play()
    if failures > 0:
        print("%d failed" % failures)
    quit(1 if failures > 0 else 0)

func _frames(count: int) -> void:
    for i in count: await process_frame

func _loud(way: String) -> float:
    return AudioServer.get_bus_volume_linear(AudioServer.get_bus_index(way))

func _escape() -> void:
    for down in [true, false]:
        var press := InputEventKey.new()
        press.physical_keycode = KEY_ESCAPE
        press.keycode = KEY_ESCAPE
        press.pressed = down
        root.push_input(press)

func _play() -> void:
    root.disable_3d = true
    story.Answer = 0
    for k in 40:
        await _step(5)
        if story.has_node("Film"): _key(KEY_ENTER)
    story.Only = "-"
    if story.MissionName != "":
        story.Abort()
        await _until(func(): return story.MissionName == "", 20)
    await _step(120)
    var hud = city.Hud
    for i in 20:
        if hud.Asking: hud.Accept()
        elif story.Scene != "": story.EndScene(true)
        await _step(30)
    story.Darken(false, 0.0)
    await _step(60)
    var bed = city.get_node("CityAudio/Street")
    var voice = get_nodes_in_group("Heard")
    _check(voice.size() > 5 and bed.playing and bed.can_process() and _loud("World") > 0.99, "the city can be heard: %d voices, %.2f" % [voice.size(), _loud("World")])

    print("Under a box")
    story.ShowBox(612, 613, 0)
    await _frames(30)
    _check(paused and bed.can_process() and _loud("World") > 0.99, "everything goes on: %.2f" % _loud("World"))
    await _frames(40)
    hud.Accept()
    await _frames(5)
    _check(not paused and bed.can_process(), "and so does the world after it")

    print("Under the pause menu")
    _escape()
    await _frames(4)
    _check(paused and bed.can_process() and _loud("World") > 0.05 and _loud("World") < 0.95, "it fades: %.2f" % _loud("World"))
    await _frames(10)
    _check(not bed.can_process() and _loud("World") < 0.01, "it is gone within two fifteenths of a second: %.2f" % _loud("World"))
    _check(_loud("Signs") > 0.99, "all but the signs of the interface")
    _escape()
    await _frames(10)
    _check(not paused and bed.can_process() and _loud("World") > 0.1 and _loud("World") < 0.9, "and it comes back: %.2f" % _loud("World"))
    await _frames(30)
    _check(_loud("World") > 0.99, "in half a second: %.2f" % _loud("World"))

    print("In the dark")
    story.Darken(true, 1.0)
    await _frames(30)
    _check(absf(_loud("World") - 0.5) < 0.1 and absf(_loud("Signs") - 0.5) < 0.1, "it goes with the light: %.2f" % _loud("World"))
    _escape()
    await _frames(5)
    _check(not paused, "there is no pause menu in the dark")
    await _frames(40)
    _check(_loud("World") < 0.01 and _loud("Scenes") < 0.01, "and there is nothing left")
    story.Darken(false, 0.5)
    await _frames(40)
    _check(_loud("World") > 0.99, "until there is light again: %.2f" % _loud("World"))
    _escape()
    await _frames(20)
    _check(paused, "and the menu comes up again")
    _escape()
    await _frames(40)
