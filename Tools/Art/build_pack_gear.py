"""Sewn hardware for the FBX builder. X across the back, Y outward, Z up, in mm."""
from math import cos, sin, tau

import numpy as np

RED, WEB, GRAPHITE, AMBER, TEAL, HIDE = 1, 3, 4, 5, 7, 8
IVORY, CANVAS, LED, METAL = 16, 19, 22, 23


def unit(x):
    return x / np.linalg.norm(x)


class Gear:
    def __init__(self):
        self.points = {}
        self.faces = []

    def face(self, slot, points, normals=None, coords=None):
        # Reflect the local outward axis into the rig's -Y and reverse winding.
        corners = []
        if normals is None:
            a, b, c = np.array(points[:3])
            normals = [unit(np.cross(b-a, c-a))] * len(points)
        for (x,y,z), (nx,ny,nz), st in zip(points, normals, coords or [(0,0),(1,0),(1,1),(0,1)]):
            key = tuple(round(float(c)*.001,7) for c in (x,-y,z))
            corners.append((self.points.setdefault(key,len(self.points)), st, (nx,-ny,nz)))
        for i in range(1,len(corners)-1):
            self.faces.append((slot,(corners[i+1],corners[i],corners[0])))

    def sew(self, actor, bone):
        start = len(actor.vertices)
        origin = actor.bones[bone][0]
        for point in self.points:
            actor.vertices.append(tuple(a+b for a,b in zip(origin,point)))
            actor.weights.append({bone:1.})
        for slot,corners in self.faces:
            ids, st, normals = zip(*corners)
            actor.gear_normals[len(actor.faces)] = normals
            actor.faces.append(tuple(start+i for i in ids))
            actor.tiles.append((slot,st))

    def panel(self, x, y, z, width, height, slot, bevel=0, depth=0):
        """Camera-facing corners and a slim, sloping stitched lip."""
        w,h = width/2,height/2
        if not bevel:
            ring=[(x-w,y,z-h), (x-w,y,z+h), (x+w,y,z+h), (x+w,y,z-h)]
            self.face(slot, ring)
            if depth:
                # Buckles have square edges where the webbing passes through.
                back=[(u,v-depth,t) for u,v,t in ring]
                for i in range(4):
                    self.face(slot,[ring[i],ring[i-1],back[i-1],back[i]])
            return
        path = [(-w,-h+bevel),(-w,h-bevel),(-w+bevel,h),(w-bevel,h),
                (w,h-bevel),(w,-h+bevel),(w-bevel,-h),(-w+bevel,-h)]
        ring = [np.array((x+u, y, z+v)) for u,v in path]
        outer = [np.array((x+u*1.07, y-depth, z+v*1.07)) for u,v in path]
        # Three coplanar quads share eight corners without a fan centre.
        for ids in ((0,1,4,5),(1,2,3,4),(5,6,7,0)):
            self.face(slot, [ring[i] for i in ids],
                      coords=[(.5+path[i][0]/width,.5+path[i][1]/height) for i in ids])
        if depth:
            for i in range(8):
                self.face(slot, [ring[i], ring[i-1], outer[i-1], outer[i]])

    def cable(self, path, radii, slots, sides=10, closed=False):
        """Sweep a round profile with continuous normals around the circumference."""
        points = np.array(path, dtype=float)
        rings = []
        normals = []
        first = unit(points[1]-points[0])
        u = np.eye(3)[np.argmin(abs(first))]
        for i,(p,r) in enumerate(zip(points, radii)):
            last = len(points)-1
            start = points[i-1] if closed or i else p
            end = points[(i+1)%len(points)] if closed or i!=last else p
            axis = unit(end-start)
            v = unit(np.cross(axis,u))
            u = np.cross(v,axis)
            normals.append([u*cos(tau*j/sides)+v*sin(tau*j/sides) for j in range(sides)])
            rings.append([p+r*n for n in normals[-1]])
        # Use one continuous UV island around the rolled canvas, hose, cord
        # or flask. Splitting every cell forced four copies at each seam.
        for i,slot in enumerate(slots):
            if slot is None:
                continue
            k = (i+1)%len(points)
            for j in range(sides):
                ids = [(i,j-1),(i,j),(k,j),(k,j-1)]
                vertices = [rings[a][b] for a,b in ids]
                radial = [normals[a][b] for a,b in ids]
                # A steep change of diameter should catch light along the folded edge.
                if abs(radii[i]-radii[k]) > np.linalg.norm(points[k]-points[i])*.5:
                    radial = None
                u,v = j/sides, i/len(slots)
                u1,v1 = (j+1)/sides,(i+1)/len(slots)
                self.face(slot, vertices, radial, [(u,v),(u1,v),(u1,v1),(u,v1)])
        if not closed:
            for i in (0,-1):
                for j in range(sides):
                    edge = [rings[i][j-1],rings[i][j]]
                    coords=[(.5+.5*cos(tau*k/sides), .5+.5*sin(tau*k/sides)) for k in (j-1,j)]
                    self.face(slots[i], [points[i], *(edge if i else reversed(edge))],
                              coords=[(.5,.5),*(coords if i else reversed(coords))])


