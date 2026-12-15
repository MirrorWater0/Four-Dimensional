"""Bake bounced light on the court. Direct light and cast shadows render in Godot."""
import math
import sys
from pathlib import Path

import bpy
from mathutils import Vector

output = Path(sys.argv[sys.argv.index("--") + 1])
output.mkdir(parents=True, exist_ok=True)
scene = bpy.context.scene
scene.frame_set(scene.frame_start)
scene.render.engine = "CYCLES"
scene.cycles.samples = 48
scene.cycles.max_bounces = 5
scene.cycles.diffuse_bounces = 3
scene.cycles.use_denoising = False

try:
    prefs = bpy.context.preferences.addons["cycles"].preferences
    prefs.compute_device_type = "OPTIX"
    prefs.refresh_devices()
    if any(device.type == "OPTIX" for device in prefs.devices):
        for device in prefs.devices:
            device.use = device.type == "OPTIX"
        scene.cycles.device = "GPU"
except (TypeError, RuntimeError):
    pass

# The source file retains its presentation lighting. For the bake, use the stage key
# and the two deep spotlights. These coordinates are the Godot transforms in Blender Z-up.
def set_stage_spot(name, location, aim, energy, color, angle, softness):
    light = bpy.data.lights.new(name, "SPOT")
    light.energy = energy
    light.color = color
    light.spot_size = math.radians(angle * 2)
    light.spot_blend = 0.24
    light.shadow_soft_size = softness
    obj = bpy.data.objects.new(name, light)
    scene.collection.objects.link(obj)
    obj.location = location
    obj.rotation_euler = (Vector(aim) - obj.location).to_track_quat("-Z", "Y").to_euler()


for obj in scene.objects:
    if obj.type != "LIGHT":
        continue
    if obj.name.startswith("West | warm grazing rim"):
        obj.hide_render = True
    elif obj.name.startswith(("West | moonlight", "North | skylight", "East | polar bounce")):
        obj.data.energy *= 0.34
    elif obj.name.startswith("Relic | raking gold"):
        obj.data.energy *= 0.47

set_stage_spot("Stage key", (-18.6, -5.1, 16.6), (1.5, 8.2, 0), 2350, (1, .77, .57), 41, .24)
set_stage_spot("West gallery shaft", (-9.8, 39.7, 13.6), (-4.9, 42.5, 0), 240, (1, .64, .36), 10.2, .21)
set_stage_spot("East choir shaft", (14.6, 57.5, 18.3), (9.7, 60.5, 0), 360, (.39, .60, 1), 8.5, .25)

# The UV chart shares the world bounds in CourtMarble.gdshader. Keep a single receiver
# above the paving and keep animated fragments and fog out of the permanent shadows.
for obj in scene.objects:
    if obj.type != "MESH":
        continue
    group = obj.users_collection[0].name[:2]
    if group in ("03", "06") or obj.name.startswith(("Reflecting court |", "Meridian pavement |", "BeamHeart")):
        obj.hide_render = True

mesh = bpy.data.meshes.new("Court irradiance receiver")
mesh.from_pydata([(-42, -26, .024), (42, -26, .024), (42, 66, .024), (-42, 66, .024)], [], [(0, 1, 2, 3)])
uv = mesh.uv_layers.new(name="Court coordinates")
for index, point in enumerate(((0, 0), (1, 0), (1, 1), (0, 1))):
    uv.data[index].uv = point
receiver = bpy.data.objects.new(mesh.name, mesh)
scene.collection.objects.link(receiver)

material = bpy.data.materials.new("White diffuse receiver")
material.use_nodes = True
tree = material.node_tree
tree.nodes.clear()
diffuse = tree.nodes.new("ShaderNodeBsdfDiffuse")
diffuse.inputs["Color"].default_value = (1, 1, 1, 1)
surface = tree.nodes.new("ShaderNodeOutputMaterial")
tree.links.new(diffuse.outputs[0], surface.inputs["Surface"])
image = bpy.data.images.new("Court floor irradiance", 768, 832, alpha=False, float_buffer=True)
target = tree.nodes.new("ShaderNodeTexImage")
target.image = image
tree.nodes.active = target
mesh.materials.append(material)

bpy.ops.object.select_all(action="DESELECT")
receiver.select_set(True)
bpy.context.view_layer.objects.active = receiver
bpy.ops.object.bake(type="DIFFUSE", pass_filter={"INDIRECT"}, margin=0)
image.filepath_raw = str(output / "court_irradiance.exr")
image.file_format = "OPEN_EXR"
image.save()
print("Baked court floor indirect illumination:", image.filepath_raw, flush=True)
