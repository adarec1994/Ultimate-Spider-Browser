extends SceneTree

enum Web {NONE, SWING, ZIP}

var failures := 0

func _initialize() -> void:
    _run.call_deferred()

func _check(ok: bool, message: String) -> void:
    if ok:
        return
    failures += 1
    if failures <= 12:
        push_error(message)

func _sample(hero, state: StringName, name: StringName, clip: Animation) -> void:
    var time := clip.length * 0.36
    var tree = hero.Motion
    var skeleton: Skeleton3D = hero.Rig
    tree.Playback.start(state)
    tree.advance(0.0)
    tree.advance(time)
    _check(tree.Playback.get_current_node() == state, "Unreachable state %s" % state)
    if state == &"Swing_Cycle_A":
        time = 0.0
    for track in clip.get_track_count():
        var path := clip.track_get_path(track)
        if clip.track_get_type(track) == Animation.TYPE_VALUE:
            var chain := skeleton.get_node_or_null(NodePath(path.get_name(1)))
            var expected: Vector3 = clip.value_track_interpolate(track, time)
            _check(chain != null and expected.distance_to(chain.get(path.get_subname(0))) < 0.001,
                "%s failed symbiote pose for %s" % [name, path])
            continue
        var index := skeleton.find_bone(path.get_subname(0))
        if index < 0 or path.get_name(0) != skeleton.name:
            _check(false, "%s has an unbound track %s" % [name, path])
            continue
        match clip.track_get_type(track):
            Animation.TYPE_ROTATION_3D:
                var expected := clip.rotation_track_interpolate(track, time)
                var angle := skeleton.get_bone_pose_rotation(index).angle_to(expected)
                _check(angle < 0.01, "%s failed rotation for %s" % [name, path])
            Animation.TYPE_POSITION_3D:
                var expected := clip.position_track_interpolate(track, time)
                var error := skeleton.get_bone_pose_position(index).distance_to(expected)
                _check(error < 0.001, "%s failed position for %s" % [name, path])

func _verify_tree(hero, bones := 66, bindings := 291, clips := 287) -> void:
    var player: AnimationPlayer = hero.get_node("Visual/AnimationPlayer")
    var tree = hero.Motion
    var sampled := {}
    _check(hero.Rig.get_bone_count() == bones, "Unexpected hero rig")
    _check(hero.States.size() == bindings, "Incomplete player state table")
    _check(tree.Graph.has_transition("Walk", "RUN"), "Missing walk-to-run link")
    for state in tree.Clips:
        var node = tree.Graph.get_node(state)
        if state == &"Swing_Cycle_A":
            node = node.get_node("Poses")
        var blend := node is AnimationNodeBlendSpace1D
        var count: int = node.get_blend_point_count() if blend else 1
        for i in count:
            if blend:
                var path: String = "parameters/Swing_Cycle_A/Poses/blend_position" if state == &"Swing_Cycle_A" else "parameters/%s/blend_position" % state
                tree.set(path, float(i))
            var name: StringName = node.get_blend_point_node(i).animation if blend else node.animation
            _check(player.has_animation(name), "Missing clip %s" % name)
            if player.has_animation(name):
                _sample(hero, state, name, player.get_animation(name))
                sampled[name] = true
    for name in player.get_animation_list():
        _check(name == "RESET" or sampled.has(name), "No state for %s" % name)
    _check(sampled.size() >= clips, "Incomplete mounted animation library")
    print("Sampled ", sampled.size(), " clips across ", tree.Clips.size(), " states")
    tree.Playback.start("idle")
    tree.advance(0.0)

func _ray(hero, from: Vector3, to: Vector3) -> Dictionary:
    var query := PhysicsRayQueryParameters3D.create(from, to, hero.collision_mask)
    return hero.get_world_3d().direct_space_state.intersect_ray(query)

var camera_of = null
var heading := 0.0

func _steady(hero, yaw: float) -> void:
    camera_of = hero
    heading = yaw
    hero.Yaw = yaw

func _wait_ticks(count: int) -> void:
    for i in count:
        if camera_of != null and is_instance_valid(camera_of):
            camera_of.Yaw = heading
        await physics_frame

func _input_button(button: int, down: bool, mouse := false) -> void:
    var event
    if mouse:
        event = InputEventMouseButton.new()
        event.button_index = button
    else:
        event = InputEventKey.new()
        event.physical_keycode = button
        event.keycode = button
    event.pressed = down
    Input.parse_input_event(event)
    Input.flush_buffered_events()

func _verify_constraint(hero) -> void:
    var rope = hero.Swing
    var out := Vector3.RIGHT
    _check(rope.Constrain(out * 9.0, out * 40.0, 10.0, 0.0, 0.02).is_equal_approx(out * 40.0), "Slack web")
    _check(rope.Constrain(out * 10.0, out * 50.0, 10.0, 0.0, 0.02).length() < 0.001, "Taut web")
    _check(rope.Constrain(out * 10.0, out * 50.0, 10.0, 0.4, 0.02).is_equal_approx(out * 20.0), "Web entry smoothing")
    _check(rope.Constrain(out * 10.0, Vector3.ZERO, 9.8, 0.0, 0.02).is_equal_approx(out * -10.0), "Reel rate")

func _verify_ground_motion(hero) -> void:
    var turned: Vector3 = hero.Turn(Vector3.FORWARD, Vector3.RIGHT, Vector3.UP, 0.02, 10.0, 0.99)
    _check(absf(Vector3.FORWARD.angle_to(turned) - PI * 0.1) < 0.001, "Proportional turn")
    var near := Vector3.FORWARD.rotated(Vector3.UP, 0.1)
    _check(hero.Turn(Vector3.FORWARD, near, Vector3.UP, 0.02, 10.0, 0.99) == Vector3.FORWARD, "Turn dead zone")
    _check(absf(hero.WalkSpeed - 2.62) < 0.01 and absf(hero.RunSpeed - 8.305) < 0.01, "Clip stride speeds")
    _check(absf(hero.Motion.BlendTime(&"RUN") - 0.16) < 0.002, "Run blend time")
    hero.Wall = Vector3.LEFT
    hero.Facing = Vector3.UP
    hero.WallRunPush(Vector3.BACK)
    var way := Vector3(-1, 0, 5).normalized()
    _check(hero.Facing.is_equal_approx(way) and hero.velocity.is_equal_approx(way * 15.0 + Vector3.UP * 8.0), "Steered wall run push")
    hero.WallRunLaunch()
    _check(hero.velocity.y > 21.0 and hero.velocity.slide(Vector3.UP).normalized().is_equal_approx(way), "Wall run launch")
    hero.Respawn()
    _steady(hero, 0.0)

