extends SceneTree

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
    var tree = hero.motion
    var skeleton: Skeleton3D = hero.rig
    tree.playback.start(state)
    tree.advance(0.0)
    tree.advance(time)
    _check(tree.playback.get_current_node() == state, "Unreachable state %s" % state)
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
    var tree = hero.motion
    var sampled := {}
    _check(hero.rig.get_bone_count() == bones, "Unexpected hero rig")
    _check(hero.states.size() == bindings, "Incomplete player state table")
    _check(tree.graph.has_transition("Walk", "RUN"), "Missing walk-to-run link")
    for state in tree._clips:
        var node = tree.graph.get_node(state)
        if state == &"Swing_Cycle_A":
            node = node.get_node("Poses")
        var blend := node is AnimationNodeBlendSpace1D
        var count: int = node.get_blend_point_count() if blend else 1
        for i in count:
            if blend:
                var path: String = tree.SWING_BLEND if state == &"Swing_Cycle_A" else "parameters/%s/blend_position" % state
                tree.set(path, float(i))
            var name: StringName = node.get_blend_point_node(i).animation if blend else node.animation
            _check(player.has_animation(name), "Missing clip %s" % name)
            if player.has_animation(name):
                _sample(hero, state, name, player.get_animation(name))
                sampled[name] = true
    for name in player.get_animation_list():
        _check(name == "RESET" or sampled.has(name), "No state for %s" % name)
    _check(sampled.size() >= clips, "Incomplete mounted animation library")
    print("Sampled ", sampled.size(), " clips across ", tree._clips.size(), " states")
    tree.playback.start("idle")
    tree.advance(0.0)

func _wait_ticks(count: int) -> void:
    for i in count:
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
    var rope = hero.swing
    _check(is_equal_approx(rope._radial_limit(9.02, 10.0, 10.0, 0.02), 50.0), "Slack web")
    _check(is_equal_approx(rope._radial_limit(11.02, 10.0, 10.0, 0.02), -15.0), "Tension bias")
    _check(is_equal_approx(rope._radial_limit(20.0, 10.0, 10.0, 0.02), -50.0), "Tension cap")
    _check(is_equal_approx(rope._radial_limit(10.02, 10.0, 9.8, 0.02), -10.0), "Reel rate")

func _verify_swing_poses(hero) -> void:
    hero.swing.elapsed = 0.19
    _check(not hero._can_exit_swing(), "Early release gate")
    hero.swing.elapsed = 0.20
    _check(hero._can_exit_swing(), "Swing release threshold")
    hero.swing.elapsed = 0.0
    var poses = hero.swing_motion
    var entries := {
        -141: "BackToSwing", -105: "BackLeftSideToSwing", -64: "LeftSideToSwing",
        -36: "FrontLeftSideToSwing", 30: "ForwardToSwing", 31: "FrontRightSideToSwing",
        61: "RightSideToSwing", 101: "BackRightSideToSwing", 141: "BackToSwing"
    }
    var forward := Vector3.FORWARD
    for degrees in entries:
        var arm := forward.rotated(Vector3.UP, -deg_to_rad(degrees))
        _check(poses.launch(forward, forward, arm, false) == entries[degrees], "Launch at %d" % degrees)
    _check(poses.launch(forward, forward, -forward, true) == &"JumpToSwingLaunch", "Ground launch priority")
    _check(is_equal_approx(hero.motion.time_to_cycle("ForwardToSwing"), 28.0 / 30.0), "Forward clip lead")
    _check(is_equal_approx(hero.motion.time_to_cycle("SwingReelUp"), 18.0 / 30.0), "Reel clip lead")
    var exits := {
        80: "JumpFromSwingFlail", 100: "JumpFromSwingNormal2", 115: "JumpFromSwingFlip2",
        125: "JumpFromSwingFlip3", 126: "JumpFromSwingFlip1"
    }
    for degrees in exits:
        var state = poses.choose("Jump_From_Swing", {106: 11, 10: degrees})
        _check(state == exits[degrees], "Exit at %d" % degrees)
    var low := {106: 10.0, 10: 126.0, 17: 0.31}
    _check(poses.choose("Jump_From_Swing", low, "", 0.25) == &"JumpFromSwingNormal1", "Low release")
    _check(poses.choose("Jump_From_Swing", low, "", 0.75) == &"JumpFromSwingFlail", "Low release variant")
    _check(poses.choose("Jump_From_Swing", {20: 1.0, 106: 15, 10: 150}) == &"JumpFromSwingNormal1", "Priority exit")
    for degrees in [45, 90, 130, 210, 325]:
        poses.frame = Basis(Vector3.RIGHT, deg_to_rad(degrees - 90.0))
        _check(is_equal_approx(poses.angle(), degrees), "Swing angle %d" % degrees)
    var points := {0: 12.0, 11.25: 12.25, 22.5: 1.0, 90: 4.0, 180: 8.0, 225: 9.0, 270: 10.0, 337.5: 11.5}
    for degrees in points:
        _check(is_equal_approx(poses.pose(degrees), points[degrees]), "Swing blend at %s" % degrees)
    for hz in [30, 60, 120]:
        var dt: float = 1.0 / hz
        var average: float = poses.sample(60.0, 1.0 / 30.0, true)
        _check(is_equal_approx(average, 60.0), "History reset")
        for i in int(hz * 0.5):
            average = poses.sample(120.0, dt, false)
        _check(is_equal_approx(average, 90.0), "Angle history at %d Hz" % hz)

    poses.sample(60.0, 1.0 / 60.0, true)
    _check(is_equal_approx(poses.sample(120.0, 1.0 / 60.0, false), 61.0), "Weighted half-frames")
    poses.frame = Basis.IDENTITY
    _check(poses.wall_pose(Vector3.RIGHT, 3.0, 12.0) == &"SwingBounceRight", "Right bounce")
    _check(poses.wall_pose(Vector3.LEFT, 3.0, 12.0) == &"SwingBounceLeft", "Left bounce")
    _check(poses.wall_pose(Vector3.BACK, 3.0, 12.0) == &"", "Head-on contact")
    _check(poses.wall_pose(Vector3.RIGHT, 1.19, 9.99) == &"SwingToStickyHangLeft", "Left hang")
    _check(poses.wall_pose(Vector3.LEFT, 1.19, 9.99) == &"SwingToStickyHangRight", "Right hang")
    _check(poses.wall_pose(Vector3.LEFT, 1.2, 9.99) == &"", "Distant pivot")

