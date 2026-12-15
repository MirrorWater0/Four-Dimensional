import bpy,sys
from pathlib import Path
from runpy import run_path
out=Path(sys.argv[sys.argv.index('--')+1]);out.mkdir(parents=True, exist_ok=True)
S=bpy.context.scene;S.render.engine='CYCLES';S.cycles.samples=1;S.render.bake.margin=8;S.render.bake.use_clear=True
S.frame_set(S.frame_start)
try:
    cp=bpy.context.preferences.addons['cycles'].preferences;cp.compute_device_type='OPTIX';cp.refresh_devices()
    if any(d.type=='OPTIX' for d in cp.devices):
        for d in cp.devices:d.use=d.type=='OPTIX'
        S.cycles.device='GPU'
except Exception:pass
rocks_only = '--floating-rocks-only' in sys.argv
rocks = run_path(str(Path(__file__).with_name('fractured_floatstone.py')))['rebuild_floating'](S)
meshes = rocks if rocks_only else [o for o in S.objects if o.type == 'MESH']
def bake(o,name,w,h,raw=False):
    bpy.ops.object.select_all(action='DESELECT');o.select_set(True);bpy.context.view_layer.objects.active=o;t=o.active_material.node_tree
    if raw:
        pp=next(n for n in t.nodes if n.type=='BSDF_PRINCIPLED');base=pp.inputs['Base Color'].links[0].from_socket;em=t.nodes.new('ShaderNodeEmission');t.links.new(base,em.inputs[0]);t.links.new(em.outputs[0],next(n for n in t.nodes if n.type=='OUTPUT_MATERIAL').inputs[0]);
    im=bpy.data.images.new(name,w,h,alpha=False,float_buffer=True);tex=t.nodes.new('ShaderNodeTexImage');tex.image=im;t.nodes.active=tex
    bpy.ops.object.bake(type='EMIT');im.filepath_raw=str(out/(name+'.exr'));im.file_format='OPEN_EXR';im.save();print('BAKED',name,flush=True)
if not rocks_only and not {'--reuse-sky-atlases','--reuse-firmament'}.intersection(sys.argv):
    sky = next(o for o in meshes if 'continuous cloud vault' in o.name)
    bake(sky,'firmament',3072,1536)
if not rocks_only and '--reuse-sky-atlases' not in sys.argv:
    globe = next(o for o in meshes if 'lithosphere' in o.name)
    bake(globe,'lithosphere',1536,768,True)
# Store local geometric visibility in COLOR_0; no lightmap UVs, screen-space history or
# per-frame ray casts. This is contact AO, not baked direct lighting. Do not include fog
# cards or moving bodies in the occluder mesh (they would permanently stamp false shadows).
def bake_architecture_visibility():
    from math import sqrt, sin, cos, pi
    from mathutils import Vector
    from mathutils.bvhtree import BVHTree
    from array import array
    architecture=[o for o in meshes if o.users_collection[0].name[:2] in ('01','02','05')
                  or 'stylobate' in o.name]
    fixed=[o for o in architecture if o.name != 'BeamHeart']
    verts=[]; faces=[]
    for o in fixed:
        offset=len(verts); world=o.matrix_world
        verts.extend(world @ v.co for v in o.data.vertices)
        o.data.calc_loop_triangles()
        faces.extend(tuple(offset+k for k in tri.vertices) for tri in o.data.loop_triangles)
    # Analytic court plane: includes ground contact, but never intersect the receiving structures themselves twice.
    base=len(verts); verts.extend([(-90,-80,0),(90,-80,0),(90,90,0),(-90,90,0)])
    faces.extend([(base,base+1,base+2),(base,base+2,base+3)])
    tree=BVHTree.FromPolygons(verts,faces,all_triangles=True);del verts,faces
    N=16; disk=[]
    for j in range(N):
        u=(j+.5)/N; angle=j*pi*(3-sqrt(5))
        disk.append((sqrt(u)*cos(angle),sqrt(u)*sin(angle),sqrt(1-u)))
    count=0
    for o in fixed:
        mesh=o.data; world=o.matrix_world; normal_matrix=world.to_3x3().inverted_safe().transposed()
        colors=array('f'); cache={}; radius=1.1
        for vert in mesh.vertices:
            point=world @ vert.co; n=(normal_matrix @ vert.normal).normalized()
            key=tuple(round(v,2) for v in (*point,*n)); occ=cache.get(key)
            if occ is None:
                tangent=n.cross(Vector((0,0,1) if abs(n.z)<.9 else (0,1,0))).normalized(); bitangent=n.cross(tangent)
                origin=point+.018*n; blocked=0.0
                for x,y,z in disk:
                    direction=tangent*x+bitangent*y+n*z
                    hit=tree.ray_cast(origin,direction,radius)[3]
                    if hit is not None: blocked+=(1.0-hit/radius)**2
                occ=max(.16,1.0-blocked/N);cache[key]=occ
            colors.extend((occ,occ,occ,1.0))
        layer=mesh.color_attributes.new(name='SanctumAO',type='FLOAT_COLOR',domain='POINT')
        layer.data.foreach_set('color',colors);count+=len(mesh.vertices)
    print('BAKED local visibility:',len(fixed),'static meshes,',count,'vertices',flush=True)
