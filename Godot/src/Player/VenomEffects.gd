extends Node3D

const WALL_PUFFS := 7
const MAX_MARKS := 30
var _rig: Skeleton3D
var _chains: Array[Node3D] = []
var _swiping: Dictionary = {}
var _marks: Array[MeshInstance3D] = []
var _active_marks: Dictionary = {}
var _puffs: Array[Node3D] = []
var _next_puff := 0
var _delayed: Dictionary = {}
var _state: StringName
var _clock := -1.0
var _line := false
var _extension := 0.0
@onready var _land_model := get_node_or_null("FX_DECAL_LAND") as MeshInstance3D
@onready var _claw_model := get_node_or_null("FX_VENOMCLAW") as MeshInstance3D
@onready var _landing := get_node_or_null("LandingBurst") as Node3D

func bind(body) -> void:
    _rig = body.rig
    for chain in ["UpLeftTent", "UpRightTent"]:
        if _rig.has_node(chain):
            _chains.append(_rig.get_node(chain))
    var puff := get_node_or_null("WallBurst") as Node3D
    if puff:
        _puffs.append(puff)
        for i in range(1, WALL_PUFFS):
            var copy := puff.duplicate() as Node3D
            copy.name = "WallBurst%d" % i
            add_child(copy)
            _puffs.append(copy)

func _emit(cloud: CPUParticles3D) -> void:
    cloud.restart()
    cloud.emitting = true

func _burst(group: Node3D, point: Vector3, normal: Vector3) -> void:
    if not group:
        return
    group.global_position = point + normal * 0.035
    for cloud: CPUParticles3D in group.get_children():
        if cloud.emission_shape == CPUParticles3D.EMISSION_SHAPE_DIRECTED_POINTS or cloud.name == &"FX_HALO_02":
            cloud.global_basis = _surface(point, normal, Vector3.FORWARD).basis
        else:
            var v: Vector3 = cloud.get_meta("velocity", Vector3.ZERO)
            cloud.direction = (normal * v.z + Vector3.UP * v.y).normalized() if not v.is_zero_approx() else normal
        var delay: float = cloud.get_meta("delay", 0.0)
        if delay > 0.0:
            _delayed[cloud] = delay
        else:
            _emit(cloud)

func _puff(body, point: Vector3, normal: Vector3) -> void:
    if _puffs.is_empty():
        return
    _burst(_puffs[_next_puff], point, normal)
    _next_puff = (_next_puff + 1) % _puffs.size()
    body._cue("walldebri")

func _bone(raw: String) -> String:
    return raw.to_lower().trim_prefix("bip01 ").replace(" ", "_").replace("toe0", "toe")

func _pose(bone: String) -> Transform3D:
    var index := _rig.find_bone(bone)
    return _rig.global_transform * _rig.get_bone_global_pose(index) if index >= 0 else _rig.global_transform

func _surface(point: Vector3, normal: Vector3, along: Vector3) -> Transform3D:
    var tangent := along.slide(normal)
    if tangent.length_squared() < 0.001:
        tangent = (Vector3.UP if absf(normal.y) < 0.9 else Vector3.FORWARD).slide(normal)
    return Transform3D(Basis.looking_at(tangent.normalized(), normal), point + normal * 0.025)

func _contact(body, at: Vector3, normal: Vector3) -> Dictionary:
    var hit: Dictionary = body._ray(at + normal * 0.5, at - normal * 0.5)
    if not hit.is_empty() and hit.normal.dot(normal) > 0.65:
        return hit
    for axis in [Vector3(1, 1, 1), Vector3(-1, 1, 1), Vector3(1, 1, -1), Vector3(-1, 1, -1)]:
        var corner: Vector3 = axis * (0.5 if axis.dot(normal) >= 0.0 else -0.5)
        hit = body._ray(at + corner, at - corner)
        if hit.is_empty() or hit.normal.dot(normal) < 0.65:
            continue
        var half: Vector3 = hit.normal * 0.5
        hit = body._ray(at + half, at - half)
        if not hit.is_empty() and hit.normal.dot(normal) > 0.65:
            return hit
    return {}

