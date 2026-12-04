extends SceneTree

func frames(n: int) -> void:
	for i in n:
		await process_frame

func pad_button(b: JoyButton, pressed: bool) -> void:
	var e := InputEventJoypadButton.new()
	e.device = 0
	e.button_index = b
	e.pressed = pressed
	Input.parse_input_event(e)

func pad_axis(a: JoyAxis, v: float) -> void:
	var e := InputEventJoypadMotion.new()
	e.device = 0
	e.axis = a
	e.axis_value = v
	Input.parse_input_event(e)

func _initialize() -> void:
	var main: Node = load("res://scenes/main/Main.tscn").instantiate()
	root.add_child(main)
	await frames(30)
	var player: CharacterBody3D = main.get_node("World/Player")
	var rig: Node3D = main.get_node("World/CameraRig")
	var arm: SpringArm3D = rig.get_node("Yaw/Pitch/SpringArm3D")
	var tracker = root.get_node("InputDeviceTracker")
	var ok := true

	# Gamepad stick forward, tap L3 => toggled sprint, no button held
	pad_axis(JOY_AXIS_LEFT_Y, -1.0)
	await frames(5)
	pad_button(JOY_BUTTON_LEFT_STICK, true); await frames(2); pad_button(JOY_BUTTON_LEFT_STICK, false)
	await frames(150)
	var spd: float = player.get("HorizontalSpeed")
	print("device=%s gait=%s speed=%.2f" % [tracker.get("ActiveDevice"), player.get("CurrentGait"), spd])
	ok = ok and spd > 7.0
	# Release stick => sprint cancels; push again => run, not sprint
	pad_axis(JOY_AXIS_LEFT_Y, 0.0); await frames(40)
	pad_axis(JOY_AXIS_LEFT_Y, -1.0); await frames(120)
	spd = player.get("HorizontalSpeed")
	print("after re-push speed=%.2f (expect run 4.6)" % spd)
	ok = ok and spd < 4.8 and spd > 4.4
	pad_axis(JOY_AXIS_LEFT_Y, 0.0)

	# Right stick turns camera
	var yaw0: float = rig.get_node("Yaw").rotation.y
	pad_axis(JOY_AXIS_RIGHT_X, 1.0); await frames(30); pad_axis(JOY_AXIS_RIGHT_X, 0.0)
	var yaw1: float = rig.get_node("Yaw").rotation.y
	print("camera yaw change=%.2f rad" % (yaw1 - yaw0))
	ok = ok and abs(yaw1 - yaw0) > 0.3

	# Camera collision: player in corridor facing -Z with camera behind against the tunnel roof/walls
	player.global_position = Vector3(0, 0.05, 30)
	rig.set("_yaw", PI)  # look toward +Z... camera sits on -Z side; use wall test instead
	rig.set("_yaw", PI / 2)  # camera to the side -> into the corridor wall
	await frames(60)
	var cam_dist: float = arm.get_hit_length()
	print("spring arm hit length in corridor=%.2f (open=3.2)" % cam_dist)
	ok = ok and cam_dist < 2.0

	print("RESULT: ", "PASS" if ok else "FAIL")
	quit(0 if ok else 1)
