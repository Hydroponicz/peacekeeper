#!/usr/bin/env python3
"""Regenerates scenes/levels/TestMap.tscn (gray-box test map). Run from the project root: python3 tools/gen_greybox_map.py"""
import math
nodes = []
uid = [0]
MAT = {"ground": "1_ground", "wall": "2_wall", "accent": "3_accent", "blue": "4_blue"}

def v3(x, y, z): return f"Vector3({x:g}, {y:g}, {z:g})"

def box(name, pos, size, mat="wall", parent=".", collide=True, extra=""):
    nodes.append(f'''[node name="{name}" type="CSGBox3D" parent="{parent}"]
position = {v3(*pos)}
{"use_collision = true" if collide else ""}
size = {v3(*size)}
material = ExtResource("{MAT[mat]}")
{extra}''')

def label(name, pos, text, size=96):
    nodes.append(f'''[node name="{name}" type="Label3D" parent="."]
position = {v3(*pos)}
billboard = 1
pixel_size = 0.004
text = "{text}"
font_size = {size}
outline_size = 18
''')

# Ground + perimeter
box("Ground", (0, -0.5, 0), (240, 1, 240), "ground")
for i, (p, s) in enumerate([((0, 0.6, -120), (240, 1.2, 1)), ((0, 0.6, 120), (240, 1.2, 1)),
                            ((-120, 0.6, 0), (1, 1.2, 240)), ((120, 0.6, 0), (1, 1.2, 240))]):
    box(f"Perimeter{i}", p, s, "wall")

# A: speed lane (posts every 10 m)
for d in range(10, 101, 10):
    for side in (-3, 3):
        box(f"LanePost_{d}_{'L' if side < 0 else 'R'}", (side, 0.6, -d), (0.2, 1.2, 0.2), "accent")
    label(f"LaneLabel_{d}", (-3, 1.7, -d), f"{d} m")
label("LaneTitle", (0, 2.5, -4), "SPEED LANE  (debug panel shows speed)", 72)

# B: ramps (slope limit is 46 degrees in MovementSettings)
for i, deg in enumerate([10, 20, 30, 40, 50]):
    x = 14 + i * 7
    run = 8.0
    h = run * math.tan(math.radians(deg))
    nodes.append(f'''[node name="Ramp_{deg}" type="CSGPolygon3D" parent="."]
position = {v3(x + 2, 0, -4)}
rotation = Vector3(0, 1.5708, 0)
use_collision = true
polygon = PackedVector2Array(0, 0, {run:g}, 0, {run:g}, {h:.3f})
depth = 4.0
material = ExtResource("{MAT['accent']}")
''')
    box(f"RampTop_{deg}", (x, h / 2, -4 - run - 2), (4, h, 4), "wall")
    label(f"RampLabel_{deg}", (x, 2.2, -2.5), f"{deg}°")
label("RampTitle", (28, 3.4, -1.5), "SLOPES (max walkable 46°)", 72)

# C: step heights, curb, stairs
for i, h in enumerate([0.1, 0.2, 0.3, 0.4, 0.5]):
    x = -10 - i * 4.5
    box(f"Step_{int(h*100)}cm", (x, h / 2, -8), (3, h, 3), "blue")
    label(f"StepLabel_{int(h*100)}", (x, h + 1.0, -6.2), f"{int(h*100)} cm")
label("StepTitle", (-19, 2.6, -5), "LEDGES (max step 35 cm)", 72)
box("Sidewalk_Curb", (-19, 0.075, -16), (24, 0.15, 3), "wall")
label("CurbLabel", (-19, 1.2, -14.3), "15 cm curb / sidewalk")
rise, tread, n = 0.17, 0.3, 12
for i in range(n):
    box(f"Stair_{i:02d}", (-19, rise * (i + 1) / 2, -22 - tread * i), (3, rise * (i + 1), tread), "wall")
top = rise * n
box("StairLanding", (-19, top / 2, -22 - tread * n - 2 + tread / 2), (3, top, 4), "wall")
label("StairLabel", (-19, 1.4, -20.5), "Stairs 17 cm (walk off the top to test falling)")

# D: camera collision corridor + tunnel (behind spawn)
box("Corridor_WallL", (-1.75, 2, 25), (0.5, 4, 30), "wall")
box("Corridor_WallR", (1.75, 2, 25), (0.5, 4, 30), "wall")
box("Tunnel_Roof", (0, 2.75, 32), (4, 0.3, 10), "wall")
label("CorridorLabel", (0, 4.6, 10), "CAMERA COLLISION: corridor + low tunnel", 72)

