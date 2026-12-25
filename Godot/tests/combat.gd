extends SceneTree

const STREET := Vector3(-110, 1.2, 480)
const TOWNS := {"Uptown": STREET, "Midtown": Vector3(128, 107, -353), "Queens": Vector3(-1280, 18, 788), "Downtown": Vector3(60, 60, -1500)}

var life
var city
var hero
var failures := 0
var events := {}
var hurt := []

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
    var press := InputEventKey.new()
    press.physical_keycode = code
    press.pressed = true
    root.push_input(press)

func _click() -> void:
    for down in [true, false]:
        var press := InputEventMouseButton.new()
        press.button_index = MOUSE_BUTTON_LEFT
        press.pressed = down
        root.push_input(press)
        await _step(1)

func _hold(code: Key, down: bool) -> void:
    var press := InputEventKey.new()
    press.physical_keycode = code
    press.pressed = down
    Input.parse_input_event(press)
    Input.flush_buffered_events()

func _web(down: bool) -> void:
    var press := InputEventMouseButton.new()
    press.button_index = MOUSE_BUTTON_LEFT
    press.pressed = down
    root.push_input(press)

func _put(at: Vector3) -> void:
    hero.position = at
    hero.velocity = Vector3.ZERO

func _car(id: int) -> Dictionary:
    for e in life.Snapshot():
        if e.kind == "car" and e.id == id:
            return e
    return {}

func _thugs(skip := []) -> Array:
    var found: Array = life.Drivers().filter(func(d): return d.role == "Thug" and not d.stance in skip)
    found.sort_custom(func(a, b): return a.position.distance_to(hero.position) < b.position.distance_to(hero.position))
    return found

func _face(who: Dictionary) -> void:
    hero.Facing = ((who.position - hero.position) * Vector3(1, 0, 1)).normalized()

func _duel(gap: float, at := STREET) -> void:
    for i in 240:
        _put(at + Vector3(300, 60, 0))
        await _step(1)
        if i > 3 and _thugs().is_empty() and hero.Assaulting == "":
            break
    _put(at)
    for i in 120:
        await _step(1)
        if i > 10 and hero.is_on_floor() and hero.Motion.Selected == "idle":
            break
    hero.SetHitPoints(100.0)
    hero.Facing = Vector3.FORWARD
    hero.Yaw = 0.0
    if gap > 0.0:
        life.StartBrawl(hero.position + Vector3(0, 0, -gap), 1)
        await _step(4)
        _face(_thugs()[0])

