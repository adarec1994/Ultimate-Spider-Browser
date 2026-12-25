extends "res://tests/player.gd"

const HEROES := ["SpiderMan", "Venom", "SpiderGwen"]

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
    await _wait_ticks(10)
    _check(Array(city.Roster) == HEROES, "Unexpected roster %s" % [city.Roster])
    for who in HEROES:
        _check(city.HeroPortrait(who) != null, "No portrait of " + who)
        _check(city.HeroTitle(who) != "", "No title for " + who)

    var spider = city.get_node("SpiderMan")
    spider.SetHitPoints(40.0)
    var stood: Vector3 = spider.position
    var bones: int = spider.Rig.get_bone_count()
    var states: Dictionary = spider.States.duplicate()
    var clips: Array = spider.get_node("Visual/AnimationPlayer").get_animation_list()
    _check(city.ChooseHero("SpiderGwen"), "Gwen cannot be chosen")
    await _wait_ticks(4)
    var gwen = city.get_node_or_null("SpiderGwen")
    if gwen == null:
        push_error("Gwen did not come")
        quit(1)
        return
    _check(city.HeroName == "SpiderGwen" and gwen.visible and gwen.position.distance_to(stood) < 3.0, "Gwen is not where he stood")
    _check(gwen.HitPoints == gwen.MostHitPoints and gwen.HitPoints > 40.0, "Gwen shares his health")
    _check(not city.ChooseHero("SpiderGwen"), "Chose who is there already")
    var body := gwen.Rig.get_node("Geometry") as MeshInstance3D
    _check(body.mesh.resource_name == "SpiderGwen" and body.mesh.get_surface_count() == 3, "Wrong body")
    for i in body.skin.get_bind_count():
        _check(body.skin.get_bind_bone(i) == i, "Unbound bone %d" % i)
    for i in body.mesh.get_surface_count():
        var paint := body.mesh.surface_get_material(i) as ShaderMaterial
        _check(paint != null and paint.get_shader_parameter("person") and paint.get_shader_parameter("ink") != null and paint.next_pass != null, "Surface %d is not inked" % i)
    var head: int = gwen.Rig.find_bone("head")
    var top: float = body.mesh.get_aabb().size.y
    _check(absf(top - 1.92) < 0.03, "Her height is %.3f" % top)
    _check(head >= 0, "No head")
    _check(gwen.States == states, "Her moves are not his")
    _check(Array(gwen.get_node("Visual/AnimationPlayer").get_animation_list()) == clips, "Her animations are not his")
    _verify_tree(gwen, bones, states.size(), clips.size() - 1)

    gwen.SetHitPoints(1.0)
    _check(city.get_node("SpiderGwen").HitPoints == 1.0, "Her health did not change")
    for who in ["SpiderMan", "Venom", "SpiderGwen"]:
        _check(city.ChooseHero(who), "Could not choose " + who)
        await _wait_ticks(4)
        _check(city.HeroName == who and city.has_node(who), "Did not become " + who)
    for who in ["SpiderMan", "Venom", "SpiderGwen"]:
        _input_button(KEY_F2, true)
        await _wait_ticks(2)
        _input_button(KEY_F2, false)
        await _wait_ticks(4)
        _check(city.HeroName == who, "F2 went to %s, not %s" % [city.HeroName, who])
    for who in ["SpiderMan", "Venom", "SpiderGwen"]:
        city.ChooseHero(who)
        await _wait_ticks(4)
        _input_button(KEY_ESCAPE, true)
        _input_button(KEY_ESCAPE, false)
        await _wait_ticks(4)
        var shown := {}
        for picture in root.find_children("SplashBack*", "TextureRect", true, false):
            if picture.name in ["SplashBack04", "SplashBackVenom", "SplashBackGwen"] and picture.is_visible_in_tree():
                shown[String(picture.name)] = picture.texture != null
        var expected: String = {"SpiderMan": "SplashBack04", "Venom": "SplashBackVenom", "SpiderGwen": "SplashBackGwen"}[who]
        _check(shown == {expected: true}, "Pause shows %s for %s" % [shown, who])
        _input_button(KEY_ESCAPE, true)
        _input_button(KEY_ESCAPE, false)
        await _wait_ticks(2)
    print("Gwen failures = ", failures)
    quit(1 if failures else 0)
