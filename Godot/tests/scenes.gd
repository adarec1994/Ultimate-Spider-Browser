extends "res://tests/story_base.gd"

func _play() -> void:
    story.Answer = 0
    root.disable_3d = true
    for k in 40:
        await _step(5)
        if story.has_node("Film"): _key(KEY_ENTER)
    story.Only = "-"
    if story.MissionName != "":
        story.Abort()
        await _until(func(): return story.MissionName == "", 20)
    await _step(30)
    var only := OS.get_environment("ONLY").to_upper()
    var count := 0
    var still := []
    for what in story.Scenes():
        if only != "" and not what.to_upper().contains(only): continue
        var parts = what.split(":")
        var from: Vector3 = city.Hero.global_position
        if not story.ShowScene(parts[0], parts[1]):
            print("  --    ", what, " has nothing to show")
            continue
        count += 1
        var ready := await _until(func(): return story.SceneState() != "loading", 60)
        var long: float = story.SceneLength()
        var began: bool = ready and story.Scene.to_lower() == parts[1].to_lower()
        var state: String = story.SceneState()
        var t := Time.get_ticks_msec()
        for k in int(long / 0.5) + 20:
            if story.Scene == "": break
            story.WindScene(0.5)
            if k % 8 == 0: await _step(1)
        var over: bool = story.Scene == ""
        if long == 0.0: still.append(what)
        _check(began and over and city.Hero.visible and city.Hero.process_mode != Node.PROCESS_MODE_DISABLED,
            "%s: %.1f s, %s, %d ms" % [what, long, state, Time.get_ticks_msec() - t])
        if not over: story.Skip()
        city.Hero.global_position = from
        await _step(2)
    _check(only != "" or still.is_empty() and count > 110, "%d scenes, %d of them without pictures: %s" % [count, still.size(), still])
