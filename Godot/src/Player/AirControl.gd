extends RefCounted

enum Mode { FALL, JUMP, DOUBLE, WALL, SWING, GROUND_ZIP, AIR_ZIP, SUPER }

const UP := Vector3.UP
var mode := Mode.FALL
var strength := 0.4
var gravity_scale := 0.0
var _ramp := 0.0
var _feedback := Vector3.ZERO
var _drag := 0.0
var _jump_released := false
var _falling := false

func begin(next: Mode = Mode.FALL) -> void:
    mode = next
    _feedback = Vector3.ZERO
    _drag = 0.0
    _jump_released = false
    _falling = false
    gravity_scale = 0.0
    _ramp = 0.0
    match mode:
        Mode.FALL:
            strength = 0.4
        Mode.WALL:
            strength = 0.4
            _ramp = 0.5
        Mode.GROUND_ZIP:
            strength = 0.0
        Mode.AIR_ZIP:
            strength = 0.0
            _ramp = 2.0
        _:
            strength = 1.0

func _steer(body, flat: Vector3, direction: Vector3, dt: float) -> Vector3:
    var tuning: Dictionary = body.tuning
    strength = minf(1.0, strength + _ramp * dt)
    if direction.is_zero_approx():
        flat += _feedback.limit_length(tuning.get("jets_decay_limit", 0.5))
        _feedback *= tuning.get("jets_decay_coeff", 0.6)
    else:
        var impulse := direction.normalized() * (35.0 * strength * dt)
        _feedback = (_feedback * float(tuning.get("jets_force_feedback", 0.6)) - impulse).limit_length(
            tuning.get("jets_force_limit", 2.0))
        flat = (flat + impulse).limit_length(maxf(8.0, flat.length()))
        if body.is_on_wall():
            var normal: Vector3 = body.get_wall_normal().slide(UP).normalized()
            if flat.dot(normal) < 0.0:
                flat = flat.slide(normal)
    if flat.length_squared() > 33.0 * 33.0:
        _drag += (2.3 + 0.25 * _drag) * dt
        flat = flat.move_toward(Vector3.ZERO, _drag)
    else:
        _drag = 0.0
    return flat

func step(body, velocity: Vector3, direction: Vector3, dt: float) -> Vector3:
    var tuning: Dictionary = body.tuning
    var flat := velocity.slide(UP)
    var vertical := velocity.y
    if mode in [Mode.JUMP, Mode.DOUBLE, Mode.WALL, Mode.SUPER]:
        var held: bool = body.controls.swing != 0 if mode == Mode.SUPER else (
            Input.is_physical_key_pressed(KEY_SPACE) or Input.is_joy_button_pressed(0, JOY_BUTTON_A))
        if not held:
            _jump_released = true
        if _jump_released and vertical > -float(tuning.get("jump_mario_peak", 0.0)):
            vertical -= float(tuning.get("jump_mario_power", 45.0)) * dt
            flat *= 1.0 - 0.5 * dt
    flat = _steer(body, flat, direction, dt)
    if vertical < 0.0 and not _falling:
        _falling = true
        gravity_scale = tuning.get("jump_gravity_peak", 2.0)
    if _falling:
        gravity_scale = move_toward(gravity_scale, tuning.get("jump_gravity_fall", 3.78),
            float(tuning.get("jump_gravity_mod_speed", 8.5)) * dt)
    else:
        gravity_scale = tuning.get("jump_gravity_initial", 3.0)
    return flat + UP * maxf(-68.0, vertical - 9.8 * gravity_scale * dt)
