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
	ok = ok and top > 3.9 and top < 4.1 and player.global_position.z < -5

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

	# 5b. 40 cm block must not be climbed from any angle or speed; 30 cm step must not bob
	for cfg in [[0.5, false], [0.5, true], [-0.5, true]]:
		await place(Vector3(-23.5, 0.05, -4.5), 0.0)
		rig.set("_yaw", 0.0)
		Input.action_press("move_forward", 1.0)
		Input.action_press("move_right" if cfg[0] > 0 else "move_left", abs(cfg[0]))
		if cfg[1]: Input.action_press("sprint")
		var top_y := 0.0
		for i in 90:
			await physics_frame
			# Only count height while over the 40 cm block's footprint (x -25..-22, z -6.5..-9.5)
			var p := player.global_position
			if p.x > -25.2 and p.x < -21.8 and p.z < -6.0:
				top_y = max(top_y, p.y)
		release_all()
		print("40cm diagonal %s sprint=%s: max_y=%.3f" % [cfg[0], cfg[1], top_y])
		ok = ok and top_y < 0.05
	await place(Vector3(-19, 0.05, -4.5), 0.0)
	Input.action_press("move_forward", 1.0)
	var on_step := false
	var min_after := 1.0
	for i in 60:
		await physics_frame
		var y := player.global_position.y
		if y > 0.29: on_step = true
		if on_step and player.global_position.z > -9.4: min_after = min(min_after, y)
	release_all()
	print("30cm step bob: lowest y after stepping up=%.3f" % min_after)
	ok = ok and on_step and min_after > 0.29

	# 6. Stairs (x=-19, start z=-21.8 going -Z, top 2.04 m)
	await place(Vector3(-19, 0.05, -19), 0.0)
	await run_for("move_forward", 1.0, 2.5)
	print("stairs: max_y=%.2f z=%.2f" % [max_y, player.global_position.z])
	ok = ok and max_y > 1.9

	# 7. Ramps 30 deg (walkable) and 50 deg (not)
	for deg in [30, 50]:
		var x := 14.0 + [10, 20, 30, 40, 50].find(deg) * 7.0
		await place(Vector3(x, 0.05, -2), 0.0)
		await run_for("move_forward", 1.0, 3.0)
		print("ramp %d: y=%.2f z=%.2f" % [deg, player.global_position.y, player.global_position.z])
		if deg == 30: ok = ok and player.global_position.y > 3.0
		else: ok = ok and player.global_position.y < 2.0

	# 8. Responsiveness metrics (the "floatiness" numbers)
	await place(Vector3(0, 0.05, 0))
	Input.action_press("move_forward", 1.0)
	var t := 0.0
	while player.get("HorizontalSpeed") < 0.9 * 4.0 and t < 2.0:
		await physics_frame
		t += 1.0 / 60.0
	print("accel: time to 90%% run speed: %.3f s" % t)
	ok = ok and t < 0.2
	await frames(30)
	release_all()
	var stop_from := player.global_position
	t = 0.0
	while player.get("HorizontalSpeed") > 0.01 and t < 2.0:
		await physics_frame
		t += 1.0 / 60.0
	var stop_dist := player.global_position.distance_to(stop_from)
	print("stop from run: %.3f s, %.2f m" % [t, stop_dist])
	ok = ok and t < 0.2 and stop_dist < 0.4
	# Reversal: run forward, then full back — time until moving backward at 90% run speed
	Input.action_press("move_forward", 1.0)
	await frames(60)
	release_all()
	Input.action_press("move_back", 1.0)
	t = 0.0
	while not (player.velocity.z > 0.9 * 4.0) and t < 2.0:
		await physics_frame
		t += 1.0 / 60.0
	release_all()
	print("180 reversal to 90%% speed: %.3f s" % t)
	ok = ok and t < 0.35
	# 90-degree turn: run forward, then right — time until velocity points within 10 deg of +X
	await place(Vector3(0, 0.05, 0))
	Input.action_press("move_forward", 1.0)
	await frames(60)
	release_all()
	Input.action_press("move_right", 1.0)
	t = 0.0
	while t < 2.0:
		var hv := Vector3(player.velocity.x, 0, player.velocity.z)
		if hv.length() > 0.5 and hv.normalized().angle_to(Vector3.RIGHT) < deg_to_rad(10): break
		await physics_frame
		t += 1.0 / 60.0
	release_all()
	print("90 turn: %.3f s" % t)
	ok = ok and t < 0.12
	# Fall: walk off the 2.04 m stair landing; measure airtime
	await place(Vector3(-19, 2.1, -27.0), 0.0)
	Input.action_press("move_forward", 1.0)
	var air := 0.0
	var airborne := false
	for i in 240:
		await physics_frame
		if not player.is_on_floor():
			airborne = true
			air += 1.0 / 60.0
		elif airborne:
			break
	release_all()
	print("fall 2 m: airtime %.2f s (y=%.2f)" % [air, player.global_position.y])
	ok = ok and air > 0.3 and air < 0.6

	print("RESULT: ", "PASS" if ok else "FAIL")
	quit(0 if ok else 1)
