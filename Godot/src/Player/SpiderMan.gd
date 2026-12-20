extends CharacterBody3D

@export var camera_shape: SphereShape3D
const SwingMotion := preload("res://src/Player/SwingMotion.gd")
var swing_rules: Dictionary
var swing_motion: SwingMotion
var states: Dictionary
var attacks: Dictionary
var transitions: Dictionary
var idle_weights: Dictionary
var tuning: Dictionary

@onready var visual: Node3D = $Visual
@onready var rig: Skeleton3D = get_node_or_null("Visual/Skeleton3D")
@onready var motion = $Visual/AnimationTree
@onready var camera: Camera3D = $FollowCamera
@onready var web = $Web
@onready var hand := rig.find_bone("r_hand") if rig else -1
@onready var spawn := global_position

const UP := Vector3.UP
const CHEST := Vector3.UP * 1.07
const CENTRE := Vector3.UP * 0.825
@onready var capsule_center: Vector3 = $Collider.position
@onready var root_offset: Vector3 = $Visual.position
var tunnel_saves := 0
const STEP_HEIGHT := 0.34
var _step_contact := KinematicCollision3D.new()
const RUN := 8.3
const WALK := 2.34
var _run_speed := RUN
var _walk_speed := WALK
const WALL_RUN := 18.74
const CRAWL := 5.56
const WallCorner := preload("res://src/Player/WallCorner.gd")
var wall_plant := 0.44
const TURN_RATE := deg_to_rad(600.0)
const LOOK_LIMIT := 1.22
enum Web { NONE, SWING, ZIP }
var line := Web.NONE
var anchor := Vector3.ZERO
var swing = preload("res://src/Player/Swing.gd").new()
const AirControl := preload("res://src/Player/AirControl.gd")
var air := AirControl.new()
const WebZip := preload("res://src/Player/WebZip.gd")
var web_zip := WebZip.new()
var controls := preload("res://src/Player/WebControls.gd").new()
var swing_held := false
var takeoff_facing := Vector3.FORWARD
var takeoff_velocity := Vector3.ZERO
var web_retry := 0.0
var hang: StringName
var wall := Vector3.ZERO
var wall_cooldown := 0.0
var attach_buffer := 0.0
var run_time := 0.0
var wall_state: StringName
var wall_rate := 1.0
@onready var palm_base := rig.find_bone("l_hand") if rig else -1
@onready var palm_tip := rig.find_bone("l_finger_2_0") if rig else -1
var facing := Vector3.FORWARD
var race_locked := false
var yaw := 0.0
var pitch := -0.16
var camera_distance := 4.6
var distance := 4.6
var coyote := 0.0
var double_jump := true
var jump_buffer := 0.0
var jump_delay := 0.0
var jump_heading := Vector3.ZERO
var attach_requested := false
const Melee := preload("res://src/Player/Melee.gd")
var melee := Melee.new()
var boost_pressed := false
var action: StringName
var action_time := 0.0
var still_time := 0.0
var vault := {}
var stalled := 0.0
var feet: PackedInt32Array
var foot_low := [0.0, 0.0]
var foot_high := [0.0, 0.0]
var foot_armed := [false, false]
var foot_steps := 0
@onready var foley: Node = get_node_or_null("Foley")

func _ready() -> void:
    if rig == null:
        process_mode = Node.PROCESS_MODE_DISABLED
        push_warning("Run NYC.tscn or New Game to mount the playable character.")
        return
    swing_motion = SwingMotion.new(swing_rules)
    feet = PackedInt32Array([rig.find_bone("l_foot"), rig.find_bone("r_foot")])
    motion.configure(states, transitions, swing_rules)

func capture_mouse() -> void:
    if get_window().has_focus():
        Input.mouse_mode = Input.MOUSE_MODE_CAPTURED

func set_playing(enabled: bool) -> void:
    if enabled:
        controls.reset()
        camera.make_current()
        _camera_step(0.0)
        capture_mouse()
    else:
        Input.mouse_mode = Input.MOUSE_MODE_VISIBLE
        _clear_input()

func _clear_input() -> void:
    jump_buffer = 0.0
    web_zip.jump_queued = false
    melee.pending.clear()
    boost_pressed = false
    attach_requested = false
    attach_buffer = 0.0
    controls.reset()
    swing_held = false

func _notification(what: int) -> void:
    if what == NOTIFICATION_PAUSED or what == NOTIFICATION_WM_WINDOW_FOCUS_OUT:
        _clear_input()

func _input(event: InputEvent) -> void:
    if event is InputEventKey and event.pressed and not event.echo:
        if event.physical_keycode == KEY_HOME:
            get_parent().RaceInput("cancel")
        elif event.physical_keycode == KEY_BACKSPACE and get_parent().RaceInput("cancel"):
            return
        elif event.physical_keycode == KEY_R and get_parent().RaceInput("retry"):
            return
    elif event is InputEventJoypadButton and event.pressed and event.button_index == JOY_BUTTON_BACK:
        if get_parent().RaceInput("cancel"):
            return
    if race_locked:
        if event is InputEventKey and event.pressed and not event.echo:
            if event.physical_keycode in [KEY_Q, KEY_CTRL, KEY_ENTER]:
                get_parent().RaceInput("accept")
            elif event.physical_keycode in [KEY_E, KEY_ALT]:
                get_parent().RaceInput("decline")
        elif event is InputEventJoypadButton and event.pressed:
            if event.button_index == JOY_BUTTON_X:
                get_parent().RaceInput("accept")
            elif event.button_index == JOY_BUTTON_Y:
                get_parent().RaceInput("decline")
        return
    controls.event(event)
    if event is InputEventMouseMotion and Input.mouse_mode == Input.MOUSE_MODE_CAPTURED:
        yaw -= event.screen_relative.x * 0.003
        pitch = clampf(pitch - event.screen_relative.y * 0.003, -LOOK_LIMIT, LOOK_LIMIT)
    elif event is InputEventMouseButton and event.pressed:
        capture_mouse()
    elif event is InputEventKey and event.pressed and not event.echo:
        match event.physical_keycode:
            KEY_SPACE: jump_buffer = 0.14
            KEY_F, KEY_SHIFT: attach_requested = true
            KEY_Q, KEY_CTRL: _press_attack(&"Punch")
            KEY_E, KEY_ALT: _press_attack(&"Kick")
            KEY_B: _center_camera()
            KEY_HOME: _respawn()
    elif event is InputEventJoypadButton and event.pressed:
        match event.button_index:
            JOY_BUTTON_A: jump_buffer = 0.14
            JOY_BUTTON_B: attach_requested = true
            JOY_BUTTON_X: _press_attack(&"Punch")
            JOY_BUTTON_Y: _press_attack(&"Kick")
            JOY_BUTTON_RIGHT_STICK: _center_camera()

