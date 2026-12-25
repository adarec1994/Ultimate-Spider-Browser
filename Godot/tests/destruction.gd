extends "res://tests/player.gd"

const BASE := Vector3(0, 600, 0)
const POLE := Vector3(70.13503, 1.2, -291.0354)

func _attack(key: int, ticks := 75) -> void:
    _input_button(key, true)
    await _wait_ticks(2)
    _input_button(key, false)
    await _wait_ticks(ticks - 2)

func _instances(city, model: String) -> int:
    var count := 0
    for group in ["Entities", "Conglomerates", "Props"]:
        for node in city.get_node(group + "/Mounted").get_children():
            if node is MultiMeshInstance3D and node.multimesh.mesh.resource_name == model:
                var visible: int = node.multimesh.visible_instance_count
                count += node.multimesh.instance_count if visible < 0 else visible
            elif node is MeshInstance3D and node.mesh.resource_name == model and node.visible:
                count += 1
    return count

func _position(hero, prop: StaticBody3D, reach: float) -> void:
    hero.Respawn()
    hero.global_position = BASE + Vector3.UP * 0.02
    prop.global_position = BASE + Vector3.FORWARD * reach + Vector3.UP * 0.77
    await _wait_ticks(40)

func _street(hero, target: StaticBody3D, distance: float, strikes: int) -> void:
    var model: String = target.get_meta("breakable", "")
    var before := _instances(hero.get_parent(), model)
    var point := target.position
    point.y = 0.2
    hero.Respawn()
    hero.position = point + Vector3.BACK * distance + Vector3.UP * 0.08
    await _wait_ticks(22)
    for i in strikes:
        if not is_instance_valid(target):
            break
        await _attack(KEY_Q)
    _check(not is_instance_valid(target), "%s failed to break %s near spawn" % [hero.name, model])
    _check(_instances(hero.get_parent(), model) < before, "%s is still drawn" % model)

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
    await _wait_ticks(5)
    var hero = city.get_node("SpiderMan")
    var barrels: Array[StaticBody3D] = []
    var lantern: StaticBody3D
    var street := {}
    var spawn := Vector3(20, 0.2, -616)
    for body in city.get_node("Collision/Mounted").get_children():
        var model: String = body.get_meta("breakable", "")
        if model in ["STREETLAMPA", "TREEA", "TRASHCANA", "HYDRANTA", "MAILBOXA"]:
            if body.position.distance_to(spawn) < 75 and (not model in street or
                    body.position.distance_to(spawn) < street[model].position.distance_to(spawn)):
                street[model] = body
        if model == "GN_BARREL":
            barrels.append(body)
        if lantern == null and body.get_meta("breakable", "") == "PH_LANTERNA" and body.collision_layer == 8:
            lantern = body
    _check(barrels.size() >= 4, "Missing GN barrel instances")
    _check(street.size() == 5, "Missing damage targets on the streets near spawn")
    if barrels.size() < 4 or street.size() != 5:
        quit(1)
        return

    var ray: Dictionary = _ray(hero, POLE + Vector3.BACK, POLE + Vector3.FORWARD)
    _check(not ray.is_empty(), "Missing Times Square pole")
    hero.Respawn()
    hero.global_position = POLE + Vector3.BACK - Vector3.UP * 0.95
    await _wait_ticks(17)
    await _attack(KEY_Q)
    _check(is_instance_valid(ray.collider) and ray.collider.get_meta("prop_health", -1) == 4.5,
        "First punch should damage the pole exactly once")
    await _attack(KEY_Q)
    _check(_ray(hero, POLE + Vector3.BACK, POLE + Vector3.FORWARD).is_empty(), "Pole still blocks movement")
    var debris := false
    var audio := false
    for effect in city.get_node("Destruction").get_children():
        if effect.name.begins_with("STREETLAMPA_PHYS"):
            debris = effect.get_child_count() > 1 and effect.get_child(0) is RigidBody3D
        if effect is AudioStreamPlayer3D:
            audio = effect.stream != null
    _check(debris and audio, "Missing lamp debris or break sound")

    await _street(hero, street.MAILBOXA, 0.85, 2)
    await _street(hero, street.HYDRANTA, 0.85, 1)
    _check(city.has_node("Destruction/HydrantSpray"), "Missing street hydrant water")

    var before := _instances(city, "GN_BARREL")
    _box(BASE - Vector3.UP, Vector3(30, 2, 30))
    await _position(hero, barrels[0], 1.1)
    await _attack(KEY_E)
    _check(is_instance_valid(barrels[0]) and barrels[0].get_meta("prop_health") == 4.5, "Kick missed barrel")
    await _attack(KEY_Q)
    _check(not is_instance_valid(barrels[0]), "Second hit missed barrel")
    _check(_instances(city, "GN_BARREL") == before - 1, "Batch removed the wrong number of instances")

    _input_button(KEY_F2, true)
    await _wait_ticks(3)
    _input_button(KEY_F2, false)
    hero = city.get_node("Venom")
    for model in ["STREETLAMPA", "TREEA", "TRASHCANA"]:
        await _street(hero, street[model], 1.15, 1)
    await _position(hero, barrels[-1], 1.4)
    await _attack(KEY_Q, 46)
    _check(not is_instance_valid(barrels[-1]), "Claw should destroy a fresh barrel in one hit")
    await _position(hero, barrels[1], 3.1)
    var wall := _box(BASE + Vector3(0, 2, -1.8), Vector3(20, 5, 0.2))
    await _wait_ticks(3)
    await _attack(KEY_E, 60)
    _check(barrels[1].get_meta("prop_health") == 10.0, "Tentacles hit through a wall")
    wall.queue_free()
    await _position(hero, barrels[1], 3.1)
    await _attack(KEY_E, 60)
    _check(is_instance_valid(barrels[1]) and barrels[1].get_meta("prop_health") == 3.5,
        "Tentacle sweep must damage the same prop only once")
    _check(barrels[2].get_meta("prop_health") == 10.0 and _instances(city, "GN_BARREL") == before - 2,
        "An unrelated instance was changed")
    await _wait_ticks(260)
    _check(city.get_node("Destruction").get_child_count() == 0, "Transient debris or sounds leaked")
    var fire_escape := Vector3(91.5, 16.73, -635.06)
    city.BeginPropAttack()
    city.StrikeProps(fire_escape + Vector3.UP, fire_escape, fire_escape, 0.8, 20)
    await _wait_ticks(2)
    var hit: Dictionary = _ray(hero, fire_escape + Vector3.UP * 2, fire_escape - Vector3.UP * 2)
    _check(not hit.is_empty() and absf(hit.position.y - fire_escape.y) < 0.8, "Fire escape collision lost")
    _check(lantern != null, "Missing melee shape for a dummy COLL")
    if lantern:
        var p := lantern.global_position
        city.BeginPropAttack()
        var contact := p + Vector3.RIGHT * 0.2
        city.StrikeProps(p + Vector3.RIGHT * 0.8, contact, contact, 0.7, 5)
        await _wait_ticks(2)
        _check(not is_instance_valid(lantern) and city.has_node("Destruction/PH_LANTERNA_DMG"),
            "Missing mounted lantern replacement")
    print("Destruction failures = ", failures)
    quit(1 if failures else 0)
