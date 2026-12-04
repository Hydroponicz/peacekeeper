# Milestone 1 – Gunplay Feel: Playtest Guide

Pull `preview`, press **Build** in Godot, then **Play**. Everything from M0 still works.
Teleport with the dev console: `tp range` (firing range) or `tp props` (physics props yard).

## Controls
| Action | DualSense / any gamepad | Keyboard & mouse |
|---|---|---|
| Aim (tight over-the-shoulder, walk while aiming) | Hold **L2** | Hold right mouse |
| Fire (hip fire works, but less accurate) | **R2** | Left mouse |
| Reload | Square (X on Xbox) | R |
| Next / previous weapon | D-pad right / left | Mouse wheel |
| Holster / draw | D-pad down | H |
| Pistol / carbine | – | 1 / 2 |

You can't sprint while aiming. Firing from the hip turns the body to face the shot for a moment.

## What's in
- **Service pistol:** semi-auto, 17 + 68 rounds, 1.4 s reload.
- **Patrol carbine:** full auto at 750 RPM, 30 + 120 rounds, 2.2 s reload.
- **Hitscan bullets** from the chest toward the crosshair:
  - Spread grows while firing and moving, and shrinks while aiming.
  - Recoil kicks the camera; most of it recovers, a little stays (you pull it down).
- **Aim assist** (gamepad only, light):
  - Slows the camera near targets.
  - Small snap when you start aiming.
  - Fully adjustable, or off with `aim_assist.enabled`.
- **Feedback:**
  - Hit marker (red = headshot), muzzle flash, tracers.
  - Bullet holes, sparks and dust.
  - Camera shake and controller rumble.
- **Placeholder visuals and sound:** procedural block guns and arms, and synthesized gunshot, reload and impact sounds. Real assets replace them later.
- **Range** (targets at 7–40 m):
  - Pop-up steel targets drop when shot (a headshot always drops them) and reset after 2.5 s.
  - Paper targets keep the bullet holes.
  - One target moves side to side.
- **Props yard:**
  - Barrels and crates react to bullets.
  - Bottles shatter.
  - Cans get knocked over.

## Things to feel out and report back
1. **Aiming:** zoom amount, how fast the aim blends in, look speed while aiming, and the shoulder framing.
2. **Recoil:** too much or too little for each gun? Does the pull-back feel natural?
3. **Accuracy:** is hip fire too random or too accurate? How fast does the aimed spread settle?
4. **Fire rate and reload times.**
5. **Aim assist:** too sticky, not enough? Does the snap feel like cheating?
6. **Feedback:** do hits *feel* like hits? (Sound, marker, rumble, target reaction.)
7. **Props:** does the reaction feel weighty or floaty?

When something is off, change it live in the console, then `print` and send me the values,
or describe the feeling and I'll tune it.

## Dev console commands (new in M1)
| Name | What it does |
|---|---|
| `weapon.select pistol/carbine` | Switch weapon |
| `weapon.infinite_ammo` | Never run out |
| `weapon.refill` | Full ammo |
| `weapon.status` | Print ammo, phase, spread |
| `weapon.tracers`, `weapon.damage_numbers` | Show/hide tracers and floating damage numbers |
| `weapon.debug_rays` | Draw every shot's ray (green = hit, red = miss) |
| `weapon.clear_decals` | Remove bullet holes |
| `pistol.*`, `carbine.*` | Every weapon stat (damage, fire rate, spread, recoil, reload...), plus `reset` / `print` / `save` |
| `aim_assist.*` | Aim assist on/off, strength, radius, snap angle and time; `aim_assist.reset` / `save` |
| `range.reset` | Stand all targets back up |
| `range.stats` | Shots, hits, headshots, accuracy |
| `range.moving_targets` | Turn moving targets on/off |
| `props.reset` | Put every prop (and broken bottle) back |
| `props.wake` | Nudge all props |
| `input.rumble_enabled`, `input.rumble_scale` | Controller vibration on/off and strength |
| `input.trigger_press` | How far R2/L2 must be pulled to fire/aim (default 0.35) |
| `input.trigger_release` | How far R2 must come back before the next shot can fire (default 0.15) |
| `input.triggers` | Print live trigger values; the debug panel (tap Create) also shows them |
| `time.scale 0.25` | Slow motion: handy for watching recoil and tracers |

## Measured in automated tests
| Check | Result |
|---|---|
| Aimed pistol at the 15 m popper | Drops it |
| Head zone | Registers as a headshot |
| Carbine fire rate | 12–13 shots/s (750 RPM) |
| Magazine / reload counts | Correct |
| Move speed while aiming | 2.4 m/s, body faces aim within 0.6° |
| Aim-assist snap | 2.7° off → 0.1° off |
| Console open | Blocks firing |
| Can hit by pistol | Knocked ~3 m (capped so light props don't fly off) |
| Camera clipping, normal and aimed | 0 bad frames |
