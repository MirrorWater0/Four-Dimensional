"""Cut a flat-capped aisle mesh into a ruined pier. All dimensions are local scene units.

Split the dressed stone, insets and ribs at the same cuts. Cap stone solids with
new planar faces; open ornamental ribbons are trimmed but never span a missing bite.
"""
from collections import defaultdict
from math import cos, sin, radians
import random

from itertools import combinations

import bpy
import bmesh
from mathutils import Matrix, Vector

EPS = 1e-6


def split_face(points, normal, limit):
    """Clip one face to both sides of n.p = d, recording the cut segment."""
    ds = [normal.dot(v) - limit for v in points]
    if max(ds) <= EPS:
        return points, [], None
    if min(ds) >= -EPS:
        return [], points, None
    inside, outside, cut = [], [], []
    for i, a in enumerate(points):
        b = points[(i+1) % len(points)]; da, db = ds[i], ds[(i+1) % len(points)]
        if da <= EPS: inside.append(a)
        if da >= -EPS: outside.append(a)
        if abs(da) <= EPS: cut.append(a)
        if (da < -EPS and db > EPS) or (da > EPS and db < -EPS):
            v = a.lerp(b, da/(da-db)); inside.append(v); outside.append(v); cut.append(v)
    return inside, outside, (cut[0], cut[-1]) if len(cut) >= 2 else None


def key(p):
    return tuple(round(v, 5) for v in p)


def lids(segments, normal):
    # Each call handles one original mesh island. Do not weld the stone core to
    # the separate inlay and then try to cap several overlapping loops as one.
    neighbours = defaultdict(set); coords = {}
    for a,b in segments:
        x,y = key(a),key(b)
        if x == y: continue
        coords[x]=a;coords[y]=b;neighbours[x].add(y);neighbours[y].add(x)
    while neighbours:
        start=next(iter(neighbours)); group={start}; stack=[start]
        while stack:
            for v in neighbours[stack.pop()]-group: group.add(v);stack.append(v)
        adj={k:neighbours.pop(k) for k in group}
        if len(group)<3 or any(len(v)!=2 for v in adj.values()):continue
        ring=[start];last=None;v=start
        while True:
            u=next(k for k in sorted(adj[v]) if k!=last)
            if u==start:break
            ring.append(u);last,v=v,u
        loop=[coords[k] for k in ring];n=Vector((0,0,0))
        for j,a in enumerate(loop):n+=(a-loop[0]).cross(loop[(j+1)%len(loop)]-loop[0])
        if n.length_squared<1e-12:continue
        if n.dot(normal)<0:loop.reverse()
        yield loop


def clip(faces, plane, exposed):
    n,d=plane; inside=[];outside=[];segments=[]
    for points,material,smooth,cut in faces:
        a,b,seg=split_face(points,n,d)
        if len(a)>2:inside.append((a,material,smooth,cut))
        if len(b)>2:outside.append((b,material,smooth,cut))
        if seg is not None:segments.append(seg)
    if inside and outside:
        for loop in lids(segments,n):inside.append((loop,exposed,False,True))
    return inside,outside


def subtract(island, planes, stone):
    # Keep external patches from each split. Intermediate lids are temporary;
    # only those INSIDE the complete cutter form the exposed fracture facets.
    pending=[(p,m,s,False) for p,m,s,_ in island]; kept=[]
    for plane in planes:
        pending,out=clip(pending,plane,stone)
        kept.extend(f for f in out if not f[3])
        if not pending:return island
    kept.extend((p[::-1],m,False,False) for p,m,_,cut in pending if cut)
    return kept


def carve_solid(faces, cutters, materials, h, r):
    """Use exact solid subtraction on the load-bearing core, including its interior faces."""
    scene = bpy.context.scene
    vertices, indices, polygons = [], {}, []
    for points, *_ in faces:
        ids = []
        for v in points:
            k = key(v)
            if k not in indices: indices[k] = len(vertices); vertices.append(v)
            ids.append(indices[k])
        polygons.append(ids)
    body = bpy.data.meshes.new('Core under construction'); body.from_pydata(vertices, [], polygons)
    for m in materials: body.materials.append(m)
    for face, (_, material, smooth, _) in zip(body.polygons, faces):
        face.material_index = material; face.use_smooth = smooth
    ob = bpy.data.objects.new('Stone core workpiece', body); scene.collection.objects.link(ob)
    bounds = [(Vector(n), d) for n, d in [((1,0,0),3*r),((-1,0,0),3*r),((0,1,0),3*r),
                                          ((0,-1,0),3*r),((0,0,1),h+4*r),((0,0,-1),r)]]
    tools = []
    try:
        for shape, material in cutters:
            planes = bounds + shape
            positions = {}
            for triple in combinations(planes, 3):
                matrix = Matrix([tuple(n) for n,d in triple]); det = matrix.determinant()
                if abs(det)<1e-8: continue
                v = matrix.inverted() @ Vector([d for n,d in triple])
                if all(n.dot(v) <= d + 1e-5 for n,d in planes): positions[key(v)] = v
            bm = bmesh.new(); points=[bm.verts.new(v) for v in positions.values()]
            bmesh.ops.convex_hull(bm, input=points)
            mesh=bpy.data.meshes.new('Fracture tool'); bm.to_mesh(mesh); bm.free()
            for m in materials: mesh.materials.append(m)
            for f in mesh.polygons: f.material_index=material
            tool=bpy.data.objects.new('Fracture tool', mesh); scene.collection.objects.link(tool); tools.append(tool)
            mod=ob.modifiers.new('Stone loss','BOOLEAN');mod.operation='DIFFERENCE';mod.solver='EXACT';mod.object=tool
        deps=bpy.context.evaluated_depsgraph_get();evaluated=ob.evaluated_get(deps);result=evaluated.to_mesh()
        # Triangulate planar faces with inner contours before transferring to the final mesh.
        result.calc_loop_triangles()
        output=[([result.vertices[i].co.copy() for i in tri.vertices],tri.material_index,False,False) for tri in result.loop_triangles]
        evaluated.to_mesh_clear();return output
    finally:
        bpy.data.objects.remove(ob,do_unlink=True);bpy.data.meshes.remove(body)
        for tool in tools:
            mesh=tool.data;bpy.data.objects.remove(tool,do_unlink=True);bpy.data.meshes.remove(mesh)


