extends Camera3D

@export_range(1.0, 500.0) var speed := 55.0

# Runtime only. Keep the free camera and the collision body independent
# so switching back to fly mode never leaves a collider behind.
const EYE_HEIGHT := 1.64
var _walker: CharacterBody3D
var _jump_requested := false

func _toggle_walk() -> void:
    if _walker:
        _walker.queue_free()
        _walker = null
        _jump_requested = false
        return
    if not get_parent().Loaded or not get_parent().BuildCollision:
        return
    _walker = CharacterBody3D.new()
    _walker.name = "Walker"
    _walker.floor_snap_length = 0.25
    var collider := CollisionShape3D.new()
    var capsule := CapsuleShape3D.new()
    capsule.radius = 0.34
    capsule.height = 1.8
    collider.shape = capsule
    collider.position.y = capsule.height * 0.5
    _walker.add_child(collider)
    _walker.position = position - Vector3.UP * EYE_HEIGHT
    get_parent().add_child(_walker)

func _unhandled_input(event: InputEvent) -> void:
    if event is InputEventKey and event.pressed and not event.echo:
        if event.physical_keycode == KEY_F:
            _toggle_walk()
        elif event.physical_keycode == KEY_SPACE and _walker:
            _jump_requested = true
    elif event is InputEventMouseButton:
        if event.button_index == MOUSE_BUTTON_RIGHT:
            Input.mouse_mode = Input.MOUSE_MODE_CAPTURED if event.pressed else Input.MOUSE_MODE_VISIBLE
        elif event.pressed and event.button_index == MOUSE_BUTTON_WHEEL_UP:
            speed = minf(500.0, speed * 1.25)
        elif event.pressed and event.button_index == MOUSE_BUTTON_WHEEL_DOWN:
            speed = maxf(1.0, speed / 1.25)
    elif event is InputEventMouseMotion and Input.mouse_mode == Input.MOUSE_MODE_CAPTURED:
        rotation.y -= event.relative.x * 0.003
        rotation.x = clampf(rotation.x - event.relative.y * 0.003, -1.56, 1.56)
    elif event.is_action_pressed("ui_cancel"):
        Input.mouse_mode = Input.MOUSE_MODE_VISIBLE

func _movement() -> Vector3:
    var x := int(Input.is_physical_key_pressed(KEY_D)) - int(Input.is_physical_key_pressed(KEY_A))
    var y := int(Input.is_physical_key_pressed(KEY_E)) - int(Input.is_physical_key_pressed(KEY_Q))
    var z := int(Input.is_physical_key_pressed(KEY_S)) - int(Input.is_physical_key_pressed(KEY_W))
    return Vector3(x, y, z)

func _process(delta: float) -> void:
    if _walker:
        return
    var motion := _movement()
    motion = basis.x * motion.x + Vector3.UP * motion.y + basis.z * motion.z
    var boost := 4.0 if Input.is_key_pressed(KEY_SHIFT) else 1.0
    position += motion.normalized() * delta * speed * boost


func _physics_process(delta: float) -> void:
    if not _walker:
        return
    if not get_parent().Loaded or not get_parent().BuildCollision:
        _toggle_walk()
        return
    var motion := _movement()
    motion.y = 0.0
    motion = motion.normalized().rotated(Vector3.UP, rotation.y)
    var pace := 8.0 if Input.is_key_pressed(KEY_SHIFT) else 4.0
    var velocity := _walker.velocity
    velocity.x = motion.x * pace
    velocity.z = motion.z * pace
    # USM 4DFCC0 uses 9.8, a down vector and a per-body multiplier of 1
    # by default. Use the matching Godot world gravity for the walker.
    velocity += _walker.get_gravity() * delta
    if _walker.is_on_floor() and _jump_requested:
        velocity.y = 5.0
    _jump_requested = false
    _walker.velocity = velocity
    _walker.move_and_slide()
    position = _walker.position + Vector3.UP * EYE_HEIGHT
    if position.y <= get_parent().WaterLevel + 0.25:
        # No invisible floor across the river. Return to flight at the surface.
        position.y = get_parent().WaterLevel + EYE_HEIGHT
        _toggle_walk()