func _watch(frames: int, input: Dictionary) -> Dictionary:
    var seen := {"hero": [], "man": [], "top": hero.position.y, "health": _thugs()[0].health if not _thugs().is_empty() else 0.0}
    for i in frames:
        if input.has(i):
            input[i].call()
        await _step(1)
        seen.top = maxf(seen.top, hero.position.y)
        if hero.Assaulting != "" and not hero.Assaulting in seen.hero:
            seen.hero.append(hero.Assaulting)
        for man in _thugs():
            if not man.clip in seen.man:
                seen.man.append(man.clip)
            seen.health = man.health
            seen.gap = (man.position - hero.position).dot(hero.Facing)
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
    life.EventRaised.connect(func(name, _car_id, _at): events[name] = events.get(name, 0) + 1)
    hero = city.get_node("SpiderMan")
    _put(STREET)
    _key(KEY_TAB)
    await _step(300)
    hero.Hurt.connect(func(damage): hurt.append(damage))
    life.EnableTraffic(false)
    life.EnableCivilians(false)

    print("Health")
    _check(hero.MostHitPoints == 100.0 and hero.HitPoints == 100.0, "he starts with 100 points")
    for drop in [50.0, 100.0]:
        hurt.clear()
        hero.SetHitPoints(100.0)
        _put(STREET + Vector3(0, drop, 0))
        for i in 900:
            await _step(1)
            if i > 30 and hero.is_on_floor():
                break
        await _step(30)
        if drop < 60:
            _check(hurt.is_empty(), "a fall of %.0f m does nothing" % drop)
        else:
            _check(hurt.size() == 1 and absf(hurt[0] - 41.0) < 2.5, "one of %.0f m costs a point a metre beyond 60: %s" % [drop, hurt])

    print("Gangs")
    for town in TOWNS:
        hero.SetHitPoints(100.0)
        hurt.clear()
        _put(TOWNS[town])
        await _step(150)
        if not hero.is_on_floor():
            print("        nothing to stand on in ", town)
            continue
        life.StartBrawl(hero.position + Vector3(0, 0, -2.5), 1)
        var pack: String = _thugs()[0].pack
        for i in 60 * 12:
            await _step(1)
            if not hurt.is_empty():
                break
        _check(not hurt.is_empty() and hero.Reaction != "", "%s: %s hits for %s, and he flinches" % [town, pack, hurt])
        for thug in _thugs(["Out"]):
            for i in 40:
                if _thugs(["Out"]).is_empty():
                    break
                hero.SetHitPoints(100.0)
                if _thugs(["Out"])[0].health > 0.0:
                    _face(_thugs(["Out"])[0])
                    _key(KEY_Q)
                await _step(24)
        _check(_thugs(["Out"]).is_empty(), "and can be knocked out")
        var lying: Dictionary = _thugs()[0]
        _put(lying.position + Vector3(0, -1.0, 2.0))
        await _step(10)
        _face(_thugs()[0])
        await _click()
        await _step(60)

    print("A street fight")
    events.clear()
    var ring := STREET - Vector3(0, 0, 20)
    _put(ring)
    hero.SetHitPoints(100.0)
    await _step(150)
    _check(hero.is_on_floor(), "on firm ground")
    _check(life.StartBrawl(hero.position + Vector3(0, 0, -5), 3) == 3, "three of them")
    var crowd := [0, 0, 0, 0]
    for i in 60 * 10:
        await _step(1)
        crowd[_thugs().filter(func(d): return d.stance == "Striking").size()] += 1
    _check(crowd[0] < 60 * 6 and crowd[1] + crowd[2] + crowd[3] > 0, "they come for him: %s" % [crowd])
    var standing: int = life.Brawling
    _check(standing == 3, "%d on their feet" % standing)
    var victim := {}
    for i in 60 * 30:
        hero.SetHitPoints(100.0)
        if i % 24 == 0 and not _thugs().any(func(d): return d.health <= 0.0 and d.stance == "Reeling"):
            _face(_thugs(["Out", "Tied"])[0])
            _key(KEY_Q)
        await _step(1)
        var out := _thugs().filter(func(d): return d.stance == "Out" and d.position.distance_to(hero.position) < 8.0)
        if not out.is_empty():
            victim = out[0]
            break
    _check(not victim.is_empty(), "blows knock them out")
    if not victim.is_empty():
        _put(hero.position + Vector3(0, 40, 0))
        var slept := 0
        for i in 60 * 14:
            await _step(1)
            _put(ring + Vector3(0, 40, 0))
            var him := _thugs().filter(func(d): return d.stance == "Out" and not d.webbed and d.position.distance_to(victim.position) < 5.0)
            if him.is_empty():
                break
            slept += 1
        _check(absf(slept / 60.0 - 8.0) < 0.6, "for eight seconds (%.1f)" % (slept / 60.0))
        await _step(60 * 4)
        var risen := _thugs().filter(func(d): return not d.webbed and d.position.distance_to(victim.position) < 15.0)
        _check(risen.any(func(d): return d.pack == victim.pack and d.health >= 10.0), "and he wakes up fresh: %s" % [risen.map(func(d): return d.health)])
    for n in 150:
        var left := _thugs(["Tied"]).filter(func(d): return not d.webbed and d.position.distance_to(ring) < 60.0)
        if left.is_empty() and events.get("SUBDUED", 0) >= 3:
            break
        hero.SetHitPoints(20.0)
        if left.is_empty() or hero.Stricken or hero.Assaulting != "" and left[0].health > 0.0:
            await _step(6)
            continue
        _put(left[0].position + Vector3(0, -1.0, 2.5))
        await _step(4)
        _face(left[0])
        if left[0].health > 0.0:
            _key(KEY_Q)
        else:
            await _click()
        await _step(45)
    _check(events.get("SUBDUED", 0) >= 3, "webs finish them for good: %d" % events.get("SUBDUED", 0))
    await _step(60 * 4)
    _check(hero.HitPoints >= 90.0, "and health drops from the sky: %.0f points" % hero.HitPoints)

    print("Moves")
    var punch := func(): _key(KEY_Q)
    var kick := func(): _key(KEY_E)
    var grab := func(): _key(KEY_F)
    var shoot := func(): _web(true)
    var let_go := func(): _web(false)
    await _duel(0.0)
    var move: Dictionary = await _watch(20, {0: grab})
    _check(move.hero == ["GrabOutOfRange"], "with nobody about he grabs at nothing: %s" % [move.hero])
    await _duel(2.0)
    var full: float = _thugs()[0].health
    move = await _watch(24, {0: grab})
    var hand: Vector3 = hero.Rig.global_transform * hero.Rig.get_bone_global_pose(hero.Rig.find_bone("r_hand")).origin
    _check(move.hero == ["Grab1Start"] and absf(full - move.health - 8.5) < 0.1, "he takes hold of a man next to him, for %.1f" % (full - move.health))
    _check(hand.distance_to(_thugs()[0].position) < 0.8, "and has his hands on him: %.2f m" % hand.distance_to(_thugs()[0].position))
    move = await _watch(90, {})
    _check(move.top > STREET.y + 5.0 and "ReactionRecoverCode" in move.man, "throws him down and leaps off: %.1f m up, %s" % [move.top - STREET.y, move.man])
    await _duel(5.0)
    move = await _watch(60, {0: grab})
    _check(move.hero == ["Grab2Start"] and "Grab2BySpider" in move.man, "one further off he goes for feet first: %s" % [move.man])
    for way in {"Punch": punch, "Kick": kick, "Grab": grab, "Yank": func(): _hold(KEY_S, true)}:
        await _duel(6.0)
        var after: Callable = {"Punch": punch, "Kick": kick, "Grab": grab, "Yank": func(): _hold(KEY_S, true)}[way]
        move = await _watch(150, {0: shoot, 2 if way != "Yank" else 60: let_go, 12: after})
        _hold(KEY_S, false)
        _check(move.hero.slice(0, 2) == ["FdWebTieStart", "FdWeb" + way] and "Web%sBySpider" % way in move.man, "on a web: %s, %s" % [move.hero, move.man])
        if way == "Kick":
            _check(move.gap > 8.0, "and off he flies, %.0f m" % move.gap)
        elif way == "Punch":
            _check("FdWebTieBySpiderLoop" in move.man, "and he is still caught in it: %s" % [move.man])
    var arm := Vector3.INF
    for i in life.PoleCount:
        if life.PolePosition(i).distance_to(STREET) < arm.distance_to(STREET):
            arm = life.PolePosition(i)
    var leap := func(): _key(KEY_SPACE)
    await _duel(0.0, Vector3(arm.x + 3.0, 1.2, arm.z + 3.0))
    life.StartBrawl(Vector3(arm.x, 0.2, arm.z), 1)
    await _step(4)
    _face(_thugs()[0])
    events.clear()
    move = await _watch(400, {0: shoot, 2: let_go, 20: leap})
    var hung: Dictionary = _thugs()[0]
    _check(move.hero == ["FdWebTieStart", "WebToPole"] and hero.is_on_floor(), "over a lamppost and down again: %s" % [move.hero])
    _check(hung.stance == "Hung" and events.has("SUBDUED"), "which is the end of it for the man on the web")
    _check(absf(arm.distance_to(hung.position) - 4.8) < 0.4, "he hangs on %.1f m of it" % arm.distance_to(hung.position))
    await _duel(4.0)
    move = await _watch(45, {0: shoot, 2: let_go, 20: leap})
    _check(move.hero == ["FdWebTieStart"] and hero.is_on_floor(), "without one nothing comes of it: %s" % [move.hero])
    await _duel(5.0)
    _put(hero.position + Vector3(0, 4, 0))
    move = await _watch(60, {3: punch, 26: punch})
    _check(move.hero == ["AirPunchFast", "AirPunch2Fast"], "two dives from one jump: %s" % [move.hero])
    await _duel(2.0)
    move = await _watch(60, {0: punch, 14: func(): _key(KEY_SPACE)})
    _check(move.hero == ["Punch1Close", "CombatJump"] and move.top > STREET.y + 3.0, "he can leap out of a combo: %s, %.1f m up" % [move.hero, move.top - STREET.y])
    for leaps in [false, true]:
        await _duel(1.6)
        hurt.clear()
        for i in 480:
            await _step(1)
            if _thugs()[0].stance == "Striking":
                break
        if leaps:
            leap.call()
        await _step(50)
        _check(hurt.is_empty() == leaps, "a punch %s him%s" % ["misses" if leaps else "hits", " when he jumps in time" if leaps else ""])
    await _duel(2.0)
    move = await _watch(120, {0: punch, 20: punch, 40: punch, 60: punch, 80: punch})
    _check(move.hero == ["Punch1Close", "Punch2Close", "Punch3Close", "Punch4Close"], "a punch after the other, each in its own time: %s" % [move.hero])
    _check("Dodge_State" in move.man and move.health > 4.0, "a mercenary puts his guard up after three quick blows: %s" % [move.man])
    var kerb := Vector3(-120, 0.2, 470)
    await _duel(0.0, kerb)
    hero.Yaw = PI / 2
    hero.Facing = Vector3.LEFT
    life.StartBrawl(kerb + Vector3(3, 0, 0), 1)
    await _step(4)
    _hold(KEY_W, true)
    move = await _watch(50, {2: kick, 10: func(): _hold(KEY_W, false)})
    _check(move.hero.size() == 2 and move.hero[0].begins_with("BounceKickStart") and move.hero[1] == "BounceKickEnd" and move.health < full, "he bounces off a wall at him: %s" % [move.hero])
    await _duel(0.0, kerb)
    hero.Yaw = PI / 2
    _put(Vector3(-124.6, 6, 470))
    hero.Facing = Vector3.LEFT
    _hold(KEY_W, true)
    _hold(KEY_F, true)
    await _step(6)
    _hold(KEY_F, false)
    await _step(2)
    _hold(KEY_W, false)
    await _step(20)
    life.StartBrawl(kerb + Vector3(2, 0, 0), 1)
    await _step(4)
    var clinging: bool = hero.Wall != Vector3.ZERO
    move = await _watch(60, {0: punch})
    _check(clinging and move.hero.size() == 2 and move.hero[1].begins_with("CrawlPunch") and move.health < full, "and jumps at him off one: %s" % [move.hero])
    await _duel(0.0)

    print("Blast")
    life.EnableTraffic(true)
    life.SetParkingDensity(1.0)
    _put(STREET)
    await _step(300)
    var parked: int = life.NearestCar(hero.position, true)
    if parked >= 0:
        for far in [true, false]:
            hurt.clear()
            parked = life.NearestCar(hero.position, true)
            var at: Vector3 = _car(parked).position
            _put(at + Vector3(0, 0, 9.0 if far else 4.0))
            hero.SetHitPoints(100.0)
            await _step(20)
            city.BeginPropAttack()
            city.StrikeProps(at, at, at, 0.6, 60.0)
            await _step(3)
            if far:
                _check(not 15.5 in hurt, "nine metres from an exploding car is far enough: %s" % [hurt])
            else:
                _check(15.5 in hurt, "four metres is not: %s" % [hurt])
            await _step(60 * 8)

    print("Police")
    life.EnableCivilians(false)
    _put(STREET)
    await _step(200)
    events.clear()
    var getaway: int = life.StartChase(true, 1)
    for i in 60 * 8:
        await _step(1)
        _put(_car(getaway).position + Vector3(0, 30, 0))
    var stage := {}
    var wreck: Vector3 = _car(getaway).position
    life.AiTrafficSetValue(getaway, 0, 10.0)
    city.BeginPropAttack()
    city.StrikeProps(wreck, wreck, wreck, 0.6, 30.0)
    for i in 60 * 150:
        await _step(1)
        var cops: Array = life.Drivers().filter(func(d): return d.role == "Cop")
        if cops.is_empty():
            continue
        var up := _thugs(["Out", "Cuffed", "Tied"]).filter(func(d): return d.state == "Fighting" and d.position.distance_to(wreck) < 60.0)
        if events.has("DESTROYED") and cops[0].state == "Fighting" and not up.is_empty():
            if hero.position.distance_to(up[0].position) > 4.0:
                _put(up[0].position + Vector3(0, -1.0, 1.4))
            if i % 24 == 0 and up[0].health > 0.0:
                hero.SetHitPoints(100.0)
                _face(up[0])
                _key(KEY_Q)
            continue
        stage[cops[0].stance if cops[0].state == "Fighting" else cops[0].state] = true
        var busy := _thugs(["Cuffed"]).filter(func(d): return not d.webbed and d.position.distance_to(wreck) < 60.0)
        if not events.has("DESTROYED") or busy.size() > 0 or cops[0].stance != "Idle":
            _put(wreck + Vector3(12, 25, 0))
        elif hero.position.distance_to(cops[0].position) > 8.0:
            _put(cops[0].position + Vector3(2.5, 0, 0))
        if stage.has("Thanking") and cops[0].stance == "Idle":
            break
    _check(stage.has("GettingOut"), "an officer gets out at the wreck")
    _check(stage.has("Arresting") and events.get("SUBDUED", 0) == 2, "arrests both of them: %d" % events.get("SUBDUED", 0))
    _check(stage.has("Thanking"), "and thanks Spider-Man: %s" % [stage.keys()])
    life.EndChase()

    print("Being beaten")
    life.EnableTraffic(false)
    _put(STREET)
    hero.SetHitPoints(100.0)
    await _step(60)
    hero.ApplyDamage(1000.0)
    _check(hero.Down and hero.HitPoints == 0.0, "he goes down")
    await _step(60 * 4)
    _check(hero.Down, "and stays there until the news has been read")
    await _step(60)
    _key(KEY_Q)
    await _step(60 * 3)
    _check(not hero.Down and hero.HitPoints == hero.MostHitPoints, "then he is back with %.0f points" % hero.HitPoints)
    _check(hero.position.distance_to(STREET) > 50.0, "somewhere safe: %s" % hero.position)

    print("Venom")
    _put(STREET)
    await _step(30)
    _key(KEY_F2)
    await _step(90)
    if city.has_node("Venom"):
        hero = city.get_node("Venom")
        hero.SetHitPoints(hero.MostHitPoints)
        await _step(60 * 10)
        _check(absf(hero.MostHitPoints - 10.0 - hero.HitPoints) <= 1.0, "he starves by a point a second: %.0f of %.0f" % [hero.HitPoints, hero.MostHitPoints])
        hero.SetHitPoints(hero.MostHitPoints * 0.2 + 1.0)
        await _step(60 * 12)
        _check(hero.HitPoints == hero.MostHitPoints * 0.2, "but never below a fifth: %.0f" % hero.HitPoints)
        hurt.clear()
        var before: float = hero.HitPoints
        _put(STREET + Vector3(0, 90, 0))
        await _step(60 * 7)
        _check(hero.is_on_floor() and hero.HitPoints >= before, "and falls don't hurt him")
    else:
        print("  skipped: Venom could not be loaded")

    print("Combat test: ", "passed" if failures == 0 else "%d failures" % failures)
    quit(0 if failures == 0 else 1)
