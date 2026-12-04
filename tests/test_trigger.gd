extends SceneTree
## Analog trigger firing: a single squeeze must fire exactly one semi-auto shot even with a noisy,
## slow or hovering trigger, and quick follow-up pulls must never be dropped.
## Drives the real R2 axis (InputEventJoypadMotion) like a DualSense reporting at ~250 Hz.

var main: Node
var console: Node
var ok := true
var rng := RandomNumberGenerator.new()
const AXIS_R2 := 5
const AXIS_L2 := 4

func frames(n: int) -> void:
	for i in n: await physics_frame

func secs(t: float) -> void:
	await create_timer(t, true, false, true).timeout

func check(cond: bool, what: String) -> void:
	print(("  ok   " if cond else "  FAIL ") + what)
	ok = ok and cond

func cmd(line: String) -> String:
	var out: RichTextLabel = console.get("_output")
	var before := out.get_parsed_text().length()
	console.call("Submit", line)
	await process_frame
	await process_frame
	return out.get_parsed_text().substr(before)

func mag() -> int:
	var t := await cmd("weapon.status")
	var r := RegEx.new()
	r.compile(": (\\d+)/")
	var m := r.search(t)
	return int(m.get_string(1)) if m else -1

func send_axis(axis: int, value: float) -> void:
	var e := InputEventJoypadMotion.new()
	e.device = 0
	e.axis = axis
	e.axis_value = clampf(value, 0.0, 1.0)
	Input.parse_input_event(e)

func press_button(button: int) -> void:
	var e := InputEventJoypadButton.new()
	e.device = 0
	e.button_index = button
	e.pressed = true
	Input.parse_input_event(e)
	await frames(4)
	var r := InputEventJoypadButton.new()
	r.device = 0
	r.button_index = button
	r.pressed = false
	Input.parse_input_event(r)
	await frames(2)

## Plays a trigger curve: `curve(t)` returns the trigger value at time t (s); events every 4 ms plus noise.
func play(axis: int, duration: float, curve: Callable, noise: float) -> void:
	var start := Time.get_ticks_usec()
	var next := 0.0
	while true:
		var t := (Time.get_ticks_usec() - start) / 1e6
		if t >= duration:
			break
		if t >= next:
			send_axis(axis, curve.call(t) + rng.randf_range(-noise, noise))
			next += 0.004
		await process_frame
	send_axis(axis, curve.call(duration))
	await frames(2)

func shots_during(f: Callable) -> int:
	await cmd("weapon.refill")
	await frames(10)
	var before := await mag()
	await f.call()
	await secs(0.35) # let any buffered/late shot happen
	return before - await mag()

func _initialize() -> void:
	rng.seed = 1234
	var watchdog := create_timer(120.0, true, false, true)
	watchdog.timeout.connect(func(): print("RESULT: FAIL (timeout)"); quit(1))
	main = load("res://scenes/main/Main.tscn").instantiate()
	root.add_child(main)
	await secs(1.0)
	console = root.get_node("DevConsole")
	await cmd("tp range")
	await cmd("weapon.select pistol")
	await secs(1.0)

	print("Pistol (semi-auto) on analog R2:")
	var n := await shots_during(func():
		await play(AXIS_R2, 0.35, func(t): return t / 0.35, 0.06)      # slow noisy squeeze
		await play(AXIS_R2, 0.4, func(t): return 1.0, 0.03)            # hold
		await play(AXIS_R2, 0.35, func(t): return 1.0 - t / 0.35, 0.06) # slow noisy release
	)
	check(n == 1, "slow noisy squeeze + hold + release = 1 shot (got %d)" % n)

	n = await shots_during(func():
		await play(AXIS_R2, 0.15, func(t): return 0.6, 0.0)
		await play(AXIS_R2, 0.8, func(t): return 0.32, 0.07) # resting a finger near the fire point
		await play(AXIS_R2, 0.1, func(t): return 0.0, 0.0)
	)
	check(n == 1, "pull then rest finger near the fire point = 1 shot (got %d)" % n)

	n = await shots_during(func():
		for i in 6:
			await play(AXIS_R2, 0.06, func(t): return 1.0, 0.0)
			await play(AXIS_R2, 0.09, func(t): return 0.0, 0.0)
	)
	check(n == 6, "6 quick full pulls (150 ms apart) = 6 shots (got %d)" % n)

	n = await shots_during(func():
		for i in 6:
			await play(AXIS_R2, 0.05, func(t): return 1.0, 0.0)
			await play(AXIS_R2, 0.07, func(t): return 0.0, 0.0)
	)
	check(n == 6, "6 pulls faster than the fire rate (120 ms apart) = 6 shots, none dropped (got %d)" % n)

	n = await shots_during(func():
		await play(AXIS_R2, 0.03, func(t): return 0.7, 0.0)
		await play(AXIS_R2, 0.05, func(t): return 0.0, 0.0)
	)
	check(n == 1, "very short light tap = 1 shot (got %d)" % n)

	print("Aim (L2) hovering near its threshold must not flicker:")
	var rig: Node = main.get_node("World/CameraRig")
	var flips := 0
	var last := false
	var start := Time.get_ticks_usec()
	var next := 0.0
	while (Time.get_ticks_usec() - start) / 1e6 < 0.8:
		var t := (Time.get_ticks_usec() - start) / 1e6
		if t >= next:
			send_axis(AXIS_L2, (0.8 if t < 0.1 else 0.27) + rng.randf_range(-0.07, 0.07))
			next += 0.004
		await process_frame
		var aiming: bool = rig.get("TargetIsAiming")
		if aiming != last:
			flips += 1
			last = aiming
	send_axis(AXIS_L2, 0.0)
	await frames(4)
	check(flips == 1, "aim engaged once and held while resting near the threshold (state changes %d)" % flips)

	print("D-pad weapon buttons (one press = one action):")
	await press_button(JOY_BUTTON_DPAD_RIGHT)
	await secs(1.0)
	var st := await cmd("weapon.status")
	check(st.contains("Carbine") and st.contains("Ready"), "D-pad right once: pistol -> carbine (%s)" % st.strip_edges())
	await press_button(JOY_BUTTON_DPAD_DOWN)
	await secs(1.0)
	st = await cmd("weapon.status")
	check(st.contains("Holstered"), "D-pad down once: holstered (%s)" % st.strip_edges())
	await press_button(JOY_BUTTON_DPAD_DOWN)
	await secs(1.0)
	st = await cmd("weapon.status")
	check(st.contains("Carbine") and st.contains("Ready"), "D-pad down again: carbine drawn (%s)" % st.strip_edges())

	print("RESULT: " + ("PASS" if ok else "FAIL"))
	quit(0 if ok else 1)
