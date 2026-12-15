# Astral Sanctum | Blender 4.5+ | standalone, no external resources.
import bpy, math, random, os, runpy, sys
from mathutils import Vector, Matrix
from math import sin,cos,pi,tau
from pathlib import Path
rng=random.Random(729641)
ROOT=Path(__file__).resolve().parents[1]
OUT = Path(sys.argv[sys.argv.index('--output-dir')+1]) if '--output-dir' in sys.argv else ROOT/'asset'/'Environment'/'AstralSanctum'
OUT.mkdir(parents=True, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
sc=bpy.context.scene
sc.name='THE SIDEREAL WELL | 星穹圣坛'; sc.render.engine='CYCLES'
sc.cycles.samples=64; sc.cycles.use_denoising=True; sc.cycles.max_bounces=5; sc.cycles.diffuse_bounces=2; sc.cycles.glossy_bounces=3
sc.render.resolution_x=1560; sc.render.resolution_y=1000; sc.render.resolution_percentage=100
sc.render.image_settings.file_format='PNG';sc.render.image_settings.color_mode='RGB';sc.render.film_transparent=False
sc.view_settings.view_transform='AgX';sc.view_settings.exposure=0.1
bpy.context.preferences.filepaths.save_version=0
cols={}
def col(k):
    if k not in cols:
        cols[k]=bpy.data.collections.new(k);sc.collection.children.link(cols[k])
    return cols[k]
ARCH='01  /  The sundered nave'; ALT='02  /  Meridian engine'; ORB='03  /  Eclipsed world'; GND='04  /  Obsidian sea'; FAR='05  /  Distant cloisters'; ATM='06  /  Aether and fragments'; LIGHT='07  /  Camera and lights'
for c in [ARCH,ALT,ORB,GND,FAR,ATM,LIGHT]: col(c)
# Shader helpers. Directions use real world units so the quarried stone is consistent across blocks.
def nd(tree,kind,x=0,y=0):
    n=tree.nodes.new(kind);n.location=(x,y);return n
def setin(t,n,i,v):
    if isinstance(v,bpy.types.NodeSocket):t.links.new(v,n.inputs[i])
    else:n.inputs[i].default_value=v
def mathn(t,op,a,b=0):
    n=nd(t,'ShaderNodeMath');n.operation=op;setin(t,n,0,a);setin(t,n,1,b);return n.outputs[0]
def vec(t,op,a,b=None):
    n=nd(t,'ShaderNodeVectorMath');n.operation=op;setin(t,n,0,a)
    if b is not None:setin(t,n,1,b)
    return n.outputs[0]
def chan(t,a,i):
    n=nd(t,'ShaderNodeSeparateXYZ');setin(t,n,0,a);return n.outputs[i]
def ramp(t,a,stops):
    n=nd(t,'ShaderNodeValToRGB');r=n.color_ramp;r.elements.remove(r.elements[1]);r.interpolation='EASE'
    for i,(p,c) in enumerate(stops):
        e=r.elements[0] if i==0 else r.elements.new(p);e.position=p;e.color=(*c,1)
    setin(t,n,0,a);return n.outputs[0]
def noi(t,co,scale,detail,rough=.58,dist=0,output='Fac'):
    n=nd(t,'ShaderNodeTexNoise');setin(t,n,'Vector',co);setin(t,n,'Scale',scale);setin(t,n,'Detail',detail);setin(t,n,'Roughness',rough);setin(t,n,'Distortion',dist);return n.outputs[output]
def mixcol(t,fac,a,b,op='MIX'):
    n=nd(t,'ShaderNodeMixRGB');n.blend_type=op;setin(t,n,0,fac);setin(t,n,1,a);setin(t,n,2,b);return n.outputs[0]
def emis(t,color,power=1):
    n=nd(t,'ShaderNodeEmission');setin(t,n,0,color);setin(t,n,1,power);return n.outputs[0]
def mat(name,base,metal,rough,variation=.0,haze=True,ground=False):
    m=bpy.data.materials.new(name);m.diffuse_color=(*base,1);m.use_nodes=True;t=m.node_tree;p=t.nodes.get('Principled BSDF');o=t.nodes.get('Material Output');p.inputs['Metallic'].default_value=metal;p.inputs['Roughness'].default_value=rough;pos=nd(t,'ShaderNodeNewGeometry').outputs['Position'];p.inputs['Base Color'].default_value=(*base,1)
    if variation:
        co=vec(t,'MULTIPLY',pos,(1,1,.48) if not ground else (.75,1.45,1));f=noi(t,co,1.6 if not ground else .65,5,.62,.65);color=ramp(t,f,[(.22,tuple(x*(1-variation) for x in base)),(.65,tuple(x*(1+.6*variation) for x in base)),(.8,tuple(min(x*(1+2*variation)+.02,1) for x in base))]);setin(t,p,'Base Color',color)
        fine=noi(t,pos,18 if not ground else 1.8,3,.62,.32);bump=nd(t,'ShaderNodeBump');setin(t,bump,'Height',fine);setin(t,bump,'Strength',.23 if not ground else .11);setin(t,bump,'Distance',.045 if not ground else .024);setin(t,p,'Normal',bump.outputs[0]);setin(t,p,'Roughness',mathn(t,'ADD',rough-.035,mathn(t,'MULTIPLY',f,.07)))
    if haze:
        y=chan(t,pos,1);amount=mathn(t,'DIVIDE',mathn(t,'MAXIMUM',0,mathn(t,'ADD',y,5)),100);amount=mathn(t,'MINIMUM',amount,.84);mx=nd(t,'ShaderNodeMixShader');setin(t,mx,0,amount);setin(t,mx,1,p.outputs[0]);setin(t,mx,2,emis(t,(.045,.057,.136,1),.75));setin(t,o,'Surface',mx.outputs[0]);
    return m
def glow(name,c,e):
    m=bpy.data.materials.new(name);m.diffuse_color=(*c,1);m.use_nodes=True;t=m.node_tree;setin(t,t.nodes.get('Material Output'),'Surface',emis(t,(*c,1),e));return m
apply_stone_relief = runpy.run_path(str(ROOT/'tools'/'astral_sanctum'/'stone_relief.py'))['apply_relief']
def marble(name, base, polish):
    m = mat(name, base, 0.0, polish, haze=False)
    surface = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    surface.inputs['IOR'].default_value = 1.49
    apply_stone_relief(m)
    return m

stone = marble('01 | Carrara • grey-blue marble', (.48,.49,.52), .37)
dark = marble('02 | Bardiglio • shadow marble', (.20,.23,.29), .42)
edge = marble('03 | Carrara • pale dressed marble', (.72,.72,.73), .32)
deep = marble('06 | Bleu de Savoie • recessed marble', (.13,.19,.29), .35)
ivory = marble('Reliquary • ivory marble', (.83,.79,.70), .34)
pearl = marble('Reliquary • pearl marble', (.56,.62,.71), .37)
brass=mat('04 | Electrum • aged satin',(.56,.355,.155),.76,.27,.57)
bright=mat('05 | Electrum • burnished lip',(.91,.65,.31),.78,.205,.29)
silver=mat('07 | Argent • blade edges',(.5,.61,.82),.73,.24,.3)
_dress=runpy.run_path(str(ROOT/'tools'/'astral_sanctum'/'court_marble.py'))['dress']
floors=[_dress(bpy.data.materials.new('Court slab'),i) for i in range(5)]
grout=_dress(bpy.data.materials.new('Mortar'))
amber=glow('Inlay • champagne light',(1,.6,.28),2.1);opal=glow('Inlay • opal',(.47,.66,1),2.7);ice=glow('Aether • azure',(.018,.24,1),7.4);vio=glow('Aether • ionized violet',(.41,.12,1),5.3);core=glow('Aether • white-hot heart',(.68,.34,1),13); star=glow('Cold starlight',(.72,.86,1),4.4)
sanctum_light = glow('Reliquary • candlelight', (1,.81,.56), 3.1)
# Each mesh is one editable architectural component; separate material indices mark the courses.
class B:
    def __init__(self):self.v=[];self.f=[];self.mi=[];self.ms=[];self.smooth=[]
    def add(self,vs,faces,m,sm=False):
        off=len(self.v);self.v.extend(vs)
        if m not in self.ms:self.ms.append(m)
        idx=self.ms.index(m)
        for f in faces:self.f.append(tuple(off+i for i in f));self.mi.append(idx);self.smooth.append(sm)
    def make(self,name,c,loc=(0,0,0),rot=None):
        if not self.v:return None
        mesh=bpy.data.meshes.new(name);mesh.from_pydata(self.v,[],self.f);mesh.materials.clear()
        for m in self.ms:mesh.materials.append(m)
        for p,i,sm in zip(mesh.polygons,self.mi,self.smooth):p.material_index=i;p.use_smooth=sm
        mesh.update();o=bpy.data.objects.new(name,mesh);col(c).objects.link(o);o.location=loc
        if rot:o.rotation_euler=rot
        return o
    def lathe(self,x,y,profile,m,n=12,off=0,smooth=False):
        vs=[(x+r*cos(off+tau*i/n),y+r*sin(off+tau*i/n),z) for z,r in profile for i in range(n)];q=len(profile);fs=[(j*n+i,j*n+(i+1)%n,(j+1)*n+(i+1)%n,(j+1)*n+i) for j in range(q-1) for i in range(n)];fs+=[tuple(range(n-1,-1,-1)),tuple((q-1)*n+i for i in range(n))];self.add(vs,fs,m,smooth)
    def ring(self,r,z,w,h,m,n=100,cx=0,cy=0,arc=None):
        section=[(r-w*.5,z-h*.32),(r-w*.42,z-h*.5),(r+w*.4,z-h*.5),(r+w*.5,z-h*.22),
                 (r+w*.5,z+h*.22),(r+w*.4,z+h*.5),(r-w*.40,z+h*.5),(r-w*.5,z+h*.30)]
        start,end = arc if arc is not None else (0,tau)
        steps = n+1 if arc is not None else n
        angles = [start+(end-start)*i/n for i in range(steps)]
        vertices = [(cx+rr*cos(a),cy+rr*sin(a),zz) for rr,zz in section for a in angles]
        faces = [(j*steps+i,j*steps+(i+1)%steps,((j+1)%8)*steps+(i+1)%steps,((j+1)%8)*steps+i)
                 for j in range(8) for i in range(n)]
        if arc is not None:
            faces.extend([tuple(j*steps for j in range(8)),
                          tuple(j*steps+n for j in range(7,-1,-1))])
        self.add(vertices,faces,m)
    def path(self,pts,r,m,n=6,loop=False):
        pts=[Vector(p) for p in pts];vs=[];q=len(pts); prev=None
        for i,p in enumerate(pts):
            d=(pts[(i+1)%q] - pts[(i-1)%q]).normalized() if loop or 0<i<q-1 else (pts[min(i+1,q-1)]-pts[max(i-1,0)]).normalized(); guide=Vector((0,0,1)) if abs(d.z)<.88 else Vector((0,1,0));u=d.cross(guide).normalized() if prev is None else (prev-d*prev.dot(d)).normalized();v=d.cross(u);prev=u;vs.extend([tuple(p+r*(cos(tau*j/n)*u+sin(tau*j/n)*v)) for j in range(n)])
        self.add(vs,[(i*n+j,i*n+(j+1)%n,((i+1)%q)*n+(j+1)%n,((i+1)%q)*n+j) for i in range(q if loop else q-1) for j in range(n)],m,True)
    def box(self,x,y,z,dx,dy,dz,m,a=0):
        local=[(-1,-1,-1),(1,-1,-1),(1,1,-1),(-1,1,-1),(-1,-1,1),(1,-1,1),(1,1,1),(-1,1,1)];v=[(x+u*dx*.5*cos(a)-w*dy*.5*sin(a),y+u*dx*.5*sin(a)+w*dy*.5*cos(a),z+k*dz*.5) for u,w,k in local];self.add(v,[(3,2,1,0),(4,5,6,7),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7)],m)
    def shard(self,x,y,z,r,h,m,lean=0,n=5):
        a=rng.random()*tau; vs=[(x+r*.43*cos(a+i*tau/n),y+r*.43*sin(a+i*tau/n),z-h*.49) for i in range(n)]+[(x+r*cos(a+i*tau/n),y+r*sin(a+i*tau/n),z+h*(.08+.09*cos(i))) for i in range(n)]+[(x+lean,y+r*.18,z+h*.55),(x-r*.15,y,z-h*.65)];self.add(vs,[(i,(i+1)%n,n+(i+1)%n,n+i) for i in range(n)]+[(n+i,n+(i+1)%n,2*n) for i in range(n)]+[((i+1)%n,i,2*n+1) for i in range(n)],m)