func _center_camera() -> void:
    if facing.slide(UP).length_squared() > 0.01:
        yaw = atan2(-facing.x, -facing.z)
    pitch = -0.16

func _held(primary: Key, alternate: Key) -> bool:
    return Input.is_physical_key_pressed(primary) or Input.is_physical_key_pressed(alternate)

func _stick(x: JoyAxis, y: JoyAxis) -> Vector2:
    var input := Vector2(Input.get_joy_axis(0, x), Input.get_joy_axis(0, y))
    return input.limit_length() if input.length() > 0.19 else Vector2.ZERO

func _movement() -> Vector2:
    var move := _stick(JOY_AXIS_LEFT_X, JOY_AXIS_LEFT_Y)
    move.x += float(_held(KEY_D, KEY_RIGHT)) - float(_held(KEY_A, KEY_LEFT))
    move.y += float(_held(KEY_S, KEY_DOWN)) - float(_held(KEY_W, KEY_UP))
    return move.limit_length()

func _camera_step(dt: float) -> void:
    var view := Basis.from_euler(Vector3(pitch, yaw, 0.0))
    var focus := global_position + root_offset + UP * 0.26
    var query := PhysicsShapeQueryParameters3D.new()
    query.shape = camera_shape
    query.transform.origin = focus
    query.collision_mask = collision_mask
    query.motion = view.z * camera_distance
    var fraction := get_world_3d().direct_space_state.cast_motion(query)[0]
    var allowed := maxf(fraction * camera_distance - 0.03, 0.12)
    distance = minf(allowed, distance + 10.0 * dt)
    camera.global_transform = Transform3D(view, focus + view.z * distance)
    visual.visible = distance > 0.57

func _ray(from: Vector3, to: Vector3, mask: int = collision_mask) -> Dictionary:
    var query := PhysicsRayQueryParameters3D.create(from, to, mask)
    return get_world_3d().direct_space_state.intersect_ray(query)

func _can_exit_swing() -> bool:
    return swing.elapsed + 0.000001 >= tuning.get("web_swing_timer", 0.2)

func _release() -> void:
    if line != Web.NONE:
        web.release()
    if line == Web.SWING:
        air.begin(AirControl.Mode.SWING)
        hang = &""
        action_time = 0.0
    line = Web.NONE
    web_retry = 0.2

func race_start(at: Vector3, target: Vector3) -> void:
    _respawn()
    global_position = at
    var heading := (target - at).slide(UP).normalized()
    if not heading.is_zero_approx():
        facing = heading
    _center_camera()
    visual.basis = Basis.looking_at(facing, UP)
    distance = camera_distance
    _animate(0.016, Vector2.ZERO, false)
    reset_physics_interpolation()

func _respawn() -> void:
    _clear_input()
    _release()
    air.begin()
    web.reset()
    web_retry = 0.0
    swing.cooldown = 0.0
    wall_cooldown = 0.0
    run_time = 0.0
    wall_state = &""
    jump_delay = 0.0
    coyote = 0.0
    wall = Vector3.ZERO
    facing = Vector3.FORWARD
    yaw = 0.0
    pitch = -0.16
    global_position = spawn
    velocity = Vector3.ZERO
    visual.transform = Transform3D(Basis.IDENTITY, root_offset)
    double_jump = true
    action = &""
    action_time = 0.0
    melee.reset()
    still_time = 0.0
    vault = {}
    stalled = 0.0
    reset_physics_interpolation()

func _play_once(state: StringName, limit := INF) -> void:
    if motion.selected == state:
        motion.playback.start(state)
    action = state
    action_time = minf(limit, motion.duration(state))

func _launch(height: float, gravity_scale := 0.0) -> float:
    if gravity_scale <= 0.0:
        gravity_scale = tuning.get("jump_gravity_initial", 3.0)
    return sqrt(2.0 * 9.8 * gravity_scale * height)

func _ground_jump(direction: Vector3) -> void:
    air.begin(AirControl.Mode.JUMP)
    var height: float = tuning.get("jump_run_height", 6.0)
    velocity.y = _launch(height, tuning.get("physics_gravity_normal", 3.75))
    if not direction.is_zero_approx():
        var stride: float = tuning.get("jump_run_distance", 16.0) * velocity.y / (4.0 * height)
        velocity += direction * maxf(stride - velocity.dot(direction), 0.0)
    coyote = 0.0

func _double_launch(direction: Vector3) -> void:
    var idle := direction.is_zero_approx()
    var height: float = tuning.get("jump_double_idle_height" if idle else "jump_double_height", 6.75)
    var reach: float = tuning.get("jump_double_idle_distance" if idle else "jump_double_distance", 0.0 if idle else 7.0)
    var rise := _launch(height, air.gravity_scale)
    var heading := facing.slide(UP).normalized()
    if heading.is_zero_approx():
        heading = direction.normalized()
    velocity += heading * (reach * rise / maxf(4.0 * height, 0.01))
    if air.mode in [AirControl.Mode.JUMP, AirControl.Mode.WALL] or velocity.y < 0.0:
        velocity.y = 0.0
    velocity.y += rise
    air.begin(AirControl.Mode.DOUBLE)

