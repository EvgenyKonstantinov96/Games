"""Small, surface-bound details visible from the pursuit and side cameras."""
import math
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from mathutils.geometry import barycentric_transform
from infected_surface import mixed_weights


def sampler(actor, faces):
    triangles = [(f[0], f[i], f[i+1]) for f in faces for i in range(1,len(f)-1)]
    tree = BVHTree.FromPolygons(actor.vertices, triangles, all_triangles=True)

    def project(origin, outward, height):
        point, _, index, _ = tree.ray_cast(origin + outward*.32, -outward, .45)
        assert point is not None, (actor.name, 'unfitted detail', tuple(origin))
        ids = triangles[index]
        mix = barycentric_transform(point, *(Vector(actor.vertices[i]) for i in ids),
                                    Vector((1,0,0)),Vector((0,1,0)),Vector((0,0,1)))
        actor.vertices.append(tuple(point + height*outward))
        actor.weights.append(mixed_weights((actor.weights[i], max(0.,w)) for i,w in zip(ids,mix)))
    return project


def grid(actor, start, columns, rows, material, reverse=False):
    for j in range(rows-1):
        for i in range(columns-1):
            a = start + columns*j + i
            face = (a,a+1,a+columns+1,a+columns)
            uv = ((0,0),(1,0),(1,1),(0,1))
            actor.faces.append(face[::-1] if reverse else face)
            actor.tiles.append((material(i,j), uv[::-1] if reverse else uv))


def boot_finish(actor, side, ankle, center, surface_faces):
    # Tread paths follow the curved outsole. Split the rows at the ball
    # so the forefoot can roll without levering a long solid sole.
    project = sampler(actor,surface_faces)
    down = Vector((0,0,-1))
    rear = Vector((0,-1,0))
    width = .041 if actor.name == 'Max' else .035
    for row,y in enumerate((-.043,-.014,.016,.066,.094,.123,.152)):
        first = len(actor.vertices)
        half = width*(.86 if row<2 or row==6 else 1.)
        for dy,depth in ((-.011,-.001),(-.007,.003),(.007,.003),(.011,-.001)):
            for x in (-1,-.72,0,.72,1):
                turn = (.010 if row<3 else -.010)*(1-abs(x))
                p = Vector((ankle.x+half*x,ankle.y+y+turn+dy,0))
                project(p,down,-.001 if abs(x)==1 else depth)
        grid(actor,first,5,4,lambda i,j:23 if j==1 and i in (1,2) else 3,True)

    # Wrap the heel in a raised leather counter and sew in a pull tab.
    first = len(actor.vertices)
    for z,bias in ((.043,-.001),(.050,.005),(.082,.007),(.094,.006),(.099,-.001)):
        for t in (-1,-.82,-.56,-.30,0,.30,.56,.82,1):
            ray = Vector((math.sin(t*1.35),-math.cos(t*1.35),0))
            project(Vector((ankle.x,ankle.y,z-.012*abs(t))),ray,-.001 if abs(t)==1 else bias)
    grid(actor,first,9,5,lambda i,j:8 if j==2 and i in (3,4) else 3)
    first = len(actor.vertices)
    for z,rise in ((.105,-.001),(.112,.005),(.148,.006),(.171,.016),(.188,.014),(.197,-.002)):
        for t in (-1,-.68,.68,1):
            project(Vector((center.x+t*.012,center.y,z)),rear,rise*(.76 if abs(t)==1 else 1))
    grid(actor,first,4,6,lambda i,j:8 if i==1 else 3)


def wrist_kit(actor,side):
    """Glove cuff, leather support and a recessed field watch on the off hand."""
    elbow,wrist,_ = actor.bones['Forearm'+side]
    axis = (wrist-elbow).normalized()
    outward = Vector((-1 if side=='L' else 1,0,0))
    outward = (outward-axis*axis.dot(outward)).normalized()
    across = axis.cross(outward)
    bones = ('Forearm'+side,'Hand'+side)
    faces = [f for f in actor.faces if all(sum(actor.weights[k].get(b,0.) for b in bones)>.60 for k in f)]
    project = sampler(actor,faces)
    first = len(actor.vertices)
    # Continuous cuff with raised lips. Close the seam with shared indices.
    sides = 12
    for z,rise in ((-.069,-.001),(-.066,.006),(-.060,.008),(-.056,.006),
                   (-.033,.006),(-.029,.008),(-.024,.005),(-.020,-.001)):
        for i in range(sides):
            a = i*math.tau/sides
            project(wrist+axis*z,math.cos(a)*outward+math.sin(a)*across,rise)
    for j in range(7):
        for i in range(sides):
            a = first+j*sides+i
            b = first+j*sides+(i+1)%sides
            actor.faces.append((a,b,b+sides,a+sides))
            tile = 3 if j in (0,3,6) else 8 if side=='L' else 4
            actor.tiles.append((tile,((0,0),(1,0),(1,1),(0,1))))
    if side != 'L':
        return
    first = len(actor.vertices)
    for radius,height in ((.025,.004),(.025,.012),(.021,.017),(.016,.017),(.015,.014)):
        for i in range(12):
            r = radius * (.74 if actor.name == "Eva" else 1.)
            a = math.tau*i/12
            project(wrist+axis*(r*math.sin(a)-.045)+across*(r*math.cos(a)),outward,height)
    for j in range(4):
        for i in range(12):
            a = first+j*12+i
            b = first+j*12+(i+1)%12
            actor.faces.append((a,b,b+12,a+12))
            tile = 19 if j==2 and i%3==0 else 4 if j in (1,2) else 3
            actor.tiles.append((tile,((0,0),(1,0),(1,1),(0,1))))
    actor.faces.append(tuple(first+48+i for i in range(12)))
    actor.tiles.append((20,tuple((.5+.47*math.cos(math.tau*i/12),.5+.47*math.sin(math.tau*i/12)) for i in range(12))))
