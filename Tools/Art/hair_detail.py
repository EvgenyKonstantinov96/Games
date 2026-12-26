"""Fitted, opaque lock sections. Use the existing scalp atlas and hair joints."""
from math import cos, sin, pi, tau
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from makehuman_body import smooth


def lock(actor, path, radii, plane, tile, weight, lane, sides=6):
    """Continuous UVs along the fibre, with a closed section at both ends."""
    base = len(actor.vertices)
    last = len(path)-1
    for j,(center,(width,depth)) in enumerate(zip(path,radii)):
        tangent = (path[min(last,j+1)]-path[max(0,j-1)]).normalized()
        across = plane.cross(tangent).normalized()
        up = tangent.cross(across)
        for k in range(sides):
            a = tau*k/sides
            actor.vertices.append(tuple(center+across*(width*cos(a))+up*(depth*sin(a))))
            actor.weights.append(weight(j/last))
            if j:
                start = base + (j-1)*sides
                i, next_i = start+k, start+(k+1)%sides
                u,v = .035+.93*(j-1)/last, lane+.18*k/sides
                actor.faces.append((i,next_i,next_i+sides,i+sides))
                actor.tiles.append((tile,((u,v),(u,v+.18/sides),
                                         (u+.93/last,v+.18/sides),(u+.93/last,v))))
    for end in (0,last):
        ring = range(sides) if end else reversed(range(sides))
        ring = tuple(ring)
        actor.faces.append(tuple(base+end*sides+k for k in ring))
        actor.tiles.append((tile,tuple((.05+.9*end/last+.01*cos(tau*k/sides),
                                        lane+.09+.01*sin(tau*k/sides)) for k in ring)))


def tail_curve(t):
    # Centre line of the source ponytail after the raised nape cut, in metres.
    return Vector((.018+.142*t, -.079-.022*t-.023*sin(pi*t), 1.65-.092*t))


def tail_sweep(t):
    # Lift the tied end and let the tips flare beyond the shoulder.
    return Vector((.019*t*t,-.006*t-.009*sin(pi*t),.016*sin(pi*t)+.014*t))


def eva_locks(actor):
    def weight(t):
        release = smooth(.18,.73,t)
        return {'HairTie':1-release,'HairTail':release}

    # The outer locks part at different lengths. Their roots are inside
    # the original groom and inherit the same two-joint spring as the core.
    for i in range(13):
        path,radii=[],[]
        angle = i*tau/13
        length = .83+.27*(.5+.5*sin(i*2.7+.3))
        for j in range(14):
            s = j/13
            t = length*s
            spread = sin(pi*s)**.7
            phase = angle+.46*sin(t*4.7+.57*i)
            p = tail_curve(t)+tail_sweep(t)
            p.y += (.004+.024*spread+.012*s)*cos(phase)+.013*s*sin(i*1.6+t*7)
            p.z += (.004+.014*spread+.017*s)*sin(phase)+.011*s*s*cos(1.7*i)
            p.x += .009*sin(2*phase)*spread
            path.append(p)
            radius = .00046+(.007+.003*cos(3*i))*(.48+.65*spread)*(1-s**3)
            radii.append((radius,radius*.61))
        lock(actor,path,radii,Vector((0,-1,0)),35,weight,.06+.19*(i%4))

    # Narrow double wrap at the gathered section, inside the root strands.
    ties = [tail_curve(t)+tail_sweep(t) for t in (.018,.04,.063,.083,.101)]
    lock(actor,ties,[(.014,.016),(.018,.021),(.016,.020),(.018,.021),(.014,.016)],
         Vector((0,-1,0)),3,weight,.22,sides=10)


def max_nape(actor, points, geometry):
    """Blend the back of the short cut into the higher swept crown."""
    center = Vector((0,.042,actor.h*.948))
    faces = [f for f,_ in geometry if all(points[i].z>actor.h*.88 for i in f)]
    native = BVHTree.FromPolygons(points,faces)
    scalp = BVHTree.FromPolygons(actor.vertices,[f for f,(tile,_) in zip(actor.faces,actor.tiles)
                                                 if tile==17])
    for i in range(9):
        angle = (i-4)*.295
        path,radii=[],[]
        for j in range(6):
            t = j/5
            z = .986-.05*t+.004*sin(i*2.7+t)
            a = angle-.29*(1-t)+.058*sin(3*t)
            ray = Vector((.088*sin(a),-.088*cos(a),actor.h*z-center.z)).normalized()
            origin = center+ray*.22
            hits = [tree.ray_cast(origin,-ray,.24)[0] for tree in (native,scalp)]
            p = max((hit for hit in hits if hit is not None),key=lambda q:(q-center).length)
            fullness = sin(t*pi)**.65
            path.append(p+ray*(.0020*fullness-.0025))
            radii.append((.001+.016*fullness,.00065+.0032*fullness))
        lock(actor,path,radii,(path[2]-center).normalized(),34,lambda t:{'Head':1.},
             .08+.21*(i%4),sides=5)