def ovolo(b,z,r,w,h,m,n=12): b.lathe(0,0,[(z-h*.5,r-w*.85),(z-h*.29,r-w*.12),(z-h*.17,r),(z+h*.16,r),(z+h*.35,r-w*.2),(z+h*.5,r-w)],m,n,pi/n)
# Niche with a pointed arch, gilded archivolt and forked mullions, on each face of the shaft.
def niche(b,a,d,hw,z0,z1):
    radial=Vector((cos(a),sin(a),0));tan=Vector((-sin(a),cos(a),0));H=z1-z0
    def P(u,v,depth=0):return tuple(radial*(d+depth)+tan*u+Vector((0,0,z0+v)))
    outline=[(-hw,0),(-hw,H*.71),(-hw*.93,H*.79),(-hw*.63,H*.885),(0,H),(hw*.63,H*.885),(hw*.93,H*.79),(hw,H*.71),(hw,0)];b.add([P(x,y) for x,y in outline],[tuple(range(len(outline)))],deep);b.path([P(x,y,.013) for x,y in outline],max(.009,hw*.087),edge,6);b.path([P(x*.87,y*.966+.012,.025) for x,y in outline],max(.006,hw*.024),brass,5);b.path([P(0,H*.09,.02),P(0,H*.70,.02)],hw*.038,brass);b.path([P(-hw*.76,H*.8,.022),P(0,H*.70,.022),P(hw*.76,H*.8,.022)],hw*.033,brass)

break_pier=runpy.run_path(str(ROOT/'tools'/'astral_sanctum'/'ruined_piers.py'))['break_pier']

def pier(name,x,y,h,r,c=ARCH,spire=0,ornate=True,broken=None,flat_cap=False):
    if broken is not None:
        # Use the entire aisle shaft (including its inset flutes), then cut away stone.
        obj=pier(name,x,y,6.8,.72,c,ornate=True,flat_cap=True)
        return break_pier(obj,h,r,broken)
    b=B();n=8;A=pi/n
    prof=[(0,1.55),(.018,1.6),(.032,1.59),(.038,1.48),(.05,1.46),(.061,1.28),(.092,1.2),(.116,1.15),(.143,1.02),(.16,.955),(.77,.89),(.82,.95),(.85,1.03),(.88,1.19),(.907,1.26),(.926,1.20),(.939,1.42),(.96,1.47),(.983,1.37),(1,1.39)]
    b.lathe(0,0,[(f*h,k*r) for f,k in prof],stone,n,A)
    for f,k,w,hh,matl in [(.035,1.61,.16,.012,dark),(.062,1.45,.17,.014,edge),(.116,1.23,.15,.013,brass),(.159,1.10,.11,.013,edge),(.817,1.03,.12,.012,brass),(.875,1.23,.15,.017,dark),(.909,1.36,.12,.012,edge),(.938,1.51,.15,.012,brass),(.969,1.53,.13,.014,edge)]:
        ovolo(b,h*f,r*k,r*w,h*hh,matl,n)
    for i in range(n):
        a=A+i*tau/n;xx,yy=cos(a)*r*.88,sin(a)*r*.88
        b.lathe(xx,yy,[(h*.103,r*.26),(h*.14,r*.236),(h*.19,r*.14),(h*.774,r*.125),(h*.805,r*.18),(h*.85,r*.25),(h*.873,r*.24)],edge if i%3 else stone,7,a)
        b.lathe(xx,yy,[(h*.181,r*.16),(h*.193,r*.16),(h*.199,r*.13),(h*.765,r*.12),(h*.778,r*.16),(h*.792,r*.16)],stone,7,a)
        if ornate:
            aa=i*tau/n;niche(b,aa,r*.884,r*.22,h*.22,h*.77)
        if not flat_cap and (spire or (ornate and i%2==0)):
            xx,yy=cos(a)*r*1.17,sin(a)*r*1.17
            b.lathe(xx,yy,[(h*.905,r*.235),(h*.98,r*.20),(h*1.028,r*.15),(h*1.05,r*.114),(h*1.07+r*.48,.012)],dark,6,a)
    if spire and not flat_cap:
        b.lathe(0,0,[(h,r*.93),(h+spire*.075,r*.84),(h+spire*.17,r*.67),(h+spire*.23,r*.5),(h+spire*.42,r*.36),(h+spire*.62,r*.18),(h+spire,.013)],deep,8,A)
        ovolo(b,h+spire*.18,r*.74,r*.13,r*.13,brass,8)
    return b.make(name,c,(x,y,0))