def storm_flap(gear, scout):
    """A fitted storm cover folded across the lid, tucked under two straps.

    The high centre ridge is canvas under tension. The narrow hem drops
    between the clips, then rolls back into the front pocket. Leave room for
    the existing handle, hanging antenna and central badge.
    """
    cap = 152 if scout else 169
    half = 129 if scout else 149
    cloth = 50 if scout else 49
    trim = CANVAS if scout else AMBER
    # rear depth, height down from lid, width and material to the next fold
    rows = [(52, 9, .92, cloth), (67,-11,.94,cloth), (95,-10,.97,cloth),
            (119,5,.99,cloth), (122,31,1,cloth), (124,50,.98,trim),
            (124,56,.97,WEB), (120,64,.96,WEB), (80,62,.93,WEB)]
    # Keep the two compression channels and centre fold. The broad panel
    # between each strap and the badge needs no intermediate subdivision.
    columns = [-1,-.84,-.62,0,.62,.84,1]
    def point(i,j):
        y, drop, width, _ = rows[i]
        t = columns[j]
        edge = max(0, (abs(t)-.84)/.16)
        cinch = 1 if abs(t)==.62 else 0
        return np.array((t*width*half, y - 32*edge - 6*cinch - 2*abs(t),
                         cap-drop - 12*edge - 5*cinch - max(0,1-1.6*abs(t))*max(0,i-2)*3))
    for i,(*_,slot) in enumerate(rows[:-1]):
        for j in range(len(columns)-1):
            ids=[(i+1,j),(i,j),(i,j+1),(i+1,j+1)]
            gear.face(slot, [point(a,b) for a,b in ids],
                      coords=[(.5+.5*columns[b], 1-a/(len(rows)-1)) for a,b in ids])
    # One continuous strap per side. Each passes round the fold and
    # through the clasp, covering the shallow trough under compression.
    for side in (-1,1):
        x = side*(76 if scout else 88)
        # Run from inside the shoulder harness, over the lid and back into
        # the sewn webbing. The upper fold is supported by the padded yoke.
        shoulder = side*(105 if scout else 129)
        end = -58 if scout else -99
        strap=[(shoulder,end+14,cap-27,WEB),(shoulder,end,cap-1,WEB),
               (shoulder,end+6,cap+12,WEB),(shoulder,end+13,cap+15,AMBER),
               (shoulder,end+27,cap+15,WEB),(shoulder,end+36,cap+16,WEB),
               (shoulder-8*side,end+50,cap+12,METAL),
               (x+5*side,42,cap+10,WEB),
               (x,62,cap+13,WEB),(x,94,cap+13,WEB),(x,122,cap-5,WEB),
               (x,127,cap-50,GRAPHITE),(x,127,cap-68,WEB),
               (x,115,cap-99,WEB),(x,106,cap-111,WEB)]
        def pt(j,d):
            cx,y,z,_ = strap[j]
            return cx+d*(18 if j<7 else 13),y,z
        for i,(*_,slot) in enumerate(strap[:-1]):
            u,v=i/14,(i+1)/14
            # A folded, double-sided tape over the shoulder. The inner
            # run remains visible from the side with backface culling on.
            quad=[pt(i+1,-1),pt(i,-1),pt(i,1),pt(i+1,1)]
            gear.face(51 if slot==WEB else slot,quad,coords=[(v,0),(u,0),(u,1),(v,1)])
            if i<9:
                gear.face(WEB, [(a,b,c-3) for a,b,c in reversed(quad)])
                for a,b in ((1,0),(3,2)):
                    p,q=quad[a],quad[b]
                    gear.face(WEB,[p,q,(q[0],q[1],q[2]-3),(p[0],p[1],p[2]-3)])
        gear.panel(x,131,cap-69,34,34,METAL,depth=16)
        gear.panel(x,132,cap-69,23,23,WEB)
        gear.panel(x,133,cap-69,23,9,AMBER)
    # A three-tab rescue stripe picked out in contrasting sewn patches.
    for i,slot in enumerate((AMBER,IVORY,IVORY) if scout else (WEB,WEB,AMBER)):
        x=(i-1)*22
        gear.face(slot,[(x-14,124,cap-46),(x,122,cap-18),
                        (x+14,122,cap-18),(x,124,cap-46)])


