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

func tap(b: JoyButton) -> void:
	pad_button(b, true); await frames(2); pad_button(b, false); await frames(2)

func pad_axis(a: JoyAxis, v: float) -> void:
	var e := InputEventJoypadMotion.new()
	e.device = 0
	e.axis = a
	e.axis_value = v
	Input.parse_input_event(e)

func secs(t: float) -> void:
	await create_timer(t, true, false, true).timeout

func _initialize() -> void:
	create_timer(50.0, true, false, true).timeout.connect(func(): print("RESULT: TIMEOUT"); quit(2))
	var main: Node = load("res://scenes/main/Main.tscn").instantiate()
	root.add_child(main)
	await frames(30)
	var console = root.get_node("DevConsole")
	var overlay = main.get_node("DebugOverlay")
	var player: CharacterBody3D = main.get_node("World/Player")
	var ok := true

	# Tap Create -> overlay toggles, console stays closed
	var ov0: bool = overlay.visible
	await tap(JOY_BUTTON_BACK)
	await frames(3)
	print("tap: overlay %s->%s console_open=%s" % [ov0, overlay.visible, console.get("_open")])
	ok = ok and overlay.visible != ov0 and not console.get("_open")

	# Hold Create -> console opens
	pad_button(JOY_BUTTON_BACK, true); await secs(0.6); pad_button(JOY_BUTTON_BACK, false); await frames(3)
	print("hold: console_open=%s overlay=%s" % [console.get("_open"), overlay.visible])
	ok = ok and console.get("_open") and overlay.visible != ov0

	# Gameplay blocked: push stick, player should not move
	var p0 := player.global_position
	pad_axis(JOY_AXIS_LEFT_Y, -1.0); await secs(0.6); pad_axis(JOY_AXIS_LEFT_Y, 0.0); await frames(5)
	print("blocked move dist=%.3f" % player.global_position.distance_to(p0))
	ok = ok and player.global_position.distance_to(p0) < 0.01

	# R1 to categories until "Player", then find player.walk_speed and nudge right
	var guard := 0
	var seen := []
	while console.get("CurrentCategory") != "Player" and guard < 20:
		seen.append(console.get("CurrentCategory"))
		await tap(JOY_BUTTON_RIGHT_SHOULDER); guard += 1
	await frames(3)
	print("categories passed: ", seen, " now: ", console.get("CurrentCategory"))
	ok = ok and console.get("CurrentCategory") == "Player"
	# Use the typed path for precise checks (C# objects aren't introspectable from GDScript)
	var motor_settings = player.get("Settings")
	var w0: float = motor_settings.get("WalkSpeed")
	console.call("SetOpen", true)
	# navigate down a few rows and nudge right; check that SOME setting changed
	var before := {}
	for prop in ["WalkSpeed","RunSpeed","SprintSpeed","WalkStickThreshold","SprintCancelThreshold","Acceleration","SprintAcceleration","Deceleration","AirControl","TurnSpeed","SprintTurnSpeed","GravityScale","MaxSlopeDegrees","FloorSnapLength","MaxStepHeight"]:
		before[prop] = motor_settings.get(prop)
	for i in 3:
		await tap(JOY_BUTTON_DPAD_DOWN)
	print("selected: ", console.get("SelectedEntryName"))
	await tap(JOY_BUTTON_DPAD_RIGHT)
	var changed := []
	for prop in before:
		if not is_equal_approx(before[prop], motor_settings.get(prop)): changed.append("%s %s->%s" % [prop, before[prop], motor_settings.get(prop)])
	print("d-pad right changed: ", changed)
	ok = ok and changed.size() == 1

	# Typed commands
	var dc = console
	dc.call("Submit", "player.walk_speed 2.5")
	dc.call("Submit", "tp stairs_top")
	dc.call("Submit", "time.scale 0.5")
	dc.call("Submit", "nonsense_cmd")
	await frames(5)
	print("walk=%.2f pos=%s timescale=%.2f" % [motor_settings.get("WalkSpeed"), player.global_position, Engine.time_scale])
	ok = ok and is_equal_approx(motor_settings.get("WalkSpeed"), 2.5) and player.global_position.distance_to(Vector3(-19, 2.1, -27)) < 0.2 and is_equal_approx(Engine.time_scale, 0.5)
	dc.call("Submit", "player.reset")
	dc.call("Submit", "time.reset")
	await frames(3)
	print("after reset walk=%.2f" % motor_settings.get("WalkSpeed"))
	ok = ok and is_equal_approx(motor_settings.get("WalkSpeed"), 1.7)

	# Engine errors are mirrored into the console
	push_error("test error from script")
	await frames(3)
	var out: RichTextLabel = console.get("_output")
	var txt := out.get_parsed_text()
	print("--- console output tail ---\n", txt.substr(max(0, txt.length() - 600)))
	ok = ok and txt.contains("test error from script") and txt.contains("Unknown command 'nonsense_cmd'")

	# Circle closes, gameplay unblocked
	await tap(JOY_BUTTON_B)
	await frames(3)
	print("after circle: open=%s" % console.get("_open"))
	ok = ok and not console.get("_open")
	p0 = player.global_position
	pad_axis(JOY_AXIS_LEFT_Y, -1.0); await secs(0.6); pad_axis(JOY_AXIS_LEFT_Y, 0.0)
	print("unblocked move dist=%.2f" % player.global_position.distance_to(p0))
	ok = ok and player.global_position.distance_to(p0) > 0.5

	print("RESULT: ", "PASS" if ok else "FAIL")
	quit(0 if ok else 1)
