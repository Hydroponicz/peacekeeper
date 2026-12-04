# Dev Console

An in-game console for testing, fully usable with a controller.
**Rule: every new feature ships with the console commands it needs.**

## Opening
| | Gamepad (any) | Keyboard |
|---|---|---|
| Open / close | **Hold Create** (Back/View) | ` (backtick) |
| Debug panel | Tap Create | Tap F1 (hold F1 also opens the console) |

The game keeps running while the console is open (set `console.pause_game on` to freeze it),
but your character and camera ignore input.

## Controller use
| Button | Does |
|---|---|
| D-pad / left stick ↑↓ | Select entry |
| D-pad / left stick ←→ | Adjust a value or choose an option (hold = faster) |
| Cross / A | Run command / toggle ON-OFF / print a value |
| L1 / R1 | Previous / next category (All, Recent, Camera, Player, Time, ...) |
| Circle / B | Close |

**Recent** collects everything you used, so your favourite tweaks are one tab away.

## Keyboard use
Type `name` to print a value, `name value` to set it, `name args` to run a command.
Tab autocompletes, ↑/↓ recalls history, mouse click runs/toggles a row, mouse wheel adjusts.

## Commands (Milestone 0)
| Name | What it does |
|---|---|
| `help [filter]` | List everything (e.g. `help camera`) |
| `clear` | Clear output |
| `console.pause_game` | Freeze the game while the console is open |
| `time.scale` / `time.reset` | Game speed (0 = frozen, 0.25 = slow motion) |
| `render.fps_limit`, `render.vsync`, `render.fullscreen` | Display options |
| `input.devices` | List connected controllers and which one is active |
| `input.rumble light/heavy/both` | Test controller vibration |
| `sys.info` | Engine / GPU / CPU info |
| `quit` | Quit to desktop |
| `debug.overlay` | Show/hide the debug panel |
| `tp <location>` / `tp x y z` | Teleport (spawn, speed_lane, slopes, ledges, stairs, stairs_top, corridor, tunnel, pillars, scale_refs) |
| `player.where` | Print position, speed, gait |
| `player.gamepad_sprint_toggle` | L3 tap-to-toggle (ON) vs hold (OFF) |
| `player.move_deadzone` | Left stick deadzone |
| `player.*` | Every movement setting (walk/run/sprint speed, acceleration, turning, step height, slope limit...) |
| `camera.*` | Every camera setting (distance, shoulder offset, FOV, look speed, invert...) |
| `camera.snap` | Put the camera behind the character |
| `player.reset` / `camera.reset` | Back to defaults |
| `player.print` / `camera.print` | Print all values (copy them to send to the dev team) |
| `player.save` / `camera.save` | **Save your tuned values to the settings file** (when running from the editor) |

Milestone 1 adds `weapon.*`, `pistol.*`, `carbine.*`, `aim_assist.*`, `range.*`, `props.*`,
`input.rumble_enabled` / `input.rumble_scale`, `input.trigger_*`, `cover.*` and the `range` / `props` / `cover`
teleports. See
[M1_PLAYTEST.md](milestones/M1_PLAYTEST.md#dev-console-commands-new-in-m1).

Engine messages, warnings and errors also appear in the console output.

## For developers: adding commands
```csharp
// In the feature's _Ready (owner = this so they're removed in _ExitTree):
DevConsole.Command("vehicle.spawn", "Spawn a test car.", "Vehicles", args => Spawn(args), owner: this);
DevConsole.Variable("vehicle.god_mode", "Car takes no damage.", "Vehicles", DevVarKind.Bool,
    () => GodMode, v => GodMode = v.AsBool(), owner: this);
// Whole settings resource in one line:
DevResourceExposer.Expose("vehicle", "Vehicles", Settings, owner: this);

public override void _ExitTree() => DevConsole.UnregisterOwner(this);
```
Commands with a `choices` list (like `tp`) become left/right pickers on the controller.