def mesh_islands(mesh, scale):
    parent=list(range(len(mesh.vertices)))
    def root(i):
        while parent[i]!=i:parent[i]=parent[parent[i]];i=parent[i]
        return i
    for e in mesh.edges:
        a,b=e.vertices;parent[root(a)]=root(b)
    coords=[Vector((v.co.x*scale[0],v.co.y*scale[0],v.co.z*scale[1])) for v in mesh.vertices]; groups=defaultdict(list)
    for f in mesh.polygons:
        groups[root(f.vertices[0])].append(([coords[i] for i in f.vertices],f.material_index,f.use_smooth,False))
    return groups.values()


# Slope across the view, slope in depth, azimuth of the principal side loss,
# vertical placement on the surviving shaft, width and depth of the fracture.
STYLES = [
    (.99,-.36,-27,.58,1.25,.50),    # diagonal crown / long split on the right arris
    (-.85,-.42,-147,.55,.71,.33),   # reversed crown / deep shell knocked from the left
    (.42,-.79,-81,.71,1.04,.39),    # low shelf on crown / front flute sheared away
    (-.58,-.69,-26,.42,.53,.48),    # crown with secondary bevel / two spaced spalls
]
NEAR = {'Nave 2 | West fractured pier':0,'Nave 2 | East fractured pier':1,
        'Nave 3 | West fractured pier':2,'Nave 4 | East fractured pier':3,
        'West aisle | vault pier 1':1,'East aisle | vault pier -1':3}


def side_cut(r,z,angle,length,depth,skew):
    a=radians(angle);u=Vector((cos(a),sin(a),0));v=Vector((-sin(a),cos(a),0));up=Vector((0,0,1))
    # A faceted, finite bite, open through the actual outer edge. Off-axis
    # ridges and unequal shoulder slopes keep it from looking like a saw notch.
    anchor=z*up
    def plane(n,d):return n,d*r+n.dot(anchor)
    return [plane(-u+.16*v+skew*up,-depth),plane(-u-.42*v-.12*up,-depth-.06),
            plane(-u+.93*up/length,-.06),plane(-u-.64*up/length,-.18),
            plane(-u+1.41*v+.18*up,.09),plane(-u-1.12*v-.22*up,.14)]


def break_pier(obj,h,r,remaining):
    mesh=obj.data; rng=random.Random(obj.name);style=NEAR[obj.name] if obj.name in NEAR else rng.randrange(len(STYLES))
    sx,sy,az,where,length,depth=STYLES[style];z=h*remaining
    stone=next(i for i,m in enumerate(mesh.materials) if m.name.startswith('01 |'))
    fresh=next(i for i,m in enumerate(mesh.materials) if m.name.startswith('03 |'))
    crown=[(Vector((-sx,-sy,1)),z), (Vector((.32 if sx>0 else -.38,.62,1)),z+r*(.39 if style!=2 else .15))]
    cuts=[side_cut(r,max(.25*h,z*where),az+rng.uniform(-6,6),length*(1.45 if style==0 else 1.),depth,rng.uniform(-.16,.16))]
    if style in (1,3):cuts.append(side_cut(r,z*(.84 if style==1 else .76),-53 if style==1 else -132,.66,.54,-.22))
    if style==2:cuts.append(side_cut(r,z-.28*r,35,.84,.34,.27))
    # A shallow ledge at just one end, not a uniformly serrated ring.
    cuts.append(side_cut(r,z+.12*r,(-120 if sx>0 else -35),.46,.65,-.13))
    verts=[];polys=[];attrs=[]
    for faces in mesh_islands(mesh,(r/.72,h/6.8)):
        bounds=[p.z for f in faces for p in f[0]]
        if min(bounds)>z+2.1*r:continue
        if min(bounds)<EPS and max(bounds)>h*.98:
            cutters=[([(-n,-d)],fresh) for n,d in crown] + [(shape,stone) for shape in cuts]
            faces=carve_solid(faces,cutters,mesh.materials,h,r)
        else:
            for plane in crown:
                faces,_=clip(faces,plane,fresh)
                if not faces:break
            for cutter in cuts:
                if not faces:break
                faces=subtract(faces,cutter,stone)
        index={}
        for points,mat,smooth,_ in faces:
            ids=[]
            for point in points:
                k=key(point)
                if k not in index:index[k]=len(verts);verts.append(tuple(point))
                i=index[k]
                if i not in ids:ids.append(i)
            if len(ids)>=3:polys.append(ids);attrs.append((mat,smooth))
    out=bpy.data.meshes.new(obj.name+' | carved fracture');out.from_pydata(verts,[],polys)
    for m in mesh.materials:out.materials.append(m)
    for f,(mat,smooth) in zip(out.polygons,attrs):f.material_index=mat;f.use_smooth=smooth
    out.update();obj.data=out;obj.scale=(1,1,1);obj['fracture_style']=style
    if not mesh.users:bpy.data.meshes.remove(mesh)
    return obj
