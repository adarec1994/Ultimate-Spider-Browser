extends RefCounted

const UP := Vector3.UP
const PERIOD := 1.0 / 30.0
var frame := Basis.IDENTITY
var launch_yaw := 0.0
var _history := PackedFloat32Array()
var _index := 0
var _filled := 0.0
var _rules: Dictionary

func _init(rules: Dictionary) -> void:
    _rules = rules
    _history.resize(30)

func choose(group: String, inputs: Dictionary, previous := "", roll := -1.0) -> StringName:
    for rule in _rules[group]:
        if rule.previous != "" and rule.previous != previous:
            continue
        var parameters: PackedInt32Array = rule.parameters
        var bounds: PackedFloat32Array = rule.bounds
        var matches := true
        for i in parameters.size():
            var value: float = inputs.get(parameters[i], 0.0)
            if value < bounds[2 * i] or value > bounds[2 * i + 1]:
                matches = false
                break
        if matches:
            if roll < 0.0:
                roll = randf() if rule.choices.size() > 1 else 0.0
            for state in rule.choices:
                roll -= float(rule.choices[state])
                if roll <= 0.0:
                    return state
    push_error("Missing mounted animation for " + group)
    return &"Swing_Cycle_A"

func launch(heading: Vector3, velocity: Vector3, arm: Vector3, ground: bool) -> StringName:
    if heading.slide(UP).length_squared() < 0.0001:
        heading = Vector3.FORWARD
    frame = Basis.looking_at(heading, UP)
    var travel := velocity.slide(UP)
    if travel.is_zero_approx():
        travel = heading
    launch_yaw = -rad_to_deg(travel.signed_angle_to(arm.slide(UP), UP))
    return choose("Swing_Launch", {13: launch_yaw}, "Jump_To_Swing" if ground else "")

func orient(pull: Vector3, velocity: Vector3, elapsed: float) -> void:
    var up := pull.normalized() if pull.length_squared() >= 0.01 else UP
    var tangent := velocity.slide(up)
    if tangent.length_squared() < 0.0001:
        tangent = -frame.z.slide(up)
    if tangent.length_squared() < 0.0001:
        tangent = up.cross(frame.x)
    var target := Basis.looking_at(tangent.normalized(), up)
    var amount := elapsed * elapsed if elapsed < 1.0 else 0.5
    var forward := -frame.slerp(target, amount).z.slide(up)
    frame = Basis.looking_at(forward.normalized(), up) if forward.length_squared() > 0.0001 else target

func wall_pose(normal: Vector3, gap: float, speed: float) -> StringName:
    if gap < 1.2 and speed < 10.0:
        if UP.cross(normal).dot(-frame.z) < 0.0:
            return &"SwingToStickyHangRight"
        return &"SwingToStickyHangLeft"
    if speed > 10.0:
        var bearing := rad_to_deg(atan2(normal.dot(frame.x), normal.dot(-frame.z)))
        if absf(bearing) >= 45.0 and absf(bearing) <= 135.0:
            return &"SwingBounceRight" if bearing > 0.0 else &"SwingBounceLeft"
    return &""

func angle() -> float:
    var arc := acos(clampf(frame.z.y, -1.0, 1.0))
    return rad_to_deg(fposmod(-arc if frame.y.y <= 0.0 else arc, TAU))

func exit_pose(height: float, elapsed: float) -> StringName:
    return choose("Jump_From_Swing", {10: angle(), 17: elapsed, 106: height})

func sample(degrees: float, dt: float, entering: bool) -> float:
    if entering:
        _history.fill(degrees)
        _index = 0
        _filled = 0.0
    while dt >= 0.0005:
        if _filled >= PERIOD - 0.000001:
            _index = (_index + 1) % _history.size()
            _filled = 0.0
        var part := minf(dt, PERIOD - _filled)
        _filled += part
        _history[_index] = lerpf(_history[_index], degrees, part / _filled)
        dt -= part
    var total := 0.0
    for value in _history:
        total += value
    return total / _history.size()

static func pose(degrees: float) -> float:
    if degrees < 22.5:
        return 12.0 + maxf(degrees, 0.0) / 45.0
    if degrees < 180.0:
        return degrees / 22.5
    return 8.0 + (degrees - 180.0) / 45.0
