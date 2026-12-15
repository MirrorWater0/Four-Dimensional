"""Cycles lighting and materials for the battle camera. Operates on the in-memory bake scene."""
import math

import bpy
from mathutils import Vector


def point_at(obj, target):
    obj.rotation_euler = (Vector(target) - obj.location).to_track_quat("-Z", "Y").to_euler()


def import_choir(path):
    bpy.ops.import_scene.gltf(filepath=str(path))
    city = next(o for o in bpy.context.selected_objects if o.type == "MESH")
    mesh = city.data
    colors = mesh.color_attributes[0]
    # The modelling tool assigns one palette entry per triangle. Translate those
    # entries into physical materials so the towers participate in shadow and glossy rays.
    slots = {}
    for face in mesh.polygons:
        index = face.vertices[0] if colors.domain == "POINT" else face.loop_start
        tint = tuple(round(v, 3) for v in colors.data[index].color[:3])
        if tint not in slots:
            material = bpy.data.materials.new("Choir | " + str(tint))
            material.use_nodes = True
            surface = material.node_tree.nodes.get("Principled BSDF")
            brass = tint[0] > tint[2] * 1.18
            linear = tuple(v**2.2 for v in tint)
            surface.inputs["Base Color"].default_value = (*linear, 1)
            surface.inputs["Roughness"].default_value = 0.36 if brass else 0.59
            surface.inputs["Metallic"].default_value = 0.70 if brass else 0.0
            if tint[2] > 0.985:
                surface.inputs["Roughness"].default_value = 0.18
                # Vary the glow by cut so opposite faces remain distinct after denoising.
                surface.inputs["Emission Color"].default_value = (0.17, 0.43, 1.0, 1)
                geom = material.node_tree.nodes.new("ShaderNodeNewGeometry")
                facet = material.node_tree.nodes.new("ShaderNodeVectorMath")
                facet.operation = "DOT_PRODUCT"
                facet.inputs[1].default_value = (-0.75, -0.6, -0.28)
                material.node_tree.links.new(geom.outputs["Normal"], facet.inputs[0])
                strength = material.node_tree.nodes.new("ShaderNodeMath")
                strength.operation = "MAXIMUM"
                strength.inputs[1].default_value = 0.06
                material.node_tree.links.new(facet.outputs["Value"], strength.inputs[0])
                material.node_tree.links.new(strength.outputs[0], surface.inputs["Emission Strength"])
            elif tint[0] > 0.985:
                surface.inputs["Emission Color"].default_value = (1.0, 0.54, 0.20, 1)
                surface.inputs["Emission Strength"].default_value = 2.0
            slots[tint] = len(mesh.materials)
            mesh.materials.append(material)
        face.material_index = slots[tint]


def finish_paving():
    for material in bpy.data.materials:
        if not material.name.startswith("Court marble | slab"):
            continue
        tree = material.node_tree
        surface = tree.nodes.get("Principled BSDF")
        base = tuple(surface.inputs["Base Color"].default_value[:3])
        # The quarry veins follow one geological direction across independently cut slabs.
        coords = tree.nodes.new("ShaderNodeTexCoord")
        stretch = tree.nodes.new("ShaderNodeVectorMath")
        stretch.operation = "MULTIPLY"
        stretch.inputs[1].default_value = (0.21, 0.63, 0.28)
        tree.links.new(coords.outputs["Object"], stretch.inputs[0])
        noise = tree.nodes.new("ShaderNodeTexNoise")
        noise.inputs["Scale"].default_value = 1.45
        noise.inputs["Detail"].default_value = 5.0
        noise.inputs["Distortion"].default_value = 0.72
        tree.links.new(stretch.outputs[0], noise.inputs["Vector"])
        ramp = tree.nodes.new("ShaderNodeValToRGB")
        shades = [(0.0, 0.47), (0.48, 0.66), (0.511, 0.38), (0.522, 0.70), (1.0, 0.57)]
        gradient = ramp.color_ramp
        gradient.elements.remove(gradient.elements[1])
        for i, (position, scale) in enumerate(shades):
            stop = gradient.elements.new(position) if i else gradient.elements[0]
            stop.color = (*[v * scale for v in base], 1)
        tree.links.new(noise.outputs["Fac"], ramp.inputs[0])
        tree.links.new(ramp.outputs[0], surface.inputs["Base Color"])
        rough = surface.inputs["Roughness"].links[0].from_node
        rough.inputs[1].default_value = 0.14
        rough.inputs[2].default_value = 0.14


def light_court(scene, city_path):
    import_choir(city_path)
    finish_paving()
    sun = scene.objects["West | moonlight"]
    sun.location = (-46, 44, 25)
    point_at(sun, (0, 9, 0))
    sun.data.color = (0.53, 0.75, 1.0)
    sun.data.energy = 3.5
    sun.data.angle = math.radians(2.0)
    for name, power in [
        ("North | skylight", 540), ("West | warm grazing rim", 420),
        ("East | polar bounce", 530), ("Relic | raking gold on stone", 950),
        ("Relic | reflected light under the altar", 320),
    ]:
        scene.objects[name].data.energy = power
    pool = scene.objects["Relic | blue fissure light"].data
    pool.color = (0.49, 0.32, 1.0)
    pool.energy = 1200
    corona = bpy.data.lights.new("Eclipse | limb bounce", "AREA")
    corona.shape = "DISK"
    corona.size = 10.0
    corona.color = (0.45, 0.38, 1.0)
    corona.energy = 1850
    emitter = bpy.data.objects.new(corona.name, corona)
    scene.collection.objects.link(emitter)
    emitter.location = (0, 30.8, 16)
    point_at(emitter, (0, 26, 0))
    emitter.visible_glossy = False

    slit = bpy.data.lights.new("West arcade | raking daylight", "SPOT")
    slit.color = (1.0, 0.69, 0.42)
    slit.energy = 82000
    slit.spot_size = math.radians(26)
    slit.spot_blend = 0.55
    slit.shadow_soft_size = 0.46
    clerestory = bpy.data.objects.new(slit.name, slit)
    scene.collection.objects.link(clerestory)
    clerestory.location = (-18.5, 17, 14.4)
    point_at(clerestory, (0.5, 3.5, 0))
    clerestory.visible_glossy = False

    # Start the aerosol beyond the actors. Pillars break up the backlight inside it.
    bpy.ops.mesh.primitive_cube_add(size=2, location=(0, 48, 21))
    air = bpy.context.object
    air.name = "Nave | illuminated air"
    air.scale = (78, 55, 23)
    medium = bpy.data.materials.new("Gallery | silver dust")
    medium.use_nodes = True
    tree = medium.node_tree
    tree.nodes.remove(tree.nodes.get("Principled BSDF"))
    dust = tree.nodes.new("ShaderNodeVolumeScatter")
    dust.inputs["Color"].default_value = (0.71, 0.79, 0.94, 1)
    dust.inputs["Density"].default_value = 0.0034
    dust.inputs["Anisotropy"].default_value = 0.48
    tree.links.new(dust.outputs[0], tree.nodes.get("Material Output").inputs["Volume"])
    air.data.materials.append(medium)
    scene.view_settings.look = "AgX - Medium High Contrast"
    scene.view_settings.exposure = -0.50