# Segmented elliptical archivolt. Separate stone voussoirs, recessed bands, broken teeth.
def archivolt(name,x,y,z,R,H,W,D,rot=0,gaps=(),c=ARCH):
    b=B();N=max(21,int(R*2.9));
    def Q(t,r,dep):return ((R+r)*cos(t),dep,z+(H+r)*sin(t))
    for i in range(N):
        u=(i+.5)/N
        if any(l<u<r for l,r in gaps):continue
        lo=i*pi/N+.0022;hi=(i+1)*pi/N-.0022
        def course(r1,r2,dep,width,m):
            ts=[lo,(lo+hi)/2,hi];v=[Q(t,r,d) for t in ts for r,d in [(r1,dep-width/2),(r2,dep-width/2),(r2,dep+width/2),(r1,dep+width/2)]];fs=[(3,2,1,0),(8,9,10,11)]+[(k*4+j,k*4+(j+1)%4,(k+1)*4+(j+1)%4,(k+1)*4+j) for k in range(2) for j in range(4)];b.add(v,fs,m)
        course(0,W,0,D,stone if rng.random()>.16 else edge);course(-W*.09,W*.095,-D*.02,D*1.08,edge);course(W*.20,W*.29,-D*.015,D*1.12,dark);course(W*.31,W*.34,0,D*1.13,brass);course(W*.76,W*.94,0,D*1.095,edge);course(W*.95,W*1.05,0,D*1.14,dark)
        if i%4==0 or abs(u-.5)<.012:course(W*.05,W*1.13,0,D*1.21,stone);course(W*.27,W*.36,0,D*1.24,brass)
        if i%6==1 and rng.random()<.8:
            xx,_,zz=Q((lo+hi)/2,W*.98,0);b.shard(xx,0,zz+.20,W*.16,W*.99,dark,.09)
    return b.make(name,c,(x,y,0),(0,0,rot))

# The nave bays share a single axis. Small fractures vary within the paired silhouettes.
nave_bays=[
    (0,-2.0,13.9,13.3,11.8,1.28,1.74,0,[(.251,.282),(.47,.53),(.727,.762)]),
    (0,12.5,13.4,12.7,16.4,1.02,1.53,0,[(0,.077),(.382,.618),(.742,.785),(.91,1)]),
    (0,29.5,16.2,10.8,14.3,.84,1.29,0,[(.235,.765),(.942,1)]),
    (0,49.0,17.8,10.0,14.6,.66,1.05,0,[(.31,.69)])]
supports=[]
fractures = {(1,-1):.68,(1,1):.58,(2,-1):.72,(3,1):.67}
for j,(x,y,R,h,H,w,d,rot,gaps) in enumerate(nave_bays):
    for side in (-1,1):
        px=x+side*R*cos(rot);py=y+side*R*sin(rot);radius=(1.40,1.02,.83,.68)[j]
        supports.append((side,px,py,radius,h))
        broken = fractures.get((j,side))
        label = 'fractured pier' if broken is not None else 'clustered pier'
        name = f'Nave {j+1} | {"West" if side<0 else "East"} {label}'
        if j == 0:
            # Identical to the intact aisle shaft, scaled up to the original arch bearing.
            front = pier(name, px, py, 6.8, .72, flat_cap=True)
            front.scale = (1.26/.72, 1.26/.72, h/6.8)
        else:
            pier(name, px, py, h, radius, broken=broken, flat_cap=True)
    archivolt('Nave %s | fractured processional arch'%(j+1),x,y,h,R,H,w,d,rot,gaps)
for row, y in enumerate((34, 48, 63, 77)):
    for j, x in enumerate((12.1, 20.2, 28.2, 35.5, 42.0)):
        x += rng.uniform(-1.35, 1.35)
        station = y + rng.uniform(-1.4, 1.4)
        h, r, spire = rng.uniform(5.4, 12.1), rng.uniform(.30, .58), rng.uniform(.8, 2.25)
        for side, wing in ((-1, 'West'), (1, 'East')):
            broken = .53+.09*(j%3) if (row+j+side)%5 in (0,1) else None
            pier(f'Choir skyline | {wing} campanile {row}-{j}', side*x, station, h, r, FAR, spire, row < 2, broken)
for j,(distance,y,r,h) in enumerate([(17.5,40.5,6.0,6.8),(24,53,7.2,6.2),(10.4,58,4.3,4.8)]):
    for side, wing in ((-1, 'West'), (1, 'East')):
        x = side*distance
        for q in (-1,1):
            pier(f'Cloister {j} | {wing} abutment {q}', x+q*r, y, h, .42, FAR, 0, False)
        archivolt(f'Cloister {j} | {wing} blind arcade', x, y, h, r, r*1.17, .38, .58,
                  0, [(.22,.33)] if side < 0 else [(.67,.78)], FAR)

ALTAR_X = 7.45
ALTAR_Y = 13

for side, wing, accent in ((-1, 'West', sanctum_light), (1, 'East', opal)):
    b = B()
    b.lathe(0,0,[(.012,1.69),(.08,1.76),(.23,1.76),(.29,1.66)],pearl,8,pi/8)
    b.lathe(0,0,[(.27,1.48),(.32,1.56),(.49,1.56),(.55,1.47)],ivory,8,pi/8)
    b.lathe(0,0,[(.53,1.15),(.66,1.16),(.87,1.01),(1.12,1.08),(1.18,1.24),
                  (1.30,1.25),(1.36,1.17)],ivory,8,pi/8)
    ovolo(b,.48,1.57,.06,.035,brass,8)
    ovolo(b,1.28,1.28,.07,.045,brass,8)
    for j in range(8):
        a = j*tau/8
        for offset in (-.27,.27):
            b.path([(r*cos(a+offset),r*sin(a+offset),z) for r,z in
                    [(1.07,.66),(.97,.89),(1.07,1.11),(1.16,1.19)]],.044,pearl,6)
        r = 1.03
        b.path([(r*cos(a),r*sin(a),.76),(1.02*cos(a+.1),1.02*sin(a+.1),.90),
                (1.08*cos(a),1.08*sin(a),1.05),(1.02*cos(a-.1),1.02*sin(a-.1),.90)],
               .018,bright,5,True)
    b.ring(.80,1.43,.25,.16,pearl,64)
    b.ring(.89,1.49,.035,.031,bright,64)
    b.lathe(0,0,[(1.37,.74),(1.41,.73)], accent, 64)
    # Equal-height offerings with a different arrangement in each basin.
    if side < 0:
        for x,y,h in [(-.29,.09,.55),(.18,.12,.72),(.39,-.13,.39)]:
            b.lathe(x,y,[(1.40,.10),(1.47,.095),(1.4+h,.061)],ivory,10)
            b.shard(x,y,1.47+h,.047,.18,sanctum_light,.022,6)
    else:
        for x,y,z,r,h in [(.04,.07,1.81,.17,.66),(-.26,.05,1.67,.10,.43),(.29,-.13,1.59,.095,.33)]:
            b.shard(x,y,z,r,h,accent,.06,6)
    b.make(f'{wing} votive altar | marble steps and offering basin', ARCH, (side*ALTAR_X,ALTAR_Y,0))

# The suspended altar is level, with a vertical port on its central axis.
AY, DECK_Z = 30.8, 6.78
PORT_Z = DECK_Z + 2.61
OZ, RR = 23.45, 8.42
FPS = 24
sc.render.fps = FPS
sc.frame_end = 480
clock = f"((frame-1)/{FPS})"

def drive(owner, path, index, expression):
    channel = owner.driver_add(path) if index is None else owner.driver_add(path,index)
    channel.driver.expression = expression

def relic_point(radius, depth, angle):
    return (radius*cos(angle), radius*sin(angle), -depth)

def relic_arc(mesh, start, end, radius, width, depth):
    rng_arc = random.Random((start+391)*313+end)
    count = max(2,round((end-start)/13))
    section = [(-.50,.53),(-.38,.91),(.36,.91),(.50,.51),
               (.50,-.53),(.36,-1),(-.34,-1),(-.50,-.58)]
    exposed = [ring_dark,ring_stone,ring_pearl,ring_stone,ring_pearl,ring_dark,ring_stone,ring_dark]
    for block in range(count):
        first = math.radians(start+(end-start)*block/count+.17)
        last = math.radians(start+(end-start)*(block+1)/count-.17)
        vertices = []
        for level,angle in enumerate((first,(first+last)*.5,last)):
            fractured = (block == 0 and level == 0) or (block == count-1 and level == 2)
            for j,(r,d) in enumerate(section):
                lateral = math.radians(rng_arc.uniform(-4.5,4.5)) if fractured else 0
                grit = rng_arc.uniform(-.095,.095) if fractured else 0
                vertices.append(relic_point(radius+width*r+grit,depth*d,angle+lateral))
        shell = [[(k*8+j,(k+1)*8+j,(k+1)*8+(j+1)%8,k*8+(j+1)%8) for k in range(2)] for j in range(8)]
        for faces,material in zip(shell,exposed):
            mesh.add(vertices,faces,material)
        for k,cut in ((0,block==0),(16,block==count-1)):
            for j in range(1,7):
                face = (k,k+j+1,k+j) if k else (k,k+j,k+j+1)
                mesh.add(vertices,[face],(ring_dark if j%2 else ring_pearl) if cut else ring_stone)
        for r,thickness,material in ((radius+width*.25,.029,brass),(radius-width*.22,.045,ring_pearl)):
            points = [relic_point(r,-depth-.031,first+(last-first)*i/8) for i in range(9)]
            mesh.path(points,thickness,material,6)
        if block%2==0:
            mid=(first+last)*.5
            mark=[(0,-.55),(-.031,-.04),(0,.28),(.031,-.04),(0,-.55)]
            mesh.path([relic_point(radius+width*r*.34,-depth-.055,mid+t) for t,r in mark],
                      .022,bright,5)
    for angle,sign in ((math.radians(start),1),(math.radians(end),-1)):
        cuts=[(-.38,.021),(-.17,.052),(-.03,.031),(.14,.109),(.23,.081),(.35,.122)]
        mesh.path([relic_point(radius+width*r,-depth-.049,angle+offset*sign)
                   for r,offset in cuts], .035, ice, 5)
        mesh.path([relic_point(radius+width*r,-depth-.059,angle+offset*sign)
                   for r,offset in cuts[1:4]], .013, opal, 5)

