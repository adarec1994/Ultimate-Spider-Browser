extends "res://tests/player.gd"

const AT := Vector3(0, 700, 0)

var hero
var parts := []

func _slab(centre: Vector3, size: Vector3, turn := Vector3.ZERO) -> StaticBody3D:
    var node := _box(AT + centre, size)
    node.rotation_degrees = turn
    parts.append(node)
    return node

func _put(hips: Vector3, wall: Vector3, facing: Vector3, yaw := 0.0) -> void:
    hero.Respawn()
    await _wait_ticks(2)
    hero.position = AT + hips - hero.RootOffset
    hero.velocity = Vector3.ZERO
    hero.Wall = wall
    hero.Facing = facing
    hero.Yaw = yaw
    hero.reset_physics_interpolation()

func _hips() -> Vector3:
    return hero.global_position + hero.RootOffset - AT

func _go(keys: Array, ticks: int, done := Callable()) -> Array:
    var seen := []
    var rig: Skeleton3D = hero.Rig
    var bone := rig.find_bone("pelvis")
    var last := (rig.global_transform * rig.get_bone_global_pose(bone)).origin
    var leap := 0.0
    var held := false
    for key in keys:
        _input_button(key, true)
    for t in ticks:
        await physics_frame
        if hero.Rounding and not seen.has(hero.WallState):
            seen.append(hero.WallState)
        var now := (rig.global_transform * rig.get_bone_global_pose(bone)).origin
        if t > 3 and held:
            leap = maxf(leap, now.distance_to(last))
        held = hero.Wall != Vector3.ZERO
        last = now
        if done.is_valid() and done.call():
            break
    for key in keys:
        _input_button(key, false)
    _check(leap < 0.45, "%s leapt %.2f m in one frame" % [hero.name, leap])
    return seen

func _clear() -> void:
    for part in parts:
        part.queue_free()
    parts = []
    await _wait_ticks(3)

func _stands() -> bool:
    return hero.Wall == Vector3.ZERO and hero.is_on_floor()

func _over_the_top(big: float) -> void:
    _slab(Vector3(0, 15, 0), Vector3(10 * big, 30, 10 * big))
    await _put(Vector3(0, 24, 5 * big + 0.42), Vector3.BACK, Vector3.UP)
    var seen: Array = await _go([KEY_W], 300, _stands)
    _check(_stands() and absf(_hips().y - 30.0 - hero.RootOffset.y) < 0.1, "%s didn't get on to the roof: %s" % [hero.name, _hips()])
    _check(seen == ["Crawl_Ext_Trans_To_Floor"], "%s took the roof's edge by %s" % [hero.name, seen])
    await _clear()
    _slab(Vector3(0, 10, 0), Vector3(20, 20, 10))
    _slab(Vector3(0, -0.5, 10), Vector3(40, 1, 40))
    await _put(Vector3(0, 6, 5.42), Vector3.BACK, Vector3.DOWN)
    await _go([KEY_S], 240, _stands)
    _check(_stands() and absf(_hips().y - hero.RootOffset.y) < 0.1, "%s didn't get down to the ground: %s" % [hero.name, _hips()])
    await _clear()

func _along_a_ceiling(big: float) -> void:
    var thick := big + 1.0
    _slab(Vector3(0, 15, 0), Vector3(20, 30, 10))
    _slab(Vector3(0, 30.0 + thick / 2.0, 5), Vector3(20, thick, 24))
    await _put(Vector3(0, 24, 5.42), Vector3.BACK, Vector3.UP)
    await _go([KEY_W], 420, func(): return hero.Wall.y < -0.99 and not hero.Rounding)
    _check(hero.Wall.y < -0.99 and absf(_hips().y - 30.0 + hero.WallPlant) < 0.15, "%s isn't under the ceiling: %s" % [hero.name, _hips()])
    await _go([KEY_W], 420, _stands)
    _check(_stands() and absf(_hips().y - 30.0 - thick - hero.RootOffset.y) < 0.1, "%s didn't come round to the top: %s" % [hero.name, _hips()])
    await _clear()

