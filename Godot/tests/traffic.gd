extends SceneTree

var life
var city
var failures := 0
const EYE := Vector3(-110, 7, 525)

func _initialize() -> void:
    _run.call_deferred()

func _check(ok: bool, message: String) -> void:
    if not ok:
        failures += 1
        if failures <= 12:
            push_error(message)

func _step(frames: int) -> void:
    for i in frames:
        await physics_frame

func _of(kind: String) -> Array:
    return life.Snapshot().filter(func(e): return e.kind == kind)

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
    _check(life.LaneCount == 2901 and life.CrossingCount == 429, "Road graph size")
    var camera: Camera3D = city.get_node("FlyCamera")
    camera.process_mode = Node.PROCESS_MODE_DISABLED
    camera.global_position = EYE
    camera.rotation = Vector3(-0.1, 0, 0)

    var seen := {}
    var moods := {}
    var last := {}
    var stuck := 0
    var pace := 0.0
    var walked := {}
    var switched := 0
    var overlaps := 0
    var fastest := 0.0
    var total := 0.0
    var samples := 0
    var peak := Vector2i.ZERO
    for frame in 60 * 150:
        await physics_frame
        if frame % 2400 == 2399:
            camera.rotation.y += 1.3
        var cars := _of("car")
        for car in cars:
            var id: int = car.id
            if car.speed < 0.1 and car.light == "Green":
                last[id] = last.get(id, 0) + 1
                if last[id] == 900:
                    stuck += 1
                    print("stuck ", car)
            else:
                last[id] = 0
            seen[car.state] = seen.get(car.state, 0) + 1
            fastest = maxf(fastest, car.speed)
            total += car.speed
            samples += 1
        peak = Vector2i(maxi(peak.x, cars.size()), peak.y)
        for i in cars.size():
            for j in range(i + 1, cars.size()):
                if cars[i].position.distance_to(cars[j].position) < 2.0:
                    overlaps += 1
                    if overlaps % 40 == 1:
                        print("overlap ", cars[i], cars[j])
        var people := _of("walker")
        peak.y = maxi(peak.y, people.size())
        for person in people:
            moods[person.state] = moods.get(person.state, 0) + 1
            pace += person.speed
            if walked.has(person.id) and walked[person.id] != person.lane:
                switched += 1
            walked[person.id] = person.lane
            _check(person.position.is_finite(), "Bad walker position")
    print("Car states ", seen)
    print("Walker moods ", moods, "  mean pace ", pace / maxi(moods.values().reduce(func(a, b): return a + b, 0), 1), "  lane switches ", switched)
    print("Peak cars/people ", peak, "  mean speed ", total / maxi(samples, 1), "  fastest ", fastest, "  stuck ", stuck, "  overlapping car-frames ", overlaps, " of ", samples)
    _check(peak.x >= 8 and peak.y >= 4, "Streets are nearly empty")
    _check(seen.has("Following") and seen.has("Waiting") or seen.has("Stopping"), "Cars never drive or stop")
    _check(seen.has("TurningOut") or seen.has("Entering"), "Cars never get through a crossing")
    _check(overlaps < samples * 0.01, "Cars overlap")
    _check(fastest < 35.0, "A car is too fast")

    camera.rotation.y = 0
    await _step(300)
    var people := _of("walker")
    _check(not people.is_empty(), "Nobody to frighten")
    if not people.is_empty():
        life.ReportDanger(people[0].position + Vector3(3, 0, 0))
        await _step(20)
        var scared := _of("walker").filter(func(e): return e.state in ["Fleeing", "Cowering"]).size()
        print("Frightened ", scared)
        _check(scared > 0, "Nobody reacts to danger")
        await _step(60 * 20)
        _check(_of("walker").any(func(e): return e.state == "Walking"), "Nobody calms down")
    print("Traffic test: ", "passed" if failures == 0 else "%d failures" % failures)
    quit(0 if failures == 0 else 1)
