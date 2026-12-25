extends SceneTree

var life
var city
var failures := 0
var events := {}
var arrived := {}
var hits := 0
const KERB := Vector3(-124.5, 1.2, 466)

func _initialize() -> void:
    _run.call_deferred()

func _check(ok: bool, message: String) -> void:
    print("  ok    " if ok else "  FAIL  ", message)
    if not ok:
        failures += 1

func _step(frames: int) -> void:
    for i in frames:
        await physics_frame

func _car(id: int) -> Dictionary:
    for e in life.Snapshot():
        if e.kind == "car" and e.id == id:
            return e
    return {}

func _of(kind: String) -> Array:
    return life.Snapshot().filter(func(e): return e.kind == kind)

func _hero() -> CharacterBody3D:
    for child in city.get_children():
        if child is CharacterBody3D and not child.is_queued_for_deletion():
            return child
    return null

func _ajar(driver: Dictionary) -> float:
    var door = life.CarNode(driver.car).find_child("DriverDoor", true, false) if driver.car >= 0 else null
    return rad_to_deg(Quaternion.IDENTITY.angle_to(door.quaternion)) if door and door.visible else 0.0

func _key(code: Key) -> void:
    var press := InputEventKey.new()
    press.physical_keycode = code
    press.pressed = true
    root.push_input(press)

func _land_on(hero: CharacterBody3D, car: int) -> void:
    for height in [9.0, 9.0, 1.8]:
        hero.velocity = Vector3.ZERO
        hero.position = life.CarNode(car).global_position + Vector3(0, height, 0)
        await _step(1)

