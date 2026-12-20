extends AnimationTree

var graph := AnimationNodeStateMachine.new()
var playback: AnimationNodeStateMachinePlayback
var selected: StringName
var _player: AnimationPlayer
var _clips: Dictionary = {}
var _columns := 12
var _lead: Dictionary = {}
const SWING_BLEND := "parameters/Swing_Cycle_A/Poses/blend_position"

func _leaf(clip: StringName) -> AnimationNodeAnimation:
    var node := AnimationNodeAnimation.new()
    node.animation = clip
    return node

func _insert(state: StringName, node: AnimationRootNode) -> void:
    var i := _clips.size()
    graph.add_node(state, node, Vector2(340 + (i % _columns) * 320, 100 + floori(i / float(_columns)) * 110))

func _link(source: StringName, target: StringName, fade: float) -> void:
    if graph.has_transition(source, target):
        return
    var edge := AnimationNodeStateMachineTransition.new()
    edge.xfade_time = _lead.get(source, fade) if target == &"Swing_Cycle_A" else fade
    edge.reset = true
    graph.add_transition(source, target, edge)

func _swing_cycle(poses: AnimationNodeBlendSpace1D, clips: PackedStringArray) -> AnimationNodeBlendTree:
    poses.max_space = 13.0
    poses.add_blend_point(_leaf(clips[0]), 12.0, -1, &"wrap0")
    poses.add_blend_point(_leaf(clips[2]), 13.0, -1, &"wrap2")
    var cycle := AnimationNodeBlendTree.new()
    cycle.add_node("Poses", poses, Vector2(-320, 100))
    cycle.add_node("Hold", AnimationNodeTimeScale.new(), Vector2(50, 100))
    cycle.connect_node("Hold", 0, "Poses")
    cycle.connect_node("output", 0, "Hold")
    return cycle

func configure(bindings: Dictionary, transitions: Dictionary, swing_rules: Dictionary) -> void:
    for state in swing_rules.get("lead_frames", {}):
        _lead[state] = swing_rules.lead_frames[state] / 30.0
    for rule in swing_rules.get("Swing_Launch", []):
        for state in rule.choices:
            _lead[state] = _lead["Swing_Launch"]
    _player = get_node(anim_player)
    callback_mode_process = AnimationMixer.ANIMATION_CALLBACK_MODE_PROCESS_MANUAL
    var used := {}
    for state in bindings:
        var value = bindings[state]
        if value is PackedStringArray:
            var blend := AnimationNodeBlendSpace1D.new()
            blend.min_space = 0.0
            blend.max_space = value.size() - 1
            blend.sync = true
            for i in value.size():
                blend.add_blend_point(_leaf(value[i]), i, -1, value[i])
                used[value[i]] = true
            if state == "Swing_Cycle_A":
                _insert(state, _swing_cycle(blend, value))
            else:
                _insert(state, blend)
            _clips[state] = value[0]
        else:
            _insert(state, _leaf(value))
            _clips[state] = value
            used[value] = true
    for clip in _player.get_animation_list():
        if clip != "RESET" and not used.has(clip) and not graph.has_node(clip):
            _insert(clip, _leaf(clip))
            _clips[clip] = clip
    for state in transitions:
        for target in transitions[state]:
            if target != state:
                _link(state, target, 0.1)
    _link("Start", "idle", 0.0)
    tree_root = graph
    if graph.has_node("Swing_Cycle_A"):
        set("parameters/Swing_Cycle_A/Hold/scale", 0.0)
    active = true
    playback = get("parameters/playback")
    selected = &"idle"
    playback.start(selected)
    advance(0.0)

func clip_for(state: StringName) -> Animation:
    return _player.get_animation(_clips[state]) if _clips.has(state) else null

func duration(state: StringName) -> float:
    return _player.get_animation(_clips[state]).length if _clips.has(state) else 0.0

func stride_speed(state: StringName, fallback: float) -> float:
    if not _clips.has(state):
        return fallback
    var clip := _player.get_animation(_clips[state])
    return float(clip.get_meta("forward_distance", fallback * clip.length)) / clip.length

func action_times(state: StringName) -> PackedFloat32Array:
    if not _clips.has(state):
        return PackedFloat32Array()
    return _player.get_animation(_clips[state]).get_meta("action_times", PackedFloat32Array())

func end_root(state: StringName) -> Vector3:
    if not _clips.has(state):
        return Vector3.ZERO
    var clip := _player.get_animation(_clips[state])
    for track in clip.get_track_count():
        if clip.track_get_type(track) == Animation.TYPE_POSITION_3D and clip.track_get_path(track).get_subname(0) == "pelvis":
            return clip.position_track_interpolate(track, clip.length)
    return Vector3.ZERO

func snap(state: StringName) -> void:
    if not graph.has_node(state):
        return
    playback.start(state)
    selected = state
    advance(0.0)

func time_to_cycle(state: StringName) -> float:
    return maxf(0.0, duration(state) - _lead.get(state, 0.0))

func step(state: StringName, delta: float, speed := 1.0, blend := 0.0, strike := false) -> void:
    if not graph.has_node(state):
        state = &"idle"
    if state != selected and state in [&"Crawl_R", &"Crawl_L"] and selected in [&"Crawl_R", &"Crawl_L", &"Crouch_to_Crawl"]:
        snap(state)
    if state != selected:
        var fade := 0.07 if state.begins_with("Crawl_") else 0.105
        _link(selected, state, 0.05 if strike else fade)
        playback.travel(state)
        selected = state
        if strike:
            advance(0.0)
    if state == &"Swing_Cycle_A":
        set(SWING_BLEND, blend)
    elif state == &"Wall_Run":
        set("parameters/Wall_Run/blend_position", blend)
    advance(delta * speed)
    if strike and playback.get_current_node() != state:
        snap(state)