func _jump(direction: Vector3) -> void:
    if jump_delay > 0.0:
        return
    if line == Web.ZIP and (web_zip.crawling or web_zip.elapsed + 0.00001 < web_zip.release_time):
        web_zip.jump_queued = true
        jump_buffer = 0.0
        return
    if line == Web.ZIP:
        web_zip.jump_queued = false
        if web_zip.travel == 0.0:
            velocity = web_zip.launch_velocity(self)
    if wall != Vector3.ZERO:
        air.begin(AirControl.Mode.WALL)
        var running: bool = motion.selected == &"Wall_Run"
        var height: float = tuning.get("jump_wall_run_height", 8.0) if running else tuning.get("jump_off_wall_height", 3.0)
        var speed := _launch(height)
        var reach: float = tuning.get("jump_wall_run_distance", 15.0) if running else tuning.get("jump_off_wall_distance", 12.0)
        velocity = UP * speed + wall * (reach * speed / (4.0 * height))
        facing = wall
        wall = Vector3.ZERO
        get_parent().RaceWallJump(global_position + root_offset)
        wall_cooldown = 0.38
        _play_once("Wall_Run_Jump_Off_Wall_Up_State" if running else "Jump_Off_Wall_Flip_State")
    elif line != Web.NONE:
        var from_swing := line == Web.SWING
        var exit_state: StringName = &"IdleZipLineToFly"
        if from_swing:
            if not _can_exit_swing():
                return
            exit_state = swing_motion.exit_pose(visual.global_position.y, swing.elapsed)
            velocity = swing.jump_velocity(velocity)
            var fast := velocity.slide(UP).length() >= 15.0
            var height: float = tuning.get("jump_fast_swing_height", 1.75) if fast else tuning.get("jump_slow_swing_height", 1.0)
            velocity.y += _launch(height)
        elif web_zip.grounded:
            air.begin(AirControl.Mode.JUMP)
            velocity.y = _launch(tuning.get("jump_run_height", 6.0))
        else:
            _double_launch(direction)
            exit_state = &"LaunchDoubleJump"
        _release()
        double_jump = from_swing or web_zip.grounded
        if motion.selected != exit_state:
            _play_once(exit_state)
    elif coyote > 0.0:
        _play_once("JumpLaunch")
        motion.snap(action)
        var times: PackedFloat32Array = motion.action_times(action)
        jump_delay = times[0] if not times.is_empty() and is_on_floor() else 0.0
        jump_heading = direction
        if jump_delay == 0.0:
            _ground_jump(direction)
    elif double_jump:
        double_jump = false
        _double_launch(direction)
        _play_once("LaunchDoubleJumpRev" if action_time > 0.0 and "LaunchDoubleJumpRev" in transitions.get(action, []) else "LaunchDoubleJump")
    else:
        return
    melee.reset()
    if action == &"JumpLaunch":
        if randf() * 3.4 < 3.0:
            _cue("Jump")
    elif action.begins_with("LaunchDouble"):
        _cue("Spin")
    else:
        _cue("Leap")
    jump_buffer = 0.0
    coyote = 0.0

func _press_attack(button: StringName) -> void:
    if button == &"Punch" and get_parent().RaceInput("accept"):
        return
    if line == Web.SWING:
        boost_pressed = boost_pressed or button == &"Punch"
    elif line == Web.NONE and wall == Vector3.ZERO and vault.is_empty():
        if tuning.get("loco_allow_punch" if button == &"Punch" else "loco_allow_kick", true):
            melee.press(button)

func _ground_air_step(direction: Vector3, speed: float, dt: float) -> void:
    var horizontal := velocity.slide(UP)
    if is_on_floor() and velocity.y <= 0.0:
        if melee.state != &"":
            var heading := facing.slide(UP).normalized()
            velocity = heading * melee.stride - UP * 0.7
            return
        var target := Vector3.ZERO
        if not direction.is_zero_approx():
            var want := direction.normalized()
            var heading := facing.slide(UP).normalized()
            if heading.is_zero_approx():
                heading = want
            var turn := heading.signed_angle_to(want, UP)
            heading = heading.rotated(UP, clampf(turn, -TURN_RATE * dt, TURN_RATE * dt))
            facing = heading
            target = heading * speed
        horizontal = horizontal.move_toward(target, 58.0 * dt)
        velocity = horizontal - UP * 0.7
    else:
        velocity = air.step(self, velocity, direction, dt)

func _begin_swing(direction: Vector3, forward: Vector3) -> void:
    var heading := direction.normalized() if not direction.is_zero_approx() else facing.slide(UP).normalized()
    if heading.is_zero_approx() or (direction.is_zero_approx() and is_on_floor()):
        heading = forward
    if is_on_floor():
        if swing_held:
            controls.pending = false
            return
        air.begin(AirControl.Mode.SWING)
        takeoff_facing = WebZip.actor_aim(self)
        takeoff_velocity = velocity
        var height: float = tuning.get("jump_to_swing_height", 2.0)
        var reach: float = tuning.get("jump_to_swing_distance", 20.0)
        var up_speed := _launch(height)
        velocity = UP * up_speed + heading * reach * up_speed / (4.0 * height)
        _cue("LongLeap")
        _play_once("JumpToSwing")
        return
    var from_ground: bool = action == &"JumpToSwing" and motion.selected == &"JumpToSwing"
    if from_ground and action_time > 0.000001:
        return
    web_retry = 0.10
    if not swing.cast(self, global_position + CHEST, heading, forward):
        return
    line = Web.SWING
    web.fire(false)
    anchor = swing.contact
    melee.reset()
    var entry := swing_motion.launch(facing, velocity, swing.pivot - global_position, from_ground)
    if absf(swing_motion.launch_yaw) > 120.0:
        velocity = Vector3.DOWN
    _play_once(entry, motion.time_to_cycle(entry))

func _cue(name_of_cue: String) -> void:
    var sound := foley.get_node_or_null(name_of_cue) as AudioStreamPlayer if foley else null
    if sound:
        sound.play()

func _zip(direction: Vector3) -> void:
    if line == Web.SWING or (line == Web.ZIP and not web_zip.can_recast(velocity)):
        return
    var takeoff: bool = action == &"JumpToSwing" and motion.duration(action) - action_time < 0.1
    var aim := takeoff_facing if takeoff else WebZip.actor_aim(self)
    if not direction.is_zero_approx():
        if wall != Vector3.ZERO:
            var move := _movement()
            var along := UP.slide(wall).normalized()
            aim = (along.cross(wall) * move.x - along * move.y).normalized()
        else:
            aim = direction.normalized()
    var next := WebZip.new()
    if not next.begin(self, aim, takeoff):
        return
    if line == Web.ZIP:
        _release()
    web_zip = next
    if not web_zip.crawling:
        air.begin(AirControl.Mode.GROUND_ZIP if web_zip.grounded else AirControl.Mode.AIR_ZIP)
    jump_delay = 0.0
    facing = web_zip.direction if web_zip.crawling else aim
    velocity = Vector3.ZERO
    anchor = web_zip.contact
    wall = Vector3.ZERO
    line = Web.ZIP
    melee.reset()
    attach_buffer = 0.0
    coyote = 0.0
    web.fire(true)
    _play_once(web_zip.state)
    motion.snap(action)
    if takeoff:
        var leap := foley.get_node_or_null("LongLeap") as AudioStreamPlayer if foley else null
        if leap:
            leap.stop()