func _verify_swing_poses(hero) -> void:
    hero.Swing.Elapsed = 0.19
    _check(not hero.CanExitSwing(), "Early release gate")
    hero.Swing.Elapsed = 0.20
    _check(hero.CanExitSwing(), "Swing release threshold")
    hero.Swing.Elapsed = 0.0
    var poses = hero.SwingMotion
    var entries := {
        -141: "BackToSwing", -105: "BackLeftSideToSwing", -64: "LeftSideToSwing",
        -36: "FrontLeftSideToSwing", 30: "ForwardToSwing", 31: "FrontRightSideToSwing",
        61: "RightSideToSwing", 101: "BackRightSideToSwing", 141: "BackToSwing"
    }
    var forward := Vector3.FORWARD
    for degrees in entries:
        var arm := forward.rotated(Vector3.UP, -deg_to_rad(degrees))
        _check(poses.Launch(forward, forward, arm, false) == entries[degrees], "Launch at %d" % degrees)
    _check(poses.Launch(forward, forward, -forward, true) == &"JumpToSwingLaunch", "Ground launch priority")
    _check(is_equal_approx(hero.Motion.TimeToCycle("ForwardToSwing"), 28.0 / 30.0), "Forward clip lead")
    _check(is_equal_approx(hero.Motion.TimeToCycle("SwingReelUp"), 18.0 / 30.0), "Reel clip lead")
    var exits := {
        80: "JumpFromSwingFlail", 100: "JumpFromSwingNormal2", 115: "JumpFromSwingFlip2",
        125: "JumpFromSwingFlip3", 126: "JumpFromSwingFlip1"
    }
    for degrees in exits:
        var state = poses.Choose("Jump_From_Swing", {106: 11, 10: degrees}, "", -1.0)
        _check(state == exits[degrees], "Exit at %d" % degrees)
    var low := {106: 10.0, 10: 126.0, 17: 0.31}
    _check(poses.Choose("Jump_From_Swing", low, "", 0.25) == &"JumpFromSwingNormal1", "Low release")
    _check(poses.Choose("Jump_From_Swing", low, "", 0.75) == &"JumpFromSwingFlail", "Low release variant")
    _check(poses.Choose("Jump_From_Swing", {20: 1.0, 106: 15, 10: 150}, "", -1.0) == &"JumpFromSwingNormal1", "Priority exit")
    for degrees in [45, 90, 130, 210, 325]:
        poses.Frame = Basis(Vector3.RIGHT, deg_to_rad(degrees - 90.0))
        _check(is_equal_approx(poses.Angle(), degrees), "Swing angle %d" % degrees)
    var points := {0: 12.0, 11.25: 12.25, 22.5: 1.0, 90: 4.0, 180: 8.0, 225: 9.0, 270: 10.0, 337.5: 11.5}
    for degrees in points:
        _check(is_equal_approx(poses.Pose(degrees), points[degrees]), "Swing blend at %s" % degrees)
    for hz in [30, 60, 120]:
        var dt: float = 1.0 / hz
        var average: float = poses.Sample(60.0, 1.0 / 30.0, true)
        _check(is_equal_approx(average, 60.0), "History reset")
        for i in int(hz * 0.5):
            average = poses.Sample(120.0, dt, false)
        _check(is_equal_approx(average, 90.0), "Angle history at %d Hz" % hz)

    poses.Sample(60.0, 1.0 / 60.0, true)
    _check(is_equal_approx(poses.Sample(120.0, 1.0 / 60.0, false), 61.0), "Weighted half-frames")
    poses.Frame = Basis.IDENTITY
    _check(poses.WallPose(Vector3.RIGHT, 3.0, 12.0) == &"SwingBounceRight", "Right bounce")
    _check(poses.WallPose(Vector3.LEFT, 3.0, 12.0) == &"SwingBounceLeft", "Left bounce")
    _check(poses.WallPose(Vector3.BACK, 3.0, 12.0) == &"", "Head-on contact")
    _check(poses.WallPose(Vector3.RIGHT, 1.19, 9.99) == &"SwingToStickyHangLeft", "Left hang")
    _check(poses.WallPose(Vector3.LEFT, 1.19, 9.99) == &"SwingToStickyHangRight", "Right hang")
    _check(poses.WallPose(Vector3.LEFT, 1.2, 9.99) == &"", "Distant pivot")

func _verify_swing(hero) -> void:
    await _wait_ticks(15)
    var web = hero.Web
    _check(web.Texture != null and web.Texture.resource_name == "SPIDEYWEBSTRING.dds", "Missing web texture")
    for fx in ["SPDYWEBSPLATTER", "WEBSPLAT_CRNR"]:
        var effect = web.get_node_or_null(fx)
        _check(effect != null and effect.material_override != null, "Missing web effect " + fx)
        if effect and effect.material_override:
            var image = effect.material_override.albedo_texture.get_image()
            _check(image.get_pixel(2, 2).a < 0.05, "Opaque background on " + fx)
    for sound in ["web_shot", "web_swing", "web_shot_impact", "web_zip"]:
        _check(hero.Sounds.HasSamples(sound), "Missing web sounds " + sound)

    _input_button(KEY_W, true)
    _input_button(MOUSE_BUTTON_RIGHT, true, true)
    await _wait_ticks(12)
    _check(hero.Motion.Selected == &"JumpToSwing" and not hero.Line, "Ground takeoff")
    await _wait_ticks(16)
    _check(hero.Motion.Selected == &"JumpToSwingLaunch", "Ground entry clip")
    await _wait_ticks(8)
    _check(hero.Motion.Selected == &"Swing_Cycle_A", "Ground entry lead")
    _check(hero.Line == Web.SWING and web.visible, "Right mouse cast")
    _check(web.mesh.get_surface_count() == 2 and web.Points.size() == 4, "Strand and wrist curl")
    if web.Points.size() == 4:
        var wrist: Vector3 = hero.Rig.to_global(hero.Rig.get_bone_global_pose(hero.Hand) * web.Grip)
        _check(web.Points[0].distance_to(wrist) < 0.02, "Strand separated from hand")
        _check(web.Points[3].is_equal_approx(hero.Anchor), "Strand missed anchor")
    var length_before = hero.Swing.Length
    _input_button(KEY_E, true)
    await _wait_ticks(18)
    _input_button(KEY_E, false)
    _check(hero.Motion.Selected == &"SwingReelUp" and hero.Swing.Length < length_before, "Reel")
    _input_button(KEY_Q, true)
    await _wait_ticks(3)
    _input_button(KEY_Q, false)
    _check(hero.Motion.Selected == &"Swing_Cycle_A", "Stop reeling")
    _check(hero.Swing.Cooldown > 0.0, "Swing boost")
    var cooldown = hero.Swing.Cooldown
    _input_button(KEY_Q, true)
    await _wait_ticks(11)
    _input_button(KEY_Q, false)
    _check(hero.Swing.Cooldown < cooldown, "Boost cooldown")
    _check(web.Splat != null and web.Splat.visible, "Wall impact")
    _input_button(MOUSE_BUTTON_RIGHT, false, true)
    _input_button(KEY_W, false)
    await _wait_ticks(3)
    _check(not hero.Line and web.ReleasedCount == 1 and hero.velocity.length() > 4.0, "Swing release")

    hero.Respawn()

    _steady(hero, 0.0)
    hero.position = Vector3(-211.0, 0.15, -30.0)
    await _wait_ticks(15)
    _steady(hero, -PI / 2.0)
    _input_button(KEY_C, true)
    _input_button(KEY_V, true)
    await _wait_ticks(7)
    _check(hero.Line == Web.ZIP, "Two-button zip")
    _input_button(KEY_C, false)
    _input_button(KEY_V, false)
    hero.Respawn()
    _steady(hero, 0.0)
    hero.position = Vector3(-211.0, 0.15, -30.0)
    await _wait_ticks(15)
    _input_button(KEY_W, true)
    _input_button(KEY_C, true)
    await _wait_ticks(48)
    _check(hero.Line == Web.SWING, "Keyboard swing")
    var active_anchor: Vector3 = hero.Anchor
    _input_button(KEY_V, true)
    await _wait_ticks(2)
    _input_button(KEY_V, false)
    _check(hero.Line == Web.SWING and hero.Anchor == active_anchor, "Fired a zip from the swing pose")
    await _wait_ticks(33)
    var first_anchor: Vector3 = hero.Anchor
    _check(hero.velocity.y > 0.0, "Street upswing")
    _input_button(KEY_C, false)
    await _wait_ticks(18)
    _input_button(KEY_C, true)
    await _wait_ticks(33)
    _check(hero.Line == Web.SWING and hero.Anchor.distance_to(first_anchor) > 5.0, "Chained swing")
    var pose = hero.SwingMotion
    var inputs := {10: pose.Angle(), 17: hero.Swing.Elapsed, 106: hero.Visual.global_position.y}
    var exits := [pose.Choose("Jump_From_Swing", inputs, "", 0.0), pose.Choose("Jump_From_Swing", inputs, "", 1.0)]
    _input_button(KEY_SPACE, true)
    _input_button(KEY_C, false)
    await _wait_ticks(8)
    _input_button(KEY_SPACE, false)
    _input_button(KEY_W, false)
    _check(not hero.Line and hero.Air.AllowsDouble and hero.Motion.Selected in exits, "Jump off web")
    _check(hero.Air.Strength == 1.0 and hero.Facing.dot(Vector3.FORWARD.rotated(Vector3.UP, hero.Yaw)) > 0.99,
        "Swing jump did not return full air control")
    await _wait_ticks(60)
    _check(web.ReleasedCount == 0, "Released web cleanup")