ring_dark, ring_stone, ring_pearl = dark, stone, pearl
b = B()
b.lathe(0,0,[(-.96,.82),(-.87,1.73),(-.78,2.71),(-.60,3.78),(-.47,4.87),
             (-.35,5.18),(.30,5.18),(.43,5.04)],ring_stone,128)
for start,end,radius,width,depth in [(4,68,5.68,1.59,.49),(75,149,5.71,1.53,.48),
                                    (155,213,5.65,1.59,.48),(224,267,5.63,1.51,.46),
                                    (275,349,5.68,1.55,.48)]:
    relic_arc(b,start,end,radius,width,depth)
for r,z,w,h,material in [(4.95,-.36,.24,.16,ring_pearl),(4.83,-.48,.075,.045,bright),
                          (4.29,-.56,.33,.17,ring_dark),(4.12,-.66,.055,.07,opal),
                          (3.58,-.69,.16,.14,ring_pearl),(2.79,-.79,.10,.10,brass),
                          (1.72,-.90,.13,.09,ring_pearl),(1.55,-.935,.046,.045,opal),
                          (1.79,.441,.060,.026,bright),(2.91,.441,.038,.024,brass),
                          (4.73,.440,.065,.031,bright)]:
    b.ring(r,z,w,h,material,112)
for j in range(12):
    a = tau*j/12
    points = [(r*cos(a+offset),r*sin(a+offset),z) for r,offset,z in
              [(1.66,0,-.96),(2.39,.032,-.90),(3.08,.072,-.81),(3.68,.066,-.73),(4.78,0,-.49)]]
    b.path(points,.071,ring_pearl,7)
    b.path([(x,y,z-.055) for x,y,z in points],.022,brass,6)
b.lathe(0,0,[(.43,1.76),(.52,1.84),(.66,1.72),(.74,1.32),(.87,.86),(1.04,.69)],ring_pearl,64)
b.ring(.56,1.046,.10,.105,opal,80)
b.make('RelicAltar',ALT,(0,AY,DECK_Z))

# Rotate the annular opening 90 degrees from the altar. A slot at the crown
# leaves a clear upward path for the beam that crosses the hollow center.
port = B()
slot = (math.radians(101),math.radians(439))
for r,z,w,h,material in [(1.94,.0,.46,.76,ivory),(2.17,.009,.13,.39,ring_pearl),
                          (2.055,.374,.07,.09,bright),(1.81,.374,.084,.09,ring_dark),
                          (1.67,.182,.10,.32,ring_pearl),(1.62,.263,.052,.08,opal),
                          (1.78,-.338,.06,.09,brass)]:
    port.ring(r,z,w,h,material,96,arc=slot)
for angle in (38,144,212,328):
    a = math.radians(angle)
    port.path([(r*cos(a+offset),r*sin(a+offset),z) for r,offset,z in
               [(1.82,0,.43),(1.99,-.082,.45),(2.13,0,.40),(1.99,.082,.45),(1.82,0,.43)]],
              .022,bright,6)
port.make('BeamEmittingPort',ALT,(0,AY,PORT_Z),(pi/2,0,0))

b = B()
b.shard(0,0,0,.39,1.12,opal,.045,6)
b.shard(0,-.06,0,.20,.86,core,.03,6)
for x,y,z,r in [(-.70,.20,.33,.13),(.67,.23,-.44,.14),(.32,.16,.74,.09),(-.28,.27,-.71,.086)]:
    b.shard(x,y,z,r,r*2.10,ring_pearl,.044,6)
b.path([(0,0,DECK_Z+1.06-PORT_Z),(0,0,0)],.036,opal,8)
b.make('BeamHeart',ALT,(0,AY,PORT_Z))
# Reflection court: thousands of bevelled, individually pitched polar pavers, segmented by very fine open joints.
b=B();b.box(0,9,-.18,175,160,.28,grout);b.make('Reflecting court | continuous wet substrate',GND)
b=B();cx=0;cy=.6;edges=[.015,.64,1.24,1.88,2.68,3.6,4.75,6.0,7.55,9.35,11.55,14.2,17.35,21.05,25.3,30.1,36.5,44,54,67,85];
for j,(ri,ro) in enumerate(zip(edges,edges[1:])):
    count=max(12,min(96,int((ri+ro)*pi / (1.5+.087*ro))));offset=(j%2)*.5*tau/count + .08*sin(j*.72);ri+=.014;ro-=.014
    for i in range(count):
        l=offset+(i*tau/count)+.011/max(ri,.5);h=offset+(i+1)*tau/count-.011/max(ri,.5);K=5;pts=[l+(h-l)*k/K for k in range(K+1)];zz=rng.uniform(-.003,.003);vs=[(cx+r*cos(a),cy+r*sin(a),z) for r,z in [(ri,zz-.03),(ri+.018,zz),(ro-.018,zz),(ro,zz-.03)] for a in pts];b.add(vs,[(w*(K+1)+k,(w+1)*(K+1)+k,(w+1)*(K+1)+k+1,w*(K+1)+k+1) for w in range(3) for k in range(K)],rng.choice(floors))
b.make('Reflecting court | hand-set radial obsidian pavement',GND)
b=B()
for r,w,m in [(.67,.035,bright),(1.23,.055,brass),(1.87,.024,opal),(2.68,.041,brass),(3.62,.057,brass),(3.72,.019,amber),(4.75,.022,silver),(6.0,.035,brass),(7.55,.044,brass),(7.68,.017,opal),(9.34,.025,brass),(11.55,.048,brass),(14.20,.037,silver),(17.35,.055,brass),(21.05,.06,brass),(25.32,.04,bright)]:b.ring(r,.007,w,.009,m,max(96,int(r*16)),cx,cy)
for i in range(120):
    a=tau*i/120;r=3.45;major=i%5==0;l=.24 if major else .095;b.box(r*cos(a),cy+r*sin(a),.012,l,.026 if major else .012,.009,bright if major else brass,a)
for i in range(16):
    a=tau*i/16
    def P(r,dt):return (r*cos(a+dt),cy+r*sin(a+dt),.014)
    for R,dr,da in [(4.1,.18,.023),(7.94,.23,.014),(11.85,.21,.009)]:b.path([P(R-dr,0),P(R,da),P(R+dr,0),P(R,-da)],.013,brass,5,True)
    b.path([P(2.0,0),P(2.27,.022),P(2.5,0)],.019,bright,5)
b.make('Meridian pavement | compass roses, chapter rings and indices',GND)
# A pair of low engraved guideways measures the distance to the tower without filling the nave.
b=B()
for side in (-1,1):
    for j in range(9):
        y=5+j*3.35;x=side*5.6
        b.box(x,y,.025,.075,2.78,.025,brass);b.box(x+side*.29,y-1.28,.03,.54,.045,.026,edge)
        if j%2==0:b.box(x,y+.79,.043,.095,.46,.018,opal)