func _zip_finish() -> void:
    if web_zip.travel <= 0.0:
        return
    var done := web_zip.travel >= web_zip.duration
    var normal := get_wall_normal() if is_on_wall() else Vector3.ZERO
    if web_zip.crawling and not done and normal.dot(web_zip.departure) > 0.95:
        normal = Vector3.ZERO
    if done and web_zip.crawling and normal == Vector3.ZERO:
        var root := global_position + root_offset
        var hit := _ray(root, root - web_zip.normal * 0.9)
        if hit:
            normal = hit.normal
    if not done and normal == Vector3.ZERO and not is_on_ceiling() and not (is_on_floor() and velocity.y <= 0.0):
        return
    if web_zip.jump_queued:
        jump_buffer = 0.14
        web_zip.jump_queued = false
    _release()
    if normal != Vector3.ZERO and absf(normal.y) < 0.2:
        if normal.dot(web_zip.normal) < 0.75 or absf((global_position + root_offset - web_zip.contact).dot(normal)) > 1.3:
            action_time = 0.0
            return
        wall = normal
        facing = web_zip.direction.slide(wall).normalized() if web_zip.crawling else UP.slide(wall).normalized()
        velocity = Vector3.ZERO
        double_jump = true
        run_time = 0.0
        _cue("WallAttach")
        if web_zip.roof_exit and _try_roof(false):
            return
        _play_once("Zip_to_Crawl")
        motion.snap(action)
        wall_state = action
        wall_rate = 1.0
    elif is_on_floor() or is_on_ceiling():
        action_time = 0.0
    else:
        velocity = web_zip.flight_velocity if not web_zip.crawling else Vector3.ZERO
        if web_zip.grounded and action != &"IdleZipLineToFly":
            _play_once("IdleZipLineToFly")

func _swing_wall(normal: Vector3, speed: float) -> bool:
    if hang != &"" or (action_time > 0.0 and (action.begins_with("SwingBounce") or action.ends_with("PushOff"))):
        return true
    if motion.selected != &"Swing_Cycle_A" or absf(normal.y) >= 0.2:
        return false
    var gap: float = (swing.pivot - global_position).slide(UP).length()
    var state := swing_motion.wall_pose(normal, gap, speed)
    if state == &"":
        return false
    if state.begins_with("SwingBounce"):
        _cue("Impact")
        _play_once(state, motion.time_to_cycle(state))
    else:
        hang = &"SwingStickyHangLeft" if state == &"SwingToStickyHangLeft" else &"SwingStickyHangRight"
        var along := UP.cross(normal).normalized()
        if along.dot(-swing_motion.frame.z) < 0.0:
            along = -along
        swing_motion.frame = Basis.looking_at(along, UP)
        velocity = Vector3.ZERO
        move_and_collide(normal * (0.58 - $Collider.shape.radius))
        _play_once(state)
    return true

func _swing_step(direction: Vector3, dt: float) -> void:
    var origin := global_position + CHEST
    var climb := controls.reel != 0
    var boost := boost_pressed
    boost_pressed = false
    if hang != &"":
        if direction.length_squared() <= 0.01:
            swing.elapsed += dt
            velocity = Vector3.ZERO
            return
        var braced: bool = motion.selected == hang
        velocity = -swing_motion.frame.z * (5.0 if braced else 1.0)
        if braced:
            _cue("Leap")
            _play_once(String(hang) + "PushOff")
        else:
            action_time = 0.0
        hang = &""
    var obstruction := _ray(origin, swing.pivot.lerp(origin, 0.001), swing.ANCHOR_MASK)
    if obstruction and origin.distance_to(obstruction.position) > 0.5:
        var gap := origin.distance_to(obstruction.position)
        if gap < 5.0:
            _release()
            return
        elif gap < 10.0:
            swing.wrap(obstruction.position, gap)
    swing_motion.orient(anchor - visual.global_position, velocity, swing.elapsed)
    velocity = swing.advance(self, origin, velocity, direction, boost, climb, dt)
    if swing.reeling:
        action_time = 0.0

func _web_input(direction: Vector3, forward: Vector3) -> void:
    var held := controls.swing != 0
    if controls.zip and vault.is_empty():
        _zip(direction)
    elif controls.pending and held and line == Web.NONE and wall == Vector3.ZERO and web_retry <= 0.0:
        _begin_swing(direction, forward)
        swing_held = true
    if not held:
        swing_held = false
    if line != Web.NONE or wall != Vector3.ZERO:
        controls.pending = false
    if not held and line == Web.SWING and jump_buffer <= 0.0 and _can_exit_swing():
        _release()
        _play_once(swing_motion.exit_pose(visual.global_position.y, swing.elapsed))
    if controls.throw_web and not controls.zip and not held and line == Web.NONE and wall == Vector3.ZERO:
        _play_once("AirWeb")
        web.cue("Shot")
    controls.zip = false
    controls.throw_web = false

func _try_wall(direction: Vector3) -> void:
    if wall != Vector3.ZERO:
        attach_buffer = 0.0
        if Input.is_physical_key_pressed(KEY_SHIFT) or _movement().y < -0.3:
            return
        wall = Vector3.ZERO
        wall_cooldown = 0.35
        return
    var origin := global_position + CHEST
    var hit := _ray(origin, origin + direction * 0.98)
    if not hit.is_empty() and absf(hit.normal.y) < 0.2:
        wall = hit.normal
        facing = UP.slide(wall).normalized()
        attach_buffer = 0.0
        _release()
        double_jump = true
        action_time = 0.0
        run_time = 0.0
        _cue("WallAttach")

func _wall_frame() -> Basis:
    return Basis.looking_at(UP.slide(wall).normalized(), wall)

func _clip_end(state: StringName) -> Vector3:
    var frame := Transform3D(global_basis * _wall_frame(), global_position + global_basis * visual.position)
    return frame * rig.transform * motion.end_root(state) - root_offset

func _floor_near(point: Vector3, above: float, below: float) -> Dictionary:
    var hit := _ray(point + UP * above, point - UP * below)
    if hit.is_empty() or hit.normal.y < 0.73:
        return {}
    if _ray(hit.position + UP * 0.05, hit.position + UP * 1.7):
        return {}
    return hit

func _begin_vault(state: StringName, data: Dictionary) -> void:
    melee.reset()
    vault = data
    vault.from = global_position
    if data.has("frame"):
        var final_pose: Vector3 = data.offset + data.frame * (rig.transform * motion.end_root(state))
        vault.correction = data.end + root_offset - global_position - final_pose
    vault.state = state
    _cue("Leap" if state == &"Crawl_Ext_Trans_To_Floor" else "Spin")
    vault.time = 0.0
    vault.wall = wall
    vault.duration = data.get("duration", motion.duration(state))
    velocity = Vector3.ZERO
    wall = Vector3.ZERO
    wall_cooldown = 0.32
    stalled = 0.0
    _release()
    action = state
    action_time = vault.duration
    if data.has("frame"):
        visual.basis = data.frame
        motion.snap(state)

