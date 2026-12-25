extends "res://tests/story_base.gd"

func _person(name: String):
    for p in story.Persons():
        if p.name == name:
            return p
    return null

func _play() -> void:
    story.Answer = 0
    root.disable_3d = true
    print("A new game")
    _check(await _until(func(): return story.MissionName != "", 30), "the first mission begins by itself")
    _check(story.MissionName.to_lower() == "s01_fathers_pride", "it is " + story.MissionName)
    _check(await _until(func(): return story.Suit() == "PETER_HOODED", 10), "Peter is still in his own clothes")
    _check(await _until(func(): return story.LastQuestion != "", 60), "the first hint: " + story.LastQuestion.left(40))
    _check(await _until(func(): return _person("VENOM") != null, 30), "Venom is there")
    story.Only = "-"
    story.Abort()
    _check(await _until(func(): return story.MissionName == "", 20), "it can be left again")
    await _shocker()
    var missed = story.Missed()
    _check(missed.is_empty(), "nothing the scripts asked for is missing" if missed.is_empty() else "missing: " + ", ".join(missed))

func _shocker() -> void:
    print("The Shocker")
    hero = city.Hero
    var roof = hero.global_position
    _check(story.Bring("S02_SHOCKER_PACK", "characters\\shocker\\shocker_s02", "Herman", hero.global_position + Vector3(6, 0.5, 0), "shocker"), "somebody out of a pack")
    await _step(10)
    var most = _person("Herman").most
    story.Strike("Herman", 12.0, "Wounded_Upper")
    _check(_person("Herman").health >= most - 0.5 and _person("Herman").clip.to_lower().begins_with("dodge"), "he dodges a fist")
    var webs := 0
    var hit := false
    for i in 3600:
        await _step(1)
        if hero.global_position.y < roof.y - 3.0:
            _put(roof)
        var points = hero.HitPoints
        if points < hero.MostHitPoints:
            hit = true
            hero.SetHitPoints(hero.MostHitPoints)
        var he = _person("Herman")
        if he == null or he.health <= 0.0:
            break
        if hit and he.stance == "Striking":
            story.Web("Herman")
            webs += 1
    _check(hit, "his blast hurts")
    _check(webs == 4, "four webs at the right time are enough (%d)" % webs)
