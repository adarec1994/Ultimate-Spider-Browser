extends RefCounted

const UP := Vector3.UP
const ANCHOR_MASK := 1
const NEAR := 9.01
const FAR := 75.01
const ANGLE_FORWARD := 0.6983062
const ANGLE_SIDE := 0.87283915
const MIN_LENGTH := 5.0
const GRAVITY := 9.8
var contact := Vector3.ZERO
var normal := Vector3.UP
var _taking_slack := true
var _settled := false
var _reel_time := 0.0
var pivot := Vector3.ZERO
var length := 0.0
var clearance_length := 0.0
var elapsed := 0.0
var cooldown := 0.0
var reeling := false
var _params: Dictionary

func _target(origin: Vector3, direction: Vector3, camera_forward: Vector3) -> Vector3:
    var angle := acos(clampf(absf(direction.dot(camera_forward)), 0.0, 1.0))
    var side := 1.0 - pow(1.0 - angle / (PI * 0.5), 2.0)
    var reach := lerpf(55.0, 35.0, side)
    var elevation := lerpf(ANGLE_FORWARD, ANGLE_SIDE, side)
    var height := origin.y + 2.0
    if height + reach * (sin(elevation) - 1.0) < 1.5:
        reach = clampf((height - 1.5) * 0.7 / (1.0 - sin(elevation)), 35.0, 55.0)
        if height + reach * (sin(elevation) - 1.0) < 1.5:
            elevation = clampf(asin(clampf((1.5 - height + reach) / reach, -1.0, 1.0)), ANGLE_FORWARD, ANGLE_SIDE)
    return (direction * cos(elevation) + UP * sin(elevation)) * reach

func cast(body, origin: Vector3, direction: Vector3, camera_forward: Vector3) -> bool:
    var aim := _target(origin, direction, camera_forward)
    var floor_hit: Dictionary = body._ray(origin, origin - UP * 15.0)
    var floor_y: float = floor_hit.position.y if floor_hit else origin.y - 15.0
    var allowance := 15.0 if body.is_on_floor() else 10.0
    var surfaces: PackedVector3Array = body.get_parent().WebSurfaces(origin, origin + aim, ANCHOR_MASK)
    var best_drop := _pick(body, origin, aim, floor_y, allowance, surfaces)
    if best_drop <= 0.0:
        surfaces = _ray_contacts(body, origin, aim, direction)
        best_drop = _pick(body, origin, aim, floor_y, allowance, surfaces)
    if best_drop <= 0.0:
        return false
    _params = body.tuning
    _taking_slack = true
    _settled = false
    _reel_time = 0.0
    elapsed = 0.0
    reeling = false
    var span := origin.distance_to(pivot)
    clearance_length = minf(span, best_drop - 3.0)
    length = maxf(span - 0.5, lerpf(span, clearance_length, 0.25))
    return true

func _ray_contacts(body, origin: Vector3, aim: Vector3, direction: Vector3) -> PackedVector3Array:
    var surfaces := PackedVector3Array()
    var base_angle := asin(aim.normalized().y)
    for bearing in [0.0, -0.23, 0.23, -0.48, 0.48, -0.77, 0.77, -1.08, 1.08, -1.4, 1.4]:
        var flat := direction.rotated(UP, bearing)
        for offset in [0.0, -0.19, 0.19, -0.38, 0.38, -0.56, 0.57, -0.76]:
            var elevation := base_angle + float(offset)
            if elevation < 0.07 or elevation > 1.48:
                continue
            var ray := flat * cos(elevation) + UP * sin(elevation)
            var hit: Dictionary = body._ray(origin, origin + ray * FAR, ANCHOR_MASK)
            if hit:
                surfaces.append(hit.position)
                surfaces.append(hit.normal)
    return surfaces

func _pick(body, origin: Vector3, aim: Vector3, floor_y: float, allowance: float, surfaces: PackedVector3Array) -> float:
    var forward := aim.normalized()
    var best := INF
    var best_drop := 0.0
    for i in range(0, surfaces.size(), 2):
        var point := surfaces[i]
        var surface := surfaces[i + 1]
        var diff := point - origin - aim
        var score := diff.length_squared() * (2.0 - forward.dot(diff.normalized()))
        if score >= best:
            continue
        var candidate := point
        if absf(surface.y) < 0.5:
            candidate += surface * 5.0
        var arm := candidate - origin
        var radius := arm.length()
        if radius <= NEAR or radius >= FAR or candidate.y <= floor_y + 1.0 + NEAR:
            continue
        if arm.dot(forward) <= radius * cos(30.0):
            continue
        var low := Vector3(candidate.x, floor_y + 1.0, candidate.z)
        var below: Dictionary = body._ray(candidate + surface * 0.2, low + surface * 0.2)
        var drop: float = candidate.y - (below.position.y if below else low.y)
        if drop < NEAR or radius - drop > allowance:
            continue
        if body._ray(origin, point.move_toward(origin, 0.01), ANCHOR_MASK):
            continue
        if candidate != point and body._ray(origin, candidate, ANCHOR_MASK):
            continue
        normal = surface
        contact = point
        pivot = candidate
        best = score
        best_drop = drop
    return best_drop

