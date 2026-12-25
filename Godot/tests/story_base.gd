extends SceneTree

var city
var story
var hero
var life
var failures := 0

func _initialize() -> void:
    _run.call_deferred()

func _check(ok: bool, message: String) -> void:
    print("  ok    " if ok else "  FAIL  ", message)
    if not ok:
        failures += 1

func _step(frames: int) -> void:
    for i in frames:
        await physics_frame

func _key(code: Key) -> void:
    for down in [true, false]:
        var press := InputEventKey.new()
        press.physical_keycode = code
        press.pressed = down
        Input.parse_input_event(press)
    Input.flush_buffered_events()

func _until(done: Callable, seconds: float) -> bool:
    for i in int(seconds * 60):
        if done.call():
            return true
        await physics_frame
    return done.call()

func _show(tag: String) -> void:
    print("== %s: mission '%s', story %d, open %s, text '%s', asked '%s', music '%s'" % [tag, story.MissionName, story.Variable("gv_num_current_story"),
        story.Variable("gv_story_unlocked") == 1.0, story.MissionText, story.LastQuestion, story.Music])
    for thread in story.Threads():
        print("     ", thread)

func _put(at: Vector3) -> void:
    hero = city.Hero
    hero.global_position = at
    hero.velocity = Vector3.ZERO

func _run() -> void:
    city = load("res://NYC.tscn").instantiate()
    city.StoryMode = true
    root.add_child(city)
    current_scene = city
    while not city.Loaded and city.LoadError == "":
        await process_frame
    life = city.Life
    story = city.Story
    if story == null:
        push_error("There is no story. " + city.LoadError)
        quit(1)
        return
    if city.has_node("PauseMenu"):
        city.get_node("PauseMenu").free()
    if city.Hero == null:
        _key(KEY_TAB)
    await _step(2)
    hero = city.Hero
    await _play()
    if failures > 0:
        print("%d failed" % failures)
    quit(1 if failures > 0 else 0)

func _play() -> void:
    pass
