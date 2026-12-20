extends RefCounted

const MOUSE := 1
const KEYBOARD := 2
const PAD := 4
const ALT_KEY := 8
var swing := 0
var shot := 0
var reel := 0
var latch_press := false
var pending := false
var zip := false
var throw_web := false
var _blocked_triggers := 0

func reset() -> void:
    swing = 0
    shot = 0
    reel = 0
    pending = false
    zip = false
    throw_web = false
    _blocked_triggers = 0
    if Input.get_joy_axis(0, JOY_AXIS_TRIGGER_RIGHT) > 0.35:
        _blocked_triggers |= 1
    if Input.get_joy_axis(0, JOY_AXIS_TRIGGER_LEFT) > 0.35:
        _blocked_triggers |= 2

func _button(right: bool, source: int, pressed: bool) -> void:
    var old := swing if right else shot
    var held := (old | source) if pressed else (old & ~source)
    if right:
        swing = held
        if swing == 0 and not latch_press:
            pending = false
    else:
        shot = held
    if old != 0 or held == 0:
        return
    if swing and shot:
        zip = true
        pending = false
        throw_web = false
    elif right:
        pending = not zip
    else:
        throw_web = not zip

func event(e: InputEvent) -> void:
    if e is InputEventKey and not e.echo:
        match e.physical_keycode:
            KEY_C: _button(true, KEYBOARD, e.pressed)
            KEY_V: _button(false, KEYBOARD, e.pressed)
            KEY_E, KEY_ALT:
                var source := KEYBOARD if e.physical_keycode == KEY_E else ALT_KEY
                reel = (reel | source) if e.pressed else (reel & ~source)
    elif e is InputEventMouseButton and e.button_index in [MOUSE_BUTTON_LEFT, MOUSE_BUTTON_RIGHT]:
        _button(e.button_index == MOUSE_BUTTON_RIGHT, MOUSE, e.pressed)
    elif e is InputEventJoypadButton and e.device == 0 and e.button_index == JOY_BUTTON_Y:
        reel = (reel | PAD) if e.pressed else (reel & ~PAD)
    elif e is InputEventJoypadMotion and e.device == 0 and e.axis in [JOY_AXIS_TRIGGER_LEFT, JOY_AXIS_TRIGGER_RIGHT]:
        var right: bool = e.axis == JOY_AXIS_TRIGGER_RIGHT
        var flag := 1 if right else 2
        if e.axis_value <= 0.35:
            _blocked_triggers &= ~flag
            _button(right, PAD, false)
        elif e.axis_value >= 0.65 and not (_blocked_triggers & flag):
            _button(right, PAD, true)
