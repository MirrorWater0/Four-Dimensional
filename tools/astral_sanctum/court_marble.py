"""Ivory marble for the editable court. Keep RT slot numbering stable on export."""
from pathlib import Path
from runpy import run_path

import bpy

SLABS = [(0.64,0.59,0.51), (0.69,0.64,0.55), (0.62,0.60,0.55),
         (0.67,0.63,0.56), (0.61,0.58,0.52)]
SLAB_ROUGHNESS = 0.13
apply_relief = run_path(str(Path(__file__).with_name('stone_relief.py')))['apply_relief']

def dress(m, index=None):
    joint = index is None
    base = (0.095,0.089,0.081) if joint else SLABS[index]
    m.name = 'Limestone mortar' if joint else f'Court marble | slab {index:02d}'
    m.diffuse_color = (*base, 1); m.use_nodes = True
    t=m.node_tree; t.nodes.clear()
    def node(kind,x,y):
        n=t.nodes.new(kind); n.location=(x,y); return n
    def link(a, out, b, inp): t.links.new(a.outputs[out],b.inputs[inp])
    surface=node('ShaderNodeBsdfPrincipled',180,60); out=node('ShaderNodeOutputMaterial',490,60)
    link(surface,0,out,'Surface'); surface.inputs['Base Color'].default_value=(*base,1)
    surface.inputs['Metallic'].default_value=0; surface.inputs['Roughness'].default_value=0.74 if joint else SLAB_ROUGHNESS
    surface.inputs['IOR'].default_value=1.49
    if not joint:
        apply_relief(m, polished=True)
    return m

if __name__=='__main__':
    mats=list(bpy.data.materials); panels=sorted((m for m in mats if m.name.startswith(('Obsidian', 'Court marble | slab '))),key=lambda m:m.name)
    joint=next(m for m in mats if m.name.startswith(('Wet basalt', 'Limestone mortar')))
    if len(panels)!=len(SLABS):raise ValueError('Expected five court panels')
    for i,m in enumerate(panels):dress(m,i)
    dress(joint);bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=bpy.data.filepath,compress=True)
