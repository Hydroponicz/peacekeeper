extends SceneTree
## Combat: equip, hit targets (body + head), ammo, carbine fire rate, reload, props,
## aim movement, aim-assist snap, console blocks firing.

var main: Node
var player: CharacterBody3D
var rig: Node3D
var cam: Camera3D
var console: Node
var ok := true


## Real input event (the player controller reads events, like a physical button press).
func act(action: String, pressed: bool) -> void:
	var e := InputEventAction.new()
	e.action = action
	e.pressed = pressed
	e.strength = 1.0 if pressed else 0.0
	Input.parse_input_event(e)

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

func tp(name: String) -> void:
	await cmd("tp " + name)
	await frames(10)

## Point the camera so the screen centre is on `world_point` (iterative: the shoulder offset shifts the ray).
func aim_at(world_point: Vector3) -> void:
	for i in 4:
		var from := cam.global_position
		var d := (world_point - from).normalized()
		var cur := -cam.global_basis.z
		var dyaw := atan2(-d.x, -d.z) - atan2(-cur.x, -cur.z)
		var dpitch := asin(d.y) - asin(cur.y)
		rig.set("_yaw", wrapf(float(rig.get("_yaw")) + dyaw, -PI, PI))
		rig.set("_pitch", float(rig.get("_pitch")) + dpitch)
		await frames(8)

func aim_error_deg(world_point: Vector3) -> float:
	return rad_to_deg((-cam.global_basis.z).angle_to(world_point - cam.global_position))

func fire_once() -> void:
	act("fire", true)
	await frames(2)
	act("fire", false)
	await frames(6)

func mag_from_status() -> int:
	var t := await cmd("weapon.status")
	var r := RegEx.new()
	r.compile(": (\\d+)/")
	var m := r.search(t)
	return int(m.get_string(1)) if m else -1

