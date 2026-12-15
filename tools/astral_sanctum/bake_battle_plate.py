"""Render the fixed battle or standalone camera with Blender's display transform."""
import math
import re
import sys
from runpy import run_path
from pathlib import Path

import bpy
from mathutils import Matrix, Vector

arguments = sys.argv[sys.argv.index("--") + 1:]
output = Path(arguments[0])
output.mkdir(parents=True, exist_ok=True)
root = Path(__file__).resolve().parents[2]
standalone = "--standalone" in arguments
cinematic = "--cinematic" in arguments
study = cinematic and "--study" in arguments
if cinematic and standalone:
    raise ValueError("The cinematic rig is composed for StageCamera.")
scene_path = "asset/Environment/AstralSanctum/AstralSanctum.tscn" if standalone else "battle/Battle.tscn"
scene_text = (root / scene_path).read_text(encoding="utf-8")


def node_properties(name):
    return re.search(rf'(?m)^\[node name="{name}" [^\r\n]+\]\r?\n([\s\S]*?)(?=^\[|\Z)', scene_text)[1]


camera = node_properties("HeroCamera" if standalone else "StageCamera")
if standalone:
    # Keep the camera's horizontal FOV and cover common landscape window ratios.
    width, height = 1920, 1440
else:
    viewport = node_properties("SanctumViewport")
    width, height = map(int, re.search(r"size = Vector2i\((\d+), (\d+)\)", viewport).groups())
transform = list(map(float, re.search(r"transform = Transform3D\(([^)]+)\)", camera)[1].split(",")))
fov = math.radians(float(re.search(r"fov = ([\d.]+)", camera)[1]))
keep_width = re.search(r"keep_aspect = (\d+)", camera)[1] == "0"
godot_to_blender = Matrix(((1, 0, 0), (0, 0, -1), (0, 1, 0)))
basis = Matrix((transform[:3], transform[3:6], transform[6:9])).transposed()
camera_world = (godot_to_blender @ basis).to_4x4()
camera_world.translation = godot_to_blender @ Vector(transform[9:12])

scene = bpy.context.scene
scene.frame_set(scene.frame_start)
scene.camera.matrix_world = camera_world
scene.camera.data.sensor_fit = "HORIZONTAL" if keep_width else "VERTICAL"
sensor_size = scene.camera.data.sensor_width if keep_width else scene.camera.data.sensor_height
scene.camera.data.lens = sensor_size / (2.0 * math.tan(fov * 0.5))
scene.camera.data.shift_x = 0.0
scene.camera.data.shift_y = 0.0

# The matching Godot world still draws these moving elements, depth-tested against the court.
for obj in scene.objects:
    group = obj.users_collection[0].name[:2]
    if group == "03" or obj.name.startswith(("BeamHeart", "RelicDebris", "DriftRaft", "Flux", "Aether | localized corona")):
        # The Godot reflection camera draws these once, along with the moving actors.
        obj.hide_render = True

# Keep the two live, deeper shafts connected to pools of light on the baked masonry.
for name, location, aim, tint, power, half_angle in (
    ("West gallery pool", (-9.8, 39.7, 13.6), (-4.9, 42.5, 0), (1, .64, .36), 65, 10.2),
    ("East choir pool", (14.6, 57.5, 18.3), (9.7, 60.5, 0), (.39, .60, 1), 112, 8.5),
):
    spot = bpy.data.lights.new(name, "SPOT")
    spot.color = tint
    spot.energy = power
    spot.spot_size = math.radians(2.0 * half_angle)
    spot.spot_blend = 0.58
    spot.shadow_soft_size = 0.29
    lamp = bpy.data.objects.new(name, spot)
    scene.collection.objects.link(lamp)
    lamp.location = location
    lamp.rotation_euler = (Vector(aim) - lamp.location).to_track_quat("-Z", "Y").to_euler()

scene.render.engine = "CYCLES"
if cinematic:
    rig = run_path(str(Path(__file__).with_name("court_photography.py")))
    rig["light_court"](scene, output / "ChoirCity.glb")
scene.cycles.samples = 72
scene.cycles.use_denoising = True
try:
    prefs = bpy.context.preferences.addons["cycles"].preferences
    prefs.compute_device_type = "OPTIX"
    prefs.refresh_devices()
    if any(device.type == "OPTIX" for device in prefs.devices):
        for device in prefs.devices:
            device.use = device.type == "OPTIX"
        scene.cycles.device = "GPU"
except (RuntimeError, TypeError):
    pass
scene.render.resolution_x = width
scene.render.resolution_y = height
scene.render.resolution_percentage = 100
if study:
    scene.cycles.samples = 10
    scene.render.resolution_percentage = 47
scene.render.image_settings.file_format = "PNG"
scene.render.image_settings.color_mode = "RGB"
scene.render.image_settings.color_depth = "8"
plate_name = "standalone_plate.png" if standalone else "battle_plate.png"
if cinematic:
    plate_name = "cinema_study.png" if study else "battle_plate_cinema.png"
scene.render.filepath = str(output / plate_name)
if "--paint-guides-only" not in arguments:
    bpy.ops.render.render(write_still=True)

if not standalone and not cinematic:
    # The paintover needs the actual pillar silhouette, not a matte traced on an old plate.
    import numpy as np
    from bpy_extras.object_utils import world_to_camera_view

    front = [scene.objects[f"Nave 1 | {wing} clustered pier"] for wing in ("West", "East")]
    # Cast the west pier onto the paving along the art-directed raking light. The
    # guide is a silhouette only; the colour / contact and penumbra are added in paint.
    west = front[0]
    west.data.calc_loop_triangles()
    projected = []
    for vertex in west.data.vertices:
        point = west.matrix_world @ vertex.co
        floor_point = Vector((point.x + 1.01 * point.z, point.y - 1.12 * point.z, .025))
        uv = world_to_camera_view(scene, scene.camera, floor_point)
        projected.append((uv.x * width, (1.0 - uv.y) * height))
    triangles = [tuple(tri.vertices) for tri in west.data.loop_triangles]
    np.savez_compressed(output / "pier_shadow.npz", xy=np.float32(projected), tri=np.int32(triangles))

    for obj in scene.objects:
        if obj.type == "MESH" and obj not in front:
            obj.hide_render = True
    scene.render.film_transparent = True
    scene.render.use_compositing = False
    scene.render.image_settings.color_mode = "RGBA"
    scene.cycles.samples = 4
    scene.cycles.use_denoising = False
    scene.render.filepath = str(output / "front_pier_matte.png")
    bpy.ops.render.render(write_still=True)
