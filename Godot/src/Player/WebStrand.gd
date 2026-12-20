extends MeshInstance3D

var _splat: Node3D
var texture: Texture2D
var grip := Vector3.ZERO
var _mesh := ImmediateMesh.new()
var _material := StandardMaterial3D.new()
var _progress := 0.0
var _points := PackedVector3Array()
var _curl := 0
var _phase := 0.0
var _loose := PackedVector3Array()
var _old := PackedVector3Array()
var _released: Array[Dictionary] = []
var _eye := Vector3.ZERO

func _ready() -> void:
    global_transform = Transform3D.IDENTITY
    mesh = _mesh
    _material.albedo_texture = texture
    _material.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
    _material.cull_mode = BaseMaterial3D.CULL_DISABLED
    _material.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
    _material.texture_filter = BaseMaterial3D.TEXTURE_FILTER_LINEAR_WITH_MIPMAPS_ANISOTROPIC
    _material.vertex_color_use_as_albedo = true

func cue(name_of_cue: String) -> void:
    var sound := get_node_or_null(name_of_cue) as AudioStreamPlayer
    if sound:
        sound.play()

func fire(zip: bool) -> void:
    _progress = 0.0
    _points.clear()
    _loose.clear()
    _old.clear()
    _phase = randf_range(1.0, 3.0)
    _curl = randi_range(0, 2)
    cue("Zip" if zip else "Shot")

func reset() -> void:
    if _splat:
        _splat.hide()
        _splat = null
    _points.clear()
    _released.clear()
    _mesh.clear_surfaces()
    for child in get_children():
        if child is AudioStreamPlayer:
            child.stop()
    hide()

func _spline(p: PackedVector3Array, samples: int) -> PackedVector3Array:
    var curve := PackedVector3Array()
    for i in range(1, p.size()):
        var a := p[i-1]
        var b := p[i]
        var prev := p[i-2] if i > 1 else a + (a - b)
        var after := p[i+1] if i + 1 < p.size() else b + (b - a)
        var c0 := prev + 4.0 * a + b
        var c1 := 3.0 * (b - prev)
        var c2 := 3.0 * (prev - 2.0 * a + b)
        var c3 := after - prev + 3.0 * (a - b)
        for j in samples - 1:
            var t := float(j) / (samples - 1)
            curve.append((c0 + (c1 + (c2 + c3 * t) * t) * t) / 6.0)
    curve.append(p[-1])
    return curve

func _ribbon(points: PackedVector3Array, limit: float, alpha := 1.0, samples := 10) -> void:
    if points.size() < 2 or limit <= 0.0001:
        return
    var curve := _spline(points, samples)
    var distance := 0.0
    _mesh.surface_begin(Mesh.PRIMITIVE_TRIANGLE_STRIP, _material)
    _mesh.surface_set_color(Color(1.0, 1.0, 1.0, alpha))
    for i in curve.size():
        var pos := curve[i]
        var prev := curve[maxi(0, i - 1)]
        if i > 0:
            var section := prev.distance_to(pos)
            if distance + section > limit:
                pos = prev.move_toward(pos, limit - distance)
            distance += section
        var tangent := curve[mini(curve.size() - 1, i + 1)] - prev
        var edge := tangent.cross(pos - _eye).normalized() * 0.05
        var v := -minf(distance, limit) * 1.5
        _mesh.surface_set_uv(Vector2(0.0, v))
        _mesh.surface_add_vertex(pos - edge)
        _mesh.surface_set_uv(Vector2(1.0, v))
        _mesh.surface_add_vertex(pos + edge)
        if distance >= limit:
            break
    _mesh.surface_end()

func _tail(hand: Vector3, velocity: Vector3, dt: float) -> void:
    var pull := Vector3.DOWN * 20.0 - velocity.limit_length(20.0)
    var axis := pull.normalized() if not pull.is_zero_approx() else Vector3.DOWN
    var side := axis.cross(Vector3.RIGHT if absf(axis.x) < 0.95 else Vector3.FORWARD).normalized()
    var across := side.cross(axis)
    var weight := minf(velocity.length() / 25.0, 1.0)
    var shift := hand - _loose[0] if _loose.size() else Vector3.ZERO
    var points := PackedVector3Array([hand])
    if _loose.is_empty():
        for i in 10:
            _loose.append(hand + axis * (0.05 * i))
        _old = _loose.duplicate()
    _loose[0] = hand
    for i in range(1, 10):
        var p := _loose[i]
        var projected := p + (p - _old[i]) * exp(-5.0 * dt) + pull * dt * dt
        _old[i] = p
        var offset := projected + shift * (1.0 - i * 0.1) - _loose[i-1]
        _loose[i] = _loose[i-1] + offset.normalized() * 0.055
        var rest: Vector3
        if _curl == 0:
            var angle := (i % 6) * TAU / 3.0
            rest = axis * (0.1 * ceilf(i / 6.0) + sin(angle) * 0.1) + side * (0.1 * (1.0 - cos(angle)))
        else:
            var t := float(i) / 10.0
            var radius := 0.2 * (1.0 - absf(1.0 - 2.0 * t)) ** 2 if _curl == 1 else 0.1 * t * t
            var angle := TAU * _phase * i / 9.0
            rest = axis * (0.05 * i) + (side * cos(angle) + across * sin(angle)) * radius
        points.append((hand + rest).lerp(_loose[i], weight))
    _ribbon(points, INF, 1.0, 5)