func _verify_swing_wall(hero) -> void:
    hero.Respawn()
    _steady(hero, 0.0)
    hero.position = Vector3(-211.0, 0.15, -30.0)
    await _wait_ticks(15)
    _input_button(KEY_C, true)
    await _wait_ticks(48)
    _check(hero.Line == Web.SWING, "No strand for wall test")
    for i in 90:
        if hero.Motion.Selected == &"Swing_Cycle_A":
            break
        await _wait_ticks(1)
    var barrier := StaticBody3D.new()
    var collider := CollisionShape3D.new()
    var shape := BoxShape3D.new()
    shape.size = Vector3(0.4, 10.0, 20.0)
    collider.shape = shape
    barrier.add_child(collider)
    root.add_child(barrier)
    barrier.global_position = hero.global_position + Vector3.LEFT * 0.56
    hero.Swing.Pivot = hero.global_position + Vector3.UP * 18.0
    hero.Swing.Contact = hero.Swing.Pivot
    hero.Anchor = hero.Swing.Contact
    hero.Swing.Length = 17.3
    hero.Swing.ClearanceLength = 17.3
    hero.SwingMotion.Frame = Basis.IDENTITY
    hero.velocity = Vector3(-5.0, 0.0, -4.0)
    await _wait_ticks(4)
    _check(hero.Motion.Selected == &"SwingToStickyHangLeft", "Slow side contact")
    _check(absf(hero.global_position.x - barrier.global_position.x - 0.2 - 0.58) < 0.01, "Hang clearance")
    await _wait_ticks(39)
    _check(hero.Motion.Selected == &"SwingStickyHangLeft" and hero.velocity.is_zero_approx(), "Hold wall")
    _input_button(KEY_W, true)
    await _wait_ticks(5)
    _check(hero.Motion.Selected == &"SwingStickyHangLeftPushOff", "Push off")
    await _wait_ticks(36)
    _check(hero.Motion.Selected == &"Swing_Cycle_A", "Resume swing")
    hero.velocity = Vector3(-11.0, 0.0, -18.0)
    await _wait_ticks(5)
    _check(hero.Motion.Selected == &"SwingBounceRight" and hero.Line == Web.SWING, "Fast side contact")
    _input_button(KEY_W, false)
    _input_button(KEY_C, false)
    barrier.queue_free()