func _verify_swing(hero) -> void:
    await _wait_ticks(15)
    var web = hero.web
    _check(web.texture != null and web.texture.resource_name == "SPIDEYWEBSTRING.dds", "Missing web texture")
    for fx in ["SPDYWEBSPLATTER", "WEBSPLAT_CRNR"]:
        var effect = web.get_node_or_null(fx)
        _check(effect != null and effect.material_override != null, "Missing web effect " + fx)
        if effect and effect.material_override:
            var image = effect.material_override.albedo_texture.get_image()
            _check(image.get_pixel(2, 2).a < 0.05, "Opaque background on " + fx)
    for sound in ["Shot", "Impact", "Swing", "Zip"]:
        var cue = web.get_node_or_null(sound)
        _check(cue != null and cue.stream.streams_count >= 2, "Missing sound variations " + sound)
        if cue:
            for index in cue.stream.streams_count:
                var clip: AudioStreamWAV = cue.stream.get_stream(index)
                var samples := clip.data
                var peak := 0
                for j in range(0, samples.size(), 2):
                    peak = maxi(peak, absi(samples.decode_s16(j)))
                _check(clip.get_length() > 0.05 and peak > 100, "Empty audio sample " + sound)

    _input_button(KEY_W, true)
    _input_button(MOUSE_BUTTON_RIGHT, true, true)
    await _wait_ticks(12)
    _check(hero.motion.selected == &"JumpToSwing" and not hero.line, "Ground takeoff")
    await _wait_ticks(16)
    _check(hero.motion.selected == &"JumpToSwingLaunch", "Ground entry clip")
    await _wait_ticks(8)
    _check(hero.motion.selected == &"Swing_Cycle_A", "Ground entry lead")
    _check(hero.line == hero.Web.SWING and web.visible, "Right mouse cast")
    _check(web.mesh.get_surface_count() == 2 and web._points.size() == 4, "Strand and wrist curl")
    if web._points.size() == 4:
        var wrist: Vector3 = hero.rig.to_global(hero.rig.get_bone_global_pose(hero.hand) * web.grip)
        _check(web._points[0].distance_to(wrist) < 0.02, "Strand separated from hand")
        _check(web._points[3].is_equal_approx(hero.anchor), "Strand missed anchor")
    var length_before = hero.swing.length
    _input_button(KEY_E, true)
    await _wait_ticks(18)
    _input_button(KEY_E, false)
    _check(hero.motion.selected == &"SwingReelUp" and hero.swing.length < length_before, "Reel")
    _input_button(KEY_Q, true)
    await _wait_ticks(3)
    _input_button(KEY_Q, false)
    _check(hero.motion.selected == &"Swing_Cycle_A", "Stop reeling")
    _check(hero.swing.cooldown > 0.0, "Swing boost")
    var cooldown = hero.swing.cooldown
    _input_button(KEY_Q, true)
    await _wait_ticks(11)
    _input_button(KEY_Q, false)
    _check(hero.swing.cooldown < cooldown, "Boost cooldown")
    _check(web._splat != null and web._splat.visible, "Wall impact")
    _input_button(MOUSE_BUTTON_RIGHT, false, true)
    _input_button(KEY_W, false)
    await _wait_ticks(3)
    _check(not hero.line and web._released.size() == 1 and hero.velocity.length() > 4.0, "Swing release")

    hero._respawn()
    hero.position = Vector3(-211.0, 0.15, -30.0)
    await _wait_ticks(15)
    hero.yaw = -PI / 2.0
    _input_button(KEY_C, true)
    _input_button(KEY_V, true)
    await _wait_ticks(7)
    _check(hero.line == hero.Web.ZIP, "Two-button zip")
    _input_button(KEY_C, false)
    _input_button(KEY_V, false)
    hero._respawn()
    hero.position = Vector3(-211.0, 0.15, -30.0)
    await _wait_ticks(15)
    _input_button(KEY_W, true)
    _input_button(KEY_C, true)
    await _wait_ticks(48)
    _check(hero.line == hero.Web.SWING, "Keyboard swing")
    var active_anchor: Vector3 = hero.anchor
    _input_button(KEY_V, true)
    await _wait_ticks(2)
    _input_button(KEY_V, false)
    _check(hero.line == hero.Web.SWING and hero.anchor == active_anchor, "Fired a zip from the swing pose")
    await _wait_ticks(33)
    var first_anchor: Vector3 = hero.anchor
    _check(hero.velocity.y > 0.0, "Street upswing")
    _input_button(KEY_C, false)
    await _wait_ticks(18)
    _input_button(KEY_C, true)
    await _wait_ticks(33)
    _check(hero.line == hero.Web.SWING and hero.anchor.distance_to(first_anchor) > 5.0, "Chained swing")
    var pose = hero.swing_motion
    var inputs := {10: pose.angle(), 17: hero.swing.elapsed, 106: hero.visual.global_position.y}
    var exits := [pose.choose("Jump_From_Swing", inputs, "", 0.0), pose.choose("Jump_From_Swing", inputs, "", 1.0)]
    _input_button(KEY_SPACE, true)
    _input_button(KEY_C, false)
    await _wait_ticks(8)
    _input_button(KEY_SPACE, false)
    _input_button(KEY_W, false)
    _check(not hero.line and hero.double_jump and hero.motion.selected in exits, "Jump off web")
    _check(hero.air.strength == 1.0 and hero.facing.dot(Vector3.FORWARD.rotated(Vector3.UP, hero.yaw)) > 0.99,
        "Swing jump did not return full air control")
    await _wait_ticks(60)
    _check(web._released.is_empty(), "Released web cleanup")

