extends "res://src/Player/Melee.gd"

var _family: StringName

func _start(body, button: StringName, direction: Vector3) -> void:
    _air = not body.is_on_floor()
    if button == &"Grab":
        state = &"GrabOutOfRange"
        combo = 0
    elif button in [&"CrawlClaw", &"CrawlTentacle"]:
        state = button
        combo = 0
    elif _air:
        state = &"JPunch" if button == &"Punch" else &"JTentacle"
        combo = 0
    else:
        var claw := button == &"Punch"
        var count := 3 if claw else 5
        var family := "Claw" if claw else "Tentacle"
        combo = combo % count + 1 if _family == button else 1
        if combo == 1 and body.velocity.slide(Vector3.UP).length() > 4.0:
            family += "Step"
        state = family + str(combo)
    _family = button
    var clip: Animation = body.motion.clip_for(state)
    if clip == null:
        reset()
        return
    if not direction.is_zero_approx() and not button.begins_with("Crawl"):
        body.facing = direction.normalized()
    _chains = clip.get_meta("chain_times", PackedFloat32Array())
    if _chains.is_empty():
        _chains = PackedFloat32Array([clip.length])
    _time = -0.0001
    _window = false
    stride = body.motion.stride_speed(state, 0.0) * RATE
    body._play_once(state, clip.length / RATE)
    body.motion.snap(state)