func _verify_traversal(hero) -> void:
    hero.Respawn()
    _steady(hero, 0.0)
    var trigger := InputEventJoypadMotion.new()
    trigger.axis = JOY_AXIS_TRIGGER_RIGHT
    trigger.axis_value = 0.49
    hero.Controls.Event(trigger)
    _check(not hero.Controls.Pending, "Trigger noise started a web")
    trigger.axis_value = 0.85
    hero.Controls.Event(trigger)
    _check(hero.Controls.Pending, "Trigger press")
    trigger.axis_value = 0.0
    hero.Controls.Event(trigger)
    _check(not hero.Controls.Pending and not hero.Controls.Swing, "Trigger release")
    await _wait_ticks(70)
    _check(hero.is_on_floor() and not hero.Line and hero.Motion.Selected == &"idle", "Unprompted web at startup")
    _input_button(KEY_C, true)
    hero.ClearInput()
    await _wait_ticks(36)
    _check(not hero.Line and hero.is_on_floor(), "Held input carried into play")
    _input_button(KEY_C, false)
    _input_button(KEY_C, true)
    await _wait_ticks(46)
    _check(hero.Line == Web.SWING, "Fresh press after reset")
    _input_button(KEY_SPACE, true)
    await _wait_ticks(2)
    _input_button(KEY_SPACE, false)
    await _wait_ticks(25)
    _check(not hero.Line and not hero.Controls.Pending, "Jump automatically cast a second strand")
    _input_button(KEY_C, false)

    hero.Respawn()

    _steady(hero, 0.0)
    hero.Facing = Vector3.LEFT
    await _wait_ticks(15)
    _input_button(KEY_C, true)
    _input_button(KEY_V, true)
    await _wait_ticks(4)
    _check(hero.Line == Web.ZIP and hero.Motion.Selected == &"ZipJumpPull", "Rooftop zip")
    _input_button(KEY_V, false)
    for tick in 75:
        await _wait_ticks(1)
        if hero.Line != Web.ZIP:
            break
    _check(not hero.Line and not hero.Controls.Pending, "Lifting only V started a swing")
    _input_button(KEY_C, false)

    hero.Respawn()

    _steady(hero, 0.0)
    hero.position = Vector3(-211, 0.15, -30)
    hero.Facing = Vector3.RIGHT
    await _wait_ticks(15)
    _steady(hero, -PI / 2.0)
    _input_button(MOUSE_BUTTON_LEFT, true, true)
    _input_button(MOUSE_BUTTON_RIGHT, true, true)
    await _wait_ticks(4)
    _check(hero.Web.Points.is_empty() and hero.is_on_floor(), "Web before firing signal")
    await _wait_ticks(4)
    _check(hero.Line == Web.ZIP and hero.Web.Points.size() == 2, "Mouse zip strand")
    _input_button(MOUSE_BUTTON_RIGHT, false, true)
    _input_button(MOUSE_BUTTON_LEFT, false, true)
    _input_button(KEY_SHIFT, true)
    await _wait_ticks(48)
    _input_button(KEY_SHIFT, false)
    _check(hero.Wall.x < -0.9 and not hero.Line, "Zip wall arrival")
    await _wait_ticks(20)
    var y: float = hero.position.y
    _input_button(KEY_V, true)
    _input_button(KEY_C, true)
    await _wait_ticks(4)
    _check(hero.Motion.Selected == &"CrawlToZip", "Wall zip launch")
    _input_button(KEY_C, false)
    _input_button(KEY_V, false)
    await _wait_ticks(16)
    _check(hero.Web.Points.size() == 2 and absf(hero.position.y - y) < 0.04, "Wall zip did not brace during pull")
    _check(hero.Visual.basis.y.dot(Vector3.LEFT) > 0.98 and -hero.Visual.basis.z.y > 0.98, "Lost wall-space pose")
    await _wait_ticks(22)
    _check(hero.velocity.y > 30.0 and hero.Motion.Selected == &"CrawlToZip", "Wall zip travel")
    await _wait_ticks(26)
    _check(hero.Wall.x < -0.9 and hero.position.y > y + 18.5, "Wall zip endpoint")
    _check(hero.WallState.begins_with("Crawl_Crouch"), "Missing zip catch")

    hero.Respawn()

    _steady(hero, 0.0)
    hero.position = Vector3(-211, 7, -31.8)
    hero.Facing = Vector3.RIGHT
    await _wait_ticks(7)
    _steady(hero, -PI / 2.0)
    _input_button(KEY_C, true)
    _input_button(KEY_V, true)
    await _wait_ticks(6)
    _check(hero.Motion.Selected == &"FallZipJump" and hero.WebZip.Travel == 0.0, "Air zip wind-up")
    await _wait_ticks(23)
    _check(hero.velocity.y > 0.0 and hero.Web.Points.is_empty(), "Air zip arc")
    _input_button(KEY_C, false)
    _input_button(KEY_V, false)
    _input_button(KEY_SHIFT, true)
    await _wait_ticks(84)
    _input_button(KEY_SHIFT, false)
    _check(hero.position.y > 0.0 and hero.Wall != Vector3.ZERO, "Recessed zip arrival")

    hero.Respawn()

    _steady(hero, 0.0)
    hero.position = Vector3(-204, 0.23, -49.69)
    _steady(hero, -PI / 2.0)
    hero.Facing = Vector3.RIGHT
    await _wait_ticks(8)
    _input_button(KEY_W, true)
    await _wait_ticks(55)
    _input_button(KEY_W, false)
    _check(hero.is_on_floor() and hero.is_on_wall() and absf(hero.position.x + 200.31) < 0.12, "Storefront gap")

    hero.Respawn()

    _steady(hero, 0.0)
    hero.position = Vector3(-211, 10, -30)
    await _wait_ticks(36)
    _check(hero.Motion.Selected == &"JumpToFly", "Dived on a short drop")
    hero.Respawn()
    _steady(hero, 0.0)
    hero.position = Vector3(-211, 75, -30)
    hero.PlayOnce("StdJumpLandToIdl", 0.33)
    await _wait_ticks(4)
    _check(hero.Motion.Selected == &"DiveFall", "Ground pose retained in free fall")
    await _wait_ticks(14)
    _check(hero.Motion.Selected == &"DiveFall", "Missing dive entry")
    await _wait_ticks(66)
    _check(hero.Motion.Selected == &"DiveFallCycle", "Missing dive cycle")
    await _wait_ticks(51)
    _check(hero.is_on_floor() and hero.Motion.Selected == &"DiveToRoll", "Dive landing")

func _verify_anchor(hero) -> void:
    var origin := Vector3(20.0, 500.0, -616.0)
    var aim := Vector3(0.0, 36.0, -30.0)
    var ledge := StaticBody3D.new()
    var collider := CollisionShape3D.new()
    var shape := ConcavePolygonShape3D.new()
    shape.backface_collision = true
    shape.set_faces(PackedVector3Array([Vector3(-3,-1,0), Vector3(3,-1,0), Vector3(0,1,0)]))
    collider.shape = shape
    ledge.add_child(collider)
    root.add_child(ledge)
    ledge.global_position = origin + aim
    await _wait_ticks(2)
    var pairs: PackedVector3Array = hero.get_parent().WebSurfaces(origin, origin + aim, hero.collision_mask)
    _check(pairs.size() >= 2 and pairs[0].is_equal_approx(origin + aim), "Closest ledge contact")
    var rope = hero.Swing
    _check(rope.Pick(hero, origin, aim, 485.0, 10.0, pairs) > 0.0, "Reachable anchor rejected")
    _check(rope.Pivot.is_equal_approx(origin + aim + Vector3.BACK * 5.0), "Wall pivot offset")
    var block := StaticBody3D.new()
    var box := CollisionShape3D.new()
    box.shape = BoxShape3D.new()
    block.add_child(box)
    root.add_child(block)
    block.global_position = origin + (aim + Vector3.BACK * 5.0) * 0.5
    await _wait_ticks(2)
    _check(rope.Pick(hero, origin, aim, 485.0, 10.0, pairs) == 0.0, "Web through obstruction")
    block.queue_free()
    ledge.queue_free()

func _box(center: Vector3, size: Vector3) -> StaticBody3D:
    var body := StaticBody3D.new()
    var collider := CollisionShape3D.new()
    var shape := BoxShape3D.new()
    shape.size = size
    collider.shape = shape
    body.add_child(collider)
    root.add_child(body)
    body.global_position = center
    return body

func _verify_climb(hero) -> void:
    hero.Respawn()

    _steady(hero, 0.0)
    await _wait_ticks(30)
    hero.global_position = Vector3(-200.32, 1.2, -30.0)
    hero.Wall = Vector3.LEFT
    hero.Sprinting = true
    hero.reset_physics_interpolation()
    _input_button(KEY_W, true)
    await _wait_ticks(20)
    _steady(hero, PI / 2.0)
    _input_button(KEY_C, true)
    _input_button(KEY_V, true)
    await _wait_ticks(3)
    _check(hero.Line == Web.ZIP and hero.Wall == Vector3.ZERO and hero.Motion.Selected == &"CrawlToZip", "Wall-run zip")
    _check(hero.WebZip.Crawling and hero.Anchor.y - hero.position.y > 19.0, "Wall-run zip didn't follow the run up the wall")
    _input_button(KEY_C, false)
    _input_button(KEY_V, false)
    _input_button(KEY_W, false)
    await _wait_ticks(10)

