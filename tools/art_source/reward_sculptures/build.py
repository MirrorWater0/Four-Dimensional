"""Build the independently moving pieces of each reward in Blender."""
from math import cos, sin, pi, tau
from pathlib import Path
import sys

import bpy
from mathutils import Vector

OUT = Path(__file__).resolve().parents[3] / "asset/UI/RewardSculptures"
OUT.mkdir(parents=True, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)


def material(name, color):
    mat = bpy.data.materials.new(name)
    mat.diffuse_color = (*color, 1)
    return mat


MATERIALS = (material("Projection membrane", (.77, .81, .86)),
             material("Projection trace", (.55, .72, .78)),
             material("Projection pane", (.27, .36, .48)),
             material("Projection inlay", (.85, .93, .98)))
FRONT = Vector((0, -1, 0))


def point(x, height, depth=0):
    return Vector((x, depth, height))


def spline(knots):
    """Interpolate authored knots in the front silhouette, with depth at each crossing."""
    pts = [point(*k) for k in knots]

    def sample(u):
        t = min(1, max(0, u)) * (len(pts) - 1)
        i = min(int(t), len(pts) - 2)
        t -= i
        a, b, c, d = pts[max(0, i-1)], pts[i], pts[i+1], pts[min(i+2, len(pts)-1)]
        return .5 * (2*b + (-a+c)*t + (2*a-5*b+4*c-d)*t*t + (-a+3*b-3*c+d)*t*t*t)
    return sample


def ellipse(rx, rz, angle, depth, start, sweep, x=0, z=0):
    def sample(u):
        t = start + sweep*u
        a, b = rx*cos(t), rz*sin(t)
        return point(x+a*cos(angle)-b*sin(angle), z+a*sin(angle)+b*cos(angle), depth*sin(t))
    return sample


def axes(path, u):
    tangent = (path(min(1, u+.0005))-path(max(0, u-.0005))).normalized()
    side = FRONT.cross(tangent)
    if side.length_squared < .00001:
        side = Vector((1, 0, 0)).cross(tangent)
    side.normalize()
    return side, tangent.cross(side).normalized()


class Surface:
    def __init__(self):
        self.verts, self.uv, self.faces, self.slots = [], [], [], []

    def strips(self, rows, slot, wrap=False):
        base = len(self.verts)
        n = len(rows[0])
        for j, row in enumerate(rows):
            for i, v in enumerate(row):
                self.verts.append(v)
                self.uv.append((i/(n-1), j/(len(rows)-1)))
            if j == 0:
                continue
            for i in range(n if wrap else n-1):
                a = base+(j-1)*n+i
                b = base+(j-1)*n+(i+1)%n
                self.faces.append((a, b, b+n, a+n))
                self.slots.append(slot)

    def foil(self, path, width, twist=.5, phase=0, steps=76):
        rows = []
        for j in range(steps+1):
            u = j/steps
            side, normal = axes(path, u)
            turn = twist*sin(tau*u + phase) + .22*cos(pi*u)
            across = side*cos(turn) + normal*sin(turn)
            ridge = normal*cos(turn) - side*sin(turn)
            # Off-centre keel and unequal bevels give each face a distinct reflection.
            w = width*(.015+.985*sin(pi*u)**.67)*(.81+.19*sin(tau*u+phase))
            p = path(u)
            rows.append([p+w*(across*s+ridge*h) for s, h in
                         ((-1, 0), (-.81, .16), (-.16, .48), (.73, .10), (1, 0))])
        self.strips(rows, 0)

    def wire(self, path, radius=.009, steps=80):
        rows = []
        for j in range(steps+1):
            u = j/steps
            side, normal = axes(path, u)
            p = path(u)
            rows.append([p+radius*(cos(k*tau/5)*side+sin(k*tau/5)*normal) for k in range(5)])
        self.strips(rows, 1, True)

    def blade(self, knots, width, twist=.5, phase=0):
        self.foil(spline(knots), width, twist, phase)

    def meridian(self, rx, rz, angle, depth, start, sweep, ticks=0, x=0, z=0):
        arc = ellipse(rx, rz, angle, depth, start, sweep, x, z)
        self.wire(arc)
        origin = point(x, z)
        for i in range(ticks):
            p = arc(.11+i*.039)
            radial = (p-origin).normalized()
            length = .065 if i%3 == 0 else .034
            self.wire(lambda u: p + radial*(.014+u*length), .005, 2)

    def emit(self, name, center, scale, smooth=False):
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata([(p-center)*scale for p in self.verts], [], self.faces)
        for mat in MATERIALS:
            mesh.materials.append(mat)
        uv = mesh.uv_layers.new(name="Ribbon")
        for face, slot in zip(mesh.polygons, self.slots):
            face.material_index = slot
            face.use_smooth = True
            for i in face.loop_indices:
                uv.data[i].uv = self.uv[mesh.loops[i].vertex_index]
        # Smooth along the ribbon, while keeping the longitudinal creases sharp.
        for edge in mesh.edges:
            a, b = edge.vertices
            edge.use_edge_sharp = not smooth and self.uv[a][0] == self.uv[b][0]
        mesh.update()
        bpy.context.collection.objects.link(bpy.data.objects.new(name, mesh))


