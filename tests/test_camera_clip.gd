extends SceneTree
## Sweeps the camera around the character at tight spots and counts frames where the
## camera is inside geometry or a wall blocks the view of the character's head.


## Real input event (the player controller reads events, like a physical button press).
func act(action: String, pressed: bool) -> void:
	var e := InputEventAction.new()
	e.action = action
	e.pressed = pressed
	e.strength = 1.0 if pressed else 0.0
	Input.parse_input_event(e)

func secs(t: float) -> void:
	await create_timer(t, true, false, true).timeout

func pad_axis(a: JoyAxis, v: float) -> void:
	var e := InputEventJoypadMotion.new()
	e.device = 0
	e.axis = a
	e.axis_value = v
	Input.parse_input_event(e)

func sweep(spot: String, pos: Vector3, player: CharacterBody3D, cam: Camera3D, space: PhysicsDirectSpaceState3D, probe: SphereShape3D, aimed: bool) -> int:
	player.global_position = pos
	player.velocity = Vector3.ZERO
	await secs(0.3)
	var inside := 0
	var blocked := 0
	var frames_n := 0
	for pitch_dir in [-1.0, 0.0, 1.0]:
		pad_axis(JOY_AXIS_RIGHT_Y, pitch_dir * 0.8)
		pad_axis(JOY_AXIS_RIGHT_X, 1.0)
		var t0 := Time.get_ticks_msec()
		while Time.get_ticks_msec() - t0 < 1800:
			await process_frame
			frames_n += 1
			var q := PhysicsShapeQueryParameters3D.new()
			q.shape = probe
			q.transform = Transform3D(Basis.IDENTITY, cam.global_position)
			q.collision_mask = 1
			if space.intersect_shape(q, 1).size() > 0:
				inside += 1
			var head := player.global_position + Vector3.UP * 1.6
			var rq := PhysicsRayQueryParameters3D.create(cam.global_position, head, 1)
			if space.intersect_ray(rq).size() > 0:
				blocked += 1
		pad_axis(JOY_AXIS_RIGHT_X, 0.0)
		pad_axis(JOY_AXIS_RIGHT_Y, 0.0)
	print("%-6s %-20s frames=%4d  camera_inside_geometry=%3d  view_blocked=%3d" % ["AIMED" if aimed else "", spot, frames_n, inside, blocked])
	return inside + blocked

func _initialize() -> void:
	create_timer(120.0, true, false, true).timeout.connect(func(): print("RESULT: TIMEOUT"); quit(2))
	var main: Node = load("res://scenes/main/Main.tscn").instantiate()
	root.add_child(main)
	await secs(0.5)
	var player: CharacterBody3D = main.get_node("World/Player")
	var rig: Node3D = main.get_node("World/CameraRig")
	var cam: Camera3D = rig.get("Camera")
	var space := player.get_world_3d().direct_space_state
	var probe := SphereShape3D.new()
	probe.radius = 0.08  # roughly the near-plane footprint
	var spots := {
		"corridor_left_wall": Vector3(-1.1, 0.05, 20), "corridor_right_wall": Vector3(1.1, 0.05, 20),
		"tunnel": Vector3(0, 0.05, 31), "tunnel_wall": Vector3(1.1, 0.05, 31),
		"pillars": Vector3(21.5, 0.05, 15.5), "building_corner": Vector3(-24.6, 0.05, 16.6),
		"beside_ramp_top": Vector3(37.6, 0.05, -14.0),
	}
	var total_bad := 0
	for aimed in [false, true]:
		if aimed:
			act("aim", true)
		for spot in spots:
			total_bad += await sweep(spot, spots[spot], player, cam, space, probe, aimed)
	act("aim", false)
	print("RESULT: ", "PASS" if total_bad == 0 else "FAIL (%d bad frames)" % total_bad)
	quit(0 if total_bad == 0 else 1)
