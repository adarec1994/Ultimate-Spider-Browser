extends RefCounted

const UP := Vector3.UP
var root_offset := UP * 0.81
var contact := Vector3.ZERO
var normal := Vector3.ZERO
var start := Vector3.ZERO
var launch := Vector3.ZERO
var carry := Vector3.ZERO
var gravity := 0.0
var duration := 0.0
var elapsed := 0.0
var crawling := false
var roof_exit := false
var grounded := false
var shot_time := 0.0
var release_time := 0.0
var travel := 0.0
var state: StringName
var departure := Vector3.ZERO
var direction := Vector3.ZERO
var goal := Vector3.ZERO
var clearance := 0.0
var jump_queued := false
var momentum := Vector3.ZERO
var flight_velocity := Vector3.ZERO

static func actor_aim(body) -> Vector3:
    if body.wall != Vector3.ZERO:
        return body.facing.slide(body.wall).normalized()
    return body.facing.slide(UP).normalized()

func _tangent_offset(body, center: Vector3, axis: Vector3) -> Vector3:
    var half := axis * 0.5
    var pos: Dictionary = body._ray(center, center + half)
    var neg: Dictionary = body._ray(center, center - half)
    if not pos and not neg:
        pos = body._ray(center - axis * 0.15, center + half)
        neg = body._ray(center + axis * 0.15, center - half)
    if pos and neg:
        return Vector3.INF
    if pos:
        return pos.position - half - center
    if neg:
        return neg.position + half - center
    return Vector3.ZERO

func _usable(body, hit: Dictionary) -> bool:
    if not hit or hit.position.y < -10000.0:
        return false
    var n: Vector3 = hit.normal
    if n.is_zero_approx():
        return false
    if not crawling and hit.position.y <= -3.0 and n.y <= 0.732421875:
        var above: Vector3 = hit.position + n * 0.025
        if body.get_parent().HasOceanAt(above) and not body._ray(above, above + UP * 22.0):
            return false
    var reference := Vector3.RIGHT if absf(n.y) > 0.99 else UP
    var tangent := n.cross(reference).normalized()
    var center: Vector3 = hit.position + n * 0.025
    var shift := _tangent_offset(body, center, tangent)
    if not shift.is_finite():
        return false
    shift += _tangent_offset(body, center, tangent.cross(n))
    if not shift.is_finite():
        return false
    if not shift.is_zero_approx():
        var point := center + shift
        if not body._ray(point, point - n * 0.1):
            return false
        hit.position += shift
    return true

func _select(body, hit: Dictionary) -> bool:
    if not _usable(body, hit):
        return false
    contact = hit.position
    normal = hit.normal
    return true

func _search(body, aim: Vector3, reach: float) -> bool:
    var end := start + aim * minf(reach, 100.0)
    var direct: Dictionary = body._ray(start, end)
    if direct:
        return _select(body, direct)
    var side := UP.cross(aim).normalized()
    var down := side.cross(aim).normalized()
    for offset in [down, -down, side, -side]:
        if _select(body, body._ray(start, start.move_toward(end + offset, 100.0))):
            return true
    if grounded:
        var raised := start + UP
        for step in [2.0, 3.0]:
            if _select(body, body._ray(raised, raised.move_toward(end + down * step, 100.0))):
                return true
    else:
        for key in ["web_zip_angle1", "web_zip_angle2"]:
            var angle := deg_to_rad(body.tuning.get(key, 15.0 if key.ends_with("1") else 30.0))
            var target := end + (aim * cos(angle) + down * sin(angle)) * reach
            if _select(body, body._ray(start, start.move_toward(target, 100.0))):
                return true
    return false

func _wall_point(t: float) -> Vector3:
    return start.lerp(goal, t) + departure * (4.0 * t * (1.0 - t) * clearance)

func _clear_path(body) -> bool:
    var steps := 1 if clearance == 0.0 else 12
    var pose: Transform3D = body.global_transform
    for i in range(1, steps + 1):
        var next := _wall_point(float(i) / steps) - root_offset
        if body.test_move(pose, next - pose.origin):
            return false
        pose.origin = next
    return true

func _wall_target(body, end: Vector3, at_roof := false) -> bool:
    var hit: Dictionary = body._ray(end + departure, end - departure * 2.0)
    if not hit or hit.normal.dot(departure) < 0.75:
        return false
    if not _usable(body, hit) or (hit.position - start).dot(direction) < (0.75 if at_roof else 4.0):
        return false
    goal = hit.position + hit.normal * (body.get_node("Collider").shape.radius + 0.03)
    for bow in [0.0, 0.4, 0.85, 1.35, 2.0]:
        clearance = bow
        if _clear_path(body):
            contact = hit.position
            normal = hit.normal
            roof_exit = at_roof
            return true
    return false

func _along_wall(body, aim: Vector3) -> bool:
    var reach: float = body.tuning.get("web_zip_from_crawl_max_length", 20.0)
    departure = body.wall.normalized()
    direction = aim.slide(departure).normalized()
    if direction.is_zero_approx() or (direction.y < -0.2 and body.is_on_floor()):
        direction = UP.slide(departure).normalized()
    if _wall_target(body, start + direction * reach):
        return true
    if direction.y > 0.8:
        var inside := start - departure
        var top: Dictionary = body._ray(inside + direction * reach, inside)
        if top and top.normal.y > 0.73 and top.position.y > start.y + 1.5:
            var edge: Vector3 = start + direction * ((top.position.y - start.y - 0.62) / direction.y)
            if _wall_target(body, edge, true):
                return true
    var obstacle: Dictionary = body._ray(start, start + direction * reach)
    if obstacle:
        var behind: Vector3 = obstacle.position + obstacle.normal
        if start.distance_squared_to(behind) > 4.0 and _wall_target(body, behind):
            return true
    var back := start - departure
    var edge_hit: Dictionary = body._ray(back + direction * reach, back)
    if edge_hit:
        var distance: float = (edge_hit.position - start).dot(direction) - 0.5
        if distance >= 4.0 and _wall_target(body, start + direction * distance):
            return true
    return false