func _verify_roofs_and_floors(hero) -> void:
    var roof := Vector3(-211.7907, 9.127, 1156.597)
    var surface: Dictionary = _ray(hero, roof + Vector3.UP, roof - Vector3.UP)
    _check(not surface.is_empty() and surface.position.distance_to(roof) < 0.01, "Warehouse roof missing")
    for floor_at in [Vector3(464.33, 0.201, -359.01), Vector3(365.62, 0.201, -551.84),
            Vector3(34.7119, 61.2, -1209.166), Vector3(231.5429, 165.25, 950.3832),
            Vector3(964.5555, 0.402, 1496.315), Vector3(330, 177.202, 786.6667),
            roof + Vector3.LEFT * 0.5]:
        hero.Respawn()
        _steady(hero, 0.0)
        hero.position = floor_at + Vector3.UP * 1.6
        await _wait_ticks(2)
        hero.velocity = Vector3.DOWN * 68
        await _wait_ticks(5)
        _check(hero.is_on_floor() and hero.position.distance_to(floor_at) < 0.09, "Missed solid floor at %s" % floor_at)

    for label in ["LE", "MF"]:
        var districts = hero.get_parent().find_children(label, "MeshInstance3D", true, false)
        _check(not districts.is_empty(), "Missing grass district " + label)
        for node in districts:
            for i in node.mesh.get_surface_count():
                var material = node.mesh.surface_get_material(i)
                if "grass" in material.resource_name:
                    _check(material.get_shader_parameter("diffuse") != null, "Flat grass in " + label)

    var pad := Vector3(40, 610, -616)
    var tile := _box(pad - Vector3.UP * 0.02, Vector3(3, 0.04, 3))
    hero.Respawn()
    _steady(hero, 0.0)
    hero.position = pad + Vector3.UP * 0.5
    await _wait_ticks(2)
    var before: Vector3 = hero.position + Vector3.UP * 0.825
    hero.position = pad - Vector3.UP * 0.18
    hero.velocity = Vector3.DOWN * 40
    hero.GuardTunnel(before)
    _check(hero.position.y >= pad.y and hero.velocity.y >= -0.01, "Feet through a thin tile")
    tile.queue_free()

    for i in 3:
        hero.Respawn()
        _steady(hero, 0.0)
        await _wait_ticks(10)
        var wall := Vector3(0.232407, 0, 0.972619).normalized() if i == 1 else Vector3.LEFT
        var roof_y := 28.19 if i == 1 else 62.202
        hero.position = Vector3(-238.0779, 23.35002, -126.6839) if i == 1 else Vector3(-200.328, 57.552, -31.8)
        hero.Wall = wall
        hero.Facing = Vector3.UP
        _steady(hero, atan2(wall.x, wall.z))
        _input_button(KEY_W, true)
        await _wait_ticks(6)
        _input_button(KEY_SHIFT, true)
        if i == 2:
            _input_button(KEY_C, true)
            _input_button(KEY_V, true)
        var rounded := false
        var zipped := false
        for tick in 165:
            await physics_frame
            rounded = rounded or hero.Rounding
            zipped = zipped or hero.Line == Web.ZIP
            if hero.is_on_floor() and hero.Wall == Vector3.ZERO and hero.Line == Web.NONE and tick > 10:
                break
        for key in [KEY_W, KEY_SHIFT, KEY_C, KEY_V]:
            _input_button(key, false)
        _check((rounded or zipped) and hero.is_on_floor() and absf(hero.position.y - roof_y) < 0.1,
            "Failed to climb roof %d at %s" % [i, hero.position])
        _check(zipped == (i == 2), "Unexpected zip state on roof %d" % i)

func _verify_air_control(hero) -> void:
    var base := Vector3(100, 720, 10)
    var pad := _box(base - Vector3.UP * 0.5, Vector3(140, 1, 140))
    var face := _box(base + Vector3(39, 16, 0), Vector3(1, 36, 12))
    for held in [false, true]:
        hero.Respawn()
        _steady(hero, 0.0)
        hero.position = base + Vector3.UP * 0.08
        _steady(hero, -PI / 2.0)
        await _wait_ticks(12)
        _input_button(KEY_SPACE, true)
        await _wait_ticks(9)
        if not held:
            _input_button(KEY_SPACE, false)
        _input_button(KEY_W, true)
        await _wait_ticks(18)
        _input_button(KEY_W, false)
        _check(absf(hero.velocity.x - 8.0) < 0.02 and hero.Facing.x > 0.99, "Camera-relative jump control")
        _check(hero.velocity.y > 7.0 if held else hero.velocity.y < 0.0, "Jump release did not shorten ascent")
        await _wait_ticks(1)
        _check(absf(hero.velocity.x - 7.5) < 0.02, "Missing correction on stick release")
        if held:
            _input_button(KEY_S, true)
            await _wait_ticks(18)
            _input_button(KEY_S, false)
            _check(hero.velocity.x < -2.9 and hero.Facing.x < -0.99, "Could not reverse a jump")
            _input_button(KEY_SPACE, false)

    for moving in [false, true]:
        hero.Respawn()
        _steady(hero, 0.0)
        hero.position = base + Vector3.UP * 48.0
        await _wait_ticks(9)
        hero.velocity = Vector3(0, -10, -16)
        _input_button(KEY_D, true)
        await _wait_ticks(18)
        var flat: Vector3 = hero.velocity.slide(Vector3.UP)
        _check(absf(flat.length() - 15.9) < 0.05 and absf(flat.x - 4.08) < 0.05, "Fall steering lost momentum")
        _check(hero.Facing.x > 0.99, "Airborne heading lagged behind the controls")
        if not moving:
            _input_button(KEY_D, false)
        _input_button(KEY_SPACE, true)
        await _wait_ticks(1)
        var gain: float = hero.velocity.x - flat.x
        _check(gain > 5.0 if moving else absf(gain) < 0.01, "Directional and neutral double jump impulses")
        _check(hero.velocity.y > 21.0 and hero.velocity.y < 22.0, "Double jump ignored gravity at takeoff")
        _input_button(KEY_D, false)
        _input_button(KEY_SPACE, false)

    hero.Respawn()

    _steady(hero, 0.0)
    hero.position = base + Vector3(38.17, 10, 0)
    hero.Wall = Vector3.LEFT
    hero.Facing = Vector3.UP
    _input_button(KEY_SPACE, true)
    await _wait_ticks(2)
    _input_button(KEY_S, true)
    await _wait_ticks(28)
    _check(absf(hero.Air.Strength - 0.65) < 0.001 and hero.velocity.z > 7.4 and hero.velocity.x < -10.0,
        "Wall jump steering ramp")
    _input_button(KEY_SPACE, false)
    _input_button(KEY_S, false)

    for airborne in [false, true]:
        hero.Respawn()
        _steady(hero, 0.0)
        hero.position = base + Vector3.UP * (13.0 if airborne else 0.08)
        hero.Facing = Vector3.RIGHT
        await _wait_ticks(12)
        hero.velocity = Vector3.ZERO
        _input_button(KEY_C, true)
        _input_button(KEY_V, true)
        await _wait_ticks(24)
        _input_button(KEY_C, false)
        _input_button(KEY_V, false)
        _input_button(KEY_S, true)
        await _wait_ticks(15)
        _check(hero.Line == Web.ZIP and hero.velocity.x > 30.0, "Steering cut the launch boost")
        if airborne:
            _check(absf(hero.velocity.z - 2.33) < 0.03, "Air zip did not ramp steering over the first quarter second")
            await _wait_ticks(15)
            _check(absf(hero.velocity.z - 8.8) < 0.05, "Air zip failed to reach full control")
            await _wait_ticks(30)
            _check(hero.Line == Web.NONE and hero.velocity.z > 21.0 and hero.Wall == Vector3.ZERO,
                "Lost control at the end of the zip")
        else:
            _check(absf(hero.velocity.z) < 0.01, "Bent the fixed ground zip launch")
        _input_button(KEY_S, false)
    hero.Respawn()
    _steady(hero, 0.0)
    pad.queue_free()
    face.queue_free()