def blessing(c, o):
    # A winged crystal with a detached halo.
    star(c, point(0, .03, -.24), .31, .62)
    for s in (-1, 1):
        for i in range(3):
            c.blade([(s*.03,-.89+.14*i,.12),(s*.34,-.48+.20*i,-.15),
                     (s*(.64+.08*i),-.31+.28*i,.09),(s*(.75+.16*i),.01+.32*i,.18)],
                    .112+.016*i, .68, i*.49)
        star(c, point(.46*s,.41,0), .045, .102)
    o.meridian(.72,.17,.04,.53,0,tau,9,0,.83)
    o.foil(ellipse(.79,.21,.04,.53,2.8,3.91,0,.83),.053)
    star(o, point(0,.83,-.02),.06,.115)


def segment(surface, a, b, radius):
    surface.wire(lambda u: a.lerp(b, u), radius, 2)


def star(surface, origin, w, h, place=point):
    # Each ray is a folded kite, alternating bright and shaded facets.
    for i in range(4):
        a = i*pi/2
        def p(t, r, depth):
            return origin + place(w*r*cos(t),h*r*sin(t),depth)
        surface.strips([[p(a-pi/4,.29,0),p(a,1,0)],
                        [p(a,0,-.31*w),p(a+pi/4,.29,0)]], 3 if i%2 == 0 else 0)


def diamond(surface, place, x, z, w, h):
    surface.strips([[place(x-w,z,0),place(x,z+h,0)],
                    [place(x,z-h,0),place(x+w,z,0)]], 3)


def relic(c, o):
    # A closed silver trefoil. A cambered face rolls into a narrow polished edge.
    profile = [(1,0),(.982,.105),(.93,.162),(.84,.19),(.55,.26),(.22,.298),
               (-.12,.31),(-.52,.28),(-.84,.19),(-.93,.162),(-.982,.105)]
    profile += [(-x,-h) for x,h in profile]
    steps, n = 288, len(profile)
    for i in range(steps):
        t = tau*i/steps
        p = point(2*sin(2*t)+sin(t), 2*cos(2*t)-cos(t), .79*sin(3*t))
        tangent = point(4*cos(2*t)+cos(t), -4*sin(2*t)+sin(t), 2.37*cos(3*t)).normalized()
        side = FRONT.cross(tangent).normalized()
        normal = tangent.cross(side)
        roll = .64*sin(3*t+.6) + .18
        across = side*cos(roll) + normal*sin(roll)
        ridge = normal*cos(roll) - side*sin(roll)
        width = .535 + .075*cos(3*t-.5)
        for j, (x,h) in enumerate(profile):
            c.verts.append(p + width*(x*across+h*ridge))
            c.uv.append((.5+.5*x, i/steps))
            a, b = i*n+j, i*n+(j+1)%n
            c.faces.append((a, b, (b+n)%(steps*n), (a+n)%(steps*n)))
            c.slots.append(0)