func _concrete(hit: Dictionary) -> bool:
    var collider: Object = hit.collider
    if collider.has_meta("terrain"):
        return String(collider.get_meta("terrain")).to_upper() == "CONCRETE"
    if not collider.has_meta("usm_surface_mesh") or hit.face_index < 0:
        return false
    var mesh := collider.get_meta("usm_surface_mesh") as ArrayMesh
    var index: int = hit.face_index * 3
    for i in mesh.get_surface_count():
        var count := mesh.surface_get_array_index_len(i)
        index -= count if count > 0 else mesh.surface_get_array_len(i)
        if index >= 0:
            continue
        var material := mesh.surface_get_name(i).to_lower()
        for token in ["grass", "water", "wood", "dirt", "earth", "sand", "soil", "metal", "glass", "grate", "steel"]:
            if token in material:
                return false
        for token in ["concrete", "cement", "pave", "road", "sidewalk", "street", "asphalt", "curb", "roof", "rf_", "floor", "tile", "brick", "stone", "plaza"]:
            if token in material:
                return true
        break
    return false

func _mark(body, model: MeshInstance3D, hit: Dictionary, along: Vector3, life: float) -> void:
    if model == null or model.mesh.get_surface_count() == 0:
        return
    var frame := _surface(hit.position, hit.normal, -along if model == _claw_model else along)
    var radius := model.get_aabb().size * 0.42
    for corner in [frame.basis.x * radius.x, frame.basis.z * radius.z]:
        for side in [-1.0, 1.0]:
            var p: Vector3 = hit.position + corner * side
            var support: Dictionary = body._ray(p + frame.basis.y * 0.1, p - frame.basis.y * 0.1)
            if support.is_empty() or support.normal.dot(frame.basis.y) < 0.94:
                return
    var slot: MeshInstance3D
    var least := INF
    for mark in _marks:
        if not mark.visible:
            slot = mark
            least = 0.0
            continue
        if mark.global_position.distance_squared_to(frame.origin) < 0.16:
            return
        var age: Vector2 = _active_marks[mark]
        if age.x < least:
            least = age.x
            slot = mark
    if least > 0.0 and _marks.size() < MAX_MARKS:
        slot = MeshInstance3D.new()
        slot.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
        add_child(slot)
        _marks.append(slot)
    if slot.mesh != model.mesh:
        slot.mesh = model.mesh
        slot.material_override = slot.mesh.surface_get_material(0).duplicate()
    var thickness := maxf(model.get_aabb().size.y, 0.018)
    slot.global_transform = frame.scaled_local(Vector3(1, 0.018 / thickness, 1))
    slot.material_override.set_shader_parameter("opacity", 1.0)
    slot.visible = true
    _active_marks[slot] = Vector2(life, life)

func _wall_damage(body) -> void:
    var normal: Vector3 = body.wall
    if normal.is_zero_approx() and body.web_zip.crawling and body.line == body.Web.ZIP:
        normal = body.web_zip.wall_frame().y
    if normal.is_zero_approx():
        return
    for side in ["l_", "r_"]:
        var hand := _pose(side + "hand").origin
        var foot := _pose(side + "foot").origin
        var hit := _contact(body, hand, normal)
        if hit.is_empty() and body.vault.has("turn"):
            var turn = body.vault.turn
            hit = _contact(body, hand, turn.second if normal == turn.first else turn.first)
        _puff(body, hand, hit.normal if not hit.is_empty() else normal)
        if not hit.is_empty():
            _mark(body, _claw_model, hit, hand - foot, 60.0)

func _impact(body, bone: String) -> void:
    var hit := _contact(body, _pose(bone).origin, Vector3.UP)
    if hit.is_empty():
        return
    _burst(_landing, hit.position, hit.normal)
    body._cue("landing")
    if _concrete(hit):
        _mark(body, _land_model, hit, body.facing, 30.0)