func _verify_wall_jumps(hero) -> void:
    var base := Vector3(100, 720, 10)
    var pad := _box(base - Vector3.UP * 0.5, Vector3(140, 1, 140))
    var face := _box(base + Vector3(39, 16, 0), Vector3(1, 36, 12))
    var sounds = hero.Sounds
    for down in [false, true]:
        hero.Respawn()
        _steady(hero, 0.0)
        hero.position = base + Vector3(38.17, 10, 0)
        hero.Wall = Vector3.LEFT
        hero.Facing = Vector3.DOWN if down else Vector3.UP
        await _wait_ticks(3)
        _input_button(KEY_SPACE, true)
        await _wait_ticks(3)
        if down:
            _check(hero.Air.Type == 5 and hero.Motion.Selected == &"JumpRelease" and hero.velocity.is_zero_approx(), "Wall release wind-up")
            await _wait_ticks(12)
            _check(hero.velocity.y < 0.0 and absf(hero.velocity.x) < 0.6, "Wall release drop")
        else:
            _check(hero.Air.Type == 6 and hero.Motion.Selected == &"Jump_Off_Wall_Flip_State", "Idle wall jump state")
            _check(hero.velocity.x < -12.0 and hero.velocity.y > 11.0, "Idle wall jump launch")
        _input_button(KEY_SPACE, false)

    hero.Respawn()

    _steady(hero, 0.0)
    hero.position = base + Vector3(36.6, 14, 0)
    _steady(hero, -PI / 2.0)
    hero.Facing = Vector3.RIGHT
    await _wait_ticks(2)
    _input_button(KEY_W, true)
    _input_button(KEY_SPACE, true)
    await _wait_ticks(1)
    _check(hero.Air.Type == 4 and not hero.Air.AllowsDouble, "Air wall jump not chosen over the double jump")
    _input_button(KEY_W, false)
    var wait := 0
    while hero.velocity.x > -8.0 and wait < 15:
        await _wait_ticks(1)
        wait += 1
    _check(hero.velocity.x < -8.0 and hero.velocity.y > 3.0, "Air wall jump launch")
    var locked := 0
    while not hero.Air.AllowsDouble and locked < 40:
        await _wait_ticks(1)
        locked += 1
    print("Air wall jump: launch ", wait, " unlock ", locked)
    _check(locked in range(11, 15), "Double jump locked for %d ticks after a wall jump" % locked)
    _input_button(KEY_SPACE, false)

    hero.Respawn()

    _steady(hero, 0.0)
    hero.position = base + Vector3.UP * 5.0
    await _wait_ticks(2)
    sounds.Played.clear()
    await _wait_ticks(60)
    _check(hero.is_on_floor() and sounds.Count("jump_land_default") == 1, "Landing sound")
    _input_button(KEY_W, true)
    await _wait_ticks(60)
    _input_button(KEY_W, false)
    _check(sounds.Count("footstep_left") in [1, 2, 3] and sounds.Count("footstep_right") in [1, 2, 3], "Run footsteps")
    hero.Respawn()
    _steady(hero, 0.0)
    pad.queue_free()
    face.queue_free()

func _verify_zip_targets(hero) -> void:
    var base := Vector3(40.0, 600.0, -616.0)
    var wall := _box(base + Vector3(-3, 23, 0), Vector3(6, 46, 9))
    var trim := _box(base + Vector3(0.33, 7, 0), Vector3(0.68, 0.35, 9))
    hero.Respawn()
    _steady(hero, 0.0)
    await _wait_ticks(10)
    hero.position = base + Vector3(0.32, 1, 0)
    hero.Wall = Vector3.RIGHT
    hero.Facing = Vector3.BACK
    _input_button(KEY_W, true)
    _input_button(KEY_C, true)
    _input_button(KEY_V, true)
    await _wait_ticks(3)
    for key in [KEY_W, KEY_C, KEY_V]:
        _input_button(key, false)
    _check(hero.Line == Web.ZIP and hero.Anchor.y > base.y + 21.5, "Latched onto the underside of a sill")
    _check(hero.WebZip.Clearance > 0.0, "Missing capsule clearance around wall trim")
    _check(hero.Web.Points.is_empty(), "Early wall strand")
    var max_x := 0.0
    for i in 68:
        await physics_frame
        max_x = maxf(max_x, hero.position.x - base.x)
    _check(max_x > 0.97 and hero.position.y > base.y + 19.0 and hero.Wall.x > 0.95, "Wall zip blocked by projecting trim")
    trim.queue_free()
    var rail := _box(base + Vector3(21, 0.6, 0), Vector3(0.25, 1.2, 8))
    var pad := _box(base + Vector3(15, -0.5, 0), Vector3(34, 1, 9))
    hero.Respawn()
    _steady(hero, 0.0)
    hero.global_position = base + Vector3(26, 0.09, 0)
    hero.Facing = Vector3.LEFT
    await _wait_ticks(10)
    _input_button(KEY_C, true)
    _input_button(KEY_V, true)
    await _wait_ticks(8)
    _input_button(KEY_C, false)
    _input_button(KEY_V, false)
    _check(hero.Line == Web.ZIP and absf(hero.Anchor.x - base.x - 21.125) < 0.02, "Direct hit skipped the railing")
    await _wait_ticks(28)
    _check(hero.position.x < base.x + 20.5 and hero.position.y > base.y + 1.2, "Clipped the top of the railing")
    await _wait_ticks(41)
    _check(hero.position.x < base.x + 7.0 and hero.is_on_floor(), "Zip failed to clear the railing")
    for part in [pad, rail, wall]:
        part.queue_free()
    hero.Respawn()
    _steady(hero, 0.0)