func _verify_swing_wall(hero) -> void:
    hero._respawn()
    hero.position = Vector3(-211.0, 0.15, -30.0)
    await _wait_ticks(15)
    _input_button(KEY_C, true)
    await _wait_ticks(48)
    _check(hero.line == hero.Web.SWING, "No strand for wall test")
    var barrier := StaticBody3D.new()
    var collider := CollisionShape3D.new()
    var shape := BoxShape3D.new()
    shape.size = Vector3(0.4, 10.0, 20.0)
    collider.shape = shape
    barrier.add_child(collider)
    root.add_child(barrier)
    barrier.global_position = hero.global_position + Vector3.LEFT * 0.56
    hero.swing.pivot = hero.global_position + Vector3.UP * 18.0
    hero.swing.contact = hero.swing.pivot
    hero.anchor = hero.swing.contact
    hero.swing.length = 17.0
    hero.swing.clearance_length = 17.0
    hero.swing_motion.frame = Basis.IDENTITY
    hero.velocity = Vector3(-5.0, 0.0, -4.0)
    await _wait_ticks(4)
    _check(hero.motion.selected == &"SwingToStickyHangLeft", "Slow side contact")
    _check(absf(hero.global_position.x - barrier.global_position.x - 0.2 - 0.58) < 0.01, "Hang clearance")
    await _wait_ticks(39)
    _check(hero.motion.selected == &"SwingStickyHangLeft" and hero.velocity.is_zero_approx(), "Hold wall")
    _input_button(KEY_W, true)
    await _wait_ticks(5)
    _check(hero.motion.selected == &"SwingStickyHangLeftPushOff", "Push off")
    await _wait_ticks(36)
    _check(hero.motion.selected == &"Swing_Cycle_A", "Resume swing")
    hero.velocity = Vector3(-11.0, 0.0, -18.0)
    await _wait_ticks(5)
    _check(hero.motion.selected == &"SwingBounceRight" and hero.line == hero.Web.SWING, "Fast side contact")
    _input_button(KEY_W, false)
    _input_button(KEY_C, false)
    barrier.queue_free()

