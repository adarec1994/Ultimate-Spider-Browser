extends SceneTree

const SIZE := Vector2i(3840, 2160)
const BUDGET := 1000.0 / 60.0
const ROUTES := ["Stationary", "Street", "Rooftops", "Waterfront"]
const DURATION := 600
const SETTLE := 60

var city
var route := -1
var ticks := 0
var view := SubViewport.new()

func _initialize() -> void:
    _run.call_deferred()

func _drive() -> void:
    if route < 0 or city.Hero == null:
        return
    var t := ticks / 60.0
    ticks += 1
    var point := Vector3(-800, 1.5, 0)
    var yaw := 1.0
    match route:
        1:
            point = Vector3(97, 7 + 5 * sin(2 * t), -210 + 32 * t)
            yaw = PI
        2:
            point = Vector3(128 + 100 * sin(0.4 * t), 102 + 15 * cos(t), 353 - 30 * t)
            yaw = t * 0.65
        3:
            point = Vector3(-800, 2, -350 + 30 * t)
            yaw = PI + 0.5 * sin(t)
    var hero = city.Hero
    hero.global_position = point
    hero.velocity = Vector3.ZERO
    hero.Yaw = yaw

func _sample(index: int) -> void:
    route = index
    ticks = -SETTLE
    while ticks < 0:
        await process_frame
    var frames := PackedFloat64Array()
    var gpu := PackedFloat64Array()
    var rid := view.get_viewport_rid()
    var total := 0.0
    var missed := 0
    var stalled := 0
    var last := Time.get_ticks_usec()
    while ticks < DURATION:
        await process_frame
        var now := Time.get_ticks_usec()
        var ms := (now - last) * 0.001
        last = now
        frames.append(ms)
        total += ms
        missed += int(ms > BUDGET)
        stalled += int(ms > BUDGET * 2)
        gpu.append(RenderingServer.viewport_get_measured_render_time_gpu(rid))
    frames.sort()
    gpu.sort()
    var n := frames.size()
    print("%s  %.1f FPS  %d frames  median %.2f ms  p95 %.2f ms  p99 %.2f ms  max %.2f ms  GPU median %.2f ms  over 16.67 ms %.2f%%  over 33.33 ms %d" % [
        ROUTES[index], 1000.0 * n / total, n, frames[n / 2], frames[int(n * 0.95)],
        frames[int(n * 0.99)], frames[-1], gpu[n / 2], missed * 100.0 / n, stalled])

func _run() -> void:
    if DisplayServer.get_name() == "headless" or OS.get_cmdline_args().has("--fixed-fps") or RenderingServer.get_current_rendering_method() != "forward_plus":
        push_error("Run this benchmark in real time with --rendering-method forward_plus and a GPU.")
        view.free()
        quit(1)
        return
    var started := Time.get_ticks_usec()
    view.size = SIZE
    view.render_target_update_mode = SubViewport.UPDATE_DISABLED
    view.audio_listener_enable_3d = true
    root.add_child(view)
    var screen := TextureRect.new()
    screen.texture = view.get_texture()
    screen.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
    screen.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
    root.add_child(screen)
    city = load("res://NYC.tscn").instantiate()
    city.StoryMode = true
    city.FreeRoam = true
    city.TemporarySession = true
    var graphics = load("res://benchmarks/MaximumGraphics.cs").new()
    graphics.Configure(root, view, city)
    if OS.get_cmdline_user_args().has("--supersample"):
        view.scaling_3d_scale = 2.0
    view.add_child(city)
    var mounted := Time.get_ticks_usec()
    while not city.Loaded and city.LoadError == "":
        await process_frame
    if city.LoadError != "" or city.Story == null or city.Life == null:
        push_error("Could not load the free-roam city. " + city.LoadError)
        quit(1)
        return
    var loaded := Time.get_ticks_usec()
    view.render_target_update_mode = SubViewport.UPDATE_ALWAYS
    city.Play()
    if city.Hero == null:
        push_error("Could not start free roam.")
        quit(1)
        return
    Input.mouse_mode = Input.MOUSE_MODE_VISIBLE
    var playing := Time.get_ticks_usec()
    await RenderingServer.frame_post_draw
    await process_frame
    var ready := Time.get_ticks_usec()
    print("Load to first playable frame %.3f s  mount %.3f s  city %.3f s  play %.3f s  first draw %.3f s" % [
        (ready - started) * 0.000001, (mounted - started) * 0.000001, (loaded - mounted) * 0.000001,
        (playing - loaded) * 0.000001, (ready - playing) * 0.000001])
    RenderingServer.viewport_set_measure_render_time(view.get_viewport_rid(), true)
    print("%s  %s  %s  scale %.2f  distance %.0fx  MSAA 8x  SMAA  anisotropy 16x  Ultra shadows and SSAO  PBR  reflections  bloom  HDR %s" % [
        RenderingServer.get_video_adapter_name(), RenderingServer.get_current_rendering_driver_name(),
        view.size, view.scaling_3d_scale, city.DetailScale, view.use_hdr_2d])
    var short := OS.get_cmdline_user_args().has("--load-only")
    for i in (15 if short else 250):
        await physics_frame
    var sky = city.find_child("StylizedSky", true, false)
    var sun = city.get_node("Sun")
    var environment = city.get_node("GraphicsEnvironment").environment
    var scale := 2.0 if OS.get_cmdline_user_args().has("--supersample") else 1.0
    if (not city.DynamicSky or sky == null or not sky.is_visible_in_tree() or city.DayLength <= 0.0
            or not sun.shadow_enabled or not environment.ssao_enabled or not environment.glow_enabled
            or not city.ScreenReflections or city.DetailScale != 8.0 or view.msaa_3d != Viewport.MSAA_8X
            or view.screen_space_aa != Viewport.SCREEN_SPACE_AA_SMAA or view.size != SIZE
            or view.scaling_3d_scale != scale or view.anisotropic_filtering_level != Viewport.ANISOTROPY_16X):
        push_error("Maximum graphics and the dynamic sky must be active for this benchmark.")
        quit(1)
        return
    var initial_sun: Vector3 = sun.global_basis.z
    print("Dynamic sky active  day length %.0f minutes  video memory %.0f MiB" % [city.DayLength, Performance.get_monitor(Performance.RENDER_VIDEO_MEM_USED) / 1048576.0])
    if not short:
        physics_frame.connect(_drive)
        for i in ROUTES.size():
            await _sample(i)
        physics_frame.disconnect(_drive)
        if initial_sun.is_equal_approx(sun.global_basis.z):
            push_error("The sun did not move during the benchmark.")
            quit(1)
            return
    screen.queue_free()
    view.queue_free()
    await process_frame
    await process_frame
    quit()