if not rocks_only:
    bake_architecture_visibility()
keys={'01 |':'Basalt','02 |':'Slate','03 |':'Ash','04 |':'Electrum','05 |':'Gold','06 |':'Lapis','07 |':'Argent','Court marble':'Mirror','Limestone mortar':'Grout','Obsidian':'Mirror','Wet basalt':'Grout','Inlay • champagne':'Amber','Inlay • opal':'Opal','Aether • azure':'Azure','Aether • ionized':'Violet','Aether • white':'Core','Cold star':'Stars','The eclipse':'Planet','Atmosphere |':'Sky','Low cloud':'Cloud','Bloom veil | polar':'BeamHaze','Bloom veil | distant':'GateHaze','Corona | violet':'HaloViolet','Corona | rose':'HaloRose','Votive |':'HaloBlue','Gate |':'Daybreak'}
keys.update({'Reliquary • ivory':'IvoryMarble','Reliquary • pearl':'PearlMarble','Reliquary • candlelight':'SanctumLight'})
keys['Fracture | weathered stone'] = 'FracturedRock'
parents={};mats={}
for o in meshes:
    if 'billowing cell' in o.name:bpy.data.objects.remove(o,do_unlink=True);continue
    for slot in o.material_slots:
        old=slot.material.name;key=next((v for k,v in keys.items() if old.startswith(k)),None)
        if not key:raise ValueError(old)
        if key=='Mirror':key+=old[-2:]
        if key not in mats:
            m=bpy.data.materials.new('RT_'+key);m.diffuse_color=slot.material.diffuse_color;m.use_backface_culling=False;mats[key]=m
        slot.material=mats[key]
    if key in ['Cloud','BeamHaze','GateHaze','HaloViolet','HaloRose','HaloBlue','Daybreak']:
        me=o.data;uv=me.uv_layers.new(name='GradientUV');xs=[v.co.x for v in me.vertices];zs=[v.co.z for v in me.vertices];
        for l in me.loops:
            p=me.vertices[l.vertex_index].co;uv.data[l.index].uv=((p.x-min(xs))/(max(xs)-min(xs)),(p.z-min(zs))/(max(zs)-min(zs)))
    c=o.users_collection[0].name[:2];groups={'01':'Nave','02':'Orrery','03':'WorldAndFlux','04':'Court','05':'Cloisters','06':'Atmosphere'}
    if c not in parents:
        par=bpy.data.objects.new(groups[c],None);S.collection.objects.link(par);parents[c]=par
    o.parent=parents[c]
bpy.ops.object.select_all(action='DESELECT')
for o in (meshes + list(parents.values()) if rocks_only else S.objects):
    if o.type in ['MESH','EMPTY']:o.select_set(True)
bpy.ops.export_scene.gltf(filepath=str(out/'Geometry.glb'),export_format='GLB',use_selection=True,export_yup=True,export_animations=False,export_cameras=False,export_lights=False,export_tangents=False,export_vertex_color='NAME',export_vertex_color_name='SanctumAO',export_all_vertex_colors=False);print('EXPORTED REALTIME GEOMETRY',flush=True)
