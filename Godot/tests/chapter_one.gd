extends "res://tests/story_base.gd"

func _venom():
    for p in story.Persons():
        if p.name.to_upper().begins_with("VENOM"):
            return p
    return null

func _scene(name: String) -> void:
    _check(await _until(func(): return story.Scene == name and story.SceneState() != "loading", 20), "the scene %s begins" % name)
    var hud = city.get_node("Hud/Combat")
    _check(story.SceneState().contains("heard"), "it is heard: " + story.SceneState())
    if hud.Asking:
        await _step(70)
        hud.Accept()
        await _step(30)
    await _step(30)
    _key(KEY_ENTER)
    await _step(2)
    _check(story.Scene == name, "nobody can skip its first second")
    await _step(60)
    _check(hud.Darkness < 0.01, "the black screen is gone")
    _key(KEY_ENTER)
    _check(await _until(func(): return story.Scene != name, 1), "then a key ends it")

func _play() -> void:
    root.disable_3d = true
    var hud = city.get_node("Hud/Combat")
    _check(await _until(func(): return story.MissionName == "s01_fathers_pride", 20), "chapter one begins")
    _check(await _until(func(): return hud.Asking, 20), "it explains how to fight")
    await _step(30)
    _key(KEY_ENTER)
    await _step(2)
    _check(hud.Asking, "it leaves him a second to read")
    await _step(60)
    _key(KEY_ENTER)
    _check(await _until(func(): return not hud.Asking, 2), "the box goes away")
    _check(await _until(func(): return story.Scene == "s01_spider_sense", 20), "Venom strikes, and he feels it coming")
    _check(await _until(func(): return hud.Asking, 5), "a box tells him what to do about that")
    await _step(70)
    _key(KEY_ENTER)
    _check(await _until(func(): return not hud.Asking, 2), "and it goes away, too")
    hero.SetHitPoints(100.0)
    _check(await _until(func(): return city.Hero.HitPoints < 100.0, 40), "Venom hits him")
    _check(await _until(func(): return story.MissionText.begins_with("WHEN SPIDER-SENSE"), 5), "so he is told once more: " + story.MissionText)
    for i in 8:
        if await _until(func(): return story.Scene == "s01_dodge_panel_1" or _venom().clip == "telegraph_state", 20) and story.Scene == "":
            _put(_venom().place + (hero.global_position - _venom().place).normalized() * 25.0 + Vector3(0, 0.5, 0))
            await _until(func(): return story.Scene != "" or _venom().clip != "telegraph_state", 5)
    _check(await _until(func(): return story.Scene == "s01_dodge_panel_1", 5), "a picture shows how he gets out of the way")
    _check(await _until(func(): return story.SceneState().contains("heard"), 5), "he says something to it: " + story.SceneState())
    _check(await _until(func(): return story.Scene == "", 10), "and is gone again")
    var bitten := false
    var beacon := false
    var dark := false
    var scenes := []
    for i in 600:
        if story.MissionName != "s01_fathers_pride":
            break
        if story.Scene != "" and not story.Scene.begins_with("s01_dodge"):
            scenes.append(story.Scene)
            await _scene(story.Scene)
        await _step(20)
        hero = city.Hero
        if hero.HitPoints < 60:
            hero.SetHitPoints(100.0)
        if hero.Stricken:
            bitten = bitten or hero.Swallowed
            hero.Tug(i % 2 == 0)
        if hud.Asking:
            _key(KEY_ENTER)
        dark = dark or hud.Darkness > 0.9
        story.Strike("VENOM", 12.0, "Wounded_Upper")
        if story.MissionText.begins_with("FOLLOW") and story.Marks().size() > 0:
            beacon = true
            if hero.global_position.distance_to(story.Marks()[0]) > 3.0:
                _put(story.Marks()[0] + Vector3.UP)
    _check(beacon, "he is sent to the beacon")
    _check(dark, "the street comes after a black screen")
    _check(bitten, "Venom swallows him there")
    _check(await _until(func(): return story.MissionName == "s02_workout", 10), "chapter two follows at once")
    _check(scenes == ["s01_fapr_igc2", "s01_fapr_igc3"], "two scenes came on: %s" % [scenes])
    await _scene("s02_wk_igc1")
    _check(await _until(func(): return hud.Darkness < 0.01, 10), "and the picture comes back")
    _check(story.Suit() == "PETER_PARKER", "he is Peter Parker now: " + story.Suit())