func _impact(body, target: Vector3, normal: Vector3) -> void:
    var n := normal.normalized()
    if n.is_zero_approx():
        return
    var up := Vector3.UP if absf(n.y) < 0.99 else Vector3.RIGHT
    var frame := Basis.looking_at(n, up, true)
    var corner := false
    var missing := Vector3.ZERO
    for offset in [frame.x + frame.y, frame.x - frame.y, -frame.x + frame.y, -frame.x - frame.y]:
        var pos: Vector3 = target + offset * 0.5
        var hit: Dictionary = body._ray(pos + n, pos - n)
        if hit.is_empty() or hit.normal.dot(n) < 0.5:
            corner = true
            missing += offset
    if corner and not missing.is_zero_approx():
        var angle := (-frame.x + frame.y).signed_angle_to(-missing, n)
        frame = frame.rotated(n, angle)
    _splat = get_node_or_null("WEBSPLAT_CRNR" if corner else "SPDYWEBSPLATTER")
    if _splat:
        _splat.global_transform = Transform3D(frame, target + n * 0.1)
        _splat.show()

func release() -> void:
    if _splat:
        _splat.hide()
        _splat = null
    if _points.size() <= 2:
        _points.clear()
        return
    if _released.size() == 3:
        _released.pop_front()
    var spans := PackedFloat32Array()
    for i in _points.size() - 1:
        spans.append(_points[i].distance_to(_points[i+1]))
    _released.append({"points": _points.duplicate(), "old": _points.duplicate(),
        "spans": spans, "age": 0.0})
    _points.clear()

func _fall(dt: float) -> void:
    for i in range(_released.size()-1, -1, -1):
        var tail := _released[i]
        tail.age += dt
        if tail.age >= 1.0:
            _released.remove_at(i)
            continue
        var points: PackedVector3Array = tail.points
        for j in range(points.size()-2, -1, -1):
            var p := points[j]
            var drift: Vector3 = (p - tail.old[j]) * exp(-5.0 * dt) + Vector3.DOWN * 20.0 * dt * dt
            tail.old[j] = p
            points[j] = points[j+1] + (p + drift - points[j+1]).normalized() * tail.spans[j]
        _ribbon(points, INF, 1.0 - smoothstep(0.55, 1.0, tail.age))

func update_strand(body, hand: Vector3, dt: float) -> void:
    if not body.line and _released.is_empty() and not visible:
        return
    _mesh.clear_surfaces()
    var camera := get_viewport().get_camera_3d()
    _eye = camera.global_position if camera else body.camera.global_position
    _fall(dt)
    visible = body.line != 0 or not _released.is_empty()
    if not body.line:
        return
    var end: Vector3 = body.anchor
    if body.line == body.Web.ZIP:
        if not body.web_zip.strand_active():
            if not _points.is_empty():
                _points.clear()
                if _splat:
                    _splat.hide()
                    _splat = null
            visible = not _released.is_empty()
            return
        if _progress == 0.0:
            _impact(body, end, body.web_zip.normal)
            _progress = 1.0
        _points = PackedVector3Array([hand, end])
        _ribbon(_points, INF)
        return
    var span: float = body.swing.length
    var sag := 0.5 * (span - hand.distance_to(end) - 0.5) + (span - 9.0) / 9.0
    var drop := Vector3.DOWN * (sag if sag >= 0.01 else 0.0)
    _points = PackedVector3Array([hand, hand.lerp(end, 0.2) + drop, hand.lerp(end, 0.7) + drop, end])
    var before := _progress
    _progress += dt * 1.5
    if before < 0.5 and _progress >= 0.5:
        cue("Swing")
    if before < 1.0 and _progress >= 1.0:
        _impact(body, end, body.swing.normal)
        cue("Impact")
    _ribbon(_points, INF if _progress >= 1.0 else _progress * hand.distance_to(end))
    _tail(hand, body.velocity, dt)