func _verify_zip_boost(hero) -> void:
    var base := Vector3(100, 600, 10)
    var pad := _box(base - Vector3.UP * 0.5, Vector3(100, 1, 14))
    var face := _box(base + Vector3(35, 18, 0), Vector3(1, 40, 20))
    for stagger in [0, 2]:
        hero.Respawn()
        _steady(hero, 0.0)
        hero.position = base + Vector3.UP * 0.05
        hero.Facing = Vector3.RIGHT
        _steady(hero, -PI / 2.0)
        await _wait_ticks(12)
        _input_button(KEY_W, true)
        await _wait_ticks(14)
        _check(absf(hero.velocity.x - 8.3) < 0.05, "Running start for zip")
        _input_button(KEY_C, true)
        await _wait_ticks(stagger)
        _input_button(KEY_V, true)
        await _wait_ticks(2)
        for key in [KEY_W, KEY_C, KEY_V]:
            _input_button(key, false)
        await _wait_ticks(22)
        _check(hero.Line == Web.ZIP and hero.WebZip.Grounded and hero.WebZip.Travel == 0.0,
            "Running zip moved before the release marker")
        await _wait_ticks(1)
        _check(absf(hero.velocity.x - 30.3) < 0.1, "Zip from a run with %d ticks between buttons" % stagger)

    hero.Respawn()

    _steady(hero, 0.0)
    hero.position = base + Vector3.UP * 14.0
    hero.Facing = Vector3.RIGHT
    await _wait_ticks(2)
    hero.velocity = Vector3(20, -34, 0)
    var start: Vector3 = hero.position
    _input_button(KEY_C, true)
    _input_button(KEY_V, true)
    await _wait_ticks(2)
    _input_button(KEY_C, false)
    _input_button(KEY_V, false)
    await _wait_ticks(22)
    _check(hero.Line == Web.ZIP and absf(hero.Anchor.y - start.y - 0.81) < 0.01, "Falling zip missed the level wall")
    _check(absf(hero.position.y - start.y) < 0.01 and hero.WebZip.Travel == 0.0, "Falling through the cast")
    await _wait_ticks(1)
    _check(absf(hero.velocity.x - 42.11) < 0.1 and hero.velocity.y > 16.0, "Missing air zip impulse")
    _check(not hero.WebZip.CanRecast(hero.velocity), "Allowed a second zip on ascent")
    _check(not hero.WebZip.CanRecast(Vector3(30, -6, 0)) and hero.WebZip.CanRecast(Vector3(30, -6.1, 0)),
        "Wrong descent threshold for a second zip")
    await _wait_ticks(5)
    _check(hero.velocity.x > 41.0 and hero.velocity.x < 41.5, "Incorrect drag after the launch")
    _input_button(KEY_SHIFT, true)
    await _wait_ticks(50)
    _input_button(KEY_SHIFT, false)
    _check(hero.Wall.x < -0.9, "Boost crossed the target wall")
    hero.Respawn()
    _steady(hero, 0.0)
    pad.queue_free()
    face.queue_free()

    var off_axis := _box(base + Vector3(30, 30, 3), Vector3(1, 12, 1))
    hero.position = base + Vector3.UP * 30.0
    hero.Facing = Vector3.RIGHT
    await _wait_ticks(3)
    _input_button(KEY_C, true)
    _input_button(KEY_V, true)
    await _wait_ticks(2)
    _input_button(KEY_C, false)
    _input_button(KEY_V, false)
    _check(hero.Line == Web.NONE and hero.velocity.y < 0.0, "Empty air zip acquired a wide side target")
    off_axis.queue_free()
    hero.Respawn()
    _steady(hero, 0.0)

    var origin := base + Vector3.UP * 30.0
    var lower := _box(origin + Vector3(20, 0.31, 0), Vector3(1, 0.4, 3))
    var upper := _box(origin + Vector3(34, 1.66, 0), Vector3(1, 0.4, 3))
    hero.position = origin
    hero.Facing = Vector3.RIGHT
    await _wait_ticks(2)
    _input_button(KEY_C, true)
    _input_button(KEY_V, true)
    await _wait_ticks(2)
    _input_button(KEY_C, false)
    _input_button(KEY_V, false)
    _check(hero.Line == Web.ZIP and absf(hero.Anchor.x - origin.x - 19.5) < 0.02,
        "Alternate rays chose by distance instead of probe order")
    lower.queue_free()
    upper.queue_free()
    hero.Respawn()
    _steady(hero, 0.0)

func _verify_zip_and_jump_events(hero) -> void:
    var pad := Vector3(42, 700, -615)
    var landing := _box(pad + Vector3(40, -0.5, 0), Vector3(90, 1, 8))
    hero.Respawn()
    _steady(hero, 0.0)
    hero.global_position = pad + Vector3.UP * 7.2
    hero.Facing = Vector3.LEFT
    await _wait_ticks(2)
    hero.velocity = Vector3(12, -2, 0)
    _input_button(KEY_D, true)
    _input_button(KEY_C, true)
    _input_button(KEY_V, true)
    await _wait_ticks(4)
    for key in [KEY_D, KEY_C, KEY_V]:
        _input_button(key, false)
    _check(hero.Line == Web.ZIP and hero.Anchor.x - pad.x > 56.0, "Air zip selected a short ground hit")
    _check(hero.position.x > pad.x + 0.4 and hero.position.x < pad.x + 1.0, "Lost incoming air zip momentum")
    var impulse: Vector3 = hero.WebZip.Launch - hero.WebZip.Momentum
    _check(absf(hero.WebZip.Momentum.x - 10.0) < 0.01, "Incorrect air zip momentum limit")
    _check(absf(impulse.slide(Vector3.UP).length() * hero.WebZip.Duration - 30.0) < 0.01, "Air zip impulse range")
    _input_button(KEY_SPACE, true)
    _input_button(KEY_SPACE, false)
    await _wait_ticks(10)
    _check(hero.Line == Web.ZIP and hero.Motion.Selected == &"FallZipJump", "Interrupted the zip before ANIM_ACTION")
    await _wait_ticks(15)
    _check(hero.Line == Web.NONE and hero.Motion.Playback.get_current_node() == &"LaunchDoubleJump" and hero.velocity.y > 0,
        "Lost buffered jump on air zip")
    hero.Respawn()
    _steady(hero, 0.0)
    hero.global_position = pad + Vector3.UP * 0.1
    await _wait_ticks(12)
    hero.Sounds.Played.clear()
    _input_button(KEY_SPACE, true)
    _input_button(KEY_SPACE, false)
    await _wait_ticks(2)
    _check(hero.Motion.Playback.get_current_node() == &"JumpLaunch" and not hero.is_on_floor(), "Jumped late")
    await _wait_ticks(6)
    _check(hero.velocity.y > 10 and hero.Motion.Selected == &"JumpLaunch", "Missed jump action")
    await _wait_ticks(36)
    _check(hero.is_on_floor() and hero.Motion.Selected == &"StdJumpLandToIdl", "Missing jump recovery")
    landing.queue_free()
    hero.Respawn()
    _steady(hero, 0.0)

func _verify_wall_motion(hero) -> void:
    hero.Respawn()
    _steady(hero, 0.0)
    await _wait_ticks(10)
    hero.global_position = Vector3(-200.32, 4, -31.8)
    hero.Wall = Vector3.LEFT
    hero.Facing = Vector3.UP
    _steady(hero, -PI / 2.0)
    hero.Sprinting = true
    _input_button(KEY_W, true)
    await _wait_ticks(12)
    _check(hero.Motion.Selected == &"Wall_Run" and hero.velocity.y > 17.0, "Wall run trajectory")
    var origin: Vector3 = hero.Visual.global_position
    var hit: Dictionary = _ray(hero, origin, origin - hero.Wall)
    _check(hit and absf(origin.distance_to(hit.position) - 0.44) < 0.02, "Wall run support plane")
    var from: float = hero.position.y
    await _wait_ticks(74)
    _check(absf((hero.position.y - from) / 74.0 * 60.0 - 16.45) < 0.4, "Wall run slowdown: %.2f" % ((hero.position.y - from) / 74.0 * 60.0))
    await _wait_ticks(8)
    _check(hero.Motion.Selected == &"Wall_Run_To_Crawl", "Skipped wall run recovery")
    var seen := {}
    for tick in 68:
        await physics_frame
        seen[hero.Motion.Selected] = true
    _check(seen.has(&"Crawl_R") and seen.has(&"Crawl_L"), "Missing alternating crawl plants")
    _input_button(KEY_W, false)
    await _wait_ticks(30)
    _check(String(hero.Motion.Selected).begins_with("Crawl_Crouch"), "Failed to stop crawling")
    hero.Respawn()
    _steady(hero, 0.0)

func _tap(button: int) -> void:
    _input_button(button, true)
    _input_button(button, false)

