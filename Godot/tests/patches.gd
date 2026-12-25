extends SceneTree

const FLOORS := {
    "the plaza in NH": Vector3(-226.64, 0.2, -755.68), "the pavement in JJ": Vector3(-654.3, 0.2, 49.0),
    "the pavement in JK": Vector3(-819.3, 0.2, 49.0), "the storefront in PH": Vector3(-115.76, 0.2, -1254.92),
    "the café in EF": Vector3(379.42, 0.2, 1039.46), "the café in NH": Vector3(-279.27, 0.2, -844.34),
    "the café in CF": Vector3(210.73, 0.2, 1305.66), "the crosswalk in FM": Vector3(-1183.4, 0.0, 892.7),
}
const POLES := [Vector3(489.24, 0.19, 1461.06), Vector3(213.63, 0.0, 1419.17), Vector3(10.37, 0.0, 1335.69), Vector3(-1179.51, 0.0, 659.32), Vector3(-1345.41, 0.0, 539.35)]
var failures := 0

func _initialize() -> void:
    _run.call_deferred()

func _check(ok: bool, what: String) -> void:
    print("  ok    " if ok else "  FAIL  ", what)
    if not ok:
        failures += 1

func _stands(city: Node, foot: Vector3) -> bool:
    for node in city.find_children("*", "MeshInstance3D", true, false):
        if node.mesh == null or node.mesh.resource_name not in ["Props", "POWERPOLEA"]:
            continue
        var top: Vector3 = node.global_transform.affine_inverse() * (foot + Vector3.UP * 11.5)
        if not node.mesh.get_aabb().grow(1.0).has_point(top):
            continue
        for k in node.mesh.get_surface_count():
            for point in node.mesh.surface_get_arrays(k)[Mesh.ARRAY_VERTEX]:
                if point.y > top.y - 0.5 and point.distance_to(top) < 1.0:
                    return true
    return false

func _run() -> void:
    change_scene_to_file("res://NYC.tscn")
    await process_frame
    await process_frame
    var city = current_scene
    while not city.Loaded and city.LoadError == "":
        await process_frame
    _check(city.LoadError == "", "the city loads")
    city.get("Life").EnableTraffic(false)
    var hero: CharacterBody3D
    for child in city.get_children():
        if child is CharacterBody3D:
            hero = child
    if city.has_node("PauseMenu"):
        city.get_node("PauseMenu").free()
    hero.position = Vector3(-110, 1.2, 480)
    var press := InputEventKey.new()
    press.physical_keycode = KEY_TAB
    press.pressed = true
    root.push_input(press)
    for i in 120:
        await physics_frame
    for place in FLOORS:
        var spot: Vector3 = FLOORS[place]
        hero.position = spot + Vector3.UP * 0.5
        hero.velocity = Vector3.ZERO
        for i in 90:
            await physics_frame
        _check(absf(hero.position.y - spot.y) < 0.05 and hero.is_on_floor(), "%s holds him at %.2f" % [place, hero.position.y])
    for foot in POLES:
        _check(_stands(city, foot), "a power pole carries the lines at (%.0f, %.0f)" % [foot.x, foot.z])
    print("Patches test: ", "passed" if failures == 0 else "%d failures" % failures)
    quit(0 if failures == 0 else 1)