def card(surface, place):
    # Clipped corners, a stepped silver bezel and a single translucent face.
    outline = [(-.57,.79),(-.43,.96),(.39,.96),(.57,.77),
               (.57,-.80),(.43,-.96),(-.39,-.96),(-.57,-.77)]
    rim = []
    for x,z in outline+[outline[0]]:
        rim.append([place(x*s,z*s,d) for s,d in
                    ((1,.018),(.98,-.028),(.92,-.041),(.90,0))])
    surface.strips(rim, 0)
    surface.strips([[place(-left,z,.012),place(right,z,.012)] for z,left,right in
                    ((-.94,.38,.42),(-.76,.55,.55),(.77,.55,.55),(.94,.42,.38))], 2)
    # A few etched lines frame the central symbol like a collectible skill card.
    for s in (-1,1):
        def ink(x,z):
            return place(s*x,s*z,-.038)
        segment(surface, ink(-.38,.70), ink(.11,.70), .008)
        segment(surface, ink(.17,.70), ink(.27,.70), .008)
        segment(surface, ink(-.43,.56), ink(-.43,.35), .007)
        diamond(surface, lambda x,z,d: place(s*x,s*z,d-.045), .36,.70,.043,.054)


def rare(c, o):
    def face(x,z,d):
        return point(x+.082*z,z-.048*x,d+.13*x)
    card(c, face)
    # Compass rose and concentric etched orbits on the foil back.
    star(o,point(0,0,-.092),.35,.57,face)
    for r in (.296,.397):
        c.wire(lambda u: face(r*cos(tau*u),r*sin(tau*u),-.055),.006)
    for i in range(32):
        a = i*tau/32
        segment(c,face(.32*cos(a),.32*sin(a),-.06),
                face((.38 if i%4==0 else .35)*cos(a),(.38 if i%4==0 else .35)*sin(a),-.06),.005)
    for s in (-1,1):
        for t in (-1,1):
            segment(c,face(s*.40,0,-.05),face(0,t*.61,-.05),.006)
            diamond(c,lambda x,z,d: face(x,z,d-.06),s*.32,t*.48,.025,.056)
        for i in range(3):
            x = (i-1)*.069
            diamond(c, lambda a,b,d: face(a,b,d-.05), x,s*.805,.020,.030)


def transform(c, o):
    for sign, surface in ((-1,c),(1,o)):
        def face(x,z,d):
            a = -sign*.19
            return point(.49*sign + .76*x*cos(a)-.82*z*sin(a),
                         .14*sign + .76*x*sin(a)+.82*z*cos(a),
                         d+sign*.16+.10*x)
        card(surface, face)
        # Opposite arrowheads make the exchange legible even at rest.
        def ink(x,z,d=0):
            return face(-sign*x,-sign*z,d-.072)
        surface.strips([[ink(-.29,.035),ink(-.29,-.035)],
                        [ink(.07,.035),ink(.07,-.035)]], 3)
        surface.strips([[ink(.06,.14),ink(.06,-.14)],
                        [ink(.25,.007),ink(.25,-.007)]], 3)
        path = spline([(sign*.63,-sign*.29,-.08),(sign*.33,-sign*.46,-.29),
                       (0,-sign*.40,-.36),(-sign*.26,-sign*.26,-.21),
                       (-sign*.45,sign*.05,.28)])
        surface.foil(path,.048,.76,sign)
        for i in range(3):
            star(surface,path(.39+i*.105)+point(0,-sign*.112),.034,.055)


def talent(c, o):
    # Binary stars on an inclined orbital plane.
    for s in (-1,1):
        x,z = .43*s,.265*s
        star(c,point(x,z,-.09),.36,.52)
        c.meridian(.32,.32,0,.03,0,tau,5,x,z)
        arc = ellipse(1.12,.47,.55,.47,.14+(s+1)*pi/2,2.85)
        o.foil(arc,.083,.82,s)
        for t in (.15,.59,.88):
            star(o,arc(t),.052,.085)
    o.meridian(1.17,.61,.55,.44,0,tau,7)


def extra(c, o):
    for i in (-1,1,0):
        a = -.44*i
        def face(x,z,d):
            return point(.48*i+.77*(x*cos(a)-z*sin(a)),.77*(x*sin(a)+z*cos(a))-.14*abs(i),
                         d+.18*abs(i))
        card(c,face)
        if i:
            diamond(c,lambda x,z,d: face(x,z,d-.05),i*.17,0,.135,.24)
    for a in (0,pi/2):
        o.strips([[point(x*cos(a)-z*sin(a),x*sin(a)+z*cos(a),-.075)
                   for x in (-.055,.055)] for z in (-.234,.234)],3)
    o.meridian(.315,.315,0,0,0,tau,0)


