# Automated tests

Headless scripts that load the real game scene, inject keyboard/gamepad input and check results.
Each prints `RESULT: PASS` or `RESULT: FAIL` and exits with code 0 or 1.

Run from the project folder (Windows PowerShell; adjust the Godot path):

```powershell
& "C:\Godot\Godot_v4.7.2-stable_mono_win64_console.exe" --headless --path . --script res://tests/test_movement.gd
& "C:\Godot\Godot_v4.7.2-stable_mono_win64_console.exe" --headless --path . --script res://tests/test_gamepad.gd
& "C:\Godot\Godot_v4.7.2-stable_mono_win64_console.exe" --headless --path . --script res://tests/test_dev_console.gd
```

Build the C# project first (Godot editor Build button, or `dotnet build`).

| Script | Covers |
|---|---|
| `test_movement.gd` | walk/run/sprint speeds, stopping, ledge step-up limits, stairs, slope limits |
| `test_gamepad.gd` | L3 sprint toggle + cancel, right-stick camera, camera collision |
| `test_dev_console.gd` | hold/tap Create, input blocking, L1/R1 categories, D-pad adjust, typed commands, teleport, reset, error capture, close |