func _palm() -> Vector3:
    var wrist := rig.get_bone_global_pose(palm_base).origin
    var knuckle := rig.get_bone_global_pose(palm_tip).origin
    return rig.to_global(wrist.lerp(knuckle, 0.6))

func _plant_vault_hand() -> void:
    if palm_base < 0 or palm_tip < 0:
        return
    var frame: float = vault.time * 30.0
    var hold := 7.0 if vault.state == &"Crawl_Ext_Trans_To_Floor" else 9.0
    var release: float = minf(vault.duration * 30.0, hold + 7.0)
    var weight := smoothstep(0.0, 3.0, frame) * (1.0 - smoothstep(hold, release, frame))
    if weight <= 0.0:
        return
    visual.global_position += (vault.grip - _palm()) * weight

func _fits(feet_at: Vector3) -> bool:
    var query := PhysicsShapeQueryParameters3D.new()
    query.shape = $Collider.shape
    query.transform = Transform3D(Basis.IDENTITY, feet_at + capsule_center + UP * 0.025)
    query.collision_mask = collision_mask
    return get_world_3d().direct_space_state.intersect_shape(query, 1).is_empty()

func _try_roof(wall_run: bool) -> bool:
    var state: StringName = &"Crawl_Ext_Trans_Hop_Fence_To_Air" if wall_run else &"Crawl_Ext_Trans_To_Floor"
    if not motion.graph.has_node(state):
        return false
    var head := global_position + UP * 1.88
    if _ray(head, head - wall * 1.2):
        return false
    var end := _clip_end(state)
    var roof := {}
    var inward := -wall.slide(UP).normalized()
    var reach := clampf((end - global_position).dot(inward), 0.8, 1.3)
    var across := inward.cross(UP)
    for side in [0.0, 0.46, -0.46]:
        for distance_in in [reach, 1.15, 1.55]:
            var sample: Vector3 = global_position + inward * distance_in + across * side + UP * 1.5
            var hit := _floor_near(sample, 0.45, 1.88)
            if hit and _fits(hit.position):
                roof = hit
                break
        if roof:
            break
    if roof.is_empty():
        return false
    var probe: float = $Collider.shape.radius + 0.045
    var lip := _floor_near(global_position + inward * probe + UP * 1.5, 0.45, 1.88)
    var grip: Vector3 = lip.position if lip and lip.position.y >= roof.position.y else roof.position
    if not lip:
        var near := probe
        var far := (grip - global_position).dot(inward)
        for i in 5:
            var mid := (near + far) * 0.5
            var edge := _floor_near(global_position + inward * mid + UP * 1.5, 0.45, 1.88)
            if edge:
                far = mid
                grip = edge.position
            else:
                near = mid
    var top: float = maxf(roof.position.y, grip.y)
    var data := {"frame": _wall_frame(), "offset": visual.position, "end": end}
    var step_up := top - global_position.y
    if wall_run:
        var landing := _floor_near(global_position + inward * 6.0 + UP * step_up, 0.55, 0.8)
        var clear := global_position + UP * (step_up + 1.0)
        if landing and _fits(landing.position) and not _ray(clear, clear + inward * 6.0):
            data.end.y = maxf(end.y, top + 0.05)
            data.exit = UP * _launch(0.85) + inward * 7.0
        else:
            wall_run = false
    if not wall_run:
        state = &"Crawl_Ext_Trans_Hop_Fence_To_Floor" if top > roof.position.y + 0.2 else &"Crawl_Ext_Trans_To_Floor"
        if not motion.graph.has_node(state):
            return false
        if step_up > 1.87:
            return false
        data.end = roof.position + UP * 0.012
        data.offset = root_offset + wall * (wall_plant - $Collider.shape.radius)
    var left := 0.38 if state == &"Crawl_Ext_Trans_To_Floor" else 0.30
    for reach_left in [left, left * 0.75, left * 0.5, left * 0.25]:
        var candidate: Vector3 = grip - data.frame.x * reach_left
        var support := _ray(candidate + UP * 0.08, candidate - UP * 0.08)
        if support and support.normal.y > 0.73:
            grip = support.position
            break
    data.grip = grip + UP * 0.035
    var corner := Vector3(global_position.x, maxf(global_position.y, top + 0.05), global_position.z)
    data.corner = corner
    if not _fits(data.end):
        return false
    _begin_vault(state, data)
    return true

func _try_overhang() -> bool:
    var base := global_position + UP * 1.0
    var face: Dictionary = _ray(base, base - wall * 1.2)
    if face.is_empty():
        return false
    var out := -1.0
    for d in [0.45, 0.7, 1.0, 1.35, 1.7, 2.1, 2.6, 3.2]:
        var column: Vector3 = face.position + wall * d + UP * 0.1
        if _ray(global_position + UP * 1.0, column):
            break
        if _ray(column, column + UP * 7.0).is_empty():
            out = d
            break
    if out < 0.0:
        return false
    var lip: Vector3 = face.position + wall * maxf(0.2, out - 0.3)
    var top: Dictionary = _ray(lip + UP * 7.1, lip + UP * 0.6)
    if top.is_empty() or top.normal.y < 0.5:
        return false
    var top_y: float = top.position.y
    var swing_out: Vector3 = face.position + wall * (out + 0.45)
    swing_out.y = top_y + 0.9
    var upper: Dictionary = _ray(swing_out, swing_out - wall * (out + 1.6))
    var corner := Vector3(swing_out.x, top_y + 0.16, swing_out.z)
    var data := {"duration": 0.55, "corner": corner}
    if upper and absf(upper.normal.y) < 0.3:
        data.end = Vector3(upper.position.x, top_y + 0.1, upper.position.z) + upper.normal * 0.33
        data.reattach = upper.normal
    else:
        var stand := _floor_near(Vector3(face.position.x, top_y, face.position.z) - wall * 0.45, 0.6, 0.6)
        if stand.is_empty():
            return false
        data.end = stand.position
    if not _fits(data.end) or _ray(swing_out, data.end + UP * 0.9):
        return false
    data.facing = -wall
    _begin_vault(&"LaunchDoubleJump", data)
    return true

