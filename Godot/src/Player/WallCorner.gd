extends RefCounted

const UP := Vector3.UP
const BEVEL := 0.3826834
const REACH_SCALE := 4.25
const PROBE := 0.08
var first: Vector3
var second: Vector3
var _outside: bool
var _angle: float
var _edge: Vector3
var _start: Vector3
var _finish: Vector3
var _exit_dir: Vector3
var _clearance: float
var _frame: Basis
var _origin: Vector3
var _correction: Vector3
var _rotation_error: float
var _camera_turn := 0.0

static func _supported(body, point: Vector3, normal: Vector3) -> bool:
    var hit: Dictionary = body._ray(point + normal * PROBE, point - normal * PROBE)
    return not hit.is_empty() and hit.normal.dot(normal) >= 0.92

static func check(body, move: Vector2, contact: Dictionary, dt: float) -> void:
    if is_zero_approx(move.x):
        return
    var normal: Vector3 = contact.normal.slide(UP).normalized()
    var along := UP.cross(normal) * signf(move.x)
    var surface: Vector3 = contact.position
    var reach: float = body.wall_plant * REACH_SCALE
    var side := along * reach
    var gap := normal * PROBE
    var inside: Dictionary = body._ray(surface + gap, surface + gap + side)
    if _try_face(body, move, surface, normal, along, inside, false, dt):
        return
    if not _supported(body, surface + side, normal):
        var outside: Dictionary = body._ray(surface + side - gap, surface - gap)
        if _try_face(body, move, surface, normal, along, outside, true, dt):
            return
    var stride: float = maxf(0.0, body.velocity.dot(along)) * dt
    if not _supported(body, surface + along * (stride + 0.04), normal):
        body.velocity = body.velocity.slide(along)
        if absf(move.y) < 0.05:
            body.wall_state = &"Crawl_Crouch"

static func _try_face(body, move: Vector2, surface: Vector3, normal: Vector3,
        along: Vector3, face: Dictionary, outside: bool, dt: float) -> bool:
    if face.is_empty() or absf(move.x) < 0.19 or absf(face.normal.y) > 0.2:
        return false
    var next: Vector3 = face.normal.slide(UP).normalized()
    var dot := normal.dot(next)
    var approach := along.dot(next)
    if dot >= 0.92 or dot <= -0.65 or (approach if outside else -approach) <= 0.35:
        return false
    var lead: float = (face.position - surface).dot(next) / approach
    if lead < -0.01 or lead > body.wall_plant * REACH_SCALE:
        return false
    var edge := surface + along * lead
    var onward := UP.cross(next) * signf(move.x)
    if not _supported(body, edge - along * 0.12, normal) or not _supported(body, edge + onward * 0.12, next):
        return false
    return new()._begin(body, move, normal, next, edge, lead, outside, dt)

