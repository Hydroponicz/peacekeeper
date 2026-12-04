# Peacekeeper – Design Document

> Living document. Only **Decided** items are committed design. **Ideas** and **Open** items
> must be discussed with the producer and playtested before they become decided.

## Vision
Feel like a real police officer in a modern-day fictional US city, with the action and energy
of classic open-world and third-person shooter games. Single player. Co-op is a future goal.

## Core principles
Fun · Player freedom · Immersion · Optimization · Smart code

## Decided
- Engine: Godot 4.7.2 .NET (C#), Jolt physics.
- Platforms: Windows + Steam first; consoles later.
- Full gamepad support for all controllers; primary test device: PS5 DualSense (USB).
  DualSense-specific features (adaptive triggers, haptics, light bar) planned for later.
- Camera: third person first. First person is planned **from day one** in the architecture
  (swappable camera modes, aim from camera/weapon, true first-person body) and enabled later.
- Driving: weighty handling, realistic damage and deformation.
- Single player. Code avoids "only one player" assumptions so co-op stays possible.
- Controller-friendly dev console; **every feature ships with the debug commands it needs**
  (see [DEV_CONSOLE.md](DEV_CONSOLE.md)).

- On-foot feel (producer-approved, M0): walk 1.7 / run 4.0 / sprint 7.2 m/s, crisp direction changes,
  2x gravity, 35 cm step-up, 46° slope limit; over-the-shoulder camera that never clips.
- Gunplay (M1 direction, agreed with the producer):
  - Aiming: hold L2 for a tight over-the-shoulder view; the body faces the aim and you can walk while aiming.
  - Hip fire is allowed but less accurate.
  - Hitscan bullets.
  - Light aim assist (slowdown plus a small snap on aim), adjustable and can be turned off.
  - First weapons: service pistol and patrol carbine.
  - Placeholder guns, arms and sounds are generated in code until real assets arrive.
- Cover (producer chose the **hybrid**, in playtest):
  - The cover button snaps you into a wall; low cover = crouch, high cover = stand.
  - The stick slides you along the wall; leaning out at edges and popping up over low cover happen automatically when you aim/fire.
  - Push away from the wall or press the button again to leave.

## Ideas (not designed yet)
- Different police roles and ranks.
- Reputation / honor system ("good cop / bad cop").

## Open questions
- City style/size.
- Cover details still to decide after playtesting the hybrid: blind fire, cover-to-cover moves, corner wrapping,
  manual shoulder swap.
- Bullet time: comes later as part of skills/abilities. An experimental toggle can come once the base gunplay feel is set.
- DualSense adaptive triggers: research spike after M1 approval (needs the producer's hardware to verify).
- Consequences for "rogue" behaviour.

## Roadmap
| # | Milestone | Playtest goal | Status |
|---|---|---|---|
| 0 | Foundation & on-foot feel | Walk / run / sprint + orbit camera on a gray-box map, any gamepad, dev console | **Done** (verified 2026-12-04) |
| 1 | Gunplay feel | Aiming, shooting, hit reactions on targets | **In playtest** ([guide](milestones/M1_PLAYTEST.md)) |
| 2 | Driving feel | One car, weighty handling, enter/exit | Planned |
| 3 | Vehicle damage | Deformation, detachable parts, glass | Planned |
| 4+ | First police gameplay loop | Designed together after the feel is right | — |

## Asset notes
- Vehicles for damage need separate parts (doors, hood, trunk, bumpers, wheels, glass) with
  correct pivots. Deformation uses a cage/lattice so messy (e.g. AI-generated) topology still
  dents smoothly. A full vehicle asset spec will be written before Milestone 3.