func _vault_step(dt: float) -> void:
    if vault.has("turn"):
        vault.turn.step(self, dt)
        return
    vault.time += dt
    var t: float = clampf(vault.time / maxf(0.001, vault.duration), 0.0, 1.0)
    var start: Vector3 = vault.from
    var end: Vector3 = vault.end
    var dest: Vector3
    var corner: Vector3 = vault.corner
    var high := Vector3(end.x, maxf(corner.y, end.y), end.z)
    if vault.has("frame"):
        if t < 0.5:
            dest = start.lerp(corner, t * 2.0)
        elif t < 0.85:
            dest = corner.lerp(high, (t - 0.5) / 0.35)
        else:
            dest = high.lerp(end, (t - 0.85) / 0.15)
    else:
        var outside := Vector3(corner.x, start.y, corner.z)
        if t < 0.3:
            dest = start.lerp(outside, t / 0.3)
        elif t < 0.7:
            dest = outside.lerp(corner, (t - 0.3) / 0.4)
        else:
            dest = corner.lerp(end, (t - 0.7) / 0.3)
    var remaining := dest - global_position
    if remaining.length_squared() > 0.000001:
        move_and_collide(remaining)
    if global_position.distance_squared_to(dest) > 0.04:
        vault = {}
        action_time = 0.0
        wall_cooldown = 0.0
        visual.position = root_offset
        velocity = Vector3.ZERO
        return
    action_time = vault.duration - vault.time
    if vault.has("frame"):
        visual.basis = vault.frame
        visual.position = vault.offset + (start - global_position) + vault.correction * smoothstep(0.25, 1.0, t)
        motion.step(vault.state, dt)
        _plant_vault_hand()
    else:
        facing = vault.facing
        _animate(dt, Vector2.ZERO, false)
    if t < 1.0:
        return
    var state: StringName = vault.state
    var old_wall: Vector3 = vault.wall
    var exit: Vector3 = vault.get("exit", Vector3.ZERO)
    var reattach: Vector3 = vault.get("reattach", Vector3.ZERO)
    vault = {}
    action_time = 0.0
    velocity = exit
    if reattach != Vector3.ZERO:
        wall = reattach
        facing = UP.slide(wall).normalized()
        run_time = 0.0
        _cue("WallAttach")
        _play_once("Air_To_Crawl", 0.3)
    elif exit != Vector3.ZERO:
        facing = -old_wall
        visual.basis = Basis.looking_at(facing, UP)
        visual.position = root_offset
        motion.snap(&"JumpToFlyNoBlend")
        action = &"JumpToFlyNoBlend"
        action_time = 0.5
    else:
        facing = -old_wall
        visual.basis = Basis.looking_at(facing, UP)
        visual.position = root_offset
        apply_floor_snap()
        if state == &"Crawl_Ext_Trans_To_Floor":
            motion.snap(&"Idle_No_Blend")
            action = &"Idle_No_Blend"
            action_time = 0.0
        elif not motion.graph.has_node(&"StdJumpLandToIdl"):
            motion.snap(&"Crawl_to_Idle")
            action = &"Crawl_to_Idle"
        else:
            _cue("Land")
            motion.snap(&"StdJumpLandToIdl")
            action = &"StdJumpLandToIdl"
            action_time = 0.33
    reset_physics_interpolation()

func _crawl_pose(moving: bool) -> StringName:
    var prev: StringName = motion.selected
    if prev == &"Wall_Run":
        return &"Wall_Run_To_Crawl" if moving else &"Wall_Run_To_Crawl_Idle"
    if moving:
        if prev in [&"Crawl_Crouch", &"Crawl_Crouch_Medium_Blend"]:
            return &"Crouch_to_Crawl"
        if prev in [&"Crawl_R", &"Crawl_L", &"Crouch_to_Crawl", &"Wall_Run_To_Crawl"]:
            if motion.playback.get_current_play_position() + 0.00001 < motion.duration(prev):
                return prev
            if prev == &"Crawl_R":
                return &"Crawl_L"
        return &"Crawl_R"
    if prev == &"Crawl_R":
        return &"Crawl_L_to_Crouch"
    if prev == &"Crawl_L":
        return &"Crawl_R_to_Crouch"
    if prev in [&"Crawl_L_to_Crouch", &"Crawl_R_to_Crouch", &"Wall_Run_To_Crawl_Idle"]:
        if motion.playback.get_current_play_position() + 0.00001 < motion.duration(prev):
            return prev
    return &"Crawl_Crouch"

func _wall_step(move: Vector2, wall_run: bool, dt: float) -> void:
    var climbing := move.y < -0.3
    if climbing and _try_roof(wall_run):
        return
    var origin := global_position + UP * 0.65
    var hit := _ray(origin, origin - wall * 1.2)
    if hit.is_empty() or absf(hit.normal.y) > 0.2:
        velocity = UP * 9.0 - wall * 5.0
        wall = Vector3.ZERO
        wall_cooldown = 0.32
        _play_once("CrawlToAir")
        return
    var blocked := is_on_ceiling() or _ray(global_position + UP * 1.0, global_position + UP * 2.1)
    stalled = stalled + dt if climbing and (blocked or get_real_velocity().y < 0.2) else 0.0
    if stalled > 0.12 and _try_overhang():
        return
    wall = hit.normal
    var along := UP.slide(wall).normalized()
    var across := along.cross(wall)
    var move_dir := across * move.x - along * move.y
    if not move_dir.is_zero_approx():
        facing = move_dir.normalized()
    elif facing.slide(wall).length_squared() > 0.01:
        facing = facing.slide(wall).normalized()
    else:
        facing = along
    run_time = run_time + dt if wall_run else 0.0
    wall_rate = lerpf(1.0, 0.7, minf(run_time / 2.0, 1.0)) if wall_run else 1.0
    var speed := 0.0
    if action == &"Zip_to_Crawl" and action_time > 0.0 and (move.is_zero_approx() or motion.duration(action) - action_time < 0.13):
        wall_state = action
        wall_rate = 1.0
    elif wall_run:
        wall_state = &"Wall_Run"
        speed = motion.stride_speed(wall_state, WALL_RUN) * wall_rate
    else:
        wall_state = _crawl_pose(not move.is_zero_approx())
        if not move.is_zero_approx():
            wall_rate = move.length()
            speed = motion.stride_speed(wall_state, CRAWL) * wall_rate
    velocity = move_dir.normalized() * speed - wall * 3.0
    if is_on_floor() and move.y > 0.0:
        wall = Vector3.ZERO
        wall_cooldown = 0.32
    elif speed > 0.0:
        WallCorner.check(self, move, hit, dt)

func _fall_pose() -> StringName:
    if velocity.y < 0.0 and tuning.get("has_dive_fall", false):
        if motion.selected in [&"DiveFall", &"DiveFallCycle"]:
            return &"DiveFallCycle"
        var root := visual.global_position
        if _ray(root, root - UP * 15.0).is_empty():
            _play_once("DiveFall")
            return action
    return &"JumpToFly"