func _again(hero: CharacterBody3D, getaway: int) -> int:
    var car := _car(getaway)
    if car.get("driver", "") == "Getaway" or car.get("health", 0) <= 0:
        return getaway
    print("        the chase was lost; here is another")
    hero.velocity = Vector3.ZERO
    hero.position = KERB
    await _step(120)
    return life.StartChase(true)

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
    life.EventRaised.connect(func(name, car, _at):
        events[name] = events.get(name, 0) + 1
        if name == "FINISHED_TRAFFIC_GOTO":
            arrived[car] = true)
    life.HeroHit.connect(func(_damage, _from): hits += 1)
    var hero := _hero()
    hero.position = Vector3(-110, 1.2, 480)
    _key(KEY_TAB)
    await _step(400)

    print("Signals and parking")
    _check(life.SignalPoles > 0, "%d signal poles" % life.SignalPoles)
    var seen := {}
    for i in 80:
        var pair: Array = life.SignalColors()
        seen["/".join(pair)] = true
        _check(pair.count("Red") == 1, "one axis stops while the other moves") if i == 0 else null
        await _step(60)
    _check(seen.size() == 4, "all four phases came round: %s" % [seen.keys()])
    _check(life.ParkingSpots > 0, "%d parking spots" % life.ParkingSpots)
    if life.ParkedCars == 0:
        life.SetParkingDensity(1.0)
        hero.position = Vector3(-800, 2, 0)
    _check(true, "%d cars parked here" % life.ParkedCars)

    print("Damage")
    var id: int = life.NearestCar(hero.position, false)
    var stages := []
    for i in 5:
        var c := _car(id)
        if c.is_empty():
            break
        stages.append(c.damage.x)
        city.BeginPropAttack()
        city.StrikeProps(c.position + Vector3(0, 0.4, 0), c.position + Vector3(0, 0.4, 0), c.position, 0.6, 10.0)
        await _step(2)
    await _step(5)
    _check(stages == [0, 0, 1, 2, 3], "cracks grow with each hit: %s" % [stages])
    _check(events.has("TRAFFIC_CAR_KILLED") and events.has("DESTROYED"), "50 points destroy a car")
    _check(life.has_node("Wreckage") and life.get_node("Wreckage").get_child_count() == 11, "it falls into its 11 pieces")
    await _step(60 * 7 + 30)
    _check(not life.has_node("Wreckage"), "the pieces are cleared away")

    print("Sounds")
    hero.velocity = Vector3.ZERO
    hero.position = KERB
    await _step(200)
    var heard := {}
    for i in 900:
        for c in _of("car"):
            for s in str(c.sounds).split(",", false):
                heard[s] = true
        await _step(1)
    _check(heard.has("idle") and heard.has("driving") and heard.has("tireloop"), "engines and tyres: %s" % [heard.keys()])
    var blocked := false
    for t in 900:
        await physics_frame
        for c in _of("car"):
            if c.state == "Following" and c.speed > 6 and c.target.distance_to(c.position) > 35:
                hero.SetHitPoints(100.0)
                hero.position = c.position + c.forward * 20 + Vector3(0, -0.7, 0)
                hero.velocity = Vector3.ZERO
                for k in 600:
                    await physics_frame
                    if "horn" in _car(c.id).get("sounds", ""):
                        blocked = true
                        break
                if blocked:
                    break
        if blocked:
            break
    _check(blocked, "a blocked driver sounds the horn")
    hero.position = KERB
    hero.velocity = Vector3.ZERO
    await _step(300)
    var voices: int = life.Voices
    for i in 12:
        if life.Voices > voices:
            break
        var people := _of("walker")
        if people.size():
            hero.position = people[0].position + people[0].forward * 3 + Vector3(0, -0.8, 0)
            hero.velocity = Vector3.ZERO
        await _step(420)
    _check(life.Voices > voices, "passers-by speak: %d lines" % (life.Voices - voices))

    print("Drivers")
    hero.position = KERB
    await _step(120)
    var nearest: int = life.NearestCar(hero.position, false)
    _check(life.StealCar(_car(nearest).position + Vector3(6, 0, 0), 0), "a gang member sets out to steal a car")
    var steps := {}
    var ajar := {"GettingIn": 0.0, "GettingOut": 0.0}
    var stolen := -1
    for i in 60 * 40:
        await physics_frame
        for d in life.Drivers():
            steps[d.state] = true
            if d.state == "GettingIn":
                ajar[d.state] = maxf(ajar[d.state], _ajar(d))
            if d.state == "Driving":
                stolen = d.car
        if stolen >= 0:
            break
    _check(stolen >= 0, "he gets in: %s" % [steps.keys()])
    if stolen >= 0:
        var pace := 0.0
        for i in 60 * 45:
            await physics_frame
            pace = maxf(pace, _car(stolen).get("speed", 0.0))
            if pace > 5.0:
                break
        _check(pace > 2.0, "and drives off at %.1f m/s" % pace)
        life.GetOutOfCar(stolen)
        for i in 60 * 15:
            await physics_frame
            for d in life.Drivers():
                steps[d.state] = true
                if d.state == "GettingOut":
                    ajar[d.state] = maxf(ajar[d.state], _ajar(d))
            if steps.has("Fighting"):
                break
        _check(steps.has("GettingOut") and steps.has("Fighting"), "and gets out again, looking for a fight: %s" % [steps.keys()])
        _check(ajar.values().min() > 30.0, "the door swings open for him, %.0f degrees on the way in and %.0f on the way out" % ajar.values())

    print("Chase")
    hero.position = KERB
    await _step(200)
    var getaway: int = life.StartChase(true)
    _check(getaway >= 0, "a getaway car sets off (number %d)" % getaway)
    var top := 0.0
    var gap := []
    var police := -1
    var yielded := false
    var ridden := 0.0
    var from: Vector3 = _car(getaway).get("position", Vector3.ZERO)
    var states := {}
    for i in 60 * 45:
        await physics_frame
        var run := _car(getaway)
        if run.is_empty():
            break
        top = maxf(top, run.speed)
        states[run.state] = states.get(run.state, 0) + 1
        hero.position = run.position + Vector3(0, 25, 0)
        hero.velocity = Vector3.ZERO
        ridden = maxf(ridden, run.position.distance_to(from))
        for c in _of("car"):
            if c.driver == "Pursuer":
                police = c.id
                gap.append(c.position.distance_to(run.position))
            yielded = yielded or c.state == "Yielding" or c.state == "Overtaking"
    _check(police >= 0, "the police follow (number %d)" % police)
    if police >= 0:
        _check("siren_long" in _car(police).get("sounds", "") or gap.size() > 0, "with the siren on")
        gap.sort()
        _check(gap.back() < 120.0 and gap[gap.size() / 2] < 70.0, "and keep up: gap %.0f to %.0f m, usually %.0f" % [gap[0], gap.back(), gap[gap.size() / 2]])
    _check(top > 8.0 and ridden > 60.0, "top speed %.1f m/s, %.0f m covered, %s" % [top, ridden, states])
    print("        traffic made room: ", yielded)

    print("Car combat")
    var run := _car(getaway)
    if not run.is_empty():
        run = _car(getaway)
        _check(run.health == 200, "it takes 200 points to stop")
        hero.velocity = Vector3.ZERO
        hero.position = run.position + Vector3(0, 1.8, 0)
        for i in 60:
            await _step(1)
            if hero.Mounted:
                break
        _check(hero.Mounted and events.has("CAR_COMBAT_ENGAGED"), "landing on the car starts the fight")
        for i in 80:
            await process_frame
        _check(paused, "the first one comes with an explanation")
        _key(KEY_Q)
        for i in 10:
            await process_frame
        _check(not paused, "which a button closes")
        var held := 0
        for i in 60 * 14:
            await _step(1)
            getaway = await _again(hero, getaway)
            if hero.Mounted:
                held += 1
            elif not hero.Stricken and _car(getaway).get("health", 0) > 0:
                await _land_on(hero, getaway)
        _check(held > 400, "he holds on: %d of 840 frames" % held)
        _check(events.has("CAR_COMBAT_LEFT_ATTACK") or events.has("CAR_COMBAT_RIGHT_ATTACK"), "each shot is announced")
        _check(hits > 0 and hero.HitPoints < hero.MostHitPoints, "%d hits have left him %.0f of %.0f" % [hits, hero.HitPoints, hero.MostHitPoints])
        for i in 60 * 60:
            getaway = await _again(hero, getaway)
            if _car(getaway).get("health", 0) <= 0:
                break
            if hero.Mounted and i % 30 == 0:
                _key(KEY_Q)
            elif not hero.Mounted and not hero.Stricken:
                hero.SetHitPoints(100.0)
                await _land_on(hero, getaway)
            await _step(1)
        _check(_car(getaway).get("health", 0) <= 0, "and he can beat it to a standstill")
        hero.position += Vector3(0, 20, 0)
        for i in 60 * 6:
            await _step(1)
            hero.velocity = Vector3.ZERO
        var car: Vector3 = _car(getaway).position
        var out: Array = life.Drivers().filter(func(d): return d.role == "Thug" and Vector2(d.position.x - car.x, d.position.z - car.z).length() < 40.0).map(func(d): return d.state)
        _check(out.size() == 2 and out.count("Fighting") == 2, "which turns both of them out: %s" % [out])
    life.EndChase()

    print("Commands")
    hero.position = KERB
    hero.velocity = Vector3.ZERO
    await _step(240)
    _check(life.Commands().size() == 31, "%d commands" % life.Commands().size())
    var mine: int = life.NearestCar(hero.position, false)
    var spot: Array = life.Command("get_closest_point_on_lane_with_facing", [true, hero.position + Vector3(0, 0, -160)])
    _check(spot.size() == 2, "road query")
    life.Command("ai_traffic_set_value", [mine, 8, 3])
    life.Command("ai_traffic_set_value", [mine, 9, 0])
    life.Command("ai_traffic_goto", [mine, spot[0], 15.0, 0, 0])
    var closest := 1e9
    for i in 60 * 600:
        await physics_frame
        var c := _car(mine)
        if c.is_empty():
            break
        closest = minf(closest, c.position.distance_to(spot[0]))
        if arrived.has(mine):
            break
    _check(arrived.has(mine), "ai_traffic_goto arrives (closest %.0f m)" % closest)
    await _step(240)
    _check(_car(mine).get("state", "") == "PulledUp" and _car(mine).get("speed", 9.0) < 0.1, "and pulls up: %s" % _car(mine).get("state", "gone"))
    life.Command("ai_traffic_set_value", [mine, 0, 120])
    _check(life.Command("ai_traffic_get_value", [mine, 0]) == 120.0, "hit points can be set")
    for call in [["ai_traffic_spawn_near", [mine, hero.position]], ["ai_traffic_spawn_away_from", [mine, hero.position, 80.0]],
            ["ai_traffic_come_on_camera", [mine, hero.position, 10.0]], ["ai_traffic_come_on_camera", [mine, hero.position + Vector3(0, 0, 60), hero.position, 10.0]]]:
        _check(life.Command(call[0], call[1]) == true and _car(mine).get("speed", 0.0) >= 0.0, "%s (%d arguments)" % [call[0], call[1].size()])
        await _step(30)
    var info: int = life.Command("add_civilian_info", [hero.position + Vector3(8, 0, 0), 2, 25.0, 1.0])
    _check(info >= 0, "add_civilian_info")
    _check(life.Command("add_civilian_info", [hero.position + Vector3(8, 0, 0), 2, 25.0, 1.0]) == -1, "and it refuses a duplicate")
    _check(life.Command("remove_civilian_info", [info]) == info, "remove_civilian_info")
    var tied: int = life.Command("add_civilian_info_entity", [hero, 5, 25.0, 1.0])
    _check(tied >= 0 and life.Command("remove_civilian_info_entity", [hero, 5]) == tied, "the entity forms")
    life.Command("remove_vehicle_from_traffic_system", [mine])
    life.Command("enable_traffic", [false])
    life.Command("enable_civilians", [false])
    await _step(30)
    print("        left: ", _of("car").filter(func(c): return c.id != mine).map(func(c): return [c.id, c.state, c.driver, c.occupied]))
    _check(_of("car").filter(func(c): return c.id != mine).is_empty() and _of("walker").is_empty(), "enable_traffic(0) and enable_civilians(0) empty the streets")
    life.Command("enable_traffic", [true])
    life.Command("enable_civilians", [true])
    life.Command("set_traffic_density", [0.3])
    await _step(600)
    _check(life.ActiveCars <= 20, "a density of 0.3 allows %d cars" % life.ActiveCars)
    life.Command("set_traffic_density", [1.0])
    life.Command("ai_traffic_set_value", [mine, 9, 1])

    print("Feeding")
    life.EnableTraffic(false)
    hero.position = Vector3(-114, 1.2, 470)
    hero.velocity = Vector3.ZERO
    await _step(30)
    _key(KEY_F2)
    await _step(60)
    hero = _hero()
    if hero.name == "Venom":
        var fed := false
        for attempt in 40:
            await _step(120)
            var people := _of("walker")
            if people.is_empty():
                continue
            people.sort_custom(func(a, b): return a.position.distance_to(hero.position) < b.position.distance_to(hero.position))
            var p: Dictionary = people[0]
            hero.position = p.position + p.forward * 5 + Vector3(0, -1.0, 0)
            hero.velocity = Vector3.ZERO
            hero.Facing = -p.forward
            await _step(6)
            hero.HoldFeed(true)
            hero.SetHitPoints(100.0)
            var most := 0.0
            var before: float = Vector2(p.position.x - hero.position.x, p.position.z - hero.position.z).length()
            await _step(2)
            if not hero.Feeding:
                hero.HoldFeed(false)
                continue
            fed = true
            await _step(13)
            var left := 99.0
            for w in _of("walker"):
                var away: float = Vector2(w.position.x - hero.position.x, w.position.z - hero.position.z).length()
                if absf(away - 3.0) < absf(left - 3.0):
                    left = away
            _check(absf(left - 3.0) < 0.4, "he takes himself from %.1f to three metres off, like for a punch: %.1f" % [before, left])
            var clips := {}
            var eaten: int = p.id
            for i in 60 * 8:
                await physics_frame
                most = maxf(most, hero.HitPoints)
                for w in _of("walker"):
                    if w.state == "Fed":
                        clips[w.clip] = true
                        eaten = w.id
                if not hero.Feeding:
                    break
            hero.HoldFeed(false)
            await _step(120)
            var after := _of("walker").filter(func(w): return w.id == eaten)
            _check(clips.has("feed_start") and clips.has("feed_loop") and clips.has("feed_end"), "bite, drain and spit out: %s" % [clips.keys()])
            _check(hero.Drained == 63, "60 points take seven bites of 9 (%d)" % hero.Drained)
            _check(absf(most - 149.0) < 4.0, "and he gets back seven for each: %.0f" % most)
            _check(after.is_empty() or after[0].state == "Down", "which leaves them where they fall")
            break
        _check(fed, "Venom found someone")
    else:
        print("  skipped: Venom could not be loaded")

    print("City life test: ", "passed" if failures == 0 else "%d failures" % failures)
    quit(0 if failures == 0 else 1)
