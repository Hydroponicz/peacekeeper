extends SceneTree
## Hybrid cover: snap in with the cover button, crouch behind low cover, slide along and stop at the
## edge, lean out around the edge when aiming (and hit a target), pop up over low cover, no shooting
## into high cover, camera shoulder follows the facing side, leave by pushing away or pressing again.

var main: Node
var player: CharacterBody3D
var cover: Node
var rig: Node3D
var cam: Camera3D
var console: Node
var ok := true

const PHASE_NONE := 0
const PHASE_IN := 2
const HEIGHT_LOW := 0
const HEIGHT_HIGH := 1
const MODE_NONE := 0
const MODE_POP := 1
const MODE_LEAN := 2

func frames(n: int) -> void:
	for i in n: await physics_frame

func secs(t: float) -> void:
	await create_timer(t, true, false, true).timeout

func check(cond: bool, what: String) -> void:
	print(("  ok   " if cond else "  FAIL ") + what)
	ok = ok and cond

func act(action: String, pressed: bool) -> void:
	var e := InputEventAction.new()
	e.action = action
	e.pressed = pressed
	e.strength = 1.0 if pressed else 0.0
	Input.parse_input_event(e)

func tap(action: String) -> void:
	act(action, true)
	await frames(3)
	act(action, false)
	await frames(2)

func hold_move(action: String, t: float) -> void:
	Input.action_press(action, 1.0)
	await secs(t)
	Input.action_release(action)
	await frames(4)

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

func aim_at(world_point: Vector3) -> void:
	for i in 5:
		var d := (world_point - cam.global_position).normalized()
		var cur := -cam.global_basis.z
		rig.set("_yaw", wrapf(float(rig.get("_yaw")) + atan2(-d.x, -d.z) - atan2(-cur.x, -cur.z), -PI, PI))
		rig.set("_pitch", float(rig.get("_pitch")) + asin(d.y) - asin(cur.y))
		await frames(6)

func phase() -> int: return int(cover.get("Phase"))
func mode() -> int: return int(cover.get("Mode"))
func crouch() -> float: return float(cover.get("CrouchAmount"))

func goto(x: float, z: float) -> void:
	await cmd("tp cover") # faces -Z, camera behind
	await frames(5)
	await cmd("tp %s 0.05 %s" % [x, z])
	await frames(15)

