extends SceneTree

const STREET := Vector3(-110, 1.2, 480)
const PARTS := ["pelvis", "head", "l_forearm", "r_forearm", "l_calf", "r_calf", "l_foot", "r_foot", "l_hand", "r_hand"]

var life
var city
var hero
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

func _put(at: Vector3) -> void:
    hero.global_position = at
    hero.velocity = Vector3.ZERO

func _thugs() -> Array:
    return life.Drivers().filter(func(d): return d.role == "Thug")

func _gang(count: int) -> void:
    _put(STREET + Vector3(300, 60, 0))
    for i in 240:
        await _step(1)
        _put(STREET + Vector3(300, 60, 0))
        if _thugs().is_empty():
            break
    _put(STREET + Vector3(14, 0, 0))
    await _step(30)
    if count > 0:
        life.StartBrawl(STREET, count)
        await _step(4)

func _skeleton(at: Vector3) -> Skeleton3D:
    var best: Skeleton3D
    var least := 4.0
    for rig: Skeleton3D in life.find_children("*", "Skeleton3D", true, false):
        var hips := rig.find_bone("pelvis")
        if hips < 0 or not rig.is_visible_in_tree():
            continue
        var gap := (rig.global_transform * rig.get_bone_global_pose(hips)).origin.distance_to(at)
        if gap < least:
            least = gap
            best = rig
    return best

func _parts(rig: Skeleton3D) -> Array:
    return PARTS.filter(func(n): return rig.find_bone(n) >= 0).map(func(n): return rig.global_transform * rig.get_bone_global_pose(rig.find_bone(n)).origin)

func _wall(centre: Vector3, size: Vector3) -> StaticBody3D:
    var body := StaticBody3D.new()
    var shape := CollisionShape3D.new()
    shape.shape = BoxShape3D.new()
    shape.shape.size = size
    body.add_child(shape)
    root.add_child(body)
    body.global_position = centre
    return body

func _follow(limit: int) -> Dictionary:
    var seen := {"ticks": 0, "speed": 0.0, "top": -INF, "low": INF, "lowest": INF, "slide": 0.0, "torn": 0.0, "far": -INF}
    var from: Vector3 = _thugs()[0].position
    var last := from
    var rig := _skeleton(from)
    var length := {}
    for i in limit:
        await _step(1)
        var man: Dictionary = _thugs()[0]
        if man.stance != "Thrown":
            break
        if i < 4:
            seen.speed = maxf(seen.speed, (man.position - last).length() * 60.0)
        last = man.position
        seen.ticks = i + 1
        seen.top = maxf(seen.top, man.position.y - from.y)
        seen.low = minf(seen.low, man.position.y)
        seen.slide = Vector2(man.position.x - from.x, man.position.z - from.z).length()
        for part in _parts(rig):
            seen.lowest = minf(seen.lowest, part.y)
            seen.far = maxf(seen.far, part.x)
        for pair in [["l_thigh", "l_calf"], ["r_thigh", "r_calf"], ["l_upperarm", "l_forearm"], ["r_upperarm", "r_forearm"]]:
            var a := rig.find_bone(pair[0])
            var b := rig.find_bone(pair[1])
            var gap := rig.get_bone_global_pose(a).origin.distance_to(rig.get_bone_global_pose(b).origin)
            seen.torn = maxf(seen.torn, absf(gap - length.get_or_add(pair[0], gap)))
    return seen

