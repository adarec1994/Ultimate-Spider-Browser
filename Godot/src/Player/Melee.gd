extends RefCounted

const RATE := 4.0 / 3.0
const FOLLOW_UP := 0.30
var pending: Array[StringName] = []
var state: StringName
var combo := 0
var stride := 0.0
var _grace := 0.0
var _air := false
var _time := 0.0
var _window := false
var _chains := PackedFloat32Array()
var _whoosh := PackedFloat32Array()
var _voice := PackedFloat32Array()
var _tags := PackedStringArray()
var _times := PackedFloat32Array()
var _active: Dictionary = {}
var _attack := Vector2.ZERO
const CHAINS := {"UPLEFTTENT": "UpLeftTent", "UPRIGHTTENT": "UpRightTent",
    "LOWLEFTTENT": "LowLeftTent", "LOWRIGHTTENT": "LowRightTent"}

func press(button: StringName) -> void:
    if pending.size() < 2:
        pending.append(button)

func reset() -> void:
    pending.clear()
    state = &""
    combo = 0
    _grace = 0.0
    stride = 0.0

func _start(body, button: StringName, direction: Vector3) -> void:
    _air = not body.is_on_floor()
    if _air:
        combo = 0
        state = "Air%sNoTarget" % button
    else:
        combo = combo % 5 + 1
        var reach := "Medium" if body.velocity.slide(Vector3.UP).length() > 4.0 else "Close"
        state = "%s%d%s" % [button, combo, reach]
    var clip: Animation = body.motion.clip_for(state)
    if not clip:
        reset()
        return
    if not direction.is_zero_approx():
        body.facing = direction.normalized()
    _chains = clip.get_meta("chain_times", PackedFloat32Array())
    _whoosh = clip.get_meta("whoosh_times", PackedFloat32Array())
    _voice = clip.get_meta("voice_times", PackedFloat32Array())
    if _chains.is_empty():
        var hits: PackedFloat32Array = clip.get_meta("attack_times", PackedFloat32Array())
        _chains = PackedFloat32Array([minf(hits[-1] + 0.1, clip.length) if not hits.is_empty() else clip.length])
    _time = -0.0001
    _window = false
    stride = body.motion.stride_speed(state, 0.0) * RATE
    body._play_once(state)
    body.action_time = clip.length / RATE

func step(body, direction: Vector3, dt: float) -> void:
    if body.line != body.Web.NONE or body.wall != Vector3.ZERO or body.jump_delay > 0.0:
        reset()
        return
    if state != &"":
        if body.action != state:
            reset()
            return
        if body.action_time > 0.000001:
            if _window and not pending.is_empty():
                _start(body, pending.pop_front(), direction)
                return
            if _air or direction.is_zero_approx() or _time < _chains[0] or not pending.is_empty():
                return
            body.action_time = 0.0
        state = &""
        _grace = FOLLOW_UP
    else:
        _grace -= dt
        if _grace <= 0.0 or not body.is_on_floor():
            combo = 0
    if not pending.is_empty():
        _start(body, pending.pop_front(), direction)

func _crossed(events: PackedFloat32Array, now: float) -> bool:
    for t in events:
        if _time < t and t <= now:
            return true
    return false

func sample(body) -> void:
    var now: float = body.motion.playback.get_current_play_position() + 0.00001
    _window = _crossed(_chains, now) or (_air and now >= _chains[0])
    if _crossed(_whoosh, now):
        body._cue("Whoosh")
    if _crossed(_voice, now):
        body._cue("Exert")
    if now >= _chains[0]:
        stride = 0.0
    _contacts(body, now)
    _time = now

func _point(rig: Skeleton3D, limb: String) -> Vector3:
    var chain: String = CHAINS.get(limb.get_slice("_", 0), "")
    if not chain.is_empty():
        var tentacle := rig.get_node_or_null(chain) as Node3D
        if not tentacle:
            return Vector3.INF
        return tentacle.global_transform * Vector3(tentacle.get("Point" + limb.get_slice("_", 1)))
    var bone := rig.find_bone(limb.to_lower().trim_prefix("bip01 ").replace(" ", "_").replace("toe0", "toe"))
    if bone < 0:
        return Vector3.INF
    return rig.global_transform * rig.get_bone_global_pose(bone).origin

func _contacts(body, now: float) -> void:
    var city: Node = body.get_parent()
    if _time < 0.0:
        _active.clear()
        _attack = body.attacks.get(state, Vector2.ZERO)
        if state == &"GrabOutOfRange" or not city.has_method("BeginPropAttack"):
            _attack = Vector2.ZERO
        if _attack.is_zero_approx():
            return
        var clip: Animation = body.motion.clip_for(state)
        _tags = clip.get_meta("strike_tags", PackedStringArray())
        _times = clip.get_meta("strike_times", PackedFloat32Array())
        city.BeginPropAttack()
    if _attack.is_zero_approx():
        return
    var closing: Array[String] = []
    for i in _times.size():
        if _time < _times[i] and _times[i] <= now:
            var limb := _tags[i].substr(1)
            if _tags[i][0] == "!" and _active.has(limb):
                continue
            if _tags[i][0] != "-":
                _active[limb] = Vector3.INF
            if _tags[i][0] != "+":
                closing.append(limb)
    var origin: Vector3 = body.global_position + body.visual.global_basis.y * 1.0
    for limb in _active:
        var point := _point(body.rig, limb)
        if not point.is_finite():
            continue
        var previous: Vector3 = _active[limb]
        city.StrikeProps(origin, previous if previous.is_finite() else point, point, _attack.y, _attack.x)
        if limb.ends_with(" HAND") and body.is_on_floor():
            var reach := (point - origin).slide(body.visual.global_basis.y)
            if reach.dot(body.facing) > 0.75:
                var inside := origin + reach.normalized() * 0.75
                city.StrikeProps(origin, point, inside, minf(_attack.y, 0.8), _attack.x)
        _active[limb] = point
    for limb in closing:
        _active.erase(limb)