func _blows(hero, keys: Array) -> Array:
    var states := []
    var ends := []
    var asked := 1
    var played := 0.0
    _tap(keys[0])
    for tick in 400:
        await physics_frame
        var state: StringName = hero.Motion.Playback.get_current_node()
        if not String(state).begins_with("Punch") and not String(state).begins_with("Kick"):
            if states.is_empty():
                continue
            break
        if states.is_empty() or state != states[-1]:
            if not states.is_empty():
                ends.append(played)
            states.append(state)
        played = hero.Motion.Playback.get_current_play_position()
        if asked < keys.size() and asked == states.size() and played >= hero.Motion.ClipFor(state).get_meta("attack_times")[-1]:
            _tap(keys[asked])
            asked += 1
    ends.append(played)
    return [states, ends]

func _verify_melee(hero) -> void:
    var base := Vector3(35, 760, -610)
    var pad := _box(base - Vector3.UP * 0.5, Vector3(60, 1, 60))
    hero.Respawn()
    _steady(hero, 0.0)
    hero.position = base + Vector3.UP * 0.08
    await _wait_ticks(14)
    for button in ["Punch", "Kick"]:
        for n in range(1, 6):
            for reach in ["Close", "Medium"]:
                var state := "%s%d%s" % [button, n, reach]
                var clip: Animation = hero.Motion.ClipFor(state)
                var hits: PackedFloat32Array = clip.get_meta("attack_times", PackedFloat32Array())
                var links: PackedFloat32Array = clip.get_meta("chain_times", PackedFloat32Array())
                _check(not hits.is_empty() and not links.is_empty() and hits[-1] < links[0], "Missing strike or chain marker on " + state)

    var blows: Array = await _blows(hero, [KEY_Q, KEY_E, KEY_Q, KEY_E, KEY_Q])
    _check(blows[0] == [&"Punch1Close", &"Kick2Close", &"Punch3Close", &"Kick4Close", &"Punch5Close"], "Mixed combo order %s" % [blows[0]])
    for i in blows[0].size() - 1:
        var beats: PackedFloat32Array = hero.Motion.ClipFor(blows[0][i]).get_meta("chain_times")
        var off := INF
        for beat in beats:
            off = minf(off, absf(beat - blows[1][i]))
        _check(off < 0.04, "%s gave way at %.3f, its beats are %s" % [blows[0][i], blows[1][i], beats])
    await _wait_ticks(60)
    _check(hero.Motion.Selected == &"idle" and hero.is_on_floor(), "Combo did not end: %s" % hero.Motion.Selected)

    hero.Sounds.Played.clear()
    _tap(KEY_Q)
    await _wait_ticks(3)
    _check(hero.Sounds.Count("whoosh") == 0, "Whoosh on button press")
    _tap(KEY_E)
    var seen := {}
    for tick in 80:
        await physics_frame
        seen[hero.Motion.Playback.get_current_node()] = true
    _check(seen.has(&"Punch1Close") and not seen.has(&"Kick2Close"), "An early press counted: %s" % [seen.keys()])
    _check(hero.Sounds.Count("whoosh") == 1, "Missed punch whoosh")

    _tap(KEY_ALT)
    await _wait_ticks(3)
    _tap(KEY_SPACE)
    await _wait_ticks(4)
    _check(hero.Motion.Selected == &"Kick1Close" and hero.is_on_floor(), "Jumped out of a kick")
    await _wait_ticks(60)
    _input_button(KEY_W, true)
    await _wait_ticks(16)
    _tap(KEY_CTRL)
    await _wait_ticks(4)
    _check(String(hero.Motion.Selected).begins_with("Punch1") and Vector2(hero.velocity.x, hero.velocity.z).length() < 4.0, "Ran on while punching")
    await _wait_ticks(50)
    _check(hero.Motion.Selected == &"RUN" and hero.velocity.z < -6.0, "Held movement stuck in recovery")
    _input_button(KEY_W, false)
    await _wait_ticks(20)

    _tap(KEY_SPACE)
    await _wait_ticks(9)
    _tap(KEY_Q)
    await _wait_ticks(4)
    _check(hero.velocity.y > 0.0 and not String(hero.Motion.Selected).begins_with("AirPunch"), "Punched the air")
    hero.ClearInput()
    hero.Respawn()
    _steady(hero, 0.0)
    pad.queue_free()

func _verify_audio_and_zip(hero) -> void:
    var mix = hero.get_parent().get_node("CityAudio")
    for name in ["Street", "High", "Sky", "Rain", "Music"]:
        var bed = mix.get_node_or_null(name)
        _check(bed != null and bed.playing and bed.stream.get_length() > 20, "Missing city audio " + name)
    for name in ["whoosh", "footstep_left", "footstep_right", "jump_land_default", "attach_to_wall_default", "sm_grabweb"]:
        _check(hero.Sounds.HasSamples(name), "Missing character audio " + name)

    hero.Respawn()

    _steady(hero, 0.0)
    hero.position = Vector3(-211, 0.15, -30)
    hero.Facing = Vector3.RIGHT
    await _wait_ticks(15)
    _input_button(KEY_C, true)
    await _wait_ticks(2)
    _input_button(KEY_V, true)
    await _wait_ticks(2)
    _check(hero.Line == Web.ZIP and hero.WebZip.Grounded, "Staggered zip chord")
    _check(hero.WebZip.Travel == 0.0, "Ground zip fired early")
    _check(hero.Motion.Playback.get_current_node() == &"ZipJumpPull", "Staggered zip still playing swing takeoff")
    _input_button(KEY_C, false)
    _input_button(KEY_V, false)
    await _wait_ticks(25)
    _check(absf(hero.velocity.x - 30.31) < 0.05, "Ground zip launch velocity")
    _input_button(KEY_SHIFT, true)
    await _wait_ticks(32)
    _input_button(KEY_SHIFT, false)
    _check(hero.Wall.x < -0.9, "Short zip crossed the facade")
    hero.Respawn()
    _steady(hero, 0.0)

func _run() -> void:
    change_scene_to_file("res://NYC.tscn")
    await scene_changed
    var city = current_scene
    var deadline := Time.get_ticks_msec() + 120000
    while Time.get_ticks_msec() < deadline and city.LoadError.is_empty():
        await process_frame
        if city.Loaded and city.has_node("SpiderMan") and city.get_node("SpiderMan").visible:
            var hero = city.get_node("SpiderMan")
            _verify_tree(hero)
            _verify_constraint(hero)
            _verify_ground_motion(hero)
            _verify_swing_poses(hero)
            await _verify_swing(hero)
            await _verify_swing_wall(hero)
            await _verify_traversal(hero)
            await _verify_anchor(hero)
            await _verify_climb(hero)
            await _verify_roofs_and_floors(hero)
            await _verify_wall_motion(hero)
            await _verify_air_control(hero)
            await _verify_wall_jumps(hero)
            await _verify_zip_targets(hero)
            await _verify_zip_boost(hero)
            await _verify_zip_and_jump_events(hero)
            await _verify_melee(hero)
            await _verify_audio_and_zip(hero)
            print("Player animation and swing failures = ", failures)
            quit(1 if failures else 0)
            return
    push_error("Could not start the mounted NYC player. " + city.LoadError)
    quit(1)