func _verify_traversal(hero) -> void:
    hero._respawn()
    var trigger := InputEventJoypadMotion.new()
    trigger.axis = JOY_AXIS_TRIGGER_RIGHT
    trigger.axis_value = 0.49
    hero.controls.event(trigger)
    _check(not hero.controls.pending, "Trigger noise started a web")
    trigger.axis_value = 0.85
    hero.controls.event(trigger)
    _check(hero.controls.pending, "Trigger press")
    trigger.axis_value = 0.0
    hero.controls.event(trigger)
    _check(not hero.controls.pending and not hero.controls.swing, "Trigger release")
    await _wait_ticks(70)
    _check(hero.is_on_floor() and not hero.line and hero.motion.selected == &"idle", "Unprompted web at startup")
    _input_button(KEY_C, true)
    hero._clear_input()
    await _wait_ticks(36)
    _check(not hero.line and hero.is_on_floor(), "Held input carried into play")
    _input_button(KEY_C, false)
    _input_button(KEY_C, true)
    await _wait_ticks(46)
    _check(hero.line == hero.Web.SWING, "Fresh press after reset")
    _input_button(KEY_SPACE, true)
    await _wait_ticks(2)
    _input_button(KEY_SPACE, false)
    await _wait_ticks(25)
    _check(not hero.line and not hero.controls.pending, "Jump automatically cast a second strand")
    _input_button(KEY_C, false)

    hero._respawn()
    hero.facing = Vector3.LEFT
    await _wait_ticks(15)
    _input_button(KEY_C, true)
    _input_button(KEY_V, true)
    await _wait_ticks(4)
    _check(hero.line == hero.Web.ZIP and hero.motion.selected == &"ZipJumpPull", "Rooftop zip")
    _input_button(KEY_V, false)
    await _wait_ticks(75)
    _check(not hero.line and not hero.controls.pending, "Lifting only V started a swing")
    _input_button(KEY_C, false)

    hero._respawn()
    hero.position = Vector3(-211, 0.15, -30)
    hero.facing = Vector3.RIGHT
    await _wait_ticks(15)
    hero.yaw = -PI / 2.0
    _input_button(MOUSE_BUTTON_LEFT, true, true)
    _input_button(MOUSE_BUTTON_RIGHT, true, true)
    await _wait_ticks(4)
    _check(hero.web._points.is_empty() and hero.is_on_floor(), "Web before firing signal")
    await _wait_ticks(4)
    _check(hero.line == hero.Web.ZIP and hero.web._points.size() == 2, "Mouse zip strand")
    _input_button(MOUSE_BUTTON_RIGHT, false, true)
    _input_button(MOUSE_BUTTON_LEFT, false, true)
    await _wait_ticks(48)
    _check(hero.wall.x < -0.9 and not hero.line, "Zip wall arrival")
    var y: float = hero.position.y
    _input_button(KEY_V, true)
    _input_button(KEY_C, true)
    await _wait_ticks(4)
    _check(hero.motion.selected == &"CrawlToZip", "Wall zip launch")
    _input_button(KEY_C, false)
    _input_button(KEY_V, false)
    await _wait_ticks(16)
    _check(hero.web._points.size() == 2 and absf(hero.position.y - y) < 0.04, "Wall zip did not brace during pull")
    _check(hero.visual.basis.y.dot(Vector3.LEFT) > 0.98 and -hero.visual.basis.z.y > 0.98, "Lost wall-space pose")
    await _wait_ticks(22)
    _check(hero.velocity.y > 30.0 and hero.motion.selected == &"CrawlToZip", "Wall zip travel")
    await _wait_ticks(26)
    _check(hero.wall.x < -0.9 and hero.position.y > y + 19.5, "Wall zip endpoint")
    _check(hero.motion.playback.get_current_node() == &"Zip_to_Crawl", "Missing zip catch")

    hero._respawn()
    hero.position = Vector3(-211, 7, -31.8)
    hero.facing = Vector3.RIGHT
    await _wait_ticks(7)
    hero.yaw = -PI / 2.0
    _input_button(KEY_C, true)
    _input_button(KEY_V, true)
    await _wait_ticks(6)
    _check(hero.motion.selected == &"FallZipJump" and hero.web_zip.travel == 0.0, "Air zip wind-up")
    await _wait_ticks(23)
    _check(hero.velocity.y > 0.0 and hero.web._points.is_empty(), "Air zip arc")
    _input_button(KEY_C, false)
    _input_button(KEY_V, false)
    await _wait_ticks(84)
    _check(hero.position.y > 0.0 and hero.wall != Vector3.ZERO, "Recessed zip arrival")

    hero._respawn()
    hero.position = Vector3(-204, 0.23, -49.69)
    hero.yaw = -PI / 2.0
    hero.facing = Vector3.RIGHT
    await _wait_ticks(8)
    _input_button(KEY_W, true)
    await _wait_ticks(55)
    _input_button(KEY_W, false)
    _check(hero.is_on_floor() and hero.is_on_wall() and absf(hero.position.x + 200.31) < 0.12, "Storefront gap")

    hero._respawn()
    hero.position = Vector3(-211, 10, -30)
    await _wait_ticks(36)
    _check(hero.motion.selected == &"JumpToFly", "Dived on a short drop")
    hero._respawn()
    hero.position = Vector3(-211, 75, -30)
    hero._play_once("StdJumpLandToIdl", 0.33)
    await _wait_ticks(4)
    _check(hero.motion.selected == &"DiveFall", "Ground pose retained in free fall")
    await _wait_ticks(14)
    _check(hero.motion.selected == &"DiveFall", "Missing dive entry")
    await _wait_ticks(66)
    _check(hero.motion.selected == &"DiveFallCycle", "Missing dive cycle")
    await _wait_ticks(51)
    _check(hero.is_on_floor() and hero.motion.selected == &"DiveToRoll", "Dive landing")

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
    var rope = hero.swing
    _check(rope._pick(hero, origin, aim, 485.0, 10.0, pairs) > 0.0, "Reachable anchor rejected")
    _check(rope.pivot.is_equal_approx(origin + aim + Vector3.BACK * 5.0), "Wall pivot offset")
    var block := StaticBody3D.new()
    var box := CollisionShape3D.new()
    box.shape = BoxShape3D.new()
    block.add_child(box)
    root.add_child(block)
    block.global_position = origin + aim * 0.5
    await _wait_ticks(2)
    _check(rope._pick(hero, origin, aim, 485.0, 10.0, pairs) == 0.0, "Web through obstruction")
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
    var base := Vector3(40.0, 600.0, -616.0)
    var parts := [_box(base + Vector3(-3.0, 6.0, 0.0), Vector3(6.0, 12.0, 8.0)),
        _box(base + Vector3(-0.1, 6.3, 0.0), Vector3(1.8, 0.6, 8.0))]
    for run in [false, true]:
        hero._respawn()
        if run:
            _input_button(KEY_SHIFT, true)
        await _wait_ticks(30)
        hero.global_position = base + Vector3(0.32, 1.2, 0.0)
        hero.wall = Vector3.RIGHT
        hero.reset_physics_interpolation()
        _input_button(KEY_W, true)
        var rounded := false
        var climbed: StringName
        for i in 420:
            await physics_frame
            if hero.vault.get("state") == &"LaunchDoubleJump":
                rounded = true
            if hero.vault.has("state") and hero.vault.state != &"LaunchDoubleJump":
                climbed = hero.vault.state
            if hero.is_on_floor() and hero.global_position.y > base.y + 11.9:
                break
        _input_button(KEY_W, false)
        _input_button(KEY_SHIFT, false)
        _check(rounded, "Stuck under a cornice (run %s) at %s, %s" % [run, hero.global_position - base, hero.motion.selected])
        var expected := &"Crawl_Ext_Trans_Hop_Fence_To_Air" if run else &"Crawl_Ext_Trans_To_Floor"
        _check(climbed == expected, "Roof edge used %s, not %s" % [climbed, expected])
        _check(hero.is_on_floor() and absf(hero.global_position.y - base.y - 12.0) < 0.1, "Didn't reach the roof (run %s)" % run)
    for part in parts:
        part.queue_free()

    hero._respawn()
    _input_button(KEY_SHIFT, true)
    await _wait_ticks(30)
    hero.global_position = Vector3(-200.32, 1.2, -30.0)
    hero.wall = Vector3.LEFT
    hero.reset_physics_interpolation()
    _input_button(KEY_W, true)
    await _wait_ticks(20)
    hero.yaw = PI / 2.0
    _input_button(KEY_C, true)
    _input_button(KEY_V, true)
    await _wait_ticks(3)
    _check(hero.line == hero.Web.ZIP and hero.wall == Vector3.ZERO and hero.motion.selected == &"CrawlToZip", "Wall-run zip")
    _check(hero.web_zip.crawling and hero.anchor.y - hero.position.y > 19.0, "Wall-run zip didn't follow the run up the wall")
    _input_button(KEY_C, false)
    _input_button(KEY_V, false)
    _input_button(KEY_W, false)
    _input_button(KEY_SHIFT, false)
    await _wait_ticks(10)