func wrap(point: Vector3, gap: float) -> void:
    pivot = point
    length = gap
    clearance_length = minf(gap, clearance_length)
    _taking_slack = true
    _settled = false

var speed_level := 0

func _drag(v: Vector3, dt: float) -> Vector3:
    var speed := v.length()
    var excess: float = speed - _params.get("physics_swing_drag_min_speed_%d" % speed_level, 7.0 - speed_level)
    if excess < 0.01:
        return v
    var vertical: float = _params.get("physics_swing_drag_up_scale", 0.8) if v.y > 0.0 else _params.get("physics_swing_drag_down_scale", 1.1)
    var horizontal: float = _params.get("physics_swing_drag_horz_scale", 1.0)
    var weight := v.slide(UP).length() * excess / (speed * speed)
    var amount: float = excess * excess * _params.get("physics_swing_drag_%d" % speed_level, [0.042, 0.035, 0.03, 0.026][speed_level]) * lerpf(vertical, horizontal, weight)
    return v.move_toward(Vector3.ZERO, amount * dt)

func _adjust_length(body, origin: Vector3, span: float, climb: bool, dt: float) -> void:
    if _taking_slack and length > clearance_length + 0.01:
        var hit: Dictionary = body._ray(origin, origin - UP * 15.0)
        if hit:
            var target: float = clearance_length * _params.get("swing_ground_avoidance_height_multiplier", 1.0)
            var proximity := 1.0 - clampf((origin.y - hit.position.y) / maxf(0.01, target), 0.0, 1.0)
            length -= proximity * clampf(length - clearance_length, 0.1, 20.0) * 4.5 * dt
    else:
        _taking_slack = false
        if _settled:
            pivot = pivot.lerp(contact, 0.8 * dt)
        elif absf((origin - pivot).y) > span * 0.85 and length * 1.2 > span:
            _settled = true
    if not _settled and span + 0.1 < length:
        length = (length + span) * 0.5
    reeling = climb and length > MIN_LENGTH
    _reel_time = _reel_time + dt if reeling else 0.0
    if reeling:
        var rate := 11.0 if _reel_time < _params.get("reel_buttons_delay", 0.0) else 10.0
        length -= rate * dt
    length = maxf(length, MIN_LENGTH)

func advance(body, origin: Vector3, v: Vector3, move: Vector3, boost: bool, climb: bool, dt: float) -> Vector3:
    elapsed += dt
    var arm := origin - pivot
    var span := arm.length()
    if span < 0.01:
        return v
    var previous_length := length
    _adjust_length(body, origin, span, climb, dt)
    arm = origin - pivot
    span = arm.length()
    var down := arm.normalized()
    var up: Vector3 = body.swing_motion.frame.y
    var heading: Vector3 = -body.swing_motion.frame.z
    var drive := move.normalized()
    if move.length_squared() <= 0.01:
        drive = Vector3.ZERO
        if not _taking_slack:
            drive = heading * remap(clampf(elapsed, 0.0, 0.2), 0.0, 0.2, 0.6, 0.0)
    var tilt := up.slide(UP)
    var alignment := drive.dot(tilt.normalized() if tilt.length_squared() > 0.0001 else up)
    var gain := 1.0 + 0.5 * alignment
    var leverage := lerpf(1.0, 3.5, clampf((clearance_length - 15.0) / 45.0, 0.0, 1.0))
    var thrust := 20.0 if v.length() >= 15.0 else 20.0 * maxf(0.0, up.y)
    v += drive.slide(up) * gain * leverage * thrust * dt
    v.y -= GRAVITY * _params.get("physics_gravity_swing", 2.25) * dt
    var angle := acos(clampf(-down.y, -1.0, 1.0))
    var low := deg_to_rad(_params.get("boost_min_angle", -90.0))
    var high := deg_to_rad(_params.get("boost_max_angle", 90.0))
    if angle > high:
        cooldown = 0.0
    elif boost and cooldown <= 0.0:
        var taper := clampf((angle - low) / maxf(0.001, high - low), 0.0, 1.0)
        v += heading * _params.get("boost_force", 50.0) * (1.0 - taper * taper)
        cooldown = _params.get("boost_cooldown", 1.0)
        body._cue("LongLeap")
    v = _drag(v, dt)
    var limit := _radial_limit(span, previous_length, length, dt)
    var outward := v.dot(down)
    if outward > limit:
        v -= down * (outward - limit)
    return v

static func _radial_limit(span: float, before: float, after: float, dt: float) -> float:
    var free_speed := (before + 0.02 - span) / maxf(dt, 1.0 / 240.0)
    if free_speed < 0.0:
        free_speed = maxf(-50.0, free_speed * 0.3)
    return free_speed + (after - before) / dt

func jump_velocity(v: Vector3) -> Vector3:
    var speed := v.length()
    v.y = maxf(0.0, v.y * _params.get("jump_from_swing_y_bias", 1.0))
    v = v.normalized() * speed * _params.get("jump_from_swing_vel_mul", 1.0)
    var flat := v.slide(UP).length()
    if flat > 35.0:
        v *= 35.0 / flat
    var threshold: float = _params.get("web_swing_jump_nerf_threshhold", 0.4)
    if elapsed < threshold:
        v *= pow(elapsed / threshold, 2.0)
    return v