def sword(c, o):
    c.blade([(-.61,-1.06,.16),(-.30,-.48,.04),(.04,-.02,-.17),(.26,.54,.08),
             (.72,1.13,.0)],.25,.69)
    for s in (-1,1):
        c.blade([(-.46,-.82,.1),(-.26+s*.37,-.44,s*.23),(-.20+s*.55,-.17,s*.27),
                 (-.08+s*.67,.15+s*.13,s*.03)],.12,.85,s)
    o.foil(ellipse(1.04,.31,.93,.48,2.26,4.58),.08)
    o.meridian(.83,.25,.93,.33,-.76,3.30,6)


def glass(c, o):
    for s in (-1,1):
        c.blade([(s*.68,.91,.06),(s*.57,.57,-s*.35),(s*.12,.12,-.21),
                 (-s*.17,-.19,.23),(-s*.60,-.57,s*.31),(-s*.69,-.91,-.08)],.175,.96,s)
        o.foil(ellipse(.72,.23,s*.19,.43,.41,5.67,0,s*.85),.092,.5,s)
    o.meridian(.98,.24,-.94,.48,-.14,4.49,5)


def stone(c, o):
    # A faceted double pyramid suspended inside separate tilted optical rings.
    for k in range(5):
        a = tau*k/5
        c.blade([(0,-.83,0),(.48*cos(a),-.19,.45*sin(a)),(.52*cos(a+.42),.12,.46*sin(a+.42)),
                 (.13,.83,-.06)], .145,.24,k*.6)
    o.foil(ellipse(1.04,.70,.86,.45,.13,5.94),.135,.94)
    o.meridian(1.13,.42,-.31,.57,1.1,4.85,7)


def pulse(c, o):
    # Radial vanes winding into a hollow impeller, with a split outer stator.
    for k in range(4):
        def vane(u):
            t = k*pi/2 + u*1.97 + .34
            r = .20+.74*u
            return point(r*cos(t),r*sin(t),.34*sin(pi*u)-.14*cos(2*t))
        c.foil(vane,.19,.75,k*.3)
    for k in range(2):
        o.foil(ellipse(1.01,.92,.31,.35,k*pi+.13,2.35),.079,.45)
    o.meridian(1.12,.63,-.67,.49,-.53,4.45,8)


def array(c, o):
    # Three open rhombi staggered along a diagonal spatial axis.
    for i in (-1,0,1):
        x,z,d = i*.21,i*.48,i*.22
        pts=[(-.67,-.09,-.23),(-.82,.08,-.12),(-.30,.31,.19),(.67,.15,.24),
             (.83,-.04,.04),(.26,-.31,-.24),(-.38,-.22,-.30)]
        c.blade([(x+a,z+b,d+h) for a,b,h in pts],.126,.71,i*.45)
    o.meridian(1.12,.39,.98,.52,2.25,4.56,6)
    o.foil(ellipse(1.01,.35,.98,.45,.42,2.06),.061)


def export(name, build):
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()
    core, orbit = Surface(), Surface()
    parts = {"Core": core, "Orbit": orbit}
    parts.update(build(core, orbit) or {})
    pts = [p for part in parts.values() for p in part.verts]
    low = Vector([min(p[i] for p in pts) for i in range(3)])
    high = Vector([max(p[i] for p in pts) for i in range(3)])
    center = (low+high)*.5
    scale = 2.23/max((high-low).x,(high-low).z)
    for part_name, part in parts.items():
        if part.verts:
            part.emit(part_name,center,scale, smooth=build is relic)
    bpy.ops.export_scene.gltf(filepath=str(OUT/(name+'.glb')),export_format='GLB',
                              export_animations=False,export_cameras=False,export_lights=False)


requested = sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else []
for name, design in [('KingsSword',sword),('EternalGlass',glass),('PhilosophersStone',stone),
                     ('PulseController',pulse),('ArrayExpander',array),('Blessing',blessing),
                     ('RandomRelic',relic),('RandomTalentPoints',talent),('RandomRareSkill',rare),
                     ('ExtraBattleSkillRewards',extra),('TransformTwoCards',transform)]:
    if not requested or name in requested:
        export(name,design)