b.make('Meridian pavement | processional guides',GND)
# Matched stylobates sit below the paired piers and the low dais below the ring.
for j,(x,y,rad) in enumerate([(px,py,2.02*r) for _,px,py,r,_h in supports]):
    if j < 2 or (j//2, supports[j][0]) in fractures: continue  # The aisle family has integral bases.
    b=B()
    for k in range(3): b.lathe(0,0,[(.015+k*.075,rad-k*.19),(.06+k*.075,rad-k*.19),(.083+k*.075,rad-k*.19-.047)],edge if k==1 else stone,12,pi/12)
    b.make('Court | weathered stylobate %02d'%j,GND,(x,y,0))
b = B()
for z, r in ((.015,6.06),(.13,5.88),(.25,5.70)):
    b.lathe(0,0,[(z,r),(z+.06,r),(z+.119,r-.12)],pearl if z==.015 else ivory,16,pi/16)
b.ring(5.61,.36,.04,.014,brass,128)
b.make('Court | tiered marble stylobate',GND,(0,AY+.40,0))

# The globe is a geometric body, not a photographic backdrop. Warped strata are procedural.
m = bpy.data.materials.new('The eclipse | flowing indigo mantle and luminous limb')
m.use_nodes=True
t = m.node_tree
p = next(node for node in t.nodes if node.type=='BSDF_PRINCIPLED')
coords = nd(t,'ShaderNodeTexCoord').outputs['Generated']
phase_node = nd(t,'ShaderNodeValue')
phase_node.label = 'Mantle time (seconds)'
drive(phase_node.outputs[0],'default_value',None,clock)
phase = phase_node.outputs[0]
rotation = nd(t,'ShaderNodeVectorRotate')
rotation.rotation_type = 'AXIS_ANGLE'
setin(t,rotation,'Vector',coords)
setin(t,rotation,'Center',(.5,.5,.5))
setin(t,rotation,'Axis',(.10,-.22,1))
setin(t,rotation,'Angle',mathn(t,'MULTIPLY',phase,.091))
u = vec(t,'MULTIPLY',rotation.outputs[0],(3.1,2.7,3.75))
warp = nd(t,'ShaderNodeTexNoise')
warp.noise_dimensions = '4D'
for label,value in [('Vector',u),('W',mathn(t,'MULTIPLY',phase,.105)),('Scale',1.35),
                    ('Detail',5),('Roughness',.62),('Distortion',1.25)]:
    setin(t,warp,label,value)
q = vec(t,'ADD',u,vec(t,'MULTIPLY',warp.outputs['Color'],(.91,.91,.8)))
f = noi(t,q,3.2,6,.61,.79)
veins = ramp(t,f,[(.20,(.002,.003,.013)),(.38,(.006,.009,.035)),(.485,(.018,.019,.068)),
                   (.52,(.026,.026,.108)),(.543,(.079,.058,.30)),(.559,(.20,.13,.48)),
                   (.57,(.030,.048,.15)),(.63,(.028,.038,.092)),(.72,(.08,.065,.21)),
                   (.80,(.10,.15,.34))])
facing = nd(t,'ShaderNodeLayerWeight').outputs['Facing']
limb = ramp(t,facing,[(0,(0,0,0)),(.52,(0,0,0)),(.72,(.03,.016,.13)),
                      (.91,(.22,.135,.62)),(1,(.94,.78,1.88))])
setin(t,p,'Base Color',veins)
setin(t,t.nodes.get('Material Output'),'Surface',emis(t,mixcol(t,1,veins,limb,'ADD'),.91))
m.diffuse_color = (.03,.03,.13,1)
def sphere(name,loc,r,matl,c,scale=None):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=112,ring_count=72,radius=r,location=loc);o=bpy.context.object;o.name=name
    for k in list(o.users_collection):k.objects.unlink(o)
    col(c).objects.link(o);o.data.materials.append(matl)
    for f in o.data.polygons:f.use_smooth=True
    if scale:o.scale=scale
    return o
sphere('The eclipsed world | lithosphere', (0,AY,OZ),RR,m,ORB)
b=B()
for j in range(24):
    # Tangled, discontinuous optical filaments that graze the globe close to the lower limb.
    aa=rng.uniform(-1.42,1.1);span=rng.uniform(.18,.86);rr=RR+rng.uniform(.035,.23);pts=[];tilt=rng.uniform(-.16,.18);off=rng.uniform(-.9,1.0)
    for k in range(45):
        a=aa+span*k/44;xx=rr*sin(a);zz=-rr*cos(a);pts.append((xx,AY+off+zz*tilt+.08*sin(4*a+j),OZ+zz))
    b.path(pts,rng.uniform(.006,.021),[vio,opal,silver][j%3],5)
b.make('The eclipsed world | fractured violet corona',ORB)
b = B()
beam_bottom = Vector((0, AY, PORT_Z))
beam_top = Vector((0, AY, OZ-RR+.12))
terminus = bpy.data.objects.new('BeamTerminal',None)
col(ORB).objects.link(terminus)
terminus.location = beam_top
b.path([beam_bottom,beam_top],.043,core,8)
for i in range(9):
    pts = []
    phase = rng.random()*tau
    for j in range(57):
        u = j/56
        spread = (.075+.40*sin(pi*u)**1.25)*(.5+.5*sin(i+u*5.8)**2)
        angle = phase+u*5.1+sin(u*12+i)*.56
        pts.append(beam_bottom.lerp(beam_top,u)+Vector((spread*cos(angle),spread*sin(angle),0)))
    b.path(pts,.009 if i>3 else .016,vio if i%3 else opal,5)
b.make('Flux | white core and ion streamers',ORB)
# Very slight world-space light haze round the core, implemented as transparent radial sheets.
def halo_material(name,color,energy,strength=1,vertical=False):
    m=bpy.data.materials.new(name);m.use_nodes=True;t=m.node_tree;o=t.nodes.get('Material Output');co=nd(t,'ShaderNodeTexCoord').outputs['Generated'];x=mathn(t,'SUBTRACT',chan(t,co,0),.5);z=mathn(t,'SUBTRACT',chan(t,co,2),.5);rr=mathn(t,'MULTIPLY',x,x)
    if not vertical:rr=mathn(t,'ADD',rr,mathn(t,'MULTIPLY',z,z))
    dist=mathn(t,'SQRT',rr);a=mathn(t,'MAXIMUM',0,mathn(t,'SUBTRACT',1,mathn(t,'MULTIPLY',2,dist)));a=mathn(t,'POWER',a,5 if vertical else 4);a=mathn(t,'MULTIPLY',a,strength);mx=nd(t,'ShaderNodeMixShader');setin(t,mx,0,a);setin(t,mx,1,nd(t,'ShaderNodeBsdfTransparent').outputs[0]);setin(t,mx,2,emis(t,(*color,1),energy));setin(t,o,'Surface',mx.outputs[0]);return m
vhalo=halo_material('Bloom veil | polar violet',(.37,.065,1),4.2,.42,True);whalo=halo_material('Bloom veil | distant daylight',(.29,.24,.85),2.1,.64)
def veil(name,x,y,z,w,h,m,c):
    b=B();b.add([(-w/2,0,-h/2),(w/2,0,-h/2),(w/2,0,h/2),(-w/2,0,h/2)],[(0,1,2,3)],m);o=b.make(name,c,(x,y,z));o.visible_shadow=False;o.display_type='WIRE';return o
flux = beam_bottom.lerp(beam_top,.5)
veil('Flux | atmospheric envelope',0,flux.y-.05,flux.z,1.18,beam_top.z-beam_bottom.z,vhalo,ORB)
veil('Sanctum | distant light behind the ruins',0,AY+18,1.16,10.2,4.4,whalo,ATM)
def altar_clearance(x, y, margin=0):
    return (abs(x)-ALTAR_X)**2 + (y-ALTAR_Y)**2 < (1.83+margin)**2
# Detached stone: chipped, asymmetrical convex prismatic fragments with individual face tones.
def rock(b,x,y,z,r,h,material):
    n=rng.randrange(4,8);a=rng.random()*tau;pts=[];ang=[a+(i+rng.uniform(-.17,.17))*tau/n for i in range(n)];dist=[r*rng.uniform(.58,1.3) for i in range(n)]
    for k,(s,hh) in enumerate([(.51,-.5),(1,-.16),(.81,.22),(.31,.52)]):
        for u,d in zip(ang,dist):pts.append((x+s*d*cos(u)+k*r*.073,y+s*d*sin(u),z+h*(hh+rng.uniform(-.09,.09))))
    b.add(pts,[(k*n+i,k*n+(i+1)%n,(k+1)*n+(i+1)%n,(k+1)*n+i) for k in range(3) for i in range(n)]+[tuple(3*n+i for i in range(n)),tuple(range(n-1,-1,-1))],material)

# Large chunks drift below the fracture, with smaller fragments tapering toward the floor.
debris = [(-4.70,-.82,4.03,.58),(-3.48,-1.17,3.02,.53),(-2.76,.60,1.66,.36),
          (-5.52,.41,2.32,.30),(-1.19,-.74,2.78,.38),(-.45,.18,1.08,.19),
          (.59,-.64,2.36,.37),(2.47,-.46,1.51,.28),(3.68,-.14,2.88,.62),
          (4.87,.76,3.90,.45),(5.54,.17,2.44,.32),(-4.05,-.84,5.29,.33),
          (3.95,.12,5.21,.28),(1.04,.56,4.57,.34),(-1.76,.73,5.80,.26)]