func _animate(dt: float, move: Vector2, walk: bool) -> void:
    if line == Web.ZIP and web_zip.crawling:
        var frame := web_zip.wall_frame()
        visual.basis = frame
        visual.position = root_offset + frame.y * (wall_plant - $Collider.shape.radius)
        motion.step(web_zip.state, dt)
        return
    var horizontal := velocity.slide(UP)
    var up := UP
    var offset := root_offset
    var state: StringName = &"idle"
    var rate := 1.0
    var blend := 0.0
    if wall != Vector3.ZERO:
        up = wall
        state = wall_state if wall_state != &"" else &"Crawl_Crouch"
        rate = wall_rate
        if state == &"Wall_Run":
            blend = 1.0 + move.x
        var center := global_position + offset
        var face := _ray(center, center - wall * 1.2)
        var gap: float = (center - face.position).dot(wall) if face else $Collider.shape.radius
        offset += wall * (wall_plant - gap)
    else:
        if line == Web.SWING and horizontal.length() > 0.7:
            facing = horizontal.normalized()
        elif not is_on_floor() and melee.state == &"" and (line == Web.NONE or web_zip.travel > 0.0):
            if air.mode == AirControl.Mode.WALL and horizontal.length() > 0.7:
                facing = horizontal.normalized()
            elif not move.is_zero_approx():
                facing = Vector3(move.x, 0.0, move.y).rotated(UP, yaw).normalized()
        if absf(facing.y) > 0.01:
            facing = Vector3.FORWARD.rotated(UP, yaw)
        if not is_on_floor() and action_time > 0.0 and (action.begins_with("StdJumpLand") or action == &"DiveToRoll"):
            action_time = 0.0
        if action_time <= 0.000001 and action == &"ZipJumpPull" and line == Web.ZIP:
            _play_once("IdleZipLineToFly")
        if action_time > 0.000001:
            state = action
        elif hang != &"":
            state = hang
        elif line == Web.SWING and swing.reeling:
            state = &"SwingReelUp"
        elif line == Web.SWING:
            state = &"Swing_Cycle_A"
            var degrees := swing_motion.sample(swing_motion.angle(), dt, motion.selected != state)
            blend = SwingMotion.pose(degrees)
        elif line == Web.ZIP:
            state = &"IdleZipLineToFly" if web_zip.grounded else &"JumpToFly"
        elif not is_on_floor():
            state = _fall_pose()
        elif horizontal.length() > 0.45:
            state = &"Walk" if walk or move.length() < 0.42 else &"RUN"
            rate = clampf(horizontal.length() / (_walk_speed if state == &"Walk" else _run_speed), 0.65, 1.65)
        else:
            still_time += dt
            if still_time > 3.0:
                still_time = 0.0
                var choice := randf()
                for next in idle_weights:
                    choice -= float(idle_weights[next])
                    if choice <= 0.0:
                        if next != "idle":
                            _play_once(next)
                            state = action
                        break
    if state != &"idle":
        still_time = 0.0
    visual.position = offset if wall != Vector3.ZERO else visual.position.lerp(offset, 1.0 - exp(-20.0 * dt))
    if facing.cross(up).length_squared() < 0.0001:
        facing = UP.slide(up).normalized() if wall != Vector3.ZERO else Vector3.FORWARD.rotated(UP, yaw)
    var striking := melee.state != &"" and state == melee.state
    motion.step(state, dt, Melee.RATE if striking else rate, blend, striking)
    var orientation := Basis.looking_at(facing, up)
    if line == Web.SWING:
        visual.basis = swing_motion.frame
    elif wall != Vector3.ZERO:
        var prev := -visual.basis.z.slide(wall).normalized()
        if visual.basis.y.dot(wall) > 0.98 and not prev.is_zero_approx():
            var turn := prev.signed_angle_to(facing, wall)
            orientation = Basis.looking_at(prev.rotated(wall, clampf(turn, -TURN_RATE * dt, TURN_RATE * dt)), wall)
        visual.basis = orientation
    else:
        visual.basis = visual.basis.slerp(orientation, 1.0 - exp(-18.0 * dt)).orthonormalized()
    if striking:
        melee.sample(self)

func _step_up(dt: float) -> void:
    var stride := velocity.slide(UP) * dt
    if stride.length_squared() < 0.000001:
        return
    var hit := _step_contact
    if not test_move(global_transform, stride, hit):
        return
    var normal := hit.get_normal()
    if normal.y < -0.01 or normal.y > 0.91 or stride.dot(normal) >= 0.0:
        return
    var across := -normal.slide(UP).normalized()
    var probe := hit.get_position() + across * 0.04
    probe.y = global_position.y
    var tread := _ray(probe + UP * (STEP_HEIGHT + 0.01), probe)
    if tread.is_empty() or tread.normal.y < cos(floor_max_angle) or tread.normal.dot(normal) > 0.98:
        return
    var height: float = tread.position.y - global_position.y
    if height < 0.012 or height > STEP_HEIGHT:
        return
    var lift := UP * (height + 0.008)
    var raised := global_transform.translated(lift)
    var reach: float = $Collider.shape.radius * sin(floor_max_angle) * 0.86
    var gap := (hit.get_position() - global_position - stride).dot(across)
    var assist := across * maxf(0.0, gap - reach)
    if test_move(global_transform, lift) or (not assist.is_zero_approx() and test_move(raised, assist)):
        return
    if test_move(raised.translated(assist), stride):
        return
    if not test_move(raised.translated(stride + assist), -lift, hit) or hit.get_normal().y < cos(floor_max_angle):
        return
    global_position += lift + assist

func _guard_tunnel(before: Vector3) -> void:
    var after := global_position + capsule_center
    if before.distance_squared_to(after) < 0.0004:
        return
    if after.y < before.y and not is_on_floor():
        var foot := _ray(before - capsule_center + UP * 0.025, global_position)
        if foot and foot.normal.y > 0.73 and foot.position.y > global_position.y:
            var safe: Vector3 = foot.position + UP * 0.012
            if _fits(safe):
                global_position = safe
                velocity = velocity.slide(foot.normal)
                apply_floor_snap()
                tunnel_saves += 1
                return
    var hit := _ray(before, after)
    if hit.is_empty():
        return
    var n: Vector3 = hit.normal
    if n.dot(after - before) > 0.0:
        n = -n
    var reach: float = absf(n.y) * capsule_center.y + (1.0 - absf(n.y)) * $Collider.shape.radius + 0.03
    global_position = hit.position + n * reach - capsule_center
    if velocity.dot(n) < 0.0:
        velocity = velocity.slide(n)
    tunnel_saves += 1