def max_gear():
    gear = Gear()
    # A waxed canvas roll is trapped under the last two webbing loops.
    # Pinched bands and darker folded endcaps give a separate silhouette.
    profile = [(-161,30,HIDE),(-152,43,HIDE),(-145,43,CANVAS),
               (-102,42,WEB),(-98,40,WEB),(-77,40,CANVAS),(-71,42,CANVAS),
               (71,42,CANVAS),(77,40,WEB),(98,40,WEB),(102,42,CANVAS),(145,43,HIDE),
               (152,43,HIDE),(161,30,HIDE)]
    gear.cable([(x,101,-165+3*cos(.03*x)) for x,r,m in profile],
               [r for x,r,m in profile],[m for x,r,m in profile[:-1]],10)
    for x in (-88,88):
        gear.panel(x,114,-103,21,86,WEB)
        gear.panel(x,118,-92,29,28,METAL,depth=4)
        gear.panel(x,119,-92,20,17,WEB)
        gear.panel(x,120,-92,22,5,CANVAS)
    # Blue enamel flask sitting in the right gusset. The sleeve meets the
    # existing side pocket, keeping its bottom half behind the webbing.
    def upright(x, y, sections):
        gear.cable([(x,y,z) for z,r,m in sections], [r for z,r,m in sections],
                   [m for z,r,m in sections[:-1]],6)
    upright(169,41,[(20,29,WEB),(50,33,TEAL),
                   (115,31,TEAL),(130,22,WEB),(148,23,AMBER),
                   (151,23,WEB),(159,22,GRAPHITE),(162,20,WEB)])
    # Field radio wraps around the antenna already modelled on Max's pack.
    gear.panel(-159,62,79,55,90,WEB,7,40)
    gear.panel(-159,65,95,44,21,GRAPHITE,3,3)
    gear.panel(-167,66,95,17,6,LED)
    for z in (65,73,81):
        gear.panel(-159,65,z,37,3,METAL)
    # High-visibility rescue chevrons sewn to the central MOLLE loops.
    gear.panel(0,111,9,101,84,49,10,24)
    gear.panel(0,113,9,94,77,WEB,8,2)
    for z,slot in ((-16,AMBER),(10,IVORY)):
        for side in (-1,1):
            pts = [(0,114,z+18),(0,114,z+34),(side*36,114,z+16),(side*36,114,z)]
            gear.face(slot,pts if side==1 else pts[::-1])
    storm_flap(gear,False)
    rescue_axe(gear)
    return gear


def eva_gear():
    gear = Gear()
    # A flat, legible marker covers the existing 126 x 70 mm pouch. No
    # second bag, belt case or dangling element near the hip.
    gear.panel(0,135,-68,106,64,50,8,24)
    gear.panel(0,136,-68,20,53,IVORY)
    for x in (-18.25,18.25):
        gear.panel(x,136,-68,16.5,20,IVORY)
    for x in (-42,42):
        gear.panel(x,136,-68,5,34,HIDE)
    # Three loops of rescue cord wind around the left side pocket.
    for x,y,r in ((-133,75,3.5),(-144,80,4),(-155,74,3.5)):
        path = [(x+25*cos(a)+9*sin(a),y+3*cos(a),-18+83*sin(a))
                for a in (tau*i/12 for i in range(12))]
        gear.cable(path,[r]*12,[AMBER]*12,4,True)
    for z in (14,-45):
        gear.panel(-143,88,z,51,15,HIDE,depth=25)
        gear.panel(-143,89,z,24,8,WEB)
    # Bent D-shackle, locking gate and keeper tape on the other pocket.
    gear.panel(132,76,38,19,49,HIDE,3,23)
    clip = [(111,85,31),(140,85,37),(149,85,31),(159,85,-27),
            (154,85,-42),(144,85,-47),(131,85,-45),(122,85,-33),(104,85,20)]
    gear.cable(clip,[5]*9,[METAL,METAL,AMBER,METAL,METAL,METAL,METAL,METAL,METAL],6,True)
    gear.cable([(150,85,18),(155,85,-10)],[7,7],[CANVAS],6)
    # Rescue shock cord woven through four anchor loops. Two passes cross
    # at staggered depths, clear of the white first-aid marker below.
    for sign in (-1,1):
        for z in (-22,48):
            gear.panel(61*sign,116,z,17,14,WEB,depth=25)
            gear.panel(61*sign,117,z,10,5,METAL)
        gear.cable([(60*sign,114,-22),(39*sign,119,-12),(0,122+sign*3,11),
                    (-37*sign,119,33),(-60*sign,114,48)],
                   [3,3,3,3,3],[WEB,CANVAS,CANVAS,WEB],5)
    storm_flap(gear,True)
    flare_holder(gear)
    return gear