func _initialize() -> void:
	create_timer(90.0, true, false, true).timeout.connect(func(): print("RESULT: TIMEOUT"); quit(2))
	main = load("res://scenes/main/Main.tscn").instantiate()
	root.add_child(main)
	await secs(0.5)
	player = main.get_node("World/Player")
	rig = main.get_node("World/CameraRig")
	cam = rig.get("Camera")
	console = root.get_node("DevConsole")
	await cmd("aim_assist.enabled off")
	await cmd("weapon.debug_rays on")

	print("[equip]")
	var st := await cmd("weapon.status")
	check(st.contains("Service Pistol: 17/17"), "starts with pistol drawn, full mag (%s)" % st.strip_edges())

	print("[hit popper body, 15 m, aimed]")
	await tp("range")
	var popper: Node3D = main.get_node("World/TestMap/Range/Popper_15m")
	var torso: Vector3 = popper.get_node("Pivot/AimPoint").global_position
	act("aim", true)
	await frames(30)
	await aim_at(torso)
	print("  aim error %.2f deg" % aim_error_deg(torso))
	await fire_once()
	check(popper.get("_down") == true, "popper dropped after one aimed shot")
	check(await mag_from_status() == 16, "magazine 16 after one shot")
	var stats := await cmd("range.stats")
	check(stats.contains("Hits 1"), "range counted the hit")

	print("[headshot, 25 m paper]")
	var paper: Node3D = main.get_node("World/TestMap/Range/Paper_25m")
	var head: Vector3 = paper.get_node("Pivot/Board/Head").global_position
	await cmd("pistol.aim_spread 0")  # this checks hit zones, not accuracy
	await aim_at(head)
	await secs(0.4)
	await fire_once()
	await cmd("pistol.reset")
	stats = await cmd("range.stats")
	check(stats.contains("Headshots 1"), "headshot registered (%s)" % stats.strip_edges())
	act("aim", false)

	print("[aim movement]")
	act("aim", true)
	Input.action_press("move_right", 1.0)
	var top := 0.0
	for i in 60:
		await physics_frame
		top = max(top, player.get("HorizontalSpeed"))
	Input.action_release("move_right")
	check(top < 2.5, "aiming caps speed (%.2f m/s)" % top)
	var cam_yaw := atan2(-(-cam.global_basis.z).x, -(-cam.global_basis.z).z)
	var diff: float = abs(wrapf(player.rotation.y - cam_yaw, -PI, PI))
	check(diff < deg_to_rad(12), "body faces aim direction while strafing (%.1f deg off)" % rad_to_deg(diff))
	act("aim", false)
	await frames(20)

	print("[carbine rate of fire + reload]")
	await cmd("weapon.select carbine")
	await secs(0.8)
	st = await cmd("weapon.status")
	check(st.contains("Patrol Carbine: 30/30"), "switched to carbine (%s)" % st.strip_edges())
	await aim_at(main.get_node("World/TestMap/Range_Backstop").global_position)
	act("fire", true)
	await secs(1.0)
	act("fire", false)
	await frames(3)
	var mag := await mag_from_status()
	var shots := 30 - mag
	check(shots >= 11 and shots <= 14, "~12.5 shots in 1 s at 750 RPM (got %d)" % shots)
	act("reload", true)
	await frames(2)
	act("reload", false)
	await secs(1.0)
	st = await cmd("weapon.status")
	check(st.contains("Reloading"), "reloading in progress")
	await secs(1.5)
	check(await mag_from_status() == 30, "magazine full after reload")

	print("[props]")
	await cmd("weapon.select pistol")
	await secs(0.6)
	await tp("props")
	await cmd("pistol.aim_spread 0")  # precision check, not accuracy
	var can: RigidBody3D = main.get_node("World/TestMap/Props/Can2")
	var can_pos := can.global_position
	act("aim", true)
	await frames(25)
	await aim_at(can_pos)
	await secs(0.5)
	await fire_once()
	var launch := can.linear_velocity.length()
	check(launch > 2.0 and launch < 7.5, "can launch speed capped (%.1f m/s)" % launch)
	await secs(0.5)
	check(can.global_position.distance_to(can_pos) > 0.3 and can.global_position.distance_to(can_pos) < 8.0, "can knocked away (moved %.2f m)" % can.global_position.distance_to(can_pos))
	var bottle: RigidBody3D = main.get_node("World/TestMap/Props/Bottle3")
	await aim_at(bottle.global_position)
	await secs(0.5)
	await fire_once()
	check(not bottle.visible, "bottle shattered")
	await cmd("pistol.reset")
	await cmd("props.reset")
	await frames(5)
	check(bottle.visible and can.global_position.distance_to(can_pos) < 0.05, "props.reset restores them")
	act("aim", false)
	await frames(20)

	print("[aim assist snap (gamepad)]")
	await cmd("aim_assist.enabled on")
	await tp("range")
	var p25: Node3D = main.get_node("World/TestMap/Range/Popper_25m").get_node("Pivot/AimPoint")
	await aim_at(p25.global_position)
	rig.set("_yaw", float(rig.get("_yaw")) + deg_to_rad(3.0))  # 3 degrees off
	await frames(10)
	var before := aim_error_deg(p25.global_position)
	var e := InputEventJoypadMotion.new()
	e.device = 0; e.axis = JOY_AXIS_TRIGGER_LEFT; e.axis_value = 1.0
	Input.parse_input_event(e)
	await secs(0.5)
	var after := aim_error_deg(p25.global_position)
	check(after < before * 0.5, "snap pulled crosshair toward target (%.2f -> %.2f deg)" % [before, after])
	e = InputEventJoypadMotion.new(); e.device = 0; e.axis = JOY_AXIS_TRIGGER_LEFT; e.axis_value = 0.0
	Input.parse_input_event(e)
	await frames(10)

	print("[console blocks firing]")
	var m0 := await mag_from_status()
	console.call("SetOpen", true)
	act("fire", true)
	await frames(10)
	act("fire", false)
	console.call("SetOpen", false)
	check(await mag_from_status() == m0, "no shot fired while console open")

	print("RESULT: ", "PASS" if ok else "FAIL")
	quit(0 if ok else 1)
