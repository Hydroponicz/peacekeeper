# Milestone 0 – Foundation & On-Foot Feel: Playtest Guide

## Open the project
1. Pull the `preview` branch.
2. Open Godot 4.7.2 **.NET**, then **Import** and select `project.godot`.
3. Press **Build** (hammer icon, top right) once, then **Play** (F5).

## Controls
| Action | DualSense / any gamepad | Keyboard & mouse |
|---|---|---|
| Move | Left stick (light tilt = walk, full = run) | WASD |
| Look | Right stick | Mouse |
| Sprint | **L3** click (toggle, cancels when you let go of the stick) | Hold Shift |
| Walk | – (use light stick tilt) | Hold Alt |
| Pause menu | Options | Esc |
| Debug panel | Tap Create | Tap F1 |
| **Dev console** | **Hold Create** | ` (backtick) |

The game switches between gamepad and keyboard automatically, whichever you touch last.

## Test areas (from spawn)
- **Ahead:** Speed lane with posts every 10 m.
- **Front-right:** Slopes 10°–50° (walkable up to 46°).
- **Front-left:** Ledges 10–50 cm (steps up to 35 cm), a 15 cm curb and a flight of stairs.
- **Behind:** A narrow corridor and low tunnel to test the camera against walls.
- **Back-right:** Pillar field.
- **Left:** Size references (sedan, doorway, 2-storey building).

## Things to feel out and report back
1. **Speeds:** walk 1.7, run 4.0, sprint 7.2 m/s. Too slow, too fast?
2. **Weight:** how quickly you start and stop. Floaty, snappy, too heavy?

### Round 2 tuning (after "way too floaty, unresponsive, run a bit fast")
| Measured | Round 1 | Round 2 |
|---|---|---|
| Reach run speed | ~0.30 s | 0.12 s |
| Stop from run | ~0.25 s | 0.10 s (0.17 m) |
| 180° reversal | ~0.65 s | 0.20 s (brake-and-go pivot) |
| 90° turn | slow curve | 0.07 s |
| 2 m drop airtime | ~0.65 s | 0.45 s (2× gravity) |
| Run speed | 4.6 m/s | 4.0 m/s |

### Round 3 fixes (after "stutter on the 40 cm block, camera clips through walls/tunnel")
- Collision body is now a flat-bottomed cylinder: the 40 cm block is cleanly blocked from every angle
  (it used to half-climb it from a diagonal), and steps no longer bob.
- Step-ups glide visually over ~0.1 s (`player.step_smoothing_time`, 0 = instant).
- Camera collision rewritten: checks head → shoulder → camera every frame with no lag, pulls in instantly,
  eases out (`camera.collision_return_sharpness`, `camera.collision_radius`). The 360° clipping sweep went
  from 424 bad frames to 0.

New dials in the console (Player category): `player.direction_change_speed` (how fast you change direction),
`player.pivot_angle` (how sharp a turn counts as a brake-and-go), plus `player.acceleration`,
`player.deceleration`, `player.gravity_scale`.
To compare with the round 1 feel: `player.acceleration 14`, `player.deceleration 18`, `player.direction_change_speed 90`, `player.gravity_scale 1`.
3. **Turning:** does the character turn too fast or too slowly?
4. **Camera:** distance, height, over-the-shoulder offset, look speed, stick feel.
5. **Sprint on L3 toggle:** does this feel right, or do you prefer holding a button (e.g. Cross or R1)?
6. **Sprint camera:** it pulls back slightly and widens the field of view. Keep it, make it stronger or weaker, or remove it?

## Dev console
Hold **Create** to open it. Use L1/R1 to pick a category, the D-pad to select, left/right to change values
and Cross to run or toggle. Useful for this milestone:
- `tp` (choose a location with left/right, then Cross): jump straight to any test area
- **Player** and **Camera** categories: change any movement or camera value live
- `player.save` / `camera.save`: keep the values you like (they're written to the settings files)
- `player.print`: dump your values so you can paste them to me
- `time.scale`: slow motion, useful for watching how the camera reacts
- `input.devices` / `input.rumble`: check that the DualSense is detected and that vibration works

Full reference: [docs/DEV_CONSOLE.md](../DEV_CONSOLE.md)

## Tweaking values yourself (no code)
While the game runs: in the editor, open the **Remote** tab of the scene tree, or edit the files directly:
- `resources/settings/officer_movement.tres`: speeds, acceleration, turning, step height
- `resources/settings/third_person_camera.tres`: distance, shoulder offset, FOV, look speed, invert

Hover over any value in the Inspector for an explanation. If you find numbers you like, tell me and I'll make them the defaults.

## Automated checks run before handoff
Run headless in Godot 4.7.2 .NET on Linux:
- Run/walk/sprint reach exactly the configured speeds and stop cleanly.
- Ledges up to 30 cm are climbed and 40/50 cm block; stairs climbed to the top.
- 30° slope walkable, 50° slope not.
- Gamepad: L3 toggles sprint, which cancels when the stick is released; right stick turns the camera.
- The camera pulls in when a wall is behind it.
- Dev console: hold/tap Create, gameplay input blocked while open, L1/R1 categories, D-pad adjust,
  typed commands, teleport, reset, engine errors shown, Circle closes. (Scripts in `tests/`.)