def eva_waist():
    # Rear stretch yoke. The trousers are driven by two different thighs,
    # leaving a visible seam of skin under the rigid belt on long steps.
    gear = Gear()
    # Heights above Pelvis and rear depths at each sampled cross section.
    levels = [(79,(87,94,94,86,63,36,15)), (64,(107,113,113,106,86,59,28)),
              (58,(112,118,118,112,93,68,38)), (22,(121,126,125,119,103,77,47)),
              (17,(123,128,127,121,105,80,50)), (4,(124,129,128,122,107,83,54)),
              (-2,(114,121,120,112,97,68,41))]
    def edge(i,j):
        z,depths=levels[i]
        x=(0,36,64,95,121,142,153)[abs(j)]
        return (x if j>=0 else -x,depths[abs(j)],z)
    for i,slot in enumerate((WEB,GRAPHITE,WEB,HIDE,WEB,WEB)):
        for j in range(-6,6):
            gear.face(slot, [edge(i+1,j),edge(i,j),edge(i,j+1),edge(i+1,j+1)])
    for x in (-57,57):
        gear.panel(x,132,43,21,53,GRAPHITE,3,26)
        gear.panel(x,133,44,13,34,WEB)
        gear.panel(x,134,45,17,6,METAL)
    gear.panel(0,124,42,50,26,HIDE,4,18)
    gear.panel(0,125,42,33,8,WEB)
    return gear


def rescue_axe(gear):
    """A short rescue tool held against the left gusset by two compression bands."""
    # Wrapped grip runs from the lower strap to the poll. Shift the eye
    # outboard of the existing antenna, with the cutting edge sheathed.
    def stem(z):
        return (-179-.21*z,80,z)
    rings=[(-126,16,WEB),(-114,14,AMBER),(-98,13,WEB),(-40,13,HIDE),
           (109,12,AMBER),(143,14,GRAPHITE),(168,14,GRAPHITE)]
    gear.cable([stem(z) for z,r,m in rings],[r for z,r,m in rings],
               [m for z,r,m in rings[:-1]],6)
    # Cross-sections perpendicular to the blade. The heel drops into
    # a lower beard while the outer welt curls over the cutting edge.
    stations=[(-178,139,174,13,GRAPHITE),(-192,146,180,14,AMBER),
              (-228,141,190,16,GRAPHITE),(-249,134,192,9,METAL),
              (-273,110,194,6,WEB),(-278,107,195,10,HIDE),(-288,103,194,8,HIDE)]
    def loop(x,low,high,r,_):
        return [(x,80+r,low),(x,80+r,high),(x,80-r,high),(x,80-r,low)]
    for left,right in zip(stations,stations[1:]):
        a,b=loop(*left),loop(*right)
        for j in range(4):
            gear.face(left[4],[a[j-1],b[j-1],b[j],a[j]])
    gear.face(GRAPHITE,loop(*stations[0]))
    gear.face(HIDE,loop(*stations[-1])[::-1])
    for z in (-76,23):
        x=stem(z)[0]
        path=[(x-6,54),(x-19,75),(x-14,94),(x+9,100),(-129,89),(-120,52)]
        for i,((u,v),(s,t)) in enumerate(zip(path,path[1:])):
            gear.face(METAL if i==2 else WEB,[(u,v,z-11),(u,v,z+11),(s,t,z+11),(s,t,z-11)])


def flare_holder(gear):
    """A red signal flare in a canvas sleeve tucked behind the D-shackle."""
    rings=[(22,21,WEB),(77,25,WEB),(87,24,RED),
           (137,21,IVORY),(152,21,RED),(165,22,GRAPHITE),(181,23,AMBER),(187,19,WEB)]
    # Seat the flare inside its side pocket below the moving hair tips.
    gear.cable([(137+.16*z,37,z-34) for z,r,m in rings],
               [r for z,r,m in rings],[m for z,r,m in rings[:-1]],6)