func _verify_roofs_and_floors(hero) -> void:
    var roof := Vector3(-211.7907, 9.127, 1156.597)
    var surface: Dictionary = hero._ray(roof + Vector3.UP, roof - Vector3.UP)
    _check(not surface.is_empty() and surface.position.distance_to(roof) < 0.01, "Warehouse roof missing")
    for floor_at in [Vector3(464.33, 0.201, -359.01), Vector3(365.62, 0.201, -551.84),
            Vector3(34.7119, 61.2, -1209.166), Vector3(231.5429, 165.25, 950.3832),
            Vector3(964.5555, 0.402, 1496.315), Vector3(330, 177.202, 786.6667),
            roof + Vector3.LEFT * 0.5]:
        hero._respawn()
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
    hero._respawn()
    hero.position = pad + Vector3.UP * 0.5
    await _wait_ticks(2)
    var before: Vector3 = hero.position + hero.CENTRE
    hero.position = pad - Vector3.UP * 0.18
    hero.velocity = Vector3.DOWN * 40
    hero._guard_tunnel(before)
    _check(hero.position.y >= pad.y and hero.velocity.y >= -0.01, "Feet through a thin tile")
    tile.queue_free()

    for i in 3:
        hero._respawn()
        await _wait_ticks(10)
        var wall := Vector3(0.232407, 0, 0.972619).normalized() if i == 1 else Vector3.LEFT
        var roof_y := 28.0 if i == 1 else 62.202
        hero.position = Vector3(-238.0779, 23.35002, -126.6839) if i == 1 else Vector3(-200.328, 57.552, -31.8)
        hero.wall = wall
        hero.facing = Vector3.UP
        hero.yaw = atan2(wall.x, wall.z)
        _input_button(KEY_W, true)
        await _wait_ticks(6)
        _input_button(KEY_SHIFT, true)
        if i == 2:
            _input_button(KEY_C, true)
            _input_button(KEY_V, true)
        var vaulted := false
        var zipped := false
        var planted := false
        var last_plant := Vector3.ZERO
        for tick in 165:
            await physics_frame
            vaulted = vaulted or not hero.vault.is_empty()
            zipped = zipped or hero.line == hero.Web.ZIP
            if hero.vault.has("grip") and hero.vault.time >= 0.12 and hero.vault.time <= 0.22:
                var palm: Vector3 = hero._palm()
                var support: Dictionary = hero._ray(palm + Vector3.UP * 0.1, palm - Vector3.UP * 0.1)
                _check(support and absf(palm.y - support.position.y - 0.035) < 0.015, "Floating vault palm on roof %d" % i)
                if planted:
                    _check(last_plant.distance_to(palm) < 0.002, "Sliding palm on roof %d" % i)
                last_plant = palm
                planted = true
            if vaulted and hero.is_on_floor() and hero.wall == Vector3.ZERO and hero.vault.is_empty():
                break
        for key in [KEY_W, KEY_SHIFT, KEY_C, KEY_V]:
            _input_button(key, false)
        _check(vaulted and hero.is_on_floor() and absf(hero.position.y - roof_y) < 0.1,
            "Failed to vault roof %d at %s" % [i, hero.position])
        _check(planted, "Missing palm contact on roof %d" % i)
        _check(zipped == (i == 2), "Unexpected zip state on roof %d" % i)

func _verify_air_control(hero) -> void:
    var base := Vector3(100, 720, 10)
    var pad := _box(base - Vector3.UP * 0.5, Vector3(140, 1, 140))
    var face := _box(base + Vector3(39, 16, 0), Vector3(1, 36, 12))
    for held in [false, true]:
        hero._respawn()
        hero.position = base + Vector3.UP * 0.08
        hero.yaw = -PI / 2.0
        await _wait_ticks(12)
        _input_button(KEY_SPACE, true)
        await _wait_ticks(9)
        if not held:
            _input_button(KEY_SPACE, false)
        _input_button(KEY_W, true)
        await _wait_ticks(18)
        _input_button(KEY_W, false)
        _check(absf(hero.velocity.x - 8.0) < 0.02 and hero.facing.x > 0.99, "Camera-relative jump control")
        _check(hero.velocity.y > 9.0 if held else hero.velocity.y < 0.0, "Jump release did not shorten ascent")
        await _wait_ticks(1)
        _check(absf(hero.velocity.x - 7.5) < 0.02, "Missing correction on stick release")
        if held:
            _input_button(KEY_S, true)
            await _wait_ticks(18)
            _input_button(KEY_S, false)
            _check(hero.velocity.x < -2.9 and hero.facing.x < -0.99, "Could not reverse a jump")
            _input_button(KEY_SPACE, false)

    for moving in [false, true]:
        hero._respawn()
        hero.position = base + Vector3.UP * 48.0
        await _wait_ticks(9)
        hero.velocity = Vector3(0, -10, -16)
        _input_button(KEY_D, true)
        await _wait_ticks(18)
        var flat: Vector3 = hero.velocity.slide(Vector3.UP)
        _check(absf(flat.length() - 16.0) < 0.02 and absf(flat.x - 4.10) < 0.03, "Fall steering lost momentum")
        _check(hero.facing.x > 0.99, "Airborne heading lagged behind the controls")
        if not moving:
            _input_button(KEY_D, false)
        _input_button(KEY_SPACE, true)
        await _wait_ticks(1)
        var gain: float = hero.velocity.x - flat.x
        _check(gain > 5.0 if moving else absf(gain) < 0.01, "Directional and neutral double jump impulses")
        _check(hero.velocity.y > 21.0 and hero.velocity.y < 22.0, "Double jump ignored gravity at takeoff")
        _input_button(KEY_D, false)
        _input_button(KEY_SPACE, false)

    hero._respawn()
    hero.position = base + Vector3(38.17, 10, 0)
    hero.wall = Vector3.LEFT
    hero.facing = Vector3.UP
    _input_button(KEY_SPACE, true)
    _input_button(KEY_S, true)
    await _wait_ticks(30)
    _check(absf(hero.air.strength - 0.65) < 0.001 and hero.velocity.z > 7.9 and hero.velocity.x < -10.0,
        "Wall jump steering ramp")
    _input_button(KEY_SPACE, false)
    _input_button(KEY_S, false)

    for airborne in [false, true]:
        hero._respawn()
        hero.position = base + Vector3.UP * (13.0 if airborne else 0.08)
        hero.facing = Vector3.RIGHT
        await _wait_ticks(12)
        hero.velocity = Vector3.ZERO
        _input_button(KEY_C, true)
        _input_button(KEY_V, true)
        await _wait_ticks(24)
        _input_button(KEY_C, false)
        _input_button(KEY_V, false)
        _input_button(KEY_S, true)
        await _wait_ticks(15)
        _check(hero.line == hero.Web.ZIP and hero.velocity.x > 30.0, "Steering cut the launch boost")
        if airborne:
            _check(absf(hero.velocity.z - 2.33) < 0.03, "Air zip did not ramp steering over the first quarter second")
            await _wait_ticks(15)
            _check(absf(hero.velocity.z - 8.8) < 0.05, "Air zip failed to reach full control")
            await _wait_ticks(30)
            _check(hero.line == hero.Web.NONE and hero.velocity.z > 21.0 and hero.wall == Vector3.ZERO,
                "Lost control at the end of the zip")
        else:
            _check(absf(hero.velocity.z) < 0.01, "Bent the fixed ground zip launch")
        _input_button(KEY_S, false)
    hero._respawn()
    pad.queue_free()
    face.queue_free()

