extends "res://src/Player/SpiderMan.gd"

const VenomMelee := preload("res://src/Player/VenomMelee.gd")
var _preparing := false
var _super_flight := false
var _from_wall := false
var _launch_dir := Vector3.ZERO
var _launch_wall := Vector3.ZERO
var _launch_type := ""
var _jump_timer := 0.0

func _ready() -> void:
    if rig == null:
        process_mode = Node.PROCESS_MODE_DISABLED
        return
    hand = -1
    controls.latch_press = true
    melee = VenomMelee.new()
    wall_plant = 1.0
    motion.configure(states, transitions, {})
    _run_speed = motion.stride_speed(&"RUN", 12.6)
    _walk_speed = motion.stride_speed(&"Walk", 4.15)
    web.bind(self)
    camera_distance = 6.0
    distance = camera_distance

func _clear_input() -> void:
    super._clear_input()
    if _preparing:
        _preparing = false
        action_time = 0.0

func _respawn() -> void:
    _super_flight = false
    _from_wall = false
    super._respawn()

func _prepare_leap(direction: Vector3) -> void:
    if not (is_on_floor() or wall != Vector3.ZERO) or line != Web.NONE:
        return
    if not tuning.get("loco_allow_super_jump", false):
        return
    melee.reset()
    jump_delay = 0.0
    _preparing = true
    _launch_wall = wall
    _from_wall = wall != Vector3.ZERO
    if not _from_wall:
        _launch_dir = direction
        if not direction.is_zero_approx():
            facing = direction.normalized()
        _launch_type = "super_jump_run"
        _play_once("SuperJumpLaunch")
        var clip: Animation = motion.clip_for(action)
        var cues: PackedFloat32Array = clip.get_meta("cue_times", PackedFloat32Array())
        _jump_timer = cues[0] if not cues.is_empty() else 1.0 / 30.0
    elif direction.is_zero_approx():
        _launch_type = "super_jump_wall_idle"
        _launch_dir = UP
        _play_once("SuperJumpLaunch")
        _jump_timer = 1.0 / 30.0
    else:
        var move := _movement()
        var up := UP.slide(wall).normalized()
        _launch_dir = (up.cross(wall) * move.x - up * move.y).normalized()
        facing = _launch_dir
        var origin := global_position + root_offset
        var end := origin + _launch_dir * 7.0
        var supported := _ray(origin, end).is_empty() and not _ray(end, end - wall * 1.5).is_empty()
        _launch_type = "super_jump_wall" if supported else "instant_super_jump_wall"
        _play_once("SuperWallJumpPreLaunch" if supported else "InstantSuperWallJumpLaunch")
        _jump_timer = motion.duration(action)
        if not supported:
            _jump_timer = _wall_signal()
    motion.snap(action)

func _wall_signal() -> float:
    var times: PackedFloat32Array = motion.action_times(&"InstantSuperWallJumpLaunch")
    return times[0] if not times.is_empty() else 0.1

func _takeoff() -> void:
    var height: float = tuning.get("jump_" + _launch_type + "_height", 45.0)
    var reach: float = tuning.get("jump_" + _launch_type + "_distance", 120.0)
    var rise := _launch(height, tuning.get("physics_gravity_normal", 3.75))
    var speed := reach * rise / (4.0 * height)
    _preparing = false
    _super_flight = true
    air.begin(AirControl.Mode.SUPER)
    if _from_wall:
        velocity = _launch_wall * rise + _launch_dir * speed
        facing = _launch_wall
        wall = Vector3.ZERO
        wall_cooldown = 0.38
        get_parent().RaceWallJump(global_position + root_offset)
        if action != &"SuperJumpLaunch":
            _cue("vn_bigjumpwhoosh")
            _cue("exert_jump")
    else:
        velocity = UP * rise + _launch_dir * speed
    coyote = 0.0
    double_jump = false

func _web_input(direction: Vector3, _forward: Vector3) -> void:
    if controls.zip:
        _zip(direction)
        if line == Web.ZIP:
            _preparing = false
            _super_flight = false
    if _preparing:
        _jump_timer -= get_physics_process_delta_time()
        if _jump_timer <= 0.00001:
            if action == &"SuperWallJumpPreLaunch":
                _play_once("InstantSuperWallJumpLaunch")
                motion.snap(action)
                _jump_timer = _wall_signal()
            else:
                _takeoff()
    elif controls.pending and not controls.zip:
        _prepare_leap(direction)
    elif controls.throw_web and line == Web.NONE and wall == Vector3.ZERO:
        melee.press(&"Grab")
    controls.zip = false
    controls.throw_web = false
    controls.pending = false