func _initialize() -> void:
	create_timer(120.0, true, false, true).timeout.connect(func(): print("RESULT: TIMEOUT"); quit(2))
	main = load("res://scenes/main/Main.tscn").instantiate()
	root.add_child(main)
	await secs(0.5)
	player = main.get_node("World/Player")
	cover = player.get("Cover")
	rig = main.get_node("World/CameraRig")
	cam = rig.get("Camera")
	console = root.get_node("DevConsole")
	await cmd("aim_assist.enabled off")
	await cmd("pistol.aim_spread 0")
	await cmd("pistol.hip_spread 0")
	await cmd("pistol.moving_spread 0")
	await cmd("weapon.infinite_ammo on")
	await cmd("range.moving_targets off")

	print("[no wall nearby]")
	await goto(101, -9)
	await tap("cover")
	await secs(0.3)
	check(phase() == PHASE_NONE, "cover button in the open does nothing")

	print("[low wall: enter + crouch]")
	await goto(90, -13.5)
	await tap("cover")
	await secs(0.8)
	var p := player.global_position
	check(phase() == PHASE_IN, "snapped into cover from 2 m away")
	check(int(cover.get("Height")) == HEIGHT_LOW, "1.0 m wall is low cover")
	check(absf(p.z - -15.4) < 0.08, "body against the wall (z %.2f, expect -15.40)" % p.z)
	check(crouch() > 0.8, "crouched behind low cover (%.2f)" % crouch())

	print("[slide along + stop at edge]")
	await hold_move("move_right", 2.5)
	p = player.global_position
	check(phase() == PHASE_IN, "still in cover after sliding")
	check(p.x > 91.6 and p.x < 91.95, "stopped at the wall's right edge (x %.2f, end at 92.00)" % p.x)
	check(bool(cover.get("AtEdgeRight")), "edge detected")
	check(float(rig.get("_shoulderSide")) > 0.8, "camera on the right shoulder (facing right along the wall)")

	print("[lean out around the edge + shoot]")
	var target: Node3D = main.get_node("World/TestMap/CoverTargets/CT_1")
	var aim_point: Vector3 = target.get_node("Pivot/AimPoint").global_position
	await cmd("range.reset")
	var before_mag := await mag()
	act("aim", true)
	await secs(0.5)
	await aim_at(aim_point)
	p = player.global_position
	check(mode() == MODE_LEAN, "aiming at the edge leans out (mode %d)" % mode())
	check(p.x > 92.3, "body stepped out past the edge (x %.2f)" % p.x)
	check(crouch() < 0.2, "stands to lean (crouch %.2f)" % crouch())
	await tap("fire")
	await secs(0.3)
	var stats := await cmd("range.stats")
	check(stats.contains("Hits 1"), "shot from the lean hit the target (%s)" % stats.strip_edges())
	act("aim", false)
	await secs(0.6)
	p = player.global_position
	check(mode() == MODE_NONE and p.x < 91.95, "releasing aim returns behind cover (x %.2f)" % p.x)
	check(crouch() > 0.8, "crouched again (%.2f)" % crouch())

	print("[pop up over low cover]")
	await hold_move("move_left", 0.8)
	p = player.global_position
	check(p.x > 89.0 and p.x < 91.4, "moved to the middle of the wall (x %.2f)" % p.x)
	check(float(rig.get("_shoulderSide")) < -0.5, "camera swapped to the left shoulder (facing left)")
	var hidden_x := p.x
	await cmd("range.reset")
	act("aim", true)
	await secs(0.5)
	await aim_at(aim_point)
	check(mode() == MODE_POP, "aiming mid-wall pops up (mode %d)" % mode())
	check(crouch() < 0.2, "standing while popped up (%.2f)" % crouch())
	check(absf(player.global_position.x - hidden_x) < 0.05, "pop-up stays in place")
	await tap("fire")
	await secs(0.3)
	stats = await cmd("range.stats")
	check(stats.contains("Hits 1"), "shot over the wall hit the target (%s)" % stats.strip_edges())
	act("aim", false)
	await secs(0.4)

	print("[leave by pushing away]")
	await hold_move("move_back", 0.5)
	check(phase() == PHASE_NONE, "pushing away from the wall leaves cover")
	check(player.global_position.z > -15.0, "moved away (z %.2f)" % player.global_position.z)
	await secs(0.6)
	check(crouch() < 0.1, "stood up after leaving (%.2f)" % crouch())
	check(float(rig.get("_shoulderSide")) > 0.8, "camera back on the right shoulder")

	print("[high wall: no shooting into it, button leaves]")
	await goto(98, -13.5)
	await tap("cover")
	await secs(0.8)
	check(phase() == PHASE_IN and int(cover.get("Height")) == HEIGHT_HIGH, "2.5 m wall is high cover")
	check(crouch() < 0.1, "stands behind high cover")
	before_mag = await mag()
	await cmd("weapon.infinite_ammo off")
	await cmd("weapon.refill")
	before_mag = await mag()
	act("aim", true)
	await secs(0.4)
	await tap("fire")
	await secs(0.5)
	check(await mag() == before_mag, "no shot into the middle of high cover")
	act("aim", false)
	await secs(0.3)
	await tap("cover")
	await secs(0.2)
	check(phase() == PHASE_NONE, "pressing cover again leaves")
	await secs(0.6)
	check(await mag() == before_mag, "no delayed shot after leaving cover")

	print("[car: crouch behind the cabin, pop up and shoot over the roof]")
	await goto(104.2, -21.5)
	await tap("cover")
	await secs(0.9)
	check(phase() == PHASE_IN, "snapped to the car")
	check(absf(player.global_position.x - 104.2) < 0.1, "slid straight in, not sideways (x %.2f)" % player.global_position.x)
	check(int(cover.get("Height")) == HEIGHT_LOW, "a car is low cover (crouch)")
	check(absf(float(cover.get("CoverTop")) - 1.45) < 0.03, "measured the cabin top behind the hood (%.2f m)" % float(cover.get("CoverTop")))
	await cmd("range.reset")
	await cmd("weapon.infinite_ammo on")
	act("aim", true)
	await secs(0.5)
	await aim_at(main.get_node("World/TestMap/CoverTargets/CT_3/Pivot/AimPoint").global_position)
	check(mode() == MODE_POP, "pops up over the car")
	await tap("fire")
	await secs(0.3)
	stats = await cmd("range.stats")
	check(stats.contains("Hits 1"), "shot over the car roof hit the target (%s)" % stats.strip_edges())
	act("aim", false)
	await secs(0.4)

	print("[teleport while leaning leaves cover]")
	await goto(90, -13.5)
	await tap("cover")
	await secs(0.8)
	await hold_move("move_right", 2.5)
	act("aim", true)
	await secs(0.5)
	check(mode() == MODE_LEAN, "leaning")
	await cmd("tp cover")
	act("aim", false)
	await secs(0.5)
	check(phase() == PHASE_NONE, "teleport exits cover")
	var tp_pos := player.global_position
	check(Vector2(tp_pos.x, tp_pos.z).distance_to(Vector2(101, -9)) < 0.2, "and stays where it teleported (%.2f, %.2f)" % [tp_pos.x, tp_pos.z])

	print("RESULT: " + ("PASS" if ok else "FAIL"))
	quit(0 if ok else 1)