func _verify_zip_targets(hero) -> void:
    var base := Vector3(40.0, 600.0, -616.0)
    var wall := _box(base + Vector3(-3, 23, 0), Vector3(6, 46, 9))
    var trim := _box(base + Vector3(0.33, 7, 0), Vector3(0.68, 0.35, 9))
    hero._respawn()
    await _wait_ticks(10)
    hero.position = base + Vector3(0.32, 1, 0)
    hero.wall = Vector3.RIGHT
    hero.facing = Vector3.BACK
    _input_button(KEY_W, true)
    _input_button(KEY_C, true)
    _input_button(KEY_V, true)
    await _wait_ticks(3)
    for key in [KEY_W, KEY_C, KEY_V]:
        _input_button(key, false)
    _check(hero.line == hero.Web.ZIP and hero.anchor.y > base.y + 21.5, "Latched onto the underside of a sill")
    _check(hero.web_zip.clearance > 0.0, "Missing capsule clearance around wall trim")
    _check(hero.web._points.is_empty(), "Early wall strand")
    var max_x := 0.0
    for i in 68:
        await physics_frame
        max_x = maxf(max_x, hero.position.x - base.x)
    _check(max_x > 0.97 and hero.position.y > base.y + 20.5 and hero.wall.x > 0.95, "Wall zip blocked by projecting trim")
    trim.queue_free()
    var rail := _box(base + Vector3(21, 0.6, 0), Vector3(0.25, 1.2, 8))
    var pad := _box(base + Vector3(15, -0.5, 0), Vector3(34, 1, 9))
    hero._respawn()
    hero.global_position = base + Vector3(26, 0.09, 0)
    hero.facing = Vector3.LEFT
    await _wait_ticks(10)
    _input_button(KEY_C, true)
    _input_button(KEY_V, true)
    await _wait_ticks(8)
    _input_button(KEY_C, false)
    _input_button(KEY_V, false)
    _check(hero.line == hero.Web.ZIP and absf(hero.anchor.x - base.x - 21.125) < 0.02, "Direct hit skipped the railing")
    await _wait_ticks(28)
    _check(hero.position.x < base.x + 20.5 and hero.position.y > base.y + 1.2, "Clipped the top of the railing")
    await _wait_ticks(41)
    _check(hero.position.x < base.x + 7.0 and hero.is_on_floor(), "Zip failed to clear the railing")
    for part in [pad, rail, wall]:
        part.queue_free()
    hero._respawn()

func _verify_zip_boost(hero) -> void:
    var base := Vector3(100, 600, 10)
    var pad := _box(base - Vector3.UP * 0.5, Vector3(100, 1, 14))
    var face := _box(base + Vector3(35, 18, 0), Vector3(1, 40, 20))
    for stagger in [0, 2]:
        hero._respawn()
        hero.position = base + Vector3.UP * 0.05
        hero.facing = Vector3.RIGHT
        hero.yaw = -PI / 2.0
        await _wait_ticks(12)
        _input_button(KEY_W, true)
        await _wait_ticks(14)
        _check(absf(hero.velocity.x - hero.RUN) < 0.05, "Running start for zip")
        _input_button(KEY_C, true)
        await _wait_ticks(stagger)
        _input_button(KEY_V, true)
        await _wait_ticks(2)
        for key in [KEY_W, KEY_C, KEY_V]:
            _input_button(key, false)
        await _wait_ticks(22)
        _check(hero.line == hero.Web.ZIP and hero.web_zip.grounded and hero.web_zip.travel == 0.0,
            "Running zip moved before the release marker")
        await _wait_ticks(1)
        _check(absf(hero.velocity.x - 38.57) < 0.1, "Lost running boost with %d ticks between buttons" % stagger)

    hero._respawn()
    hero.position = base + Vector3.UP * 14.0
    hero.facing = Vector3.RIGHT
    await _wait_ticks(2)
    hero.velocity = Vector3(20, -34, 0)
    var start: Vector3 = hero.position
    _input_button(KEY_C, true)
    _input_button(KEY_V, true)
    await _wait_ticks(2)
    _input_button(KEY_C, false)
    _input_button(KEY_V, false)
    await _wait_ticks(22)
    _check(hero.line == hero.Web.ZIP and absf(hero.anchor.y - start.y - 0.81) < 0.01, "Falling zip missed the level wall")
    _check(absf(hero.position.y - start.y) < 0.01 and hero.web_zip.travel == 0.0, "Falling through the cast")
    await _wait_ticks(1)
    _check(absf(hero.velocity.x - 42.11) < 0.1 and hero.velocity.y > 16.0, "Missing air zip impulse")
    _check(not hero.web_zip.can_recast(hero.velocity), "Allowed a second zip on ascent")
    _check(not hero.web_zip.can_recast(Vector3(30, -6, 0)) and hero.web_zip.can_recast(Vector3(30, -6.1, 0)),
        "Wrong descent threshold for a second zip")
    await _wait_ticks(5)
    _check(hero.velocity.x > 41.0 and hero.velocity.x < 41.5, "Incorrect drag after the launch")
    await _wait_ticks(50)
    _check(hero.wall.x < -0.9, "Boost crossed the target wall")
    hero._respawn()
    pad.queue_free()
    face.queue_free()

    var off_axis := _box(base + Vector3(30, 30, 3), Vector3(1, 12, 1))
    hero.position = base + Vector3.UP * 30.0
    hero.facing = Vector3.RIGHT
    await _wait_ticks(3)
    _input_button(KEY_C, true)
    _input_button(KEY_V, true)
    await _wait_ticks(2)
    _input_button(KEY_C, false)
    _input_button(KEY_V, false)
    _check(hero.line == hero.Web.NONE and hero.velocity.y < 0.0, "Empty air zip acquired a wide side target")
    off_axis.queue_free()
    hero._respawn()

    var origin := base + Vector3.UP * 30.0
    var lower := _box(origin + Vector3(20, 0.31, 0), Vector3(1, 0.4, 3))
    var upper := _box(origin + Vector3(34, 1.66, 0), Vector3(1, 0.4, 3))
    hero.position = origin
    hero.facing = Vector3.RIGHT
    await _wait_ticks(2)
    _input_button(KEY_C, true)
    _input_button(KEY_V, true)
    await _wait_ticks(2)
    _input_button(KEY_C, false)
    _input_button(KEY_V, false)
    _check(hero.line == hero.Web.ZIP and absf(hero.anchor.x - origin.x - 19.5) < 0.02,
        "Alternate rays chose by distance instead of probe order")
    lower.queue_free()
    upper.queue_free()
    hero._respawn()