func _jump(direction: Vector3) -> void:
    if _preparing or (line == Web.NONE and wall == Vector3.ZERO and coyote <= 0.0):
        jump_buffer = 0.0
        return
    if line == Web.ZIP and not web_zip.crawling:
        jump_buffer = 0.0
        return
    _super_flight = false
    if wall != Vector3.ZERO:
        var side := _movement().x
        super._jump(direction)
        _play_once("Jump_Off_Wall_Right_State" if side > 0.0 else "Jump_Off_Wall_Left_State")
        _cue("exert_jump")
        return
    super._jump(direction)

func _ground_air_step(direction: Vector3, speed: float, dt: float) -> void:
    if is_on_floor() and action == &"BigJmpLandToSlide" and action_time > 0.0:
        velocity = facing.slide(UP).normalized() * motion.stride_speed(action, speed) - UP * 0.7
        return
    super._ground_air_step(_launch_dir if _preparing else direction, speed, dt)

func _wall_step(move: Vector2, _wall_run: bool, dt: float) -> void:
    if _preparing or (action in [&"Air_To_Crawl", &"Run_to_Crawl"] and action_time > 0.0):
        velocity = -wall * 0.7
        if _preparing and action != &"SuperJumpLaunch":
            velocity += _launch_dir * motion.stride_speed(action, 0.0)
        wall_state = action
        wall_rate = 1.0
        return
    super._wall_step(move, false, dt)

func _try_wall(direction: Vector3) -> void:
    var previous := wall
    super._try_wall(direction)
    if wall == Vector3.ZERO and previous == Vector3.ZERO and attach_buffer > 0.0 and is_on_floor() and not _held(KEY_SHIFT, KEY_W):
        melee.press(&"Grab")
        attach_buffer = 0.0
    if wall != Vector3.ZERO and previous == Vector3.ZERO:
        _play_once("Run_to_Crawl" if is_on_floor() else "Air_To_Crawl", 0.32)
        _super_flight = false

func _press_attack(button: StringName) -> void:
    if _preparing:
        return
    if wall != Vector3.ZERO and vault.is_empty() and line == Web.NONE:
        velocity = wall * 8.0 + UP * 5.0
        facing = wall
        wall = Vector3.ZERO
        wall_cooldown = 0.38
        melee.press(&"CrawlClaw" if button == &"Punch" else &"CrawlTentacle")
        return
    super._press_attack(button)

func _land(impact: float, move: Vector2) -> void:
    var big := _super_flight or impact < -40.0
    _super_flight = false
    if big:
        _play_once("BigJmpLand" if move.is_zero_approx() else "BigJmpLandToSlide")
    else:
        _play_once("SoftJmpLand")
    motion.snap(action)

func _animate(dt: float, move: Vector2, walk: bool) -> void:
    if _super_flight and action == &"SuperJumpLaunch" and action_time <= 0.00001:
        _play_once("BigJumpToFly")
    if is_on_floor() and line == Web.NONE and wall == Vector3.ZERO and not _preparing:
        if action == &"SoftJmpLand" and action_time <= 0.00001:
            _play_once("SoftJmpLandToIdle" if move.is_zero_approx() else "SoftJmpLandToRun")
        elif action == &"BigJmpLandToSlide" and action_time <= 0.00001:
            _play_once("BigJmpLandToRun")
        elif action == &"BigJmpLand" and not move.is_zero_approx() and motion.duration(action) - action_time >= 0.1:
            _play_once("BigJmpLandToRun")
        elif action == &"BigJmpLandToRun" and move.is_zero_approx():
            action_time = 0.0
        elif action == &"SoftJmpLandToIdle" and not move.is_zero_approx():
            action_time = 0.0
    super._animate(dt, move, walk)

func _fall_pose() -> StringName:
    if _super_flight:
        return &"CrawlBigJumpFly" if _from_wall and velocity.y > 0.0 else &"BigJumpFly"
    return &"JumpToFly" if velocity.y > 0.0 else &"JumpFly"

func _cue(name_of_cue: String) -> void:
    match name_of_cue:
        "WallAttach": super._cue("attach_to_wall_default")
        "Land": super._cue("jump_land_default")
        "Leap": super._cue("vn_smalljumpwhoosh")
        _: super._cue(name_of_cue)

func _footsteps() -> void:
    pass