func wall_frame() -> Basis:
    var first := Basis.looking_at(direction, departure)
    var last := Basis.looking_at(direction.slide(normal).normalized(), normal)
    return first.slerp(last, travel / duration).orthonormalized()

func strand_active() -> bool:
    return elapsed + 0.00001 >= shot_time and (crawling or elapsed + 0.00001 < release_time)

func _target(body, aim: Vector3) -> bool:
    var tuning: Dictionary = body.tuning
    if crawling:
        return _along_wall(body, aim)
    return _search(body, aim, tuning.get("web_zip_max_length", 40.0))

func begin(body, aim: Vector3, takeoff := false) -> bool:
    var tuning: Dictionary = body.tuning
    if not tuning.get("loco_allow_web_zip", true):
        return false
    if body.wall == Vector3.ZERO:
        aim = aim.slide(UP).normalized()
        if aim.is_zero_approx():
            return false
    root_offset = body.root_offset
    start = body.global_position + root_offset
    crawling = body.wall != Vector3.ZERO
    roof_exit = false
    grounded = (body.is_on_floor() or takeoff) and not crawling
    if not _target(body, aim):
        return false
    elapsed = 0.0
    travel = 0.0
    jump_queued = false
    state = &"CrawlToZip" if crawling else (&"ZipJumpPull" if grounded else &"FallZipJump")
    var times: PackedFloat32Array = body.motion.action_times(state)
    shot_time = times[0] if not times.is_empty() else 0.1
    release_time = times[-1] if times.size() > 1 else (0.6 if crawling else 0.4)
    if crawling and tuning.get("has_tentacle_zip", false) and times.size() == 1:
        release_time = times[0]
        var clip: Animation = body.motion.clip_for(state)
        var cues: PackedStringArray = clip.get_meta("cue_names", PackedStringArray())
        var markers: PackedFloat32Array = clip.get_meta("cue_times", PackedFloat32Array())
        var shot := cues.find("zip")
        shot_time = markers[shot] if shot >= 0 and shot < markers.size() else 0.1
    var delta := contact - start
    var flat := delta.slide(UP)
    var incoming: Vector3 = body.takeoff_velocity if takeoff else body.velocity
    incoming = incoming.slide(UP).limit_length(30.0)
    carry = Vector3.ZERO
    if crawling:
        var span := delta.length() / maxf(1.0, tuning.get("web_zip_speed", 30.0))
        duration = maxf(span * span, maxf(0.1, flat.length() / 30.0))
        launch = (goal - start) / duration
        gravity = 0.0
    elif grounded:
        var height: float = maxf(0.01, tuning.get("jump_zip_ground_height", 2.0))
        var distance: float = tuning.get("jump_zip_ground_distance", 20.0)
        gravity = 9.8 * tuning.get("physics_gravity_normal", 3.75)
        var rise := sqrt(2.0 * height * gravity)
        duration = 2.0 * rise / gravity
        momentum = incoming
        launch = aim * (distance / duration) + UP * rise + momentum
    else:
        momentum = incoming.limit_length(10.0)
        carry = incoming.limit_length(flat.length() / maxf(release_time, 0.01))
        carry.y = clampf(body.velocity.y, 0.0, 10.0)
        launch_velocity(body)
    return true

func launch_velocity(body) -> Vector3:
    if grounded or crawling:
        return launch
    var tuning: Dictionary = body.tuning
    var delta: Vector3 = contact - (body.global_position + root_offset)
    gravity = 9.8 * tuning.get("physics_gravity_normal", 3.75)
    var apex := maxf(delta.y + tuning.get("web_zip_arc_height", 4.0), 0.5)
    var rise := sqrt(2.0 * gravity * apex)
    duration = rise / gravity + sqrt(2.0 * (apex - delta.y) / gravity)
    var distance: float = tuning.get("web_zip_distance_limit", 30.0)
    launch = delta.slide(UP).limit_length(distance) / duration + UP * rise + momentum
    return launch

func can_recast(velocity: Vector3) -> bool:
    return not crawling and travel > 0.0 and -velocity.y > 0.2 * velocity.slide(UP).length()

func advance(body, steering: Vector3, dt: float) -> Vector3:
    elapsed += dt
    var before := travel
    if elapsed <= release_time + 0.000001:
        return carry * clampf(1.0 - (elapsed - dt * 0.5) / maxf(release_time, 0.001), 0.0, 1.0)
    if before == 0.0:
        flight_velocity = launch_velocity(body)
    travel = clampf(elapsed - release_time, 0.0, duration)
    if travel <= before:
        return Vector3.ZERO
    if crawling:
        return (_wall_point(travel / duration) - _wall_point(before / duration)) / dt
    var flight_dt := travel - before
    var previous_y := flight_velocity.y
    flight_velocity = body.air.step(body, flight_velocity, steering, flight_dt)
    var average := flight_velocity
    average.y = (previous_y + flight_velocity.y) * 0.5
    return average * (flight_dt / dt)