debris_rng = random.Random(826)
for index in range(15):
    side = -1 if index%2==0 else 1
    debris.append((side*debris_rng.uniform(.9,5.55),debris_rng.uniform(-1.6,1.25),
                   debris_rng.uniform(.98,5.0),debris_rng.uniform(.075,.20)))
for index,(x,y,z,r) in enumerate(debris):
    b = B()
    rock(b,0,0,0,r,r*debris_rng.uniform(1.12,2.12),[ring_dark,ring_pearl,ring_stone][index%3])
    phase = index*2.399963
    maximum_rise = .33*(1-sin(phase))
    stone_radius = max(Vector(point).length for point in b.v)
    z = min(z,DECK_Z-.96-maximum_rise-stone_radius-.11)
    piece = b.make(f'RelicDebris{index:02d}',ATM,(x,AY+y,z))
    drive(piece,'location',0,f'{x}+.24*(sin(.61*{clock}+{phase})-sin({phase}))')
    drive(piece,'location',1,f'{AY+y}+.18*(cos(.49*{clock}+{phase})-cos({phase}))')
    drive(piece,'location',2,f'{z}+.33*(sin(.83*{clock}+{phase})-sin({phase}))')
    axis = Vector((.51,-.26,.81)).normalized()
    piece.rotation_mode = 'AXIS_ANGLE'
    piece.rotation_axis_angle = (0,*axis)
    drive(piece,'rotation_axis_angle',0,f'.26*(sin(.57*{clock}+{phase})-sin({phase}))')

b=B()
for j in range(390):
    x=rng.uniform(-27,27);y=rng.uniform(-8,45)
    if abs(x)<3.8+max(0,8-y)*.35:continue
    r=.065+rng.random()**4*.69
    if altar_clearance(x,y,r):continue
    rock(b,x,y,.045+r*.21,r,r*rng.uniform(.45,1.55),rng.choice([stone,dark,edge,stone]))
b.make('Court | shattered masonry along the processional way',GND)
rafts=[B() for _ in range(4)]
for j in range(290):
    x=rng.uniform(-29,29);y=rng.uniform(5,55);z=rng.uniform(.36,15.8)
    if (abs(x)<4.3 and z<10) or (z<2.6 and altar_clearance(x,y,.4)):continue
    r=rng.uniform(.024,.165) if j%10 else rng.uniform(.16,.37);rock(rafts[j%4],x,y,z,r,r*rng.uniform(.9,2.7),rng.choice([stone,edge,dark,silver]))
for j,(x,y,z,r) in enumerate([(-7,14,7.5,.31),(7.7,13,7,.32),(-5.2,12,9.1,.26),(4.6,13,9.5,.25),(-7.9,15,5.1,.40),(5.3,13,4.4,.28),(2.5,16,10.9,.19),(-3.5,16,11.8,.2)]):
    rock(rafts[j%4],x,y,z,r,2.2*r,edge if j%2 else stone)
for j,raft in enumerate(rafts):raft.make('DriftRaft%d'%j,ATM)
# A landscape of stone islands below the distant cloud line.
b=B()
for j in range(170):
    x=rng.uniform(-73,73);y=rng.uniform(38,85);r=rng.uniform(.43,2.7);h=r*rng.uniform(1.1,2.9)
    if abs(x)<5+r:continue
    rock(b,x,y,-h*.25,r,h,edge if j%4==0 else stone)
b.make('Horizon | broken basalt skerries',FAR)

# A physically positioned sky vault; the same clouds appear in glossy rays and in the camera.
world=bpy.data.worlds.new('Illumination | cold firmament');sc.world=world;world.use_nodes=True;bg=world.node_tree.nodes.get('Background');bg.inputs[0].default_value=(.035,.052,.14,1);bg.inputs[1].default_value=.28
m=bpy.data.materials.new('Atmosphere | layered silver cumulus, cirrus and indigo zenith');m.use_nodes=True;t=m.node_tree;o=t.nodes.get('Material Output');pos=nd(t,'ShaderNodeNewGeometry').outputs['Position'];unit=vec(t,'NORMALIZE',pos);z=chan(t,unit,2);up=mathn(t,'MAXIMUM',z,0);sky=ramp(t,up,[(0,(.013,.022,.063)),(.038,(.010,.017,.050)),(.16,(.004,.007,.023)),(.32,(.002,.003,.013)),(.52,(.001,.002,.009)),(.74,(.001,.0015,.006)),(1,(.0006,.001,.004))]);ray=nd(t,'ShaderNodeVectorMath');ray.operation='SCALE';setin(t,ray,0,unit);setin(t,ray,'Scale',mathn(t,'DIVIDE',1,mathn(t,'ADD',.24,up)));q=vec(t,'MULTIPLY',ray.outputs[0],(2.4,2.4,1.4));disp=noi(t,q,1,4,.6,.24,'Color');wc=vec(t,'ADD',q,vec(t,'MULTIPLY',disp,(.66,.66,.48)));f=noi(t,wc,1.55,7,.59,.26);threshold=mathn(t,'ADD',.53,mathn(t,'MULTIPLY',up,.23));dd=mathn(t,'SUBTRACT',f,threshold);df=mathn(t,'ADD',.5,mathn(t,'MULTIPLY',dd,3.8));factor=ramp(t,df,[(.31,(0,0,0)),(.53,(.30,.30,.30)),(.69,(.94,.94,.94)),(.80,(1,1,1))]);sh=noi(t,vec(t,'ADD',wc,(-.077,.061,.097)),1.55,6,.58,.26);grad=mathn(t,'ADD',.5,mathn(t,'MULTIPLY',mathn(t,'SUBTRACT',f,sh),3.85));cloudcol=ramp(t,grad,[(0,(.003,.004,.015)),(.32,(.008,.010,.032)),(.53,(.016,.020,.056)),(.68,(.026,.036,.086)),(.85,(.044,.058,.123)),(1,(.072,.087,.165))]);ax=mathn(t,'ABSOLUTE',chan(t,unit,0));gap=ramp(t,ax,[(0,(.20,.20,.20)),(.23,(.35,.35,.35)),(.54,(1,1,1))]);altitude=ramp(t,up,[(.04,(1,1,1)),(.22,(0,0,0))]);mask=mathn(t,'MAXIMUM',gap,altitude);factor=mathn(t,'MULTIPLY',factor,mask);clr=mixcol(t,factor,sky,cloudcol)
# Distant nebular turbulence is faint enough not to compete with the planet.
nf=noi(t,vec(t,'MULTIPLY',unit,(3.0,2.1,6.5)),3.2,6,.63,1.45);wis=ramp(t,nf,[(.46,(0,0,0)),(.65,(.014,.013,.046)),(.74,(.07,.039,.132)),(.82,(.14,.09,.23))]);clr=mixcol(t,1,clr,vec(t,'MULTIPLY',wis,(.19,.22,.35)),'ADD');setin(t,o,'Surface',emis(t,clr,1.02));dome=sphere('Firmament | continuous cloud vault',(0,0,0),137,m,ATM);dome.display_type='WIRE';dome.visible_shadow=False;dome.visible_diffuse=False;dome.visible_transmission=False
# Small stars distributed across the sky shell, never pasted over the architectural silhouettes.
b=B()
for j in range(3400):
    a=rng.uniform(-pi,pi);el=rng.uniform(.035,1.40);d=127;x=d*cos(el)*sin(a);y=d*cos(el)*cos(a);z=d*sin(el);size=.018+rng.random()**3*.121;tang=Vector((cos(a),-sin(a),0));vert=Vector((-sin(el)*sin(a),-sin(el)*cos(a),cos(el)));cc=Vector((x,y,z));b.add([tuple(cc+tang*size),tuple(cc+vert*size),tuple(cc-tang*size),tuple(cc-vert*size)],[(0,1,2,3)],star)
b.make('Firmament | stars beyond the nave',ATM)
# Atmospheric banks: procedural transparent density with sculpted ragged tops and directional shading.
def mistmat():
    m=bpy.data.materials.new('Low cloud | wind-torn banks');m.use_nodes=True;t=m.node_tree;o=t.nodes.get('Material Output');pos=nd(t,'ShaderNodeNewGeometry').outputs['Position'];co=nd(t,'ShaderNodeTexCoord').outputs['Generated'];u=chan(t,co,0);z=chan(t,co,2);q=vec(t,'MULTIPLY',pos,(.38,.48,.63));f=noi(t,q,.83,6,.63,.41);bound=mathn(t,'SUBTRACT',mathn(t,'MULTIPLY',f,1.53),mathn(t,'ADD',z,.14));alpha=ramp(t,mathn(t,'ADD',bound,.32),[(.19,(0,0,0)),(.39,(.015,.015,.015)),(.54,(.26,.26,.26)),(.72,(.85,.85,.85)),(.95,(.97,.97,.97))]);fr=ramp(t,u,[(0,(0,0,0)),(.12,(1,1,1)),(.87,(1,1,1)),(1,(0,0,0))]);alpha=mathn(t,'MULTIPLY',alpha,fr);shift=noi(t,vec(t,'ADD',q,(-.16,.09,.23)),.83,6,.63,.41);rel=mathn(t,'ADD',.5,mathn(t,'MULTIPLY',mathn(t,'SUBTRACT',f,shift),3.75));cc=ramp(t,rel,[(0,(.012,.014,.035)),(.32,(.026,.031,.078)),(.54,(.045,.061,.15)),(.71,(.084,.105,.21)),(1,(.17,.195,.33))]);mx=nd(t,'ShaderNodeMixShader');setin(t,mx,0,alpha);setin(t,mx,1,nd(t,'ShaderNodeBsdfTransparent').outputs[0]);setin(t,mx,2,emis(t,cc,1.08));setin(t,o,'Surface',mx.outputs[0]);return m