func _footsteps() -> void:
    var ground: bool = is_on_floor() and line == Web.NONE and wall == Vector3.ZERO and velocity.slide(UP).length() > 0.45
    var running: bool = wall != Vector3.ZERO and motion.selected == &"Wall_Run"
    for i in 2:
        if feet[i] < 0:
            continue
        var y := rig.get_bone_global_pose(feet[i]).origin.y
        if not (ground or running):
            foot_armed[i] = false
            foot_high[i] = y
        elif not foot_armed[i]:
            foot_high[i] = maxf(foot_high[i], y)
            if y < foot_high[i] - 0.1:
                foot_armed[i] = true
                foot_low[i] = y
        elif y < foot_low[i]:
            foot_low[i] = y
        elif y > foot_low[i] + 0.015:
            foot_armed[i] = false
            foot_high[i] = y
            if foot_low[i] < (-0.2 if running else -0.55):
                foot_steps += 1
                _cue("StepL" if i == 0 else "StepR")

func _land(impact: float, move: Vector2) -> void:
    _cue("Land")
    if impact < -28.0:
        _cue("Impact")
    if motion.selected in [&"DiveFall", &"DiveFallCycle"]:
        _play_once("DiveToRoll")
    else:
        _play_once("StdJumpLandToIdl" if move.is_zero_approx() else "StdJumpLandToRun", 0.33)

func _physics_process(dt: float) -> void:
    if race_locked:
        _camera_step(dt)
        return
    var look := _stick(JOY_AXIS_RIGHT_X, JOY_AXIS_RIGHT_Y)
    look.x += float(Input.is_physical_key_pressed(KEY_KP_6)) - float(Input.is_physical_key_pressed(KEY_KP_4))
    look.y += float(_held(KEY_KP_2, KEY_PAGEDOWN)) - float(_held(KEY_KP_8, KEY_PAGEUP))
    yaw -= look.x * dt * 3.25
    pitch = clampf(pitch - look.y * dt * 2.4, -LOOK_LIMIT, LOOK_LIMIT)
    var move := _movement()
    var forward := Vector3.FORWARD.rotated(UP, yaw)
    var direction := Vector3(move.x, 0.0, move.y).rotated(UP, yaw)
    var stick := _held(KEY_F, KEY_SHIFT) or Input.is_joy_button_pressed(0, JOY_BUTTON_B)
    var approach := stick and move.y < -0.3
    var wall_run: bool = approach and tuning.get("loco_allow_wallrun", true)
    var walk := move.length() > 0.0 and move.length() < 0.42
    var grounded := is_on_floor()
    if grounded or wall != Vector3.ZERO:
        if line == Web.NONE:
            air.begin()
        coyote = 0.11
        double_jump = true
    else:
        coyote -= dt
    wall_cooldown -= dt
    web_retry -= dt
    swing.cooldown = maxf(0.0, swing.cooldown - dt)
    action_time -= dt
    if not move.is_zero_approx() and (action.begins_with("Fidget") or action == &"StdJumpLandToIdl"):
        action_time = 0.0
    attach_buffer = 0.35 if attach_requested else attach_buffer - dt
    if not vault.is_empty():
        attach_requested = false
        jump_buffer = 0.0
        controls.zip = false
        controls.pending = false
        controls.throw_web = false
        _vault_step(dt)
        _camera_step(dt)
        web.update_strand(self, global_position + CHEST, dt)
        return
    var run_into_wall := wall == Vector3.ZERO and wall_cooldown <= 0.0 and approach and is_on_wall() and line != Web.ZIP
    if attach_buffer > 0.0 and line == Web.ZIP:
        attach_buffer = 0.0
    if attach_buffer > 0.0 or run_into_wall:
        _try_wall(direction.normalized() if not direction.is_zero_approx() else forward)
    attach_requested = false
    _web_input(direction, forward)
    if line != Web.SWING:
        boost_pressed = false
    if jump_delay > 0.0:
        if line != Web.NONE or wall != Vector3.ZERO or action != &"JumpLaunch":
            jump_delay = 0.0
        else:
            jump_delay = maxf(0.0, jump_delay - dt)
            if jump_delay < 0.00001:
                jump_delay = 0.0
                _ground_jump(jump_heading)
    if jump_buffer > 0.0 or (line == Web.ZIP and not web_zip.crawling and web_zip.jump_queued and web_zip.elapsed + 0.00001 >= web_zip.release_time):
        _jump(direction)
        jump_buffer -= dt
    if line == Web.SWING:
        _swing_step(direction, dt)
    else:
        melee.step(self, direction, dt)
        if line == Web.ZIP:
            velocity = web_zip.advance(self, direction, dt)
        elif wall != Vector3.ZERO:
            _wall_step(move, wall_run, dt)
            if not vault.is_empty():
                _camera_step(dt)
                return
        else:
            _ground_air_step(direction, _walk_speed if walk else _run_speed, dt)
    var incoming_speed := velocity.length()
    var impact := velocity.y
    var centre := global_position + capsule_center
    if grounded and wall == Vector3.ZERO and line == Web.NONE and velocity.y <= 0.0:
        _step_up(dt)
    move_and_slide()
    _guard_tunnel(centre)
    if grounded != is_on_floor() and melee.state != &"":
        if action == melee.state:
            action_time = 0.0
        melee.reset()
    if line == Web.ZIP:
        _zip_finish()
    var in_ocean: bool = global_position.y <= get_parent().WaterLevel and get_parent().HasOceanAt(global_position)
    if global_position.y < -25.0 or (in_ocean and not _ray(global_position + CHEST, global_position + UP * 22.0)):
        _respawn()
        grounded = true
    var exiting_swing := action_time > 0.0 and action.begins_with("JumpFromSwing")
    if is_on_floor() and not grounded and (impact < -2.0 or exiting_swing) and wall == Vector3.ZERO and line == Web.NONE:
        _land(impact, move)
    elif is_on_floor() and action == &"CrawlToAir" and action_time > 0.0:
        action_time = 0.0
    if line == Web.SWING and is_on_wall() and not _swing_wall(get_wall_normal(), incoming_speed):
        _release()
        if move.y < -0.3 and absf(get_wall_normal().y) < 0.2:
            _try_wall(-get_wall_normal())
    _animate(dt, move, walk)
    _footsteps()
    _camera_step(dt)
    var origin := global_position + CHEST
    if line != Web.NONE and hand >= 0:
        origin = rig.to_global(rig.get_bone_global_pose(hand) * web.grip)
    web.update_strand(self, origin, dt)
