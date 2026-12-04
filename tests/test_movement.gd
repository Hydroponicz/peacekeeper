extends SceneTree

var main: Node
var player: CharacterBody3D
var rig: Node3D
var max_y := 0.0

func frames(n: int) -> void:
	for i in n:
		await physics_frame

func release_all() -> void:
	for a in ["move_forward", "move_back", "move_left", "move_right", "sprint", "walk"]:
		Input.action_release(a)

func place(pos: Vector3, yaw := 0.0) -> void:
	player.global_position = pos
	player.velocity = Vector3.ZERO
	player.rotation = Vector3(0, yaw, 0)
	await frames(10)

func run_for(action: String, strength: float, secs: float, sprint := false) -> float:
	var start := player.global_position
	Input.action_press(action, strength)
	if sprint: Input.action_press("sprint")
	var top := 0.0
	max_y = -100.0
	for i in int(secs * 60):
		await physics_frame
		top = max(top, player.get("HorizontalSpeed"))
		max_y = max(max_y, player.global_position.y)
	release_all()
	return top

func _initialize() -> void:
	main = load("res://scenes/main/Main.tscn").instantiate()
	root.add_child(main)
	await frames(30)
	player = main.get_node("World/Player")
	rig = main.get_node("World/CameraRig")
	var ok := true

	# 1. Run forward (camera faces -Z at start since player yaw 0)
	await place(Vector3(0, 0.05, 0))
	var top := await run_for("move_forward", 1.0, 2.0)
	print("run: top=%.2f pos=%s gait_after=%s" % [top, player.global_position, player.get("CurrentGait")])
	ok = ok and top > 4.4 and top < 4.8 and player.global_position.z < -5

	# 2. Half stick = walk
	await place(Vector3(0, 0.05, 0))
	top = await run_for("move_forward", 0.4, 2.0)
	print("walk(0.4 stick): top=%.2f" % top)
	ok = ok and top < 1.8 and top > 0.5

	# 3. Sprint (keyboard path = hold)
	await place(Vector3(0, 0.05, 0))
	top = await run_for("move_forward", 1.0, 3.0, true)
	print("sprint: top=%.2f" % top)
	ok = ok and top > 7.0

	# 4. Decel: stops quickly
	await frames(30)
	print("after release speed=%.2f" % player.get("HorizontalSpeed"))
	ok = ok and player.get("HorizontalSpeed") < 0.05

	# 5. Step-ups: walk into each ledge block (blocks at z=-8, x=-10..-28, 3x3)
	for i in 5:
		var h: float = [0.1, 0.2, 0.3, 0.4, 0.5][i]
		var x := -10.0 - i * 4.5
		await place(Vector3(x, 0.05, -4), 0.0)
		rig.set("_yaw", 0.0)
		await run_for("move_forward", 1.0, 2.0)
		var on_top: bool = max_y > h - 0.05
		print("ledge %.1fm: max_y=%.2f z=%.2f climbed=%s" % [h, max_y, player.global_position.z, on_top])
		ok = ok and (on_top == (h <= 0.35))

	# 6. Stairs (x=-19, start z=-21.8 going -Z, top 2.04 m)
	await place(Vector3(-19, 0.05, -19), 0.0)
	await run_for("move_forward", 1.0, 3.0)
	print("stairs: y=%.2f z=%.2f" % [player.global_position.y, player.global_position.z])
	ok = ok and player.global_position.y > 1.9

	# 7. Ramps 30 deg (walkable) and 50 deg (not)
	for deg in [30, 50]:
		var x := 14.0 + [10, 20, 30, 40, 50].find(deg) * 7.0
		await place(Vector3(x, 0.05, -2), 0.0)
		await run_for("move_forward", 1.0, 3.0)
		print("ramp %d: y=%.2f z=%.2f" % [deg, player.global_position.y, player.global_position.z])
		if deg == 30: ok = ok and player.global_position.y > 3.0
		else: ok = ok and player.global_position.y < 2.0

	print("RESULT: ", "PASS" if ok else "FAIL")
	quit(0 if ok else 1)