func _verify_zip_and_jump_events(hero) -> void:
    var pad := Vector3(42, 700, -615)
    var landing := _box(pad + Vector3(40, -0.5, 0), Vector3(90, 1, 8))
    hero._respawn()
    hero.global_position = pad + Vector3.UP * 7.2
    hero.facing = Vector3.LEFT
    await _wait_ticks(2)
    hero.velocity = Vector3(12, -2, 0)
    _input_button(KEY_D, true)
    _input_button(KEY_C, true)
    _input_button(KEY_V, true)
    await _wait_ticks(4)
    for key in [KEY_D, KEY_C, KEY_V]:
        _input_button(key, false)
    _check(hero.line == hero.Web.ZIP and hero.anchor.x - pad.x > 56.0, "Air zip selected a short ground hit")
    _check(hero.position.x > pad.x + 0.4 and hero.position.x < pad.x + 1.0, "Lost incoming air zip momentum")
    var impulse: Vector3 = hero.web_zip.launch - hero.web_zip.momentum
    _check(absf(hero.web_zip.momentum.x - 10.0) < 0.01, "Incorrect air zip momentum limit")
    _check(absf(impulse.slide(Vector3.UP).length() * hero.web_zip.duration - 30.0) < 0.01, "Air zip impulse range")
    _input_button(KEY_SPACE, true)
    _input_button(KEY_SPACE, false)
    await _wait_ticks(10)
    _check(hero.line == hero.Web.ZIP and hero.motion.selected == &"FallZipJump", "Interrupted the zip before ANIM_ACTION")
    await _wait_ticks(15)
    _check(hero.line == hero.Web.NONE and hero.motion.playback.get_current_node() == &"LaunchDoubleJump" and hero.velocity.y > 0,
        "Lost buffered jump on air zip")
    hero._respawn()
    hero.global_position = pad + Vector3.UP * 0.1
    await _wait_ticks(12)
    hero.foley.get_node("Leap").stop()
    _input_button(KEY_SPACE, true)
    _input_button(KEY_SPACE, false)
    await _wait_ticks(2)
    _check(hero.motion.playback.get_current_node() == &"JumpLaunch" and hero.is_on_floor(), "Skipped jump anticipation")
    _check(not hero.foley.get_node("Leap").playing, "Extra leap sound over Jump_Launch")
    await _wait_ticks(6)
    _check(hero.velocity.y > 10 and hero.motion.selected == &"JumpLaunch", "Missed jump action")
    await _wait_ticks(36)
    _check(hero.motion.selected == &"JumpToFly", "Missing jump recovery")
    landing.queue_free()
    hero._respawn()

func _verify_wall_motion(hero) -> void:
    hero._respawn()
    await _wait_ticks(10)
    hero.global_position = Vector3(-200.32, 4, -31.8)
    hero.wall = Vector3.LEFT
    hero.facing = Vector3.UP
    hero.yaw = -PI / 2.0
    _input_button(KEY_W, true)
    _input_button(KEY_SHIFT, true)
    await _wait_ticks(12)
    _check(hero.motion.selected == &"Wall_Run" and hero.velocity.y > 17.0, "Wall run trajectory")
    var origin: Vector3 = hero.visual.global_position
    var hit: Dictionary = hero._ray(origin, origin - hero.wall)
    _check(hit and absf(origin.distance_to(hit.position) - 0.44) < 0.02, "Wall run support plane")
    await _wait_ticks(115)
    _check(absf(hero.velocity.y - 13.12) < 0.15, "Wall run slowdown")
    _input_button(KEY_SHIFT, false)
    await _wait_ticks(3)
    _check(hero.motion.selected == &"Wall_Run_To_Crawl", "Skipped wall run recovery")
    var seen := {}
    for tick in 68:
        await physics_frame
        seen[hero.motion.selected] = true
    _check(seen.has(&"Crawl_R") and seen.has(&"Crawl_L"), "Missing alternating crawl plants")
    _input_button(KEY_W, false)
    await _wait_ticks(30)
    _check(hero.motion.selected == &"Crawl_Crouch", "Failed to stop crawling")
    hero._respawn()

