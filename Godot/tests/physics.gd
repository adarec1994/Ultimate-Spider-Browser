extends SceneTree

const Swinging := 1
const Base := Vector3(40, 700, -616)
var failures := 0
var hero: CharacterBody3D
var parts: Array[Node] = []

func _initialize() -> void:
    _run.call_deferred()

func _check(ok: bool, what: String) -> void:
    print("  ok    " if ok else "  FAIL  ", what)
    if not ok:
        failures += 1

func _key(code: Key, down: bool) -> void:
    var event := InputEventKey.new()
    event.physical_keycode = code
    event.pressed = down
    Input.parse_input_event(event)

func _ticks(count: int) -> void:
    for i in count:
        await physics_frame

func _box(centre: Vector3, size: Vector3, layer := 1) -> StaticBody3D:
    var body := StaticBody3D.new()
    var shape := CollisionShape3D.new()
    shape.shape = BoxShape3D.new()
    shape.shape.size = size
    body.collision_layer = layer
    body.add_child(shape)
    root.add_child(body)
    body.global_position = centre
    parts.append(body)
    return body

func _place(at: Vector3, facing := Vector3.RIGHT) -> void:
    hero.Respawn()
    hero.global_position = at
    hero.Facing = facing
    hero.Yaw = atan2(-facing.x, -facing.z)
    hero.reset_physics_interpolation()

func _jumps() -> void:
    _place(Base + Vector3.UP * 0.05)
    await _ticks(20)
    var from := hero.global_position
    _key(KEY_SPACE, true)
    var top := from.y
    var least := 0.0
    for i in 130:
        await physics_frame
        top = maxf(top, hero.global_position.y)
        if i > 10 and hero.is_on_floor():
            break
    _key(KEY_SPACE, false)
    _check(absf(top - from.y - 7.3) < 0.2, "a jump on the spot goes %.2f m up" % (top - from.y))
    _check(Vector2(hero.global_position.x - from.x, hero.global_position.z - from.z).length() < 0.4, "and comes down where it began")
    _place(Base + Vector3(-18, 0.05, 0))
    _key(KEY_W, true)
    await _ticks(30)
    _key(KEY_SPACE, true)
    for i in 40:
        await physics_frame
        least = maxf(least, hero.velocity.y)
        if hero.velocity.y > 5.0:
            break
    await _ticks(3)
    _check(absf(Vector2(hero.velocity.x, hero.velocity.z).length() - 14.0) < 1.0 and least > 20.0, "a running jump leaves with %.1f m/s forward, %.1f up"
        % [Vector2(hero.velocity.x, hero.velocity.z).length(), least])
    _key(KEY_SPACE, false)
    _key(KEY_W, false)

func _fall() -> void:
    _place(Base + Vector3.UP * 170.0)
    await _ticks(150)
    _check(hero.velocity.y < -74.0 and hero.velocity.y > -95.0, "the air is all that slows a fall: %.1f m/s after two and a half seconds" % hero.velocity.y)

func _swings() -> void:
    _place(Vector3(-212, 0.15, -30), Vector3.FORWARD)
    _key(KEY_W, true)
    await _ticks(30)
    _key(KEY_C, true)
    for i in 90:
        await physics_frame
        if hero.Line == Swinging:
            break
    _check(hero.Line == Swinging, "a web finds the houses along the street")
    var swing = hero.Swing
    var speed := 0.0
    var tight := 0
    for i in 80:
        await physics_frame
        speed = maxf(speed, hero.velocity.length())
        var span: float = (hero.global_position + hero.RootOffset).distance_to(swing.Pivot)
        if hero.Line == Swinging and span < swing.Length + 0.6:
            tight += 1
    _check(tight > 78 and speed > 35.0 and speed < 70.0, "he hangs on it and reaches %.0f m/s" % speed)
    _key(KEY_SPACE, true)
    await _ticks(2)
    _key(KEY_SPACE, false)
    await _ticks(2)
    _check(hero.Line == Swinging, "the jump button does not let go of a web")
    for i in 90:
        if hero.velocity.y > 2.0:
            break
        await physics_frame
    var before := hero.velocity
    _key(KEY_C, false)
    await _ticks(2)
    _check(hero.Line == 0 and (hero.velocity - before).length() > 9.0 and hero.velocity.y > before.y + 5.0,
        "letting go of it throws him: %.1f to %.1f m/s" % [before.length(), hero.velocity.length()])
    _key(KEY_C, true)
    await _ticks(6)
    _check(hero.Line == 0, "the next web waits")
    for i in 60:
        await physics_frame
        if hero.Line == Swinging:
            break
    _check(hero.Line == Swinging, "but holding on is enough for it")
    _key(KEY_C, false)
    _key(KEY_W, false)