func _scratch(body, hand: String) -> void:
    var pos := _pose(hand).origin
    var delta: Vector3 = pos - _swiping[hand]
    var shoulder := _pose(hand.left(2) + "upperarm").origin
    var contact: Dictionary = body._ray(shoulder, pos + (pos - shoulder).normalized() * 0.28)
    if contact.is_empty() and delta.length_squared() > 0.0001:
        contact = body._ray(_swiping[hand], pos)
    if contact.is_empty():
        _swiping[hand] = pos
        return
    _swiping.erase(hand)
    _mark(body, _claw_model, contact, delta, 60.0)
    _puff(body, contact.position, contact.normal)
    body._cue("impact")

func _event(body, cue: String) -> void:
    if cue.begins_with("ATTACK_"):
        var hand := _bone(cue.get_slice("/", 1))
        if hand in ["l_hand", "r_hand"] and ("Claw" in _state or _state == &"JPunch"):
            if cue.begins_with("ATTACK_BEGIN"):
                _swiping[hand] = _pose(hand).origin
            else:
                _swiping.erase(hand)
    elif cue.begins_with("landing_fx/"):
        _impact(body, _bone(cue.get_slice("/", 1)))
    elif cue.begins_with("footstep_") and body.wall != Vector3.ZERO:
        body._cue(cue.replace("footstep", "wallcrawlstep"))
    else:
        body._cue(cue)

func _events(body) -> void:
    var current: StringName = body.motion.playback.get_current_node()
    var clip: Animation = body.motion.clip_for(current)
    if not clip:
        return
    var now: float = body.motion.playback.get_current_play_position() + 0.00001
    if _state != current or now < _clock:
        _swiping.clear()
        _clock = -1.0
        _state = current
    if clip.has_meta("cue_times"):
        var times: PackedFloat32Array = clip.get_meta("cue_times")
        var cues: PackedStringArray = clip.get_meta("cue_names")
        var last_contact := -1.0
        for i in times.size():
            if _clock < times[i] and times[i] <= now:
                if cues[i].begins_with("debris/"):
                    if times[i] != last_contact:
                        _wall_damage(body)
                        last_contact = times[i]
                else:
                    _event(body, cues[i])
    _clock = now
    for hand in _swiping.keys():
        _scratch(body, hand)

func fire(_zip: bool) -> void:
    _line = true

func release() -> void:
    _line = false
    _extension = 0.0
    for chain in _chains:
        chain.Reach(Vector3.ZERO, Vector3.ZERO, 0.0)

func reset() -> void:
    release()
    _state = &""
    _clock = -1.0
    _swiping.clear()
    _active_marks.clear()
    _delayed.clear()
    _next_puff = 0
    for mark in _marks:
        mark.visible = false
    for group in _puffs + [_landing]:
        if group:
            for particles in group.get_children():
                particles.emitting = false

func update_strand(body, _origin: Vector3, dt: float) -> void:
    for cloud in _delayed.keys():
        _delayed[cloud] -= dt
        if _delayed[cloud] <= 0.0:
            _emit(cloud)
            _delayed.erase(cloud)
    for mark in _active_marks.keys():
        var age: Vector2 = _active_marks[mark]
        age.x -= dt
        if age.x <= 0.0:
            mark.visible = false
            _active_marks.erase(mark)
        else:
            mark.material_override.set_shader_parameter("opacity", 1.0 - pow(1.0 - age.x / age.y, 4.0))
            _active_marks[mark] = age
    _events(body)
    if not _line:
        return
    var attached: bool = body.web_zip.strand_active()
    if attached and _extension == 0.0 and body.web_zip.state == &"FallZipJump":
        body._cue("zip")
    _extension = move_toward(_extension, 1.0 if attached else 0.0, 15.0 * dt)
    var tip := _rig.to_local(body.anchor)
    for i in _chains.size():
        var root := _rig.to_local(_pose("l_clavicle" if i == 0 else "r_clavicle").origin)
        _chains[i].Reach(tip, root, _extension)