mist=mistmat()
for j,(x,y,z,w,h) in enumerate([(-17,2,.28,15,2.1),(16,4,.40,14,2.7),(-10.5,13,.41,12,2.6),(11.9,13,.57,15,3.05),(-15.5,24,.44,24,3.7),(16.2,24,.49,26,3.3),(-18,36,.62,31,5.1),(16,37,.92,27,4.7),(0,61,.55,20,2.62),(-33,48,.90,32,6),(35,49,.85,34,5.8),(0,63,1.3,73,5.1)]):
    v=veil('Cloud sea | wind bank %02d'%j,x,y,z,w,h,mist,ATM);v.rotation_euler[2]=sin(j)*.14
# Short auroral filaments frame the sky outside the central beam.
b=B()
for j in range(5):
    ph=rng.random()*tau
    for start,end in ((.02,.36),(.69,.98)):
        pts=[]
        for i in range(46):
            u=start+(end-start)*i/45
            xx=-59+109*u;zz=30-24*u+15*(u-.58)**2+.28*sin(u*10+ph)+j*.066
            pts.append((xx,65+4*sin(u*pi),zz))
        b.path(pts,.005+.002*(j%3),opal if j%2 else silver,5)
b.make('Firmament | inclined aether current',ATM)

for side,wing,gaps in ((-1,'West',[(.12,.24),(.43,.59)]),
                        (1,'East',[(.41,.57),(.78,.91)])):
    angle = -side*.56
    x,y,r,h = side*17.1,5.8,4.35,6.8
    archivolt(f'{wing} aisle | fractured marble vault',x,y,h,r,6.9,.55,1.0,angle,gaps)
    for q in (-1,1):
        broken = .64 if side*q<0 else None
        pier(f'{wing} aisle | vault pier {q}',x+q*r*cos(angle),y+q*r*sin(angle),h,.72,ARCH,.82,broken=broken,flat_cap=broken is None)

# Ruined walls are laid in courses. The exposed ends are chipped from both faces,
# and one or two courses survive farther into the aisle.
for side,wing in ((-1,'West'),(1,'East')):
    for site,(x,y,turn,course_counts) in enumerate(((10.92,16.3,.20,(6,5,4,3,2,2)),
                                                    (21.25,24.6,-.35,(6,5,5,4,2,1)))):
        masonry = B()
        local = random.Random(f'{wing}-{site}')
        direction = -1 if side<0 else 1
        for row,count in enumerate(course_counts):
            for index in range(count):
                if row>=2 and index==count-1 and local.random()<.29:
                    continue
                cx=direction*(index*.84+(row%2)*.37-1.9)
                z=row*.49+.015
                depth=.57+local.uniform(-.035,.07)
                width=.414
                base=[(cx-width,-depth,z),(cx+width,-depth,z),(cx+width,depth,z),(cx-width,depth,z)]
                rim=[(px+local.uniform(-.08,.08),py*.88,z+local.uniform(.385,.468)) for px,py,_ in base]
                material = [stone,pearl,edge,dark][(index+2*row+local.randrange(3))%4]
                masonry.add(base+rim,[(3,2,1,0),(4,5,6,7),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7)],material)
                if row==2 and index<3:
                    masonry.path([(cx-.29,-depth-.023,z+.28),(cx+.21,-depth-.013,z+.28)],.021,brass,5)
        masonry.make(f'{wing} aisle | fallen marble wall {site+1}',ARCH,(side*x,y,0),(0,0,side*turn))

# Pearled optical halation at the two ends of the bridge; unlike a light object this has no hard glossy disc.
phalo=halo_material('Corona | violet scattering',(.40,.11,1),3.55,.53);pwhite=halo_material('Corona | rose white flare',(.96,.62,1),6.0,.72)
for i,(x,y,z,w,h,ma) in enumerate([(0,AY-.44,PORT_Z,3.2,2.80,phalo),(0,AY-.48,PORT_Z,1.65,1.53,pwhite),(0,AY-.33,beam_top.z,4.51,4.42,phalo),(0,AY-.38,beam_top.z,2.14,.79,pwhite),(0,AY+10,OZ+1,24,27,phalo),(0,AY+16,.85,4.2,1.7,pwhite)]):
    veil('Aether | localized corona %d'%i,x,y,z,w,h,ma,ATM)
# Broken perimeter plinths concentrate detail along the silhouette without cluttering the open central path.
b=B()
for sgn in (-1,1):
    for j in range(44):
        x=sgn*rng.uniform(5,19);y=rng.uniform(-1,24);r=rng.uniform(.19,1.15);a=rng.uniform(-.38,.38);h=rng.uniform(.07,.25)
        if altar_clearance(x,y,r*1.1):continue
        b.box(x,y,h*.5,r*rng.uniform(1.1,2.1),r*rng.uniform(.6,1.6),h,dark,a)
        if j%4==0:b.box(x-.06,y+.03,h+.045,r*1.3,r*.9,.10,edge,a)
b.make('Court | split curb and fallen voussoirs',GND)


# Low traceried screens give both side aisles the same rhythm beyond the paired altars.
for side,wing in ((-1,'West'),(1,'East')):
    for j in range(3):
        pier(f'{wing} chapel | lancet posts {j}',side*(13.85+j*1.46),20.5,4.35,.23,ARCH,.4)
    for j in range(2):
        gaps = [(.46,.69)] if j == (0 if side < 0 else 1) else []
        archivolt(f'{wing} chapel | ruined tracery {j}',side*(14.58+j*1.46),20.5,4.35,
                  .73,1.19,.19,.29,0,gaps)
# Small discontinuous kintsugi seams and splinters catch the grazing light on the wet pavers.
b=B()
for j in range(128):
    x=rng.uniform(-13,13);y=rng.uniform(-19,10)
    if abs(x)<1.05 and y<-11 and j%4:continue
    a=rng.uniform(-pi,pi);ln=rng.uniform(.17,1.32);pts=[(x,y,.012)]
    for k in range(rng.randint(3,8)):
        ang=a+rng.uniform(-.82,.82);d=ln*rng.uniform(.1,.25);x+=d*cos(ang);y+=d*sin(ang);pts.append((x,y,.012))
    width=rng.uniform(.001,.0048); mt=brass if j%4 else silver;b.add([(u,v+dy,.008) for u,v,zz in pts for dy in (-width,width)],[(2*k,2*k+1,2*k+3,2*k+2) for k in range(len(pts)-1)],mt)
    if j%3==0 and len(pts)>3:
        x,y,z=pts[2];b.path([pts[2],(x+.09,y-.04,z),(x+.18,y-.19,z),(x+.26,y-.22,z)],.0015,silver,4)
b.make('Reflecting court | healed hairline fissures',GND)
# Three-dimensional vapor: a low rim of billowing atmosphere at the feet of the ruins.
vol=bpy.data.materials.new('Sea mist | sculpted cumulus volume');vol.use_nodes=True;t=vol.node_tree;o=t.nodes.get('Material Output');t.nodes.remove(t.nodes.get('Principled BSDF'));co=nd(t,'ShaderNodeTexCoord').outputs['Generated'];loc=vec(t,'SUBTRACT',co,(.5,.5,.5));v=nd(t,'ShaderNodeVectorMath');v.operation='LENGTH';setin(t,v,0,loc);rad=v.outputs['Value'];pos=nd(t,'ShaderNodeNewGeometry').outputs['Position'];f=noi(t,vec(t,'MULTIPLY',pos,(.51,.54,.72)),1.13,4,.62,.42);density=mathn(t,'SUBTRACT',mathn(t,'MULTIPLY',f,1.12),.08);density=mathn(t,'SUBTRACT',density,mathn(t,'MULTIPLY',rad,1.25));density=mathn(t,'MAXIMUM',density,0);density=mathn(t,'MULTIPLY',density,2.5);v=nd(t,'ShaderNodeVolumePrincipled');setin(t,v,'Density',density);setin(t,v,'Color',(.31,.40,.65,1));setin(t,v,'Anisotropy',.16);setin(t,v,'Emission Color',(.12,.16,.34,1));setin(t,v,'Emission Strength',mathn(t,'MULTIPLY',density,.20));setin(t,o,'Volume',v.outputs['Volume']);vol.diffuse_color=(.62,.7,.85,1)
for j,(x,y,z,rx,ry,rz) in enumerate([(-10,7,.5,4.4,2.5,1.13),(-11.4,12,1.1,4,2.6,1.9),(-14,17,2.4,5.6,3.5,3.6),(-17,18,4,4.5,3.5,4.5),(-19.2,18,4.7,3,2.6,4.7),(-8,22,.42,3.3,2.1,1.3),(9.2,5.9,.36,3.1,2.1,1.05),(10.8,10,1,4.1,2.1,1.86),(15,16,2.2,7,3.8,3.6),(18.7,19,4.5,5.7,4,5.9),(22.2,18,5.1,4,4,6.4),(7,23,.72,4.5,2.8,1.66),(-8,49,.9,4.8,3.2,2),(8,54,1.2,6.2,4,2.6)]):
    b=B();b.box(0,0,0,2,2,2,vol);obv=b.make('Cloud sea | billowing cell %02d'%j,ATM,(x,y,z));obv.scale=(rx,ry,rz);obv.display_type='WIRE'