func _walls() -> void:
    var wall := _box(Base + Vector3(12, 60, 0), Vector3(2, 120, 20))
    var at := Base + Vector3(9.3, 20, 0)
    await _ticks(2)
    _place(at)
    await _ticks(2)
    _check(hero.Wall == Vector3.ZERO, "a wall in reach does not hold him by itself")
    _key(KEY_W, true)
    _key(KEY_F, true)
    await _ticks(3)
    _key(KEY_F, false)
    _check(hero.Wall.is_equal_approx(Vector3.LEFT), "he sticks to a wall a metre and a half away")
    await _ticks(30)
    _check(hero.Motion.Selected == &"Wall_Run" and hero.velocity.y > 15.0, "and runs up it")
    await _ticks(64)
    _check(hero.Motion.Selected != &"Wall_Run" and hero.Wall != Vector3.ZERO, "for a second and a half")
    _place(at)
    await _ticks(2)
    _key(KEY_F, true)
    await _ticks(20)
    _check(hero.Wall != Vector3.ZERO and hero.Motion.Selected != &"Wall_Run", "holding on makes him crawl")
    _key(KEY_F, false)
    _key(KEY_C, true)
    await _ticks(30)
    _check(hero.Wall == Vector3.ZERO, "the web button takes him off the wall")
    _key(KEY_C, false)
    _key(KEY_W, false)
    _place(at)
    await _ticks(2)
    _key(KEY_F, true)
    await _ticks(10)
    _key(KEY_F, false)
    var held: bool = hero.Wall != Vector3.ZERO
    hero.KnockDown(Vector3.LEFT, "Wounded_Upper")
    await _ticks(30)
    _check(held and hero.Wall == Vector3.ZERO and not hero.Stricken and hero.velocity.y < 0.0, "a blow makes him let go of a wall and does no more")
    wall.collision_layer = 1 | 128
    _place(at)
    await _ticks(2)
    _key(KEY_F, true)
    await _ticks(10)
    _check(hero.Wall == Vector3.ZERO, "nothing sticks to a smooth wall")
    _key(KEY_F, false)

func _course() -> void:
    _place(Base + Vector3.UP * 0.05)
    _key(KEY_W, true)
    await _ticks(30)
    var way := Vector2(hero.velocity.x, hero.velocity.z).normalized()
    hero.Yaw = 0.0
    await _ticks(25)
    var turned := rad_to_deg(absf(way.angle_to(Vector2(hero.velocity.x, hero.velocity.z).normalized())))
    _check(turned > 10.0 and turned < 45.0, "a held stick follows the camera slowly: %.0f degrees" % turned)
    _key(KEY_W, false)
    await _ticks(2)
    _key(KEY_W, true)
    await _ticks(25)
    _check(hero.Facing.dot(Vector3.FORWARD.rotated(Vector3.UP, hero.Yaw)) > 0.95, "a new push goes where the camera looks")
    _key(KEY_W, false)

func _run() -> void:
    change_scene_to_file("res://NYC.tscn")
    await process_frame
    await process_frame
    var city = current_scene
    while not city.Loaded and city.LoadError == "":
        await process_frame
    _check(city.LoadError == "", "the city loads")
    city.get("Life").EnableTraffic(false)
    if city.has_node("PauseMenu"):
        city.get_node("PauseMenu").free()
    hero = city.get_node("SpiderMan")
    if not hero.visible:
        _key(KEY_TAB, true)
        _key(KEY_TAB, false)
    await _ticks(5)
    _box(Base + Vector3.DOWN * 0.5, Vector3(60, 1, 60))
    await _ticks(2)
    await _jumps()
    await _fall()
    await _swings()
    await _walls()
    await _course()
    for part in parts:
        part.queue_free()
    print("Physics test: ", "passed" if failures == 0 else "%d failures" % failures)
    quit(0 if failures == 0 else 1)