func _run() -> void:
    change_scene_to_file("res://NYC.tscn")
    await process_frame
    await process_frame
    city = current_scene
    while not city.Loaded and city.LoadError == "":
        await process_frame
    life = city.Life
    if life == null:
        push_error("No traffic was built. " + city.LoadError)
        quit(1)
        return
    if city.has_node("PauseMenu"):
        city.get_node("PauseMenu").free()
    hero = city.get_node("SpiderMan")
    if not hero.visible:
        _key(KEY_TAB)
    _put(STREET)
    await _step(120)
    life.EnableTraffic(false)
    life.EnableCivilians(false)

    await _gang(1)
    var health: float = _thugs()[0].health
    life.KnockDown(STREET, Vector3(1, 0, 0.2), 5.0)
    var fall := await _follow(400)
    _check(fall.speed > 11.0 and fall.speed < 17.0, "a blow like a car's sets a man off at %.1f m/s" % fall.speed)
    _check(fall.low < 0.45 and fall.lowest > -0.05, "he ends up on the road, hips %.2f m up, and nothing of him goes through it (%.2f)" % [fall.low, fall.lowest])
    _check(fall.slide > 0.8 and fall.slide < 4.0, "%.1f m further on" % fall.slide)
    _check(fall.torn < 0.01, "his limbs stay as long as they are")
    _check(fall.ticks > 40 and fall.ticks <= 301, "and he lies there until he is still, %.1f s" % (fall.ticks / 60.0))
    await _step(30)
    var man: Dictionary = _thugs()[0]
    _check(man.position.y > 0.9 and absf(health - man.health - 5.25) < 0.3, "then he is up again, %.1f points worse off" % (health - man.health))

    await _gang(1)
    var wall := _wall(STREET + Vector3(1.6, 1.0, 0), Vector3(0.4, 4, 8))
    await _step(2)
    life.KnockDown(STREET, Vector3.RIGHT, 5.0)
    fall = await _follow(400)
    _check(fall.far < STREET.x + 1.6, "a wall stops all of him: %.2f m short of its middle" % (STREET.x + 1.6 - fall.far))
    wall.queue_free()

    await _gang(1)
    life.KnockDown(STREET, Vector3.RIGHT, 1000.0)
    await _follow(400)
    var clips := []
    for i in 200:
        await _step(1)
        for d in _thugs():
            if not d.clip in clips:
                clips.append(d.clip)
    _check("fall_unconscious" in clips, "one without a hit point left stays down: %s" % [clips])

    await _gang(6)
    for d in _thugs():
        life.KnockDown(d.position, Vector3(randf() - 0.5, 0.2, randf() - 0.5), 5.0)
    var most := 0
    var began := Time.get_ticks_usec()
    for i in 60:
        await _step(1)
        most = maxi(most, _thugs().filter(func(d): return d.stance == "Thrown").size())
    print("        %d at once, %.1f ms a tick" % [most, (Time.get_ticks_usec() - began) / 60000.0])
    _check(most == _thugs().size() and most >= 3, "a whole gang goes down together")

    await _gang(0)
    _put(STREET + Vector3(0, 7, 0))
    await _step(3)
    hero.SetHitPoints(100.0)
    hero.KnockDown(Vector3.RIGHT, "Enter_Prop_Physics")
    _check(not hero.Stricken and hero.HitPoints < 100.0, "in the air a blow costs Spider-Man points and nothing else")
    hero.Allow("aerial_hit_react", true)
    hero.KnockDown(Vector3.RIGHT, "Enter_Prop_Physics")
    var ticks := 0
    var tall: float = hero.global_position.y
    var limp := 0
    for i in 120:
        await _step(1)
        if not hero.Limp:
            break
        limp += 1
        if hero.global_position.y > 1.0:
            ticks = i
    _check(limp > 20 and limp <= 61, "Spider-Man goes limp as well, for %.2f s" % (limp / 60.0))
    await _step(20)
    _check(hero.is_on_floor() and absf(hero.global_position.y) < 0.3 and not hero.Stricken, "and is back on his feet where he lands")
    _put(STREET + Vector3(0, 60, 0))
    await _step(3)
    hero.KnockDown(Vector3.RIGHT, "Enter_Prop_Physics")
    limp = 0
    for i in 120:
        await _step(1)
        if not hero.Limp:
            break
        limp += 1
    var drop: float = STREET.y + 60.0 - hero.global_position.y
    _check(limp == 60 or limp == 61, "high up it takes him a second to come to")
    _check(drop > 11.0 and drop < 16.0, "in which he falls %.1f m, three times as fast as a stone" % drop)
    hero.Allow("aerial_hit_react", false)

    print("ragdoll: %d failure(s)" % failures)
    quit(1 if failures else 0)