# E: pillar field
for ix in range(5):
    for iz in range(5):
        box(f"Pillar_{ix}{iz}", (20 + ix * 3, 2, 14 + iz * 3), (0.6, 4, 0.6), "wall")
label("PillarLabel", (26, 4.8, 12), "PILLARS", 72)

# F: scale references
box("Scale_Car", (-7, 0.725, 6), (1.85, 1.45, 4.5), "blue")
label("CarLabel", (-7, 2.2, 6), "sedan size 4.5 x 1.85 x 1.45 m")
nodes.append(f'''[node name="Scale_DoorWall" type="CSGBox3D" parent="."]
position = {v3(-15, 1.5, 8)}
use_collision = true
size = {v3(6, 3, 0.3)}
material = ExtResource("{MAT['wall']}")
''')
nodes.append(f'''[node name="Doorway" type="CSGBox3D" parent="Scale_DoorWall"]
position = {v3(0, -0.45, 0)}
operation = 2
size = {v3(1.0, 2.1, 0.6)}
''')
label("DoorLabel", (-15, 3.6, 8), "doorway 1.0 x 2.1 m")
box("Scale_Building", (-30, 3.5, 22), (10, 7, 10), "wall")
label("BuildingLabel", (-30, 8.0, 16.5), "2-storey building 7 m")

# G: firing range (shoot toward -Z from the bench at z = -14.5)
box("Range_Bench", (62, 0.45, -14.5), (26, 0.9, 0.5), "wall")
box("Range_Backstop", (62, 3, -66), (36, 6, 1), "wall")
box("Range_WallL", (44.5, 1.5, -40), (0.5, 3, 51), "wall")
box("Range_WallR", (79.5, 1.5, -40), (0.5, 3, 51), "wall")
label("RangeTitle", (62, 2.6, -14.2), "FIRING RANGE", 72)
nodes.append('''[node name="Range" type="Node3D" parent="."]
''')
targets = [
    ("Popper_7m", 50, -21.5, "DropOnHit = true", "7 m"),
    ("Paper_10m", 54, -24.5, "DropOnHit = false", "10 m paper"),
    ("Popper_15m", 58, -29.5, "", "15 m"),
    ("Popper_25m", 62, -39.5, "", "25 m"),
    ("Popper_40m", 66, -54.5, "", "40 m"),
    ("Mover_20m", 70, -34.5, "MoveAmplitude = 2.5\nMovePeriod = 4.0", "20 m moving"),
    ("Paper_25m", 75, -39.5, "DropOnHit = false", "25 m paper"),
]
for name, x, z, props, text in targets:
    nodes.append(f'''[node name="{name}" parent="Range" instance=ExtResource("5_target")]
position = Vector3({x}, 0, {z})
{props}
'''.replace("\\n", "\n"))
    label(f"{name}_Label", (x, 2.0, z), text, 64)

# H: props yard (shoot toward +Z from z = 2)
box("Props_Table1", (58, 0.45, 8), (3, 0.9, 1), "wall")
box("Props_Table2", (64, 0.45, 8), (3, 0.9, 1), "wall")
label("PropsTitle", (61, 2.4, 7.5), "PROPS", 72)
nodes.append('''[node name="Props" type="Node3D" parent="."]
''')
props = []
for i in range(6):
    props.append((f"Bottle{i}", "6_bottle", (56.9 + i * 0.45, 0.9 + 0.125, 8.0)))
for i in range(6):
    props.append((f"Can{i}", "7_can", (62.9 + i * 0.45, 0.9 + 0.06, 8.0)))
props += [("Barrel0", "8_barrel", (55, 0.44, 14)), ("Barrel1", "8_barrel", (55.8, 0.44, 15.1)), ("Barrel2", "8_barrel", (67, 0.44, 14.5)),
          ("Crate0", "9_crate", (61, 0.3, 14)), ("Crate1", "9_crate", (61.7, 0.3, 14.2)), ("Crate2", "9_crate", (61.35, 0.9, 14.1)),
          ("Crate3", "9_crate", (64, 0.3, 15))]
for name, res, pos in props:
    nodes.append(f'''[node name="{name}" parent="Props" instance=ExtResource("{res}")]
position = {v3(*pos)}
''')