func _tap(button: int) -> void:
    _input_button(button, true)
    _input_button(button, false)

func _verify_melee(hero) -> void:
    var base := Vector3(35, 760, -610)
    var pad := _box(base - Vector3.UP * 0.5, Vector3(60, 1, 60))
    hero._respawn()
    hero.position = base + Vector3.UP * 0.08
    await _wait_ticks(14)
    for button in ["Punch", "Kick"]:
        for n in range(1, 6):
            for reach in ["Close", "Medium"]:
                var state := "%s%d%s" % [button, n, reach]
                var clip: Animation = hero.motion.clip_for(state)
                var hits: PackedFloat32Array = clip.get_meta("attack_times", PackedFloat32Array())
                var links: PackedFloat32Array = clip.get_meta("chain_times", PackedFloat32Array())
                _check(not hits.is_empty() and not links.is_empty() and hits[-1] < links[0], "Missing strike or chain marker on " + state)
    hero.foley.get_node("Whoosh").stop()
    var sequence := []
    var starts := []
    for tick in 104:
        if tick in [0, 6, 12, 28, 52]:
            _tap(KEY_E if tick in [6, 28] else KEY_Q)
        await physics_frame
        var state: StringName = hero.motion.playback.get_current_node()
        if sequence.is_empty() or state != sequence[-1]:
            starts.append(tick)
            sequence.append(state)
        if tick == 3:
            _check(not hero.foley.get_node("Whoosh").playing, "Whoosh on button press")
        if tick == 10:
            _check(hero.foley.get_node("Whoosh").playing, "Missed punch whoosh")
        if tick == 13:
            _check(state == &"Punch1Close" and hero.motion.playback.get_current_play_position() >= 8.0 / 30.0, "Cut off the first strike")
    _check(sequence == [&"Punch1Close", &"Kick2Close", &"Punch3Close", &"Kick4Close", &"Punch5Close"], "Mixed combo order %s" % [sequence])
    _check(starts.size() == 5 and starts[1] >= 18 and starts[1] <= 20 and starts[4] <= 84, "Combo timing %s" % [starts])
    _check(hero.position.z < base.z - 1.0 and hero.is_on_floor(), "Lost attack footwork")
    await _wait_ticks(45)
    _check(hero.melee.combo == 0 and hero.motion.selected == &"idle", "Combo did not expire")

    _input_button(KEY_W, true)
    await _wait_ticks(16)
    _tap(KEY_CTRL)
    await _wait_ticks(4)
    _check(hero.motion.selected == &"Punch1Medium" and hero.velocity.z < -4.0, "Lost running punch")
    await _wait_ticks(29)
    _check(hero.motion.selected == &"RUN" and hero.velocity.z < -6.0, "Held movement stuck in recovery")
    _input_button(KEY_W, false)
    _tap(KEY_ALT)
    await _wait_ticks(3)
    _tap(KEY_Q)
    _tap(KEY_SPACE)
    await _wait_ticks(9)
    _check(hero.velocity.y > 0.0 and hero.melee.pending.is_empty() and hero.melee.state == &"", "Jump kept a pending strike")
    _tap(KEY_Q)
    await _wait_ticks(4)
    _tap(KEY_E)
    _check(hero.motion.selected == &"AirPunchNoTarget", "Missing aerial punch")
    await _wait_ticks(15)
    _check(hero.motion.selected == &"AirKickNoTarget" and hero.melee.combo == 0, "Air follow-up")
    hero.position = base + Vector3.UP * 0.25
    hero.velocity = Vector3.DOWN * 9.0
    for tick in 8:
        await physics_frame
        if hero.is_on_floor():
            break
    _tap(KEY_E)
    await _wait_ticks(1)
    _check(hero.is_on_floor() and hero.motion.playback.get_current_node() == &"Kick1Close", "Lost the first attack after landing")
    _tap(KEY_Q)
    hero._clear_input()
    await _wait_ticks(26)
    _check(hero.motion.selected == &"Kick1Close", "Buffered strike survived input reset")
    hero._respawn()
    pad.queue_free()

func _verify_audio_and_zip(hero) -> void:
    var mix = hero.get_parent().get_node("CityAudio")
    for name in ["Street", "High", "Sky", "Rain", "Music"]:
        var bed = mix.get_node_or_null(name)
        _check(bed != null and bed.playing and bed.stream.get_length() > 20, "Missing city audio " + name)
    for name in ["Jump", "Spin", "Leap", "LongLeap", "Whoosh", "Exert", "Impact", "WallAttach", "Land", "StepL", "StepR"]:
        var player = hero.foley.get_node_or_null(name)
        _check(player != null and player.stream.streams_count > 0, "Missing character audio " + name)

    hero._respawn()
    hero.position = Vector3(-211, 0.15, -30)
    hero.facing = Vector3.RIGHT
    await _wait_ticks(15)
    _input_button(KEY_C, true)
    await _wait_ticks(2)
    _input_button(KEY_V, true)
    await _wait_ticks(2)
    _check(hero.line == hero.Web.ZIP and hero.web_zip.grounded, "Staggered zip chord")
    _check(hero.web_zip.travel == 0.0, "Ground zip fired early")
    _check(hero.motion.playback.get_current_node() == &"ZipJumpPull", "Staggered zip still playing swing takeoff")
    _input_button(KEY_C, false)
    _input_button(KEY_V, false)
    await _wait_ticks(25)
    _check(absf(hero.velocity.x - 30.31) < 0.05, "Ground zip launch velocity")
    await _wait_ticks(32)
    _check(hero.wall.x < -0.9, "Short zip crossed the facade")
    hero._respawn()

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
            _verify_swing_poses(hero)
            await _verify_swing(hero)
            await _verify_swing_wall(hero)
            await _verify_traversal(hero)
            await _verify_anchor(hero)
            await _verify_climb(hero)
            await _verify_roofs_and_floors(hero)
            await _verify_wall_motion(hero)
            await _verify_air_control(hero)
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
