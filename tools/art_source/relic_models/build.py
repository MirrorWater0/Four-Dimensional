"""Build the four-dimensional relic cells with Python + NumPy.
POSITION is the rest projection, UV stores W (or a motion tag) and the surface role, UV2 stores
edge arclength and prism radius. See RelicModel.gdshader for the live projection.
"""
from itertools import combinations, product
from math import cos, pi, sin, sqrt, tau
from pathlib import Path
import json
import struct
import numpy as np

OUTPUT = Path(__file__).resolve().parents[3] / 'asset/UI/RelicModels'
GLASS, PARTITION, LUMEN, EDGE, LINK, FILAMENT, CRYSTAL = range(7)
X, Y, Z = np.eye(3)


def unit(v):
    return v / np.linalg.norm(v)


class Cell:
    def __init__(self, tint):
        self.tint = tint
        self.vertices = []
        self.triangles = []
        self.points = []
        self.edges = {}

    def point(self, v, w=0):
        self.points.append((v*2.8/(3.3-w), w))
        return len(self.points)-1

    def vertex(self, i, normal, kind, u=0, radius=0):
        p,w = self.points[i]
        self.vertices.append((*(p+radius*normal), *normal, w, kind, u, radius))

    def face(self, ids, kind=GLASS):
        a,b,c = [self.points[i][0] for i in ids[:3]]
        normal = unit(np.cross(b-a,c-a))
        start = len(self.vertices)
        for j,i in enumerate(ids):
            self.vertex(i,normal,kind)
            if j >= 2:
                self.triangles.extend((start,start+j-1,start+j))
            edge = tuple(sorted((ids[j-1],i)))
            role = (EDGE,LINK,FILAMENT)[kind]
            if edge not in self.edges or role == EDGE:
                self.edges[edge] = role

    def struts(self):
        # Shared edges are drawn once, with a real hexagonal cross-section.
        for (a,b),kind in self.edges.items():
            axis = unit(self.points[b][0]-self.points[a][0])
            side = unit(np.cross(axis,Z if abs(axis[2]) < .92 else X))
            up = np.cross(axis,side)
            r = {EDGE:.017, LINK:.010, FILAMENT:.014}[kind]
            base = len(self.vertices)
            for i in range(6):
                normal = side*cos(tau*i/6)+up*sin(tau*i/6)
                self.vertex(a,normal,kind,0,r)
                self.vertex(b,normal,kind,1,r)
                j,k = base+2*i,base+2*((i+1)%6)
                self.triangles.extend((j,k,j+1, k,k+1,j+1))

    def ring(self, center, u, v, w, count, offset=0):
        return [self.point(center + cos(a)*u + sin(a)*v,w)
                for a in (tau*j/count+offset for j in range(count))]

    def join(self, a, b, kind=GLASS):
        for i in range(len(a)):
            self.face([a[i-1],a[i],b[i],b[i-1]],kind)

    def bipyramid(self, a, ring, b, kind=GLASS):
        for i in range(len(ring)):
            self.face([a,ring[i-1],ring[i]],kind)
            self.face([b,ring[i],ring[i-1]],kind)

    def nucleus(self, size):
        self.bipyramid(self.point(-size[1]*Y,-.12),
            self.ring(0*X,X*size[0],Z*size[2],0,4,pi/4),self.point(Y*size[1],.12),LUMEN)

    def save(self, name):
        self.struts()
        vertices = np.array(self.vertices,dtype='<f4')
        indices = np.array(self.triangles)
        assert len(vertices) < 65536 and np.isfinite(vertices).all()
        rgba = np.frombuffer(bytes.fromhex(self.tint+'ff'), dtype=np.uint8) / 255
        colors = np.tile(np.uint8(rgba**2.2*255+.5), (len(vertices),1))
        views, accessors, blob = [], [], bytearray()

        def stream(array, kind, component=5126, **kwargs):
            views.append(dict(buffer=0, byteOffset=len(blob), byteLength=array.nbytes))
            blob.extend(array.tobytes())
            blob.extend(b'\0'*(-len(blob)%4))
            i = len(accessors)
            accessors.append(dict(bufferView=i, componentType=component, count=len(array), type=kind, **kwargs))
            return i

        positions = vertices[:,:3]
        attrs = dict(POSITION=stream(positions,'VEC3', min=positions.min(0).tolist(), max=positions.max(0).tolist()),
                     NORMAL=stream(vertices[:,3:6], 'VEC3'), TEXCOORD_0=stream(vertices[:,6:8], 'VEC2'),
                     TEXCOORD_1=stream(vertices[:,8:10], 'VEC2'),
                     COLOR_0=stream(colors,'VEC4',5121,normalized=True))
        primitive = dict(attributes=attrs, indices=stream(indices.flatten().astype('<u2'),'SCALAR',5123), material=0)
        scene = dict(asset={'version':'2.0'}, scene=0, scenes=[{'nodes':[0]}], nodes=[dict(name=name,mesh=0)],
                     meshes=[dict(name=name,primitives=[primitive])], materials=[dict(doubleSided=True)],
                     buffers=[dict(byteLength=len(blob))], bufferViews=views, accessors=accessors)
        header = json.dumps(scene, separators=(',',':')).encode()
        header += b' '*(-len(header)%4)
        raw = struct.pack('<4sIII4s', b'glTF', 2, 28+len(header)+len(blob), len(header), b'JSON')
        OUTPUT.mkdir(exist_ok=True, parents=True)
        (OUTPUT / (name+'.glb')).write_bytes(raw + header + struct.pack('<I4s',len(blob),b'BIN\0') + blob)
        print(name, indices.size//3, 'triangles')


def eye():
    m = Cell('ff88ac')
    equator = m.ring(0*X,1.26*Y,1.20*Z,.15,6,pi/2)
    m.bipyramid(m.point(-2.22*X),equator,m.point(2.22*X))
    m.nucleus((.51,.89,.51))
    m.save('WeakeningEye')


def vitality():
    m = Cell('6aefd4')
    rings = [m.ring(h*Y,r*X,r*Z,w,5,pi*.11) for h,r,w in
             [(-1.72,.52,-.18),(-.97,1.05,.25),(.97,1.05,.25),(1.72,.52,-.18)]]
    for a,b in zip(rings,rings[1:]):
        m.join(a,b)
    m.face(rings[0])
    m.face(rings[-1])
    m.nucleus((.63,.99,.63))
    m.save('VitalityCapsule')


def fusion():
    m = Cell('ffbf70')
    # Two dual tetrahedra bound a common octahedral core.
    for s in (-1,1):
        ids = [m.point(s*np.array([x,y,x*y])*1.08,s*.37) for x,y in product((-1,1),repeat=2)]
        for triangle in combinations(ids,3):
            m.face(triangle)
    m.nucleus((.45,.43,.45))
    m.save('FusionCore')


def matrix():
    m = Cell('72d2ff')
    # Keep the eight corners of each cell in one octant. Their signs give
    # the rigid separation direction in the shader, even at the inner corners.
    faces = [(0,1,3,2), (4,6,7,5), (0,4,5,1),
             (2,3,7,6), (0,2,6,4), (1,5,7,3)]
    corners = np.array(list(product((-1,1), repeat=3)))
    for octant in corners:
        center = .60*octant
        ids = [m.point(center+.51*corner) for corner in corners]
        for face in faces:
            m.face([ids[i] for i in face])
    assert len(m.points) == 8*8 and len(m.edges) == 8*12
    m.save('MatrixShield')


def voice():
    m = Cell('c3a2ff')
    rings = []
    for i in range(-2,3):
        r = 1.45-.38*abs(i)
        ring = m.ring(.914*i*X,Y*r,Z*r,.16*cos(i*pi/2),6,0)
        m.face(ring)
        if rings:
            for j in (0,2,4):
                m.edges[rings[-1][j],ring[j]] = LINK
        rings.append(ring)
    m.nucleus((.72,.28,.28))
    m.save('IonizedVoice')


# For the new collection UV.x holds (motion * 16 + parameter) instead of W.
# Each solid can move independently without an extra node or draw call.
FIXED, Y_SPIN, Z_SPIN, RISE, SPREAD, PULSE, TWIST, FAN, SHIFT, BEND, ORBIT, GEAR = range(12)


def radial(a):
    return X*cos(a)+Z*sin(a)


class Lattice(Cell):
    def __init__(self, tint):
        super().__init__(tint)
        self.motion = []

    def point(self, v, motion=0):
        self.motion.append(motion)
        return super().point(v)

    def vertex(self, i, normal, kind, u=0, radius=0):
        p,_ = self.points[i]
        self.vertices.append((*(p+radius*normal), *normal, self.motion[i], kind, u, radius))

    def loop(self, center, u, v, n, motion=0, kind=EDGE, angle=0):
        ids = self.ring(center,u,v,motion,n,angle)
        for i,j in zip(ids,ids[1:]+ids[:1]):
            self.edges[tuple(sorted((i,j)))] = kind
        return ids

    def prism(self, outline, depth, motion=0, kind=GLASS):
        a,b = [[self.point(p+s*depth,motion) for p in outline] for s in (-1,1)]
        self.join(a,b,kind)
        self.face(a,kind)
        self.face(b,kind)

    def box(self, center, x, y, z, motion=0, kind=GLASS):
        self.prism([center+i*x+j*y for i,j in [(-1,-1),(-1,1),(1,1),(1,-1)]],z,motion,kind)

    def gem(self, center, x, y, z, motion=0, kind=LUMEN, sides=4):
        self.bipyramid(self.point(center-y,motion),self.ring(center,x,z,motion,sides),
                       self.point(center+y,motion),kind)

    def layer(self, y, radius, n, motion=0, kind=GLASS, angle=0):
        ids = self.ring(y*Y,radius*X,radius*Z,motion,n,angle)
        self.face(ids,kind)
        return ids


def move(mode, parameter=0):
    assert abs(parameter)<8
    return 16*mode+parameter


def blessing():
    m = Lattice('ffe4a1')
    # Paired fan vaults and a suspended halo.
    for s in (-1,1):
        for i in range(3):
            a = X*s*(.12+.19*i)+Y*(-1.28+.21*i)
            b = X*s*(1.05+.41*i)+Y*(-.07+.43*i)-Z*(.08+.22*i)
            c = X*s*(.32+.29*i)+Y*(-.08+.32*i)+Z*.34
            m.prism([a,b,c],Z*.092,move(FAN,s*(i+1)))
    m.loop(1.41*Y,.93*X,.93*Z,10,move(Y_SPIN,1))
    m.gem(.32*Y,.29*X,1.03*Y,.32*Z,move(PULSE))
    m.save('Blessing')


def banner():
    m = Lattice('79d5ff')
    # Adjacent vertical ribs transmit a phase wave through the forked standard.
    for j in range(3):
        xs = [-1.46+j*.94,-.62+j*.94]
        bottom = [-1.48,-.84,-.84,-1.48]
        points = [X*x+Y*y for x,y in [(xs[0],1.32),(xs[1],1.32),
                  (xs[1],bottom[j+1]),(xs[0],bottom[j])]]
        m.prism(points,.21*Z,move(BEND,j))
    m.gem(1.57*Y,1.83*X,.16*Y,.18*Z)
    m.gem(.23*Y+.46*Z,.38*X,.71*Y,.29*Z,move(PULSE))
    m.save('BattleBanner')


def badge():
    m = Lattice('71c7ff')
    # A double hexagonal bezel enclosing a rotating triangular bipyramid.
    for s in (-1,1):
        a = m.ring(.46*s*Z,1.74*X,1.74*Y,0,6,pi/2)
        b = m.ring(.67*s*Z,1.32*X,1.32*Y,0,6,pi/2)
        m.join(a,b)
        if s<0:
            back = a
        else:
            m.join(back,a,PARTITION)
    m.gem(0*X,.84*X,1.02*Y,.84*Z,move(Y_SPIN,-1),LUMEN,3)
    m.save('GuardBadge')


def beacon():
    m = Lattice('6affaf')
    for i in range(3):
        r = .75+.46*i
        m.loop(Y*(-.32+.56*i),X*r,Z*r,8,move(RISE,i*2.094))
    m.gem(-.77*Y,.46*X,1.25*Y,.46*Z,move(Y_SPIN,1),GLASS,5)
    for x,y in ((.51,.14),(.14,.53)):
        m.box(1.13*Y,x*X,y*Y,.14*Z,move(PULSE,.8),LUMEN)
    m.save('HealingBeacon')


def cleft():
    m = Lattice('ff749d')
    for i in (-1,0,1):
        center = i*(X*.88-Y*.27)
        outline = [center+X*x+Y*y for x,y in ((.2,1.57),(.54,.54),(-.27,-1.56),(-.53,-.4))]
        m.prism(outline,Z*.42,move(SHIFT,i),LUMEN if not i else GLASS)
    m.save('ArmorBreaker')


def compression():
    m = Lattice('ffc85d')
    # Six pyramids close along the normals of the faces of a cube.
    for a,b,c in [(X,Y,Z),(Y,Z,X),(Z,X,Y)]:
        for s in (-1,1):
            face = m.ring(a*s*1.52,b*.79,c*.79,move(SPREAD),4,pi/4)
            apex = m.point(a*s*.56,move(SPREAD))
            m.face(face)
            for i in range(4):
                m.face([apex,face[i-1],face[i]])
    m.gem(0*Y,.42*X,.42*Y,.42*Z,move(PULSE,3.14))
    m.save('CompressionCore')


def membership():
    m = Lattice('ffd183')
    outline = [(-1.65,.75),(-1.37,1.04),(1.65,1.04),(1.65,-.74),(1.37,-1.04),(-1.65,-1.04)]
    for s in (-1,1):
        m.prism([x*X+y*Y+.33*s*Z for x,y in outline],.065*Z,move(SHIFT,s))
    m.gem(-.66*X+.77*Z,.44*X,.63*Y,.18*Z,move(SHIFT,1))
    for i in range(3):
        m.box(X*(.32+i*.31)+.58*Z,.061*X,(.25+.14*i)*Y,.033*Z,move(RISE,i*1.1),LUMEN)
    m.save('MembershipCard')


def toolbox():
    m = Lattice('9ed3ff')
    m.box(-.57*Y,1.59*X,.58*Y,.77*Z)
    for s in (-1,1):
        m.box(s*.83*X+.41*Y,.76*X,.32*Y,.77*Z,move(SHIFT,s))
    m.prism([X*x+Y*y for x,y in [(-.86,.88),(-.55,1.47),(.55,1.47),(.86,.88)]],.22*Z)
    m.gem(.85*Z,.27*X,.46*Y,.21*Z,move(PULSE))
    m.save('Toolbox')


def backpack():
    m = Lattice('89b8ff')
    for s in (-1,1):
        # The two bonus draws rise from the open pouch.
        m.box(s*.56*X+.53*Y+s*.19*Z,.52*X,.94*Y,.088*Z,move(RISE,1.57*s))
    a = m.ring(-1.44*Y,1.36*X,.79*Z,0,4,pi/4)
    b = m.ring(.3*Y,1.87*X,1.13*Z,0,4,pi/4)
    m.join(a,b)
    m.face(a)
    m.gem(-.55*Y+.83*Z,.53*X,.38*Y,.21*Z,move(PULSE))
    m.save('Backpack')


def battery():
    m = Lattice('ffca4c')
    for s in (-1,1):
        m.box(Y*s*1.25,.87*X,.19*Y,.62*Z)
        m.box(X*s*.91,.068*X,1.02*Y,.53*Z)
    m.box(1.65*Y,.39*X,.14*Y,.33*Z)
    bolt = [(.38,1),(-.63,-.13),(-.07,-.13),(-.38,-1),(.63,.13),(.07,.13)]
    # Split the concave bolt at the two inside corners for convex caps.
    a,b = [[m.point(x*X+y*Y+s*.17*Z,move(PULSE)) for x,y in bolt] for s in (-1,1)]
    m.join(a,b,LUMEN)
    for cap in (a,b):
        m.face([cap[5],*cap[:3]],LUMEN)
        m.face(cap[2:],LUMEN)
        del m.edges[cap[2],cap[5]]
    m.save('EnergyTank')


def reservoir():
    m = Lattice('ffad61')
    a = m.layer(-1.45,1.08,6)
    b = m.layer(1.45,1.08,6)
    for i in (0,2,4):
        m.edges[a[i],b[i]] = EDGE
    for i in range(-1,2):
        m.layer(i*.64,.94,6,move(RISE,i*1.7),LUMEN if not i else GLASS)
    m.save('EnergyStorageTank')

def spiral():
    m = Lattice('8eefff')
    # Two counterposed helical rails, joined only across the width of each helix.
    for j in range(2):
        previous = None
        for i in range(12):
            h = Y*(i/11-.5)*3.23
            r = radial(i*tau/10+j*pi)
            pair = [m.point(h+r*s,move(Y_SPIN,1)) for s in (.61,1.26)]
            if previous:
                m.face([previous[0],previous[1],pair[1],pair[0]])
                m.edges[tuple(previous)] = LINK
            previous = pair
    m.gem(0*Y,.19*X,1.86*Y,.19*Z)
    m.save('SpiralAccelerator')


def converter():
    m = Lattice('ffc178')
    for side in (-1,1):
        for j in range(3):
            a = j*tau/3+side*pi/6
            def point(r,da):
                return X*(r*cos(a+da))+Y*(r*sin(a+da))+Z*.47*side
            m.prism([point(.39,0),point(1.56,.21),point(1.7,1.0),point(.87,.72)],
                    Z*.119,move(Z_SPIN,side))
    m.gem(0*Z,.45*X,.46*Y,.92*Z,move(PULSE))
    m.save('MechanicalEnergyConverter')


def refraction():
    m = Lattice('8cd7ff')
    m.prism([X*x+Y*y for x,y in [(0,1.67),(-1.49,-1.04),(1.49,-1.04)]],Z*.83)
    m.gem(-1.04*X,.99*X,.101*Y,.11*Z)
    for i in (-1,0,1):
        tip = 1.98*X+i*.72*Y
        m.prism([0*X,tip+.08*Y,tip-.08*Y],Z*.056,move(FAN,i),LUMEN)
    m.save('Refractometer')


def purifier():
    m = Lattice('78ffe7')
    for i in range(5):
        a = i*tau/5
        u,v = radial(a),radial(a+pi/2)
        m.bipyramid(m.point(-1.36*Y,move(TWIST)),
                    m.ring(.14*Y+1.10*u,.44*u,.62*v,move(TWIST),4),
                    m.point(.94*Y+1.64*u,move(TWIST)))
    m.gem(.92*Y,.4*X,.98*Y,.4*Z,move(PULSE))
    m.save('Purifier')


def helmet():
    m = Lattice('a4b7ff')
    a = m.layer(.43,1.46,6,angle=pi/6)
    b = m.layer(1.15,.89,6,angle=pi/6)
    m.join(a,b)
    for s in (-1,1):
        outline = [X*s*x+Y*y+Z*z for x,y,z in
                   [(1.28,.22,.63),(.19,-.11,1.11),(.29,-1.49,.64),(1.17,-.84,.42)]]
        m.prism(outline,.34*Z,move(SHIFT,s))
    m.gem(.59*Y,.152*X,1.35*Y,.88*Z,move(PULSE),LUMEN)
    m.save('KnightHelmet')


def stone():
    m = Lattice('ff6689')
    # Golden rectangles are the three great sections of the icosahedron.
    phi = (1+sqrt(5))/2
    points = [.985*(a*s+phi*b*t) for a,b in [(X,Y),(Y,Z),(Z,X)]
              for s,t in product((-1,1),repeat=2)]
    for v in points:
        m.point(v,move(Y_SPIN,1))
    for tri in combinations(range(12),3):
        if all(np.linalg.norm(points[a]-points[b])<2 for a,b in combinations(tri,2)):
            m.face(tri)
    assert len(m.edges)==30
    m.gem(0*X,.78*X,.81*Y,.78*Z,move(Y_SPIN,-1))
    m.save('PhilosophersStone')


def hourglass():
    m = Lattice('b496ff')
    for s in (-1,1):
        a = m.layer(s*1.48,1.26,6,move(Y_SPIN,s))
        b = m.ring(s*.11*Y,.19*X,.19*Z,move(Y_SPIN,s),6)
        m.join(a,b)
        m.gem(.75*s*Y,.44*X,.51*Y,.44*Z,move(RISE,s*1.57),LUMEN,3)
    m.save('EternalGlass')


def regalia():
    m = Lattice('ffe392')
    # A heraldic vertical axis and two detached wings.
    m.bipyramid(m.point(-.65*Y),m.ring(.34*Y,.44*X,.37*Z,0,4),m.point(2.08*Y))
    for s in (-1,1):
        m.prism([s*x*X+y*Y for x,y in [(.14,-.55),(1.36,.09),(.88,-.73),(.35,-.88)]],
                .21*Z,move(FAN,s*2))
    m.gem(-1.23*Y,.27*X,.87*Y,.27*Z,move(Y_SPIN,1),GLASS)
    m.gem(-.59*Y+.35*Z,.31*X,.37*Y,.28*Z,move(PULSE))
    m.save('KingsSword')


def pulse():
    m = Lattice('eb8aff')
    for i in range(3):
        x,y = [(X,Y),(X,Z),(Y,Z)][i]
        radius = 1.9-.37*i
        m.loop(0*X,radius*x,radius*y,10,move(ORBIT,i))
    m.gem(0*X,.62*X,.73*Y,.62*Z,move(PULSE,1.5))
    m.save('PulseController')


def array_expander():
    m = Lattice('99abff')
    for i in range(4):
        u,v = radial(i*pi/2),radial((i+1)*pi/2)
        center = 1.34*u
        m.box(center,.16*u,.87*Y,.64*v,move(SPREAD))
    m.gem(0*Y,.64*X,1.58*Y,.64*Z,move(Y_SPIN,-1))
    m.save('ArrayExpander')


class Contour(Lattice):
    """Sweep a thin continuous wire along each authored silhouette. No internal struts."""
    def trace(self, curve, motion=FIXED, radius=.021, steps=128, closed=True):
        start = len(self.vertices)
        sides = 8
        for i in range(steps if closed else steps+1):
            t = i/steps
            p = self.point(curve(t),motion)
            tangent = unit(curve(t+.0001)-curve(t-.0001))
            side = unit(np.cross(tangent,Z))
            up = np.cross(tangent,side)
            for j in range(sides):
                a = tau*j/sides
                self.vertex(p,side*cos(a)+up*sin(a),EDGE,t,radius)
                if i or closed:
                    k = i*sides+j
                    l = i*sides+(j+1)%sides
                    b,c = (k-sides)%(steps*sides),(l-sides)%(steps*sides)
                    self.triangles.extend(start+v for v in (k,b,c,k,c,l))

    def crystal(self, curve, motion=FIXED, center=None, inner=None, steps=96):
        # A single membrane spanning the wire, with no visible triangulation.
        start = len(self.vertices)
        if inner is None:
            self.vertex(self.point(center,motion), Z, CRYSTAL)
        for i in range(steps):
            t = i/steps
            self.vertex(self.point(curve(t),motion), Z, CRYSTAL)
            if inner is None:
                self.triangles.extend((start,start+1+i,start+1+(i+1)%steps))
            else:
                self.vertex(self.point(inner(t),motion), Z, CRYSTAL)
                j,k = start+2*i,start+2*((i+1)%steps)
                self.triangles.extend((j,k,j+1,k,k+1,j+1))

    def circle(self, center, size, motion=FIXED, radius=.021, glass=False):
        def point(t):
            return center+size*(cos(tau*t)*X+sin(tau*t)*Y)
        steps = 128 if glass else 48
        self.trace(point,motion,radius,steps)
        if glass:
            self.crystal(point,motion,center,steps=steps)

    def star(self, center, size, motion=FIXED):
        def point(t):
            a = tau*t
            # Round off the four tips to keep the swept normal continuous.
            return center + size*(.76*(cos(a)**3+.06*cos(a))*X+(sin(a)**3+.06*sin(a))*Y)
        self.trace(point,motion,.019,96)
        self.crystal(point,motion,center+.16*size*Z)


def field_equation():
    m = Contour('55ffcf')
    # Three inclined orbital planes, each carrying one charge around the shared core.
    turn = move(Z_SPIN, 1)
    for i in range(3):
        a = pi/2 + i*tau/3
        u = X*cos(a)+Y*sin(a)
        v = .57*(Y*cos(a)-X*sin(a))+.63*Z
        m.trace(lambda t: 1.91*(cos(tau*t)*u+sin(tau*t)*v),turn)
        m.circle(1.91*u, .16, turn)
    m.star(0*X, .59, move(PULSE))
    m.save('FieldEquation')


def infinite_engine():
    m = Contour('ffb967')
    # Two edges of a single ribbon. Opposite depths keep the crossing open.
    def belt(s):
        def point(t):
            a = tau*t
            p = 1.94*sin(a)*X+1.03*sin(2*a)*Y+.48*cos(a)*Z
            normal = unit(1.94*cos(a)*Y-2.06*cos(2*a)*X)
            return p + s*((.16+.04*cos(4*a))*normal+.04*Z)
        return point
    m.crystal(belt(1),inner=belt(-1),steps=192)
    for s in (-1,1):
        m.trace(belt(s),steps=192)
        axle = 1.17*s
        center = axle*X+.17*Z
        def pinion(t):
            a = tau*t
            r = .317+.061*np.tanh(2.0*cos(6*a))
            return center+r*(X*cos(a)+Y*sin(a))
        m.trace(pinion,move(GEAR,axle),steps=144)
        m.circle(center,.106,radius=.018)
    m.save('InfiniteEngine')


def mirror_reflection():
    m = Contour('95ceff')
    c = .54*Y
    m.circle(c,1.37,radius=.024,glass=True)
    # A partial rear arc at a different depth, leaving the face entirely open.
    def crescent(t):
        a = pi*(.10+1.8*t)
        return c + (1.37+.19*sin(pi*t))*(cos(a)*X+sin(a)*Y) - .28*sin(pi*t)*Z
    m.trace(crescent,radius=.015,closed=False)
    m.trace(lambda t: (.19-.09*cos(tau*t)+.05*cos(2*tau*t))*sin(tau*t)*X
            +(-1.47+.65*cos(tau*t))*Y+.22*(1-cos(tau*t))*Z)
    m.star(-.19*X+.53*Y+.09*Z,.64,move(RISE,1))
    m.star(.57*X+1.00*Y+.16*Z,.24,move(RISE,1))
    m.save('MirrorReflection')


def curse():
    m = Lattice('db589a')
    for i in range(5):
        a = tau*i/5+pi/2
        p = X*cos(a)+Y*sin(a)
        v = Y*cos(a)-X*sin(a)
        m.prism([.54*p+.36*v,1.93*p-.21*v,.99*p-.46*v],Z*.32,move(Z_SPIN,-1))
    m.gem(0*X,.35*X,.59*Y,.35*Z,move(PULSE))
    m.save('curse')


def phantom_aegis():
    """A faceted shield prism surrounded by two afterimage arcs."""
    m = Contour('75d9ff')
    m.circle(0 * Y, 1.38, radius=.026, glass=True)
    # Four-point shield silhouette, with a luminous inner diamond.
    outline = [(-.92 * X + .38 * Y), (.92 * X + .38 * Y),
               (.66 * X - .82 * Y), (0 * X - 1.28 * Y),
               (-.66 * X - .82 * Y)]
    m.prism(outline, .16 * Z, move(PULSE), LUMEN)
    m.star(0 * X + .05 * Y, .46, move(PULSE))
    # Two offset arcs imply the relic's paired afterimages.
    m.circle(-.42 * X, .34, move(Y_SPIN, 1), radius=.018)
    m.circle(.42 * X, .34, move(Y_SPIN, -1), radius=.018)
    m.save('PhantomAegis')


def collection():
    for make in (blessing,banner,badge,beacon,cleft,compression,membership,toolbox,
                 backpack,battery,reservoir,spiral,converter,refraction,purifier,helmet,
                 stone,hourglass,regalia,pulse,array_expander,field_equation,infinite_engine,
                 mirror_reflection,phantom_aegis,curse):
        make()


if __name__ == '__main__':
    eye()
    vitality()
    fusion()
    matrix()
    voice()
    collection()
