"""Use the stage's packed height and roughness data on Blender marble."""
from pathlib import Path

import bpy


TEXTURE = Path(__file__).resolve().parents[2] / 'asset/Environment/AstralSanctum/Realtime/Fields/marble_fields.png'
TILE_SIZE = 3.2


def apply_relief(material, polished=False):
    tree = material.node_tree
    surface = next(node for node in tree.nodes if node.type == 'BSDF_PRINCIPLED')
    texture = tree.nodes.new('ShaderNodeTexImage')
    texture.label = 'Stone grain and shallow pits'
    image = bpy.data.images.get('Sanctum Marble Relief')
    if image is None:
        image = bpy.data.images.load(str(TEXTURE))
        image.name = 'Sanctum Marble Relief'
        image.colorspace_settings.name = 'Non-Color'
        image.pack()
    texture.image = image
    texture.projection = 'BOX'
    texture.projection_blend = 0.22
    texture.extension = 'REPEAT'

    coords = tree.nodes.new('ShaderNodeTexCoord')
    mapping = tree.nodes.new('ShaderNodeVectorMath')
    mapping.operation = 'SCALE'
    mapping.inputs['Scale'].default_value = 1 / TILE_SIZE
    tree.links.new(coords.outputs['Object'], mapping.inputs[0])
    tree.links.new(mapping.outputs['Vector'], texture.inputs['Vector'])
    channels = tree.nodes.new('ShaderNodeSeparateColor')
    tree.links.new(texture.outputs['Color'], channels.inputs[0])

    bump = tree.nodes.new('ShaderNodeBump')
    bump.inputs['Strength'].default_value = 0.22 if polished else 0.65
    bump.inputs['Distance'].default_value = 0.0012 if polished else 0.041
    tree.links.new(channels.outputs['Green' if polished else 'Red'], bump.inputs['Height'])
    tree.links.new(bump.outputs['Normal'], surface.inputs['Normal'])

    # Pits catch broader highlights. The polished floor only has fine gloss variation.
    roughness = tree.nodes.new('ShaderNodeMath')
    roughness.operation = 'MULTIPLY_ADD'
    roughness.inputs[1].default_value = 0.020 if polished else 0.14
    roughness.inputs[2].default_value = surface.inputs['Roughness'].default_value - (0.010 if polished else 0.0)
    tree.links.new(channels.outputs['Green' if polished else 'Blue'], roughness.inputs[0])
    tree.links.new(roughness.outputs[0], surface.inputs['Roughness'])

    for node, x, y in [(coords, -1220, 90), (mapping, -1010, 90), (texture, -800, 90),
                       (channels, -560, 90), (bump, -340, 90), (roughness, -340, -170)]:
        node.location = (x, y)


if __name__ == '__main__':
    for material in bpy.data.materials:
        if material.use_nodes and 'marble' in material.name.casefold():
            apply_relief(material, polished=material.name.startswith('Court marble | slab '))
