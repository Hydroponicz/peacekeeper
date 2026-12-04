# Automated tests

Headless scripts that load the real game scene, inject keyboard/gamepad input and check results.
Each prints `RESULT: PASS` or `RESULT: FAIL` and exits with code 0 or 1.

Run from the project folder (Windows PowerShell; adjust the Godot path):

```powershell
& "C:\Godot\Godot_v4.7.2-stable_mono_win64_console.exe" --headless --path . --script res://tests/test_movement.gd
& "C:\Godot\Godot_v4.7.2-stable_mono_win64_console.exe" --headless --path . --script res://tests/test_gamepad.gd
& "C:\Godot\Godot_v4.7.2-stable_mono_win64_console.exe" --headless --path . --script res://tests/test_dev_console.gd
& "C:\Godot\Godot_v4.7.2-stable_mono_win64_console.exe" --headless --path . --script res://tests/test_camera_clip.gd
& "C:\Godot\Godot_v4.7.2-stable_mono_win64_console.exe" --headless --path . --script res://tests/test_combat.gd
& "C:\Godot\Godot_v4.7.2-stable_mono_win64_console.exe" --headless --path . --script res://tests/test_trigger.gd
& "C:\Godot\Godot_v4.7.2-stable_mono_win64_console.exe" --headless --path . --script res://tests/test_cover.gd
```

Build the C# project first (Godot editor Build button, or `dotnet build`).

| Script | Covers |
|---|---|
| `test_movement.gd` | speeds, responsiveness timings, ledge limits (incl. diagonal/sprint at 40 cm), step bob, stairs, slopes, fall time |
| `test_gamepad.gd` | L3 sprint toggle + cancel, right-stick camera, camera pull-in |
| `test_camera_clip.gd` | 360° camera sweeps at walls/tunnel/pillars: camera never inside geometry, view never blocked (normal and aimed) |
| `test_combat.gd` | aim/fire/reload input, hits and headshots, targets drop and reset, fire rate, ammo, aim movement and facing, aim-assist snap, props react and reset, console blocks firing |
| `test_dev_console.gd` | hold/tap Create, input blocking, L1/R1 categories, D-pad adjust, typed commands, teleport, reset, error capture, close |
| `test_trigger.gd` | analog R2/L2 with realistic noise: one squeeze = one shot, resting near the fire point doesn't re-fire, fast pulls never dropped, aim doesn't flicker; D-pad switch/holster/redraw act once per press |
| `test_cover.gd` | snap into cover, crouch, slide and stop at edges, lean out / pop up and hit targets, duck back, shoulder swap, leave by pushing away / button / teleport, no shots into high cover, car cover over the roof |