func _begin(body, move: Vector2, normal: Vector3, next: Vector3, edge: Vector3,
        lead: float, outside: bool, dt: float) -> bool:
    first = normal
    second = next
    _outside = outside
    _angle = first.signed_angle_to(second, UP)
    var along := UP.cross(first) * signf(move.x)
    var onward := UP.cross(second) * signf(move.x)
    var wish := (UP.cross(first) * move.x - UP * move.y).normalized()
    var state := "Crawl_Ext_Trans" if outside else "Crawl_Int_Trans"
    var bevel := first.dot(second) >= BEVEL
    if bevel:
        state += "_135"
    var oblique := wish.cross(first).dot(second) * (1.0 if outside else -1.0)
    var diagonal := absf(oblique) >= 0.5 - 0.00001
    if diagonal:
        state += "_R" if oblique > 0.0 else "_L"
    var duration: float = body.motion.duration(state)
    if duration <= 0.0:
        return false
    var rise := UP * signf(-move.y) if diagonal else Vector3.ZERO
    _frame = Basis.looking_at((along + rise).normalized(), first)
    _exit_dir = (onward + rise).normalized()
    var plant: float = body.wall_plant
    var travel: Vector3 = _frame * (body.rig.transform * body.motion.end_root(state))
    var displacement := travel + (first - second) * plant
    var entry := displacement.dot(second) / along.dot(second)
    _clearance = body.get_node("Collider").shape.radius + 0.025
    var minimum := 0.22 if outside else _clearance * tan(absf(_angle) * 0.5) + 0.08
    if lead > maxf(entry, minimum) + maxf(0.015, body.velocity.dot(along) * dt * 0.5):
        return false
    if not _supported(body, edge - along * (lead * 0.5), first):
        return false
    var departure := maxf(minimum, (displacement - along * entry).dot(onward))
    _start = body.global_position
    _edge = edge
    _edge.y = _start.y
    var height := travel.y if diagonal else 0.0
    for scale in [1.0, 0.7, 0.45, 0.25]:
        var surface := _edge + onward * maxf(minimum, departure * float(scale)) + UP * height
        if not _supported(body, surface + UP * 0.65, second) \
                or not _supported(body, _edge.lerp(surface, 0.5) + UP * 0.65, second):
            continue
        _finish = surface + second * _clearance
        if body._fits(_finish) and _clear_route(body):
            _origin = _edge - along * lead + first * plant + body.root_offset
            _correction = surface + second * plant + body.root_offset - (_origin + travel)
            var authored := (PI / 4.0 if bevel else PI / 2.0) * signf(_angle)
            _rotation_error = _angle - authored
            body.vault = {"turn": self, "state": StringName(state), "duration": duration, "time": 0.0}
            body.action = StringName(state)
            body.action_time = duration
            body.run_time = 0.0
            body.stalled = 0.0
            body.velocity = Vector3.ZERO
            body.visual.global_transform = Transform3D(_frame, _origin)
            body.motion.snap(state)
            return true
    return false

func _position(t: float) -> Vector3:
    var point: Vector3
    if not _outside:
        var join := _edge + (first + second) * (_clearance / (1.0 + first.dot(second)))
        point = _start.lerp(join, t * 2.0) if t < 0.5 else join.lerp(_finish, t * 2.0 - 1.0)
    elif t < 0.35:
        point = _start.lerp(_edge + first * _clearance, t / 0.35)
    elif t < 0.65:
        point = _edge + first.rotated(UP, _angle * (t - 0.35) / 0.3) * _clearance
    else:
        point = (_edge + second * _clearance).lerp(_finish, (t - 0.65) / 0.35)
    point.y = lerpf(_start.y, _finish.y, t)
    return point

func _clear_route(body) -> bool:
    var pose: Transform3D = body.global_transform
    for i in range(1, 21):
        var target := _position(i / 20.0)
        if body.test_move(pose, target - pose.origin):
            return false
        pose.origin = target
    return true

func step(body, dt: float) -> void:
    var vault: Dictionary = body.vault
    vault.time += dt
    var t: float = minf(1.0, vault.time / vault.duration)
    var target := _position(t)
    body.move_and_collide(target - body.global_position)
    if body.global_position.distance_squared_to(target) > 0.01:
        body.vault = {}
        body.action_time = 0.0
        body.visual.position = body.root_offset
        return
    var weight := smoothstep(0.1, 0.9, t)
    var turn := _angle * weight
    body.yaw += turn - _camera_turn
    _camera_turn = turn
    body.wall = first if t < 0.5 else second
    body.facing = -_frame.z.rotated(UP, turn)
    body.action_time = vault.duration - vault.time
    body.motion.step(vault.state, dt)
    var pose := _frame.rotated(UP, _rotation_error * weight)
    var pelvis: Vector3 = body.rig.get_bone_global_pose(body.rig.find_bone("pelvis")).origin
    var origin := _origin + _correction * weight + _frame * pelvis - pose * pelvis
    body.visual.global_transform = Transform3D(pose, origin)
    if t < 1.0:
        return
    body.vault = {}
    body.action_time = 0.0
    body.facing = _exit_dir
    body.wall_state = &"Crawl_Crouch" if body._movement().is_zero_approx() else &"Crawl_R"
    body.visual.basis = Basis.looking_at(_exit_dir, second)
    body.visual.position = body.root_offset + second * (body.wall_plant - _clearance)
    body.motion.snap(body.wall_state)
