"""Bake the Cycles court lighting for Godot PBR reflections; use on the untouched .blend."""
import bpy
import sys
from pathlib import Path
from mathutils import Vector

out = Path(sys.argv[sys.argv.index('--') + 1]); out.mkdir(parents=True, exist_ok=True)
scene = bpy.context.scene
camera = bpy.data.cameras.new('Court radiance capture')
camera.type = 'PANO'
camera.panorama_type = 'EQUIRECTANGULAR'
node = bpy.data.objects.new('Capture at arcade level', camera)
scene.collection.objects.link(node)
node.location = (0, 0, 4.2)
node.rotation_euler = Vector((0, 1, 0)).to_track_quat('-Z', 'Y').to_euler()
scene.camera = node
scene.render.engine = 'CYCLES'
scene.cycles.samples = 24
scene.cycles.use_denoising = True
try:
    cp = bpy.context.preferences.addons['cycles'].preferences
    cp.compute_device_type = 'OPTIX'; cp.refresh_devices()
    if any(d.type == 'OPTIX' for d in cp.devices):
        for d in cp.devices: d.use = d.type == 'OPTIX'
        scene.cycles.device = 'GPU'
except (RuntimeError, TypeError):
    pass
# No bloom, overlays, display transform or camera exposure in this linear HDR lookup.
scene.render.use_compositing = False
scene.render.use_sequencer = False
scene.render.resolution_x, scene.render.resolution_y = 1024, 512
scene.render.resolution_percentage = 100
scene.render.image_settings.file_format = 'OPEN_EXR'
scene.render.image_settings.color_mode = 'RGB'
scene.render.image_settings.color_depth = '16'
scene.render.filepath = str(out / 'court_radiance.exr')
bpy.ops.render.render(write_still=True)