# I: cover yard (east of the range; targets downrange toward -Z)
label("CoverTitle", (101, 3.2, -11), "COVER YARD  (Circle / Q)", 72)
box("Cover_LowWall", (90, 0.5, -16), (4, 1.0, 0.4), "wall")
label("Cover_LowWall_Label", (90, 1.6, -15.6), "low wall 1.0 m", 56)
box("Cover_HighWall", (98, 1.25, -16), (3, 2.5, 0.4), "wall")
label("Cover_HighWall_Label", (98, 2.9, -15.6), "high wall 2.5 m", 56)
box("Cover_LongLowWall", (108, 0.5, -16), (7, 1.0, 0.4), "wall")
box("Cover_Pillar", (94, 1.5, -24), (0.8, 3, 0.8), "wall")
label("Cover_Pillar_Label", (94, 3.4, -24), "pillar", 56)
box("Cover_CarBody", (104, 0.45, -25), (4.5, 0.9, 1.85), "blue")
box("Cover_CarCabin", (104.2, 1.175, -25), (2.2, 0.55, 1.6), "blue")
label("Cover_Car_Label", (104, 2.2, -25), "car: low cover (crouch, pop up over the roof)", 56)
box("Cover_Crate", (112, 0.6, -24), (1.2, 1.2, 1.2), "accent")
nodes.append('''[node name="CoverTargets" type="Node3D" parent="."]
''')
for name, x, z, props in [("CT_1", 88, -46, ""), ("CT_2", 95, -50, ""), ("CT_3", 101, -44, ""),
                          ("CT_4", 107, -52, ""), ("CT_5", 113, -47, ""), ("CT_Mover", 100, -56, "MoveAmplitude = 4.0\nMovePeriod = 5.0")]:
    nodes.append(f'''[node name="{name}" parent="CoverTargets" instance=ExtResource("5_target")]
position = Vector3({x}, 0, {z})
{props}
'''.replace("\\n", "\n"))

# Teleport targets for the dev console "tp" command (yaw 0 faces -Z)
nodes.append('''[node name="Teleports" type="Node3D" parent="."]
''')
for name, pos, yaw in [("spawn", (0, 0.05, 2), 0), ("speed_lane", (0, 0.05, -2), 0), ("slopes", (28, 0.05, 0), 0),
                       ("ledges", (-19, 0.05, -3), 0), ("stairs", (-19, 0.05, -19), 0), ("stairs_top", (-19, 2.1, -27), 0),
                       ("corridor", (0, 0.05, 11), 3.14159), ("tunnel", (0, 0.05, 31), 3.14159),
                       ("pillars", (26, 0.05, 10), 3.14159), ("scale_refs", (-10, 0.05, 2), 1.5708),
                       ("range", (62, 0.05, -12.5), 0), ("props", (61, 0.05, 2), 3.14159),
                       ("cover", (101, 0.05, -9), 0)]:
    nodes.append(f'''[node name="{name}" type="Marker3D" parent="Teleports" groups=["dev_teleport"]]
position = {v3(*pos)}
rotation = Vector3(0, {yaw}, 0)
''')

header = '''[gd_scene format=3]

[ext_resource type="Material" path="res://resources/materials/greybox_ground.tres" id="1_ground"]
[ext_resource type="Material" path="res://resources/materials/greybox_wall.tres" id="2_wall"]
[ext_resource type="Material" path="res://resources/materials/greybox_accent.tres" id="3_accent"]
[ext_resource type="Material" path="res://resources/materials/greybox_blue.tres" id="4_blue"]
[ext_resource type="PackedScene" path="res://scenes/range/ShootingTarget.tscn" id="5_target"]
[ext_resource type="PackedScene" path="res://scenes/props/Bottle.tscn" id="6_bottle"]
[ext_resource type="PackedScene" path="res://scenes/props/Can.tscn" id="7_can"]
[ext_resource type="PackedScene" path="res://scenes/props/Barrel.tscn" id="8_barrel"]
[ext_resource type="PackedScene" path="res://scenes/props/Crate.tscn" id="9_crate"]

[node name="TestMap" type="Node3D"]
'''
import re
body = "\n".join(re.sub(r"\n\n+", "\n", n).strip() + "\n" for n in nodes)
open("scenes/levels/TestMap.tscn", "w").write(header + "\n" + body.replace("\n[node", "\n\n[node"))
print(len(nodes), "nodes")