func _from_the_air() -> void:
    _slab(Vector3(0, 30.5, 0), Vector3(40, 1, 60))
    await _put(Vector3(0, 27, 0), Vector3.ZERO, Vector3.FORWARD)
    hero.velocity = Vector3(0, 12, -4)
    await _go([KEY_SHIFT], 40, func(): return hero.Wall != Vector3.ZERO)
    _check(hero.Wall.y < -0.99, "%s didn't get hold of the ceiling" % hero.name)
    await _wait_ticks(20)
    var from := _hips()
    await _go([KEY_W], 60)
    _check(hero.Wall.y < -0.99 and _hips().distance_to(from) > 2.0, "%s doesn't crawl along the ceiling" % hero.name)
    _input_button(KEY_SPACE, true)
    await _wait_ticks(12)
    _input_button(KEY_SPACE, false)
    _check(hero.Wall == Vector3.ZERO and _hips().y < from.y, "%s hangs on after his jump" % hero.name)
    await _clear()
    _slab(Vector3(0, 10, 0), Vector3(20, 20, 20), Vector3(-55, 0, 0))
    await _put(Vector3(0, 20, -8), Vector3.ZERO, Vector3.BACK, PI)
    await _go([KEY_SHIFT], 60, func(): return hero.Wall != Vector3.ZERO)
    _check(hero.Wall.y > 0.5 and hero.Wall.y < 0.6, "%s isn't on the slope: %s" % [hero.name, hero.Wall])
    from = _hips()
    await _go([KEY_W], 30)
    _check(hero.Wall.y > 0.5 and _hips().y > from.y + 0.5, "%s doesn't crawl up the slope" % hero.name)
    await _clear()

func _from_the_ground() -> void:
    _slab(Vector3(0, -0.5, 0), Vector3(60, 1, 60))
    _slab(Vector3(0, 15, -15), Vector3(20, 30, 10))
    await _put(Vector3(0, 1.1, 0), Vector3.ZERO, Vector3.FORWARD)
    await _wait_ticks(20)
    await _go([KEY_W, KEY_SHIFT], 150, func(): return hero.Wall.z > 0.99 and not hero.Rounding)
    _check(hero.Wall.z > 0.99, "%s didn't run up the wall: %s" % [hero.name, _hips()])
    await _clear()
    _slab(Vector3(0, 14.5, 0), Vector3(20, 29, 20))
    await _put(Vector3(0, 30.1, 0), Vector3.ZERO, Vector3.FORWARD)
    await _wait_ticks(20)
    await _go([KEY_W, KEY_SHIFT], 150, func(): return hero.Wall.z < -0.99 and not hero.Rounding)
    _check(hero.Wall.z < -0.99 and _hips().y < 29.0, "%s didn't go over the edge: %s" % [hero.name, _hips()])
    await _clear()

func _on_a_moving_thing() -> void:
    for wall in [Vector3.ZERO, Vector3.BACK, Vector3.DOWN]:
        var tile := AnimatableBody3D.new()
        tile.sync_to_physics = false
        var shape := CollisionShape3D.new()
        shape.shape = BoxShape3D.new()
        shape.shape.size = Vector3(8, 8, 8)
        tile.add_child(shape)
        root.add_child(tile)
        tile.global_position = AT
        parts.append(tile)
        var face: Vector3 = Vector3.UP if wall == Vector3.ZERO else wall
        await _put(face * (4.0 + (hero.RootOffset.y + 0.02 if wall == Vector3.ZERO else hero.WallPlant)) + Vector3.RIGHT, wall, Vector3.FORWARD if wall != Vector3.BACK else Vector3.UP)
        await _wait_ticks(30)
        var held: Vector3 = tile.to_local(_hips() + AT)
        for t in 90:
            tile.global_transform = Transform3D(Basis(Vector3.UP, t * 0.01), AT + Vector3(t * 0.12, sin(t * 0.05), 0))
            await physics_frame
        await _wait_ticks(2)
        _check(tile.to_local(_hips() + AT).distance_to(held) < 0.12, "%s was left behind by %.2f m (%s)" % [hero.name, tile.to_local(_hips() + AT).distance_to(held), wall])
        await _clear()

func _run() -> void:
    change_scene_to_file("res://NYC.tscn")
    await scene_changed
    var city = current_scene
    while city.LoadError.is_empty() and not (city.Loaded and city.has_node("SpiderMan") and city.get_node("SpiderMan").visible):
        await process_frame
    if not city.LoadError.is_empty():
        push_error(city.LoadError)
        quit(1)
        return
    for who in ["SpiderMan", "Venom"]:
        if who == "Venom":
            _input_button(KEY_F2, true)
            await _wait_ticks(3)
            _input_button(KEY_F2, false)
            await _wait_ticks(30)
        hero = city.get_node(who)
        var big := 2.0 if who == "Venom" else 1.0
        await _over_the_top(big)
        await _along_a_ceiling(big)
        await _from_the_air()
        await _from_the_ground()
        await _on_a_moving_thing()
    print("Crawling failures = ", failures)
    quit(1 if failures else 0)