# Broken voussoirs remain, but the shafts and springing points stay plumb.
b=B()
for cx,cy,R,z0,H,_w,_d,a,gaps in nave_bays:
    broken=[t for gap in gaps for t in gap]
    for f0 in broken:
        for k in range(12):
            an=pi*(f0+rng.gauss(0,.015));rad=rng.uniform(0,.75);x=(R+rad)*cos(an);Z=z0+(H+rad)*sin(an)+rng.uniform(-.58,.58);X=cx+x*cos(a);Y=cy+x*sin(a)+rng.uniform(-.60,.60);r=rng.uniform(.03,.22);rock(b,X,Y,Z,r,r*rng.uniform(.8,2.3),rng.choice([edge,dark,stone,stone]))
b.make('High nave | spalled stone at the severed ribs',ARCH)
# Glints follow the vertical beam from the port to the eclipse.
b = B()
for i in range(260):
    u=rng.uniform(-.13,1.13)
    position=beam_bottom.lerp(beam_top,u)
    spread=.20+.47*abs(u-.50)
    position.x+=rng.gauss(0,spread)
    position.y+=rng.uniform(-1.45,1.68)
    size=rng.uniform(.004,.025)*(1.55 if i%16==0 else 1)
    b.shard(*position,size*.63,size*rng.uniform(1.5,4.2),[star,vio,opal,amber][i%4],.007,4)
b.make('Flux | dust of stars',ATM)
# Glazed daybreak glowing behind the stone aperture, not on the surface of the floor.
veil('East apse | atmosphere beyond the gate',.3,AY+16,1.7,22,8.5,halo_material('Gate | scattered daybreak',(.13,.18,.44),.85,.34),ATM)

# Cool moonlight on the nave, candlelight and moonstone around the axis.
def light(name,kind,loc,color,pow,size=1,target=None):
    l=bpy.data.lights.new(name,kind);l.color=color;l.energy=pow;o=bpy.data.objects.new(name,l);col(LIGHT).objects.link(o);o.location=loc
    if kind!='SUN':o.visible_glossy=False
    if kind=='AREA':l.shape='DISK';l.size=size
    elif kind=='POINT':l.shadow_soft_size=size
    elif kind=='SUN':l.angle=math.radians(size)
    if target:o.rotation_euler=(Vector(target)-o.location).to_track_quat('-Z','Y').to_euler()
    return o
light('West | moonlight','SUN',(-23,-6,18),(.63,.74,1),.62,8,(0,5,0))
light('North | skylight','AREA',(0,11,23),(.49,.60,1),2150,14,(0,6,0))
light('West | warm grazing rim','AREA',(-13,-5,9),(1,.64,.44),1290,6,(-3,10,4))
light('East | polar bounce','AREA',(13,-5,9),(.44,.66,1),1560,6,(3,10,4))
light('Court | reflected indigo','POINT',(0,AY+1.35,2.6),(.32,.40,1),260,1.5)
light('Relic | raking gold on stone','AREA',(-4,AY-8,13),(1,.84,.60),1850,8,(0,AY,7.1))
light('Relic | blue fissure light','POINT',(0,AY-.5,PORT_Z),(.33,.47,1),660,1.35)
light('Relic | reflected light under the altar','AREA',(0,AY-5,2.1),(.51,.58,1),500,6,(0,AY,6.1))
for side, wing, color in ((-1,'West',(1,.76,.48)),(1,'East',(.49,.70,1))):
    light(f'{wing} altar | offering light','POINT',(side*ALTAR_X,ALTAR_Y-.05,2.16),color,70,.49)
cam=bpy.data.cameras.new('Hero | 24 mm');ob=bpy.data.objects.new('CAM | Across the glass sea',cam);col(LIGHT).objects.link(ob);ob.location=(.0,-23.4,1.65);ob.rotation_euler=(Vector((0,1,0))).to_track_quat('-Z','Y').to_euler();cam.lens=24;cam.shift_y=.071;cam.sensor_width=36;cam.clip_end=350;sc.camera=ob
if bpy.app.version >= (5,0,0):
    t = bpy.data.node_groups.new('Sanctum bloom','CompositorNodeTree')
    sc.compositing_node_group = t
    t.interface.new_socket(name='Image',in_out='OUTPUT',socket_type='NodeSocketColor')
    comp = nd(t,'NodeGroupOutput',490,0)
else:
    sc.use_nodes = True
    t = sc.node_tree
    t.nodes.clear()
    comp = nd(t,'CompositorNodeComposite',490,0)
rr = nd(t,'CompositorNodeRLayers',0,0)
gl = nd(t,'CompositorNodeGlare',240,0)
if 'Type' in gl.inputs:
    gl.inputs['Type'].default_value = 'Fog Glow'
    gl.inputs['Threshold'].default_value = 1.4
else:
    gl.glare_type = 'FOG_GLOW'
    gl.quality = 'HIGH'
    gl.threshold = 1.4
    gl.size = 8
t.links.new(rr.outputs['Image'],gl.inputs['Image'])
t.links.new(gl.outputs['Image'],comp.inputs['Image'])
# Make generated node graphs readable when inspecting a material in the Shader Editor.
for mm in bpy.data.materials:
    if not mm.use_nodes:continue
    tr=mm.node_tree;ends=[q for q in tr.nodes if q.type=='OUTPUT_MATERIAL'];depth={}
    def traverse(node,n):
        if n<=depth.get(node,-1):return
        depth[node]=n
        for socket in node.inputs:
            for link in socket.links:traverse(link.from_node,n+1)
    for q in ends:traverse(q,0)
    rows={}
    for q,level in depth.items():
        i=rows.get(level,0);q.location=(-235*level,-i*302);rows[level]=i+1
for screen in bpy.data.screens:
    for a in screen.areas:
        if a.type=='VIEW_3D':a.spaces.active.region_3d.view_perspective='CAMERA';a.spaces.active.region_3d.view_camera_zoom=9;a.spaces.active.overlay.show_overlays=False;a.spaces.active.shading.color_type='MATERIAL';a.spaces.active.clip_end=360
sc.frame_set(sc.frame_start)
bpy.ops.object.select_all(action='DESELECT');bpy.context.view_layer.objects.active=None
sc.render.filepath='//AstralSanctum.png'
sc['Art direction']='The Sidereal Well / 星穹圣坛 — a fractured marble nave, a suspended altar and an eclipsed world.'
sc['Materials']='All geometry, materials, stars and clouds generated for this scene. No linked images or libraries.'
preview='--draft' in sys.argv
if not preview:bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'AstralSanctum.blend'),compress=True)
# Adapt rendering to this machine, without making the saved scene dependent on its GPU.
try:
    cp=bpy.context.preferences.addons['cycles'].preferences
    for backend in ('OPTIX','CUDA','HIP','METAL','ONEAPI'):
        try:
            cp.compute_device_type=backend;cp.refresh_devices();ds=[d for d in cp.devices if d.type==backend]
            if ds:
                for d in cp.devices:d.use=(d.type==backend)
                sc.cycles.device='GPU';print('Rendering on',backend,[d.name for d in ds],flush=True);break
        except (TypeError,RuntimeError):pass
except Exception as e:print('CPU rendering',e,flush=True)
if preview:sc.render.resolution_percentage=55;sc.cycles.samples=5
sc.render.filepath=str((Path(os.environ.get('TEMP',str(OUT)))/'astral_sanctum_draft.png') if preview else OUT/'AstralSanctum.png')
print('Rendering',len(bpy.data.objects),'objects to',sc.render.filepath,flush=True);bpy.ops.render.render(write_still=True)
