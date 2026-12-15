"""Blender 4.5: blender -b -P tools/art_source/voyage_prism/build.py"""
from math import sin, cos, tau, radians
from pathlib import Path
import bpy
from mathutils import Euler, Vector

here = Path(__file__).resolve().parent
out = here.parents[2] / 'asset/UI/VoyagePrism/VoyagePrism.glb'
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.preferences.filepaths.save_version = 0

def material(name, color, metal, rough):
    m = bpy.data.materials.new(name); m.diffuse_color = (*color, 1); m.use_nodes = True
    bs = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    for key, value in [('Base Color', (*color, 1)), ('Metallic', metal), ('Roughness', rough)]: bs.inputs[key].default_value = value
    return m
ice = material('Optical quartz | IOR 1.54', (.945, .983, 1.0), 0, .042)
bs = next(n for n in ice.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
bs.inputs['Transmission Weight'].default_value = 1.0
bs.inputs['IOR'].default_value = 1.54
silver = material('Brushed platinum', (.46, .58, .62), .72, .29)
brass = material('Pale electrum', (.69, .47, .22), .68, .24)
def group(name):
    o = bpy.data.objects.new(name, None); bpy.context.collection.objects.link(o); return o
stones = group('Mineral'); halo = group('Meridian'); dial = group('Caliper')
def mesh(name, vs, fs, mat, parent):
    me = bpy.data.meshes.new(name); me.from_pydata(vs, [], fs); me.update(); o = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(o); me.materials.append(mat); o.parent = parent; return o

def cut_quartz(name, parent, outline, lower, upper, base, tip):
    # Two oblique cleavage planes bound straight prism walls; the offset end
    # points create unequal, optically flat crown and pavilion facets.
    n=len(outline)
    verts=[(x,y,h+sx*x+sy*y) for h,sx,sy in (lower,upper) for x,y in outline]
    verts.extend([base,tip]); faces=[]
    for i in range(n):
        j=(i+1)%n
        faces.extend([(i,j,n+j,n+i),(2*n,j,i),(n+i,n+j,2*n+1)])
    return mesh(name,verts,faces,ice,parent)

def quartz_blank():
    outline=[(.55*cos(tau*i/6),.45*sin(tau*i/6)) for i in range(6)]
    return cut_quartz('Quartz_Spire', stones, outline, (-.87,.19,-.12),
                      (1.06,-.40,.17), (-.12,.07,-1.86), (.24,-.09,1.86))

# An asymmetric fan with a common root. In plan view the fore and rear stones
# sit on different axes so the silhouette does not collapse when it turns.
blank=quartz_blank()
def place(name, pos, angles, size):
    obj=blank if name=='Quartz_Spire' else blank.copy()
    if obj!=blank: bpy.context.collection.objects.link(obj)
    obj.name=name; obj.location=pos; obj.rotation_euler=tuple(radians(a) for a in angles); obj.scale=(size,)*3
place('Quartz_Spire', (.04,.09,.10), (3,9,13), 1.02)
place('Quartz_Wing', (-.49,.13,-.34), (-15,-27,9), .77)
place('Quartz_Lance', (.49,-.03,-.51), (9,37,-18), .64)
place('Quartz_Fore', (-.18,-.42,-.76), (36,-12,8), .47)
place('Quartz_Spur', (.20,.41,-.79), (-39,16,-11), .41)
# Detached splinters are broken wedges, not scaled copies of the spire.
# Their authored centers remain separated from the crown and menu lettering.
splinters=group('Splinters')
def chip(name, corners, base, tip, location, angles, scale):
    obj=cut_quartz(name,splinters,corners,(-.18,.32,.13),(.20,-.27,.18),base,tip)
    obj.location=location; obj.rotation_euler=tuple(radians(a) for a in angles); obj.scale=(scale,)*3
blade=[(.24,-.04),(.05,.13),(-.21,.065),(-.13,-.14),(.14,-.13)]
flake=[(.34,-.02),(.09,.10),(-.28,.09),(-.19,-.075),(.20,-.09)]
chip('A_Splinter',blade,(-.09,.03,-.56),(.18,-.02,.61),(-1.23,.04,1.06),(4,-26,-17),.44)
chip('B_Flake',flake,(-.24,-.01,-.27),(.23,.04,.39),(-1.49,.13,.73),(15,24,46),.21)
chip('C_Sliver',flake,(-.19,.01,-.42),(.24,.01,.58),(1.10,-.13,1.09),(-16,33,12),.34)
chip('D_Chip',blade,(-.15,0,-.36),(.12,0,.39),(1.45,.14,-.66),(28,42,-19),.35)
chip('E_Fleck',flake,(-.12,0,-.32),(.20,0,.45),(-.94,-.17,-1.46),(-21,-35,30),.20)
# Each instrument is one mesh; stepped open rails, calibration notches and index diamonds.
def instrument(name, parent, radius, tilt, ranges, ticks, metal):
    v=[]; f=[]; matids=[]; rot=Euler(tuple(radians(a) for a in tilt)).to_matrix()
    def V(a,r,z): return tuple(rot @ Vector((cos(a)*r,sin(a)*r,z)))
    def strip(a,b,ri,ro,z,thick,n,mi):
        start=len(v)
        for i in range(n+1):
            t=a+(b-a)*i/n; v.extend([V(t,ro,z+thick),V(t,ri,z+thick),V(t,ri,z-thick),V(t,ro,z-thick)])
        for i in range(n):
            j=start+i*4
            for k in range(4):
                p=(k+1)%4; f.append((j+k,j+4+k,j+4+p,j+p));matids.append(mi)
        f.extend([tuple(range(start,start+4)),tuple(range(start+4*n+3,start+4*n-1,-1))]);matids.extend([mi,mi])
    for aa,bb in ranges: strip(radians(aa),radians(bb),radius-.013,radius+.013,0,.009,max(3,int((bb-aa)/3)),0)
    for i in ticks:
        a=radians(i); major=i%30==0; strip(a-.005,a+.005,radius+.022,radius+(.115 if major else .06),0,.009,1,1 if major else 0)
    o=mesh(name,v,f,metal,parent);o.data.materials.append(brass)
    for poly,mi in zip(o.data.polygons,matids):poly.material_index=mi
instrument('Meridian_Segments',halo,1.97,(12,20,-13),[(-80,57),(62,101),(119,246)],range(125,236,5),silver)
instrument('Sextant_Scale',dial,1.59,(69,-18,13),[(4,107),(142,218),(251,301)],range(12,103,6),brass)
# Show the editable master as a specimen when opened in Blender.
for area in bpy.context.screen.areas:
    if area.type=='VIEW_3D':
        space=area.spaces.active; space.region_3d.view_rotation=Euler((radians(82),0,0)).to_quaternion();space.region_3d.view_distance=6.6; space.shading.type='MATERIAL'; space.overlay.show_overlays=False
bpy.ops.wm.save_as_mainfile(filepath=str(here/'VoyagePrism.blend'),compress=True)
bpy.ops.export_scene.gltf(filepath=str(out),export_format='GLB',export_apply=True,export_animations=False,export_cameras=False,export_lights=False)
