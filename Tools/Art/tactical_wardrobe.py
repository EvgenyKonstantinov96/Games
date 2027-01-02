"""Original contoured field equipment fitted to the exported CC0 clothing, not proxy people."""
import math
from mathutils import Vector
from character_hardware import buckle
from field_finish import wrist_kit, boot_finish
from makehuman_body import smooth


def sleeve_patch(actor, side):
    """Drape the insignia and rolled binding over the actual skinned sleeve."""
    from mathutils.bvhtree import BVHTree
    from mathutils.geometry import barycentric_transform
    from infected_surface import mixed_weights

    base = actor.bones['UpperArm' + side][0]
    elbow = actor.bones['Forearm' + side][0]
    axis = (elbow - base).normalized()
    rear = Vector((0, -1, 0))
    rear = (rear - axis * rear.dot(axis)).normalized()
    across = axis.cross(rear)
    garment = 40 if actor.name == 'Max' else 41
    arm_bones = ('Clavicle' + side, 'UpperArm' + side, 'Forearm' + side)
    triangles = [(face[0], face[i], face[i + 1])
                 for face, (tile, _) in zip(actor.faces, actor.tiles) if tile == garment
                 if sum(actor.weights[index].get(bone, 0.) for index in face
                        for bone in arm_bones) > .48 * len(face)
                 for i in range(1, len(face) - 1)]
    surface = BVHTree.FromPolygons(actor.vertices, triangles, all_triangles=True)
    first = len(actor.vertices)
    for j, reach in enumerate((.22, .27, .36, .46, .53)):
        center = base.lerp(elbow, reach)
        for i, angle in enumerate((-.77, -.52, 0., .52, .77)):
            turn = angle * (.85 if j in (0, 4) else 1.)
            direction = rear * math.cos(turn) + across * math.sin(turn)
            point, _, face_index, _ = surface.ray_cast(center + direction * .17, -direction, .27)
            assert point is not None, (actor.name, side, 'sleeve patch surface miss', reach, turn)
            ids = triangles[face_index]
            amounts = barycentric_transform(point, *(Vector(actor.vertices[i]) for i in ids),
                                            Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1)))
            weights = mixed_weights((actor.weights[i], max(0, t)) for i, t in zip(ids, amounts))
            rim = i in (0, 4) or j in (0, 4)
            actor.vertices.append(tuple(point + direction * (.0025 if rim else .0085)))
            actor.weights.append(weights)
    for j in range(4):
        for i in range(4):
            a = first + j * 5 + i
            center = i in (1, 2) and j in (1, 2)
            if center:
                u, v, step = (i - 1) * .5, (3 - j) * .5, .5
                tile = 46 if actor.name == 'Max' else 47
            else:
                u, v, step = i * .25, (4 - j) * .25, .25
                tile = 8 if actor.name == 'Max' else 1
            actor.faces.append((a, a + 1, a + 6, a + 5))
            actor.tiles.append((tile, ((u, v), (u + step, v), (u + step, v - step), (u, v - step))))


def webbing_loop(actor, center, width):
    """Leave clearance under the sewn fabric and turn its two edges down."""
    x, y, z = center
    start = len(actor.vertices)
    for across, lift in ((-.5, 0.), (-.31, .004), (.31, .004), (.5, 0.)):
        for edge in (-.006, .006):
            actor.vertices.append((x + across * width, y - lift, z + edge))
            actor.weights.append({'Chest': 1.})
    for section in range(3):
        first = start + section * 2
        actor.faces.append((first, first + 2, first + 3, first + 1))
        actor.tiles.append((8 if section == 1 else 3, ((0,0), (1,0), (1,1), (0,1))))


def leg_webbing(actor, side, sign, hip, knee):
    """Fit two retaining straps, a side pocket and a shin binding to the worn trousers."""
    from mathutils.bvhtree import BVHTree
    from mathutils.geometry import barycentric_transform
    from infected_surface import mixed_weights

    # Copy weight gradients from the closest real garment triangle so the
    # clasps remain on the moving leg even when hip and knee share a vertex.
    tile = 40 if actor.name == 'Max' else 41
    triangles = [(f[0], f[i], f[i+1]) for f,(m,_) in zip(actor.faces,actor.tiles)
                 if m == tile and all(sign*actor.vertices[k][0] > -.01 for k in f)
                 for i in range(1,len(f)-1)]
    surface = BVHTree.FromPolygons(actor.vertices, triangles, all_triangles=True)
    ankle = actor.bones['Foot'+side][0]
    scout = actor.name == 'Eva'

    def project(theta, z, height):
        # Angle zero looks down the chase camera towards the back of a leg.
        center = knee.lerp(hip if z > knee.z else ankle,
                           (z-knee.z)/((hip if z > knee.z else ankle).z-knee.z))
        center.y += .017 if z > knee.z else .003
        outward = Vector((sign*math.sin(theta),-math.cos(theta),0))
        hit, _, idx, _ = surface.ray_cast(center, outward, .21)
        assert hit is not None, (actor.name,side,theta,z,'missed leg fabric')
        ids = triangles[idx]
        coeff = barycentric_transform(hit, *(Vector(actor.vertices[i]) for i in ids),
                                      Vector((1,0,0)),Vector((0,1,0)),Vector((0,0,1)))
        actor.vertices.append(tuple(hit + height*outward))
        actor.weights.append(mixed_weights((actor.weights[k], max(0,t)) for k,t in zip(ids,coeff)))

    def strip(angles, rows, sample, material):
        first = len(actor.vertices)
        count = len(angles)
        for j,row in enumerate(rows):
            for i,a in enumerate(angles):
                project(*sample(i,j,a,row))
                if not (j and i): continue
                n = first + j*count+i
                face = (n-count-1,n-count,n,n-1)
                # One UV strip per panel. Avoid repeating a complete stitch
                # border on each quad, especially on the thigh and shin.
                u0,u1 = (i-1)/(count-1), i/(count-1)
                v0,v1 = (j-1)/(len(rows)-1), j/(len(rows)-1)
                uv = ((u0,v0),(u1,v0),(u1,v1),(u0,v1))
                actor.faces.append(face if sign==1 else face[::-1])
                actor.tiles.append((material(i,j), uv if sign==1 else uv[::-1]))

    # Lightweight straps slope down from the inner thigh, curving under
    # the rear flap and disappearing under the front cargo pocket.
    fabric = 49 if scout else 0
    thigh = knee.lerp(hip,.53).z
    for index,(base,half) in enumerate(((thigh+.056,.017),(thigh-.064,.013),(knee.z-.068,.014))):
        # Spend vertices on the shoulder folds instead of the underside
        # of the three smooth tapes. Preserve both ends and the keeper.
        angles = [-1.22+i*.238 for i in (0,2,4,5,6,7,9,11,13,15,17)]
        def band(i,j,a,dz):
            fall = (.009 if index!=1 else -.007)*math.sin(a)
            return a,base+fall+dz,.006 if i not in (0,len(angles)-1) else -.002
        strip(angles,(-half,half),band,
              lambda i,j: 4 if i==4 and index==0 else 51)

    # A shallow pleated pocket on the outside. Tapering and tilted rows
    # follow the lateral silhouette instead of widening the seat.
    angles = (.50,.72,1.02,1.33,1.58,1.76)
    rows = ((-.088,.002),(-.076,.023),(-.067,.026),(.013,.029),
            (.015,.038),(.024,.039),(.057,.029),(.073,.021),(.078,.002))
    def pocket(i,j,a,row):
        dz,lift = row
        inset = (.97-a) * (.22 if j in (0,len(rows)-1) else 0)
        return a+inset, thigh+dz+.012*(a-1), lift if 0<i<5 else .001
    strip(angles,rows,pocket,
          lambda i,j: 3 if i in (1,5) or j in (1,4,8) else 50 if scout and side=="L" else 49)
    def clasp(i,j,a,z):
        return a,thigh+z,(.026,.040,.044,.043,.028)[j]+.012*(a-1)
    strip((.90,1.14),(-.033,-.027,-.004,.035,.064),clasp,
          lambda i,j: 4 if j==2 else 51)

    # Rear thigh reinforcement between the two load-bearing straps. Follow
    # the garment, including its hip/knee weight gradient. Roll the upper lip
    # and taper its corners so it reads as a folded pocket in the chase view.
    panel = (-.52,-.43,-.29,-.06,.19,.38,.49,.56)
    def reinforcement(i,j,a,row):
        dz,rise = row
        lip = 1-abs(a-.02)/.55
        return a*(.82 if j in (0,5) else 1.), thigh+dz+.010*lip-.013*a, .001+rise*lip
    strip(panel, ((-.049,.002),(-.040,.010),(.000,.009),(.006,.018),
                  (.024,.015),(.034,.003)), reinforcement,
          lambda i,j: 3 if j in (1,3) or i in (1,7) else 49)
    # Fold-over keeper and exposed latch follow the rear pocket curvature
    # and inherit its skinning instead of attaching a box to the femur.
    def keeper(i,j,a,row):
        dz,rise = row
        return a, thigh+dz+.010-.013*a, rise
    strip((-.12,.13), ((-.026,.006),(-.019,.015),(-.012,.021),
                       (-.001,.021),(.005,.024),(.019,.020)),
          keeper, lambda i,j: (5 if scout else 19) if j==3 else 51)

    # Twin folded diagonal lines release into the inner knee as it flexes.
    # Lift the crease, then return to the cloth at both ends.
    for n in (0,1):
        def dart(i,j,a,d):
            width = math.sin(math.pi*i/8)
            slope = (.023 if n else -.017)*math.sin(a+.12)
            return a,knee.z+.046+n*.054+slope+d,.0005+(.006 if j==1 else 0.)*width
        strip(tuple(-1.06+i*.27 for i in range(9)), (-.006,0,.005), dart,
              lambda i,j: fabric if j==2 and 5<=i<=7 else 3)

    # Articulated rear gaiter. Two overlapping ridges slant in opposite
    # directions as the cuff wraps around the calf, tapering into the cloth.
    angles = (-1.18,-.91,-.62,-.34,0,.32,.61,.94,1.22,1.51,1.82)
    for layer,base in enumerate((knee.z-.156,knee.z-.191)):
        def cuff(i,j,a,row):
            dz,lift = row
            taper = math.sin(math.pi*i/(len(angles)-1))**.5
            diagonal = (.019 if layer else -.015)*math.sin(a-.3)
            return a,base+diagonal+dz*taper+.003*j, .001+lift*taper
        strip(angles, ((-.012,.001),(-.009,.008),(.004,.006),(.006,0)), cuff,
              lambda i,j: fabric if j==3 or (i in (8,9) and j==2) else 3)


def back_padding(actor, mount, scout):
    """Compress two contoured pads between the carrier and the animated coat."""
    from field_finish import sampler
    # Project onto the fitted garment only. Loose straps and hair can sit
    # behind it in the bind pose and must never serve as the support surface.
    cloth = 41 if scout else 40
    faces = [f for f,(tile,_) in zip(actor.faces, actor.tiles) if tile==cloth]
    project = sampler(actor, faces)
    for side in (-1,1):
        first = len(actor.vertices)
        for dz,span in ((-.137,.72),(-.118,.94),(-.065,1),(-.010,1),(.045,1),(.097,.94),(.125,.74)):
            # One loop end inherits the jacket's exact barycentric skin
            # weights. The opposite edge is buried in the rigid pack.
            for x,outer in ((-1,False),(-.92,True),(.92,True),(1,False)):
                point = mount+Vector((side*.060+x*.052*span,0,dz))
                if outer:
                    actor.vertices.append(tuple(point+Vector((0,.007,0))))
                    actor.weights.append({'Pack':1.})
                else:
                    project(point,Vector((0,-1,0)),-.009)
        for j in range(6):
            for i in range(4):
                a=first+j*4+i
                b=first+j*4+(i+1)%4
                actor.faces.append((a,b,b+4,a+4))
                actor.tiles.append((3 if j in (0,5) else 8,((0,0),(1,0),(1,1),(0,1))))
        for j in (0,6):
            face=tuple(first+4*j+i for i in range(4))
            actor.faces.append(face if j else face[::-1])
            actor.tiles.append((3,((0,0),(1,0),(1,1),(0,1))))


def collar(actor):
    """Fold back a raised nape seam between the shoulder straps."""
    from field_finish import grid, sampler
    scout = actor.name == "Eva"
    # Project onto the reduced jacket, so the turn of the collar inherits
    # the same blend between clavicle, head and chest as the surface below.
    jacket = 41 if scout else 40
    cloth = [f for f,(tile,_) in zip(actor.faces,actor.tiles) if tile==jacket]
    project = sampler(actor,cloth)
    nape = actor.bones["Head"][0]
    start = len(actor.vertices)
    width = .107 if scout else .111
    rear = Vector((0,-1,0))
    for j,(dz,lift) in enumerate(((-.065,-.002),(-.057,.008),(-.043,.016),
                                  (-.036,.011),(-.019,.015),(-.013,.003))):
        for i in range(11):
            t=(i-5)/5
            z=dz-(.011 if scout else .017)*t*t+.003*math.sin(4*t)
            crease=math.cos(7*t+1.3*j)*.002
            project(nape+Vector((width*t,0,z)),rear,
                    (lift+crease)*(1-t**4)-.002*t**4)
    accent = 1 if scout else 0
    grid(actor,start,11,6,lambda i,j: 3 if j==0 else 8 if j==4 else accent)


def append_field_gear(actor):
    h,w=actor.h,actor.shoulder
    body=[Vector(p) for p in actor.vertices]
    fitted_faces=list(actor.faces)
    actor.knee_mounts={}

    def surface(x,z,back=False):
        # Use the already fitted body/garment and exclude limbs beyond the
        # target torso patch. Averaging the nearest front/back samples avoids
        # floating vest plates on a generic fixed-depth chest.
        eligible=[p for p in body if (p.y<.025 if back else p.y>.025)]
        nearby=sorted(eligible,key=lambda p:(p.x-x)**2+(p.z-z)**2)[:8]
        values=sorted(p.y for p in nearby)
        return sum(values[:4] if back else values[-4:])/4

    def patch(x0,x1,z0,z1,tile,back=False,offset=.017):
        # Project onto the real vest underlayer. Nearest points could pick
        # the chin at the front neckline or the neck behind the shoulders.
        from field_finish import sampler
        project = sampler(actor,[f for f,(m,_) in zip(actor.faces,actor.tiles) if m==40])
        first=len(actor.vertices)
        nu,nv=6,6
        for j in range(nv+1):
            t=j/nv
            for i in range(nu+1):
                u=i/nu
                taper=1-.28*smooth(.68,1,t)-.07*(1-smooth(0,.18,t))
                x=(x0+x1)*.5+(x1-x0)*(u-.5)*taper
                z=z0+(z1-z0)*t-.024*(1-abs(u*2-1))**2*smooth(.82,1,t)
                edge = min(1.,i,j,nu-i,nv-j)
                project(Vector((x,.025,z)),Vector((0,-1 if back else 1,0)),.001+offset*edge)
        for j in range(nv):
            for i in range(nu):
                a=first+j*(nu+1)+i
                face=(a,a+1,a+nu+2,a+nu+1)
                uv=((i/nu,j/nv),((i+1)/nu,j/nv),((i+1)/nu,(j+1)/nv),(i/nu,(j+1)/nv))
                actor.faces.append(face if back else face[::-1])
                actor.tiles.append((tile,uv if back else uv[::-1]))

    def pouch(center,size,tile,bone):
        """A sewn, filled pocket with a soft front and tapered gussets.

        Share the silhouette rings instead of stacking several beveled solids.
        The bowed front and folded flap are visible from the running camera,
        while the flatter rear sits against the carrier or backpack.
        """
        x,y,z=center
        direction=1 if y>0 else -1
        width,depth,height=[value*.5 for value in size]
        corners=3 if size[0]>.20 else 2
        radius=min(width,height)*.35
        outline=[]
        for sx,sz,angle in ((1,-1,-90),(1,1,0),(-1,1,90),(-1,-1,180)):
            for i in range(corners):
                turn=math.radians(angle+90*i/(corners-1))
                a=sx*(width-radius)+radius*math.cos(turn)
                b=sz*(height-radius)+radius*math.sin(turn)
                # Full lower corners and a narrower top give fabric pockets
                # a tailored silhouette without a spherical/boxy appearance.
                outline.append((a*(1-.09*max(0,b/height)),b))
        first=len(actor.vertices);count=len(outline)
        for offset,scale in ((-depth,.94),(depth*.72,1),(depth,.86)):
            for a,b in outline:
                actor.vertices.append((x+a*scale,y+direction*offset,z+b*scale))
                actor.weights.append({bone:1.})
        front=len(actor.vertices)
        actor.vertices.append((x,y+direction*(depth+.004),z-.008))
        actor.weights.append({bone:1.})
        uv=lambda a,b:(.5+a/(width*2)*.94,.5+b/(height*2)*.94)
        def face(ids,coords,slot):
            actor.faces.append(tuple(ids) if direction<0 else tuple(reversed(ids)))
            actor.tiles.append((slot,tuple(coords) if direction<0 else tuple(reversed(coords))))
        face([first+i for i in reversed(range(count))],
             [uv(*outline[i]) for i in reversed(range(count))],tile)
        for ring in range(2):
            for i,(a,b) in enumerate(outline):
                n=(i+1)%count;c,d=outline[n]
                ids=(first+ring*count+i,first+ring*count+n,
                     first+(ring+1)*count+n,first+(ring+1)*count+i)
                if bone=='Pack' and not ring:
                    span=max(.15,min(1.,math.hypot(c-a,d-b)/.14))
                    face(ids,((0,0),(0,span),(1,span),(1,0)),tile)
                else:
                    face(ids,((i/count,ring*.5),((i+1)/count,ring*.5),
                              ((i+1)/count,(ring+1)*.5),(i/count,(ring+1)*.5)),tile)
        for i,(a,b) in enumerate(outline):
            n=(i+1)%count;c,d=outline[n]
            face((first+2*count+i,first+2*count+n,front),
                 (uv(a,b),uv(c,d),(.5,.46)),tile)
        # The flap is a stitched fold in the same fabric, with a softened point.
        flap=len(actor.vertices)
        points=((-width*.86,height*.77),(width*.86,height*.77),
                (width*.80,height*.34),(width*.25,height*.22),
                (-width*.25,height*.22),(-width*.80,height*.34))
        for a,b in points:
            actor.vertices.append((x+a,y+direction*(depth+.008+.003*(1-abs(a)/width)),z+b))
            actor.weights.append({bone:1.})
        face([flap+i for i in reversed(range(6))],
             [uv(*points[i]) for i in reversed(range(6))],tile)
        actor.panel((x,y+direction*(depth+.013),z+height*.27),
                    (min(.024,size[0]*.23),.006,min(.035,size[2]*.20)),4,bone)

    if actor.name=='Max':
        patch(-.161,.161,h*.646,h*.810,0)
        patch(-.158,.158,h*.655,h*.818,0,True)
        # Twin MOLLE strips, magazine pockets and an asymmetric utility pouch.
        for row in range(3):
            z=h*(.736+row*.025)
            for side in (-1,1):
                x=side*.083
                actor.panel((x,surface(x,z)+.033,z),(.122,.013,.014),8,'Chest')
        for x in (-.102,-.016,.074):
            z=h*.683
            pouch((x,surface(x,z)+.047,z),(.073,.064,.130),0,'Spine')
        x,z=.145,h*.747
        pouch((x,surface(x,z)+.045,z),(.088,.053,.089),8,'Chest')
    else:
        # Scout's jacket remains visible; no assault plate over its red front.
        for side in (-1,1):
            x,z=side*.115,h*.737
            pouch((x,surface(x,z)+.028,z),(.083,.025,.065),1,'Chest')

    collar(actor)
    for side in ('L','R'):
        sleeve_patch(actor, side)

    # Padded shoulder harness. Profile in the Pack bind frame, measured on
    # the jacket from the front buckle, over the shoulder and into the side seam.
    mount=actor.bones['Pack'][0]
    scout=actor.name=='Eva'
    profile=([(341,2),(337,61),(304,126),(277,175),(244,211),(207,235),
              (167,248),(133,248),(98,235),(73,213),(57,178),(44,130),(32,64),(11,-27)]
             if scout else
             [(370,-9),(365,58),(336,121),(292,164),(263,202),(233,226),
              (200,241),(169,245),(139,233),(115,204),(95,166),(68,119),(38,67),(10,-30)])
    for side in (-1,1):
        rings=[]
        for i,(depth,dz) in enumerate(profile):
            t=math.sin(math.pi*i/(len(profile)-1))
            x=side*((.120 if scout else .144)-.020*t)
            rings.append((mount+Vector((x,depth*.001,dz*.001)),.021+.010*t,.011,{'Chest':1.}))
        actor.loft(rings,[3]*(len(rings)-1),6,0,Vector((1,0,0)))
        x,y,z=rings[1][0]
        actor.panel((x,y+.008,z),(.047,.016,.055),4,'Chest')
        # Reinforcement strip along the rounded strap, continuous weave.
        first=len(actor.vertices)
        for i,(pt,width,_,weights) in enumerate(rings):
            tangent=(rings[min(i+1,len(rings)-1)][0]-rings[max(0,i-1)][0]).normalized()
            direction=tangent.cross(Vector((1,0,0))).normalized()
            for sign in (-1,1):
                actor.vertices.append(tuple(pt+direction*.0105+Vector((.016*sign,0,0))))
                actor.weights.append(weights)
            if i:
                a=first+(i-1)*2
                u,v=(i-1)/(len(rings)-1),i/(len(rings)-1)
                actor.faces.append((a,a+2,a+3,a+1))
                actor.tiles.append((51,((u,0),(v,0),(v,1),(u,1))))

    # The lumbar padding is sewn directly onto the jacket. Exterior
    # pockets, zips and hardware share the rigid frame of the carrier.
    from build_pack_gear import max_gear, eva_gear, eva_waist
    z = mount.z
    y = mount.y-.016
    width,height = (.255,.303) if scout else (.295,.338)
    actor.gear_normals = {}
    back_padding(actor, mount, scout)
    pack_start=len(actor.vertices)
    pouch((0,y,z),(width,.155,height),49,'Pack')
    for side in (-1,1):
        cx=side*width*.55
        pouch((cx,y+.012,z-.039),(.071,.105,.167),49,'Pack')
        # Broad retention bands and contrasting tape keep the side
        # pockets legible in profile as the arms swing past them.
        for dz in (-.080,-.016):
            # A thin loop of tape around the gusset needs no hidden caps.
            start=len(actor.vertices)
            for rise in (-.008,.008):
                for dx,dy in ((-.025,-.060),(.025,-.060),(.040,-.043),(.040,.043),
                              (.025,.060),(-.025,.060),(-.040,.043),(-.040,-.043)):
                    actor.vertices.append((cx+dx,y+.010+dy,z+dz+rise))
                    actor.weights.append({'Pack':1.})
            for j in range(8):
                a,b=start+j,start+(j+1)%8
                actor.faces.append((a,b,b+8,a+8))
                actor.tiles.append((51,((j/8,0),((j+1)/8,0),((j+1)/8,1),(j/8,1))))
        actor.panel((side*width*.30,y-.084,z-.035),(.021,.014,height*.65),3,'Pack')
    for row in range(2 if scout else 3):
        row_z=z-.003+row*.042 if scout else z-.055+row*.047
        for column in (-1,0,1):
            webbing_loop(actor,(column*width*.235,y-.082,row_z),width*.198)
    if scout:
        pouch((0,y-.084,z-.067),(.126,.035,.070),50,'Pack')
    handle=[Vector((x,y-.018,z+height*.48+rise)) for x,rise in
            ((-.043,0),(-.040,.018),(-.020,.030),(.020,.030),(.040,.018),(.043,0))]
    actor.loft([(p,.007,.003,{'Pack':1.}) for p in handle],[3]*5,6,0)
    if not scout:
        actor.surface((-.147,y,z+.10),(-.157,y-.008,z+.282),
                      [(0,.009,.009),(.85,.006,.006),(1,.003,.003)],4,'Pack',8)
    for index in range(pack_start,len(actor.vertices)):
        actor.weights[index]={'Pack':1.}
    (eva_gear() if scout else max_gear()).sew(actor,'Pack')
    if scout:
        eva_waist().sew(actor,'Pelvis')

    # Belt, cargo pockets, leg straps and kneepads are weighted to their actual
    # leg chains; the knee pad blends across the joint rather than floating.
    belt_start=len(actor.vertices)
    rings=[]
    belt_levels=tuple(h*(.555+.026*i/6) for i in range(7)) if actor.name=='Eva' else (h*.555,h*.568,h*.581)
    for z in belt_levels:
        rings.append((Vector((0,.025,z)),.171,.116,{'Pelvis':1.}))
    actor.loft(rings,[3]*(len(rings)-1),48 if actor.name=='Eva' else 24,0)
    belt_end=len(actor.vertices)
    # The front lock sits on the inset webbing visible through its opening.
    actor.panel((0,.146,h*.568),(.049,.012,.023),3,'Pelvis')
    buckle(actor,(0,.152,h*.568),(.052,.023,.036),4,'Pelvis')
    if actor.name=='Eva':
        from mathutils.bvhtree import BVHTree
        # Unlike proxy clothing, the original belt used a generic ellipse
        # centered behind this waist. Fit its rings to the actual clothed torso
        # so the rear cannot float while the front disappears into the body.
        torso=('Pelvis','Spine','Chest','ThighL','ThighR')
        # The belt is rigidly anchored to the pelvis. Blend the narrow band
        # of cloth and skin directly beneath it into the same anchor, fading
        # back to the original weights towards both hip sockets and ribs.
        from infected_surface import mixed_weights
        for index, point in enumerate(body):
            weights = actor.weights[index]
            if sum(weights.get(bone,0.) for bone in torso) < .95:
                continue
            t = point.z/h
            influence = smooth(.527,.552,t) * (1-smooth(.585,.634,t))
            if influence:
                actor.weights[index] = mixed_weights(((weights,1-influence),({'Pelvis':1.},influence)))
        faces=[face for face in fitted_faces
               if all(sum(actor.weights[i].get(bone,0.) for bone in torso)>.60 for i in face)]
        waist=BVHTree.FromPolygons(actor.vertices,faces,all_triangles=False)
        centers={}
        for index in range(belt_start,belt_end):
            point=actor.body.pelvis_form(Vector(actor.vertices[index]))
            if point.z not in centers:
                front,_,_,_=waist.ray_cast(Vector((0,.5,point.z)),Vector((0,-1,0)),1.)
                back,_,_,_=waist.ray_cast(Vector((0,-.5,point.z)),Vector((0,1,0)),1.)
                assert front is not None and back is not None,(actor.name,'missing waist section',point.z)
                centers[point.z]=Vector((0,(front.y+back.y)*.5,point.z))
            direction=(point-Vector((0,.025,point.z))).normalized()
            center=centers[point.z]
            hit,_,_,_=waist.ray_cast(center+direction*.5,-direction,1.)
            assert hit is not None,(actor.name,'belt misses waist',tuple(point))
            actor.vertices[index]=tuple(hit+direction*.009)
        front,_,_,_=waist.ray_cast(Vector((0,.5,h*.568)),Vector((0,-1,0)),1.)
        assert front is not None,(actor.name,'buckle misses waist')
        for index in range(belt_end,len(actor.vertices)):
            point=actor.body.pelvis_form(Vector(actor.vertices[index]))
            point.y+=front.y+.009+.0115+.001-.152
            actor.vertices[index]=tuple(point)
    # Rear belt kit. Seat the pouch against each fitted belt (different
    # waist depth on the two bodies), then run two loops over the webbing.
    scout=actor.name=='Eva'
    x,z=(.072 if scout else -.078),h*.565
    belt=actor.vertices[belt_start:belt_end]
    def belt_back(u):
        return min(belt,key=lambda v:(v[0]-u)**2+(v[2]-z)**2 if v[1]<.025 else 1)[1]
    y=belt_back(x)-.025
    for u in (x-.028,x+.028):
        actor.panel((u,(belt_back(u)+y)*.5,z+.010),
                    (.020,abs(y-belt_back(u))+.018,.070),3,'Pelvis')
    pouch((x,y,z),(.102,.055,.090),1 if scout else 0,'Pelvis')
    actor.panel((x,y-.034,z-.013),(.020,.008,.047),3,'Pelvis')
    buckle(actor,(x,y-.041,z-.007),(.030,.010,.020),4,'Pelvis',front=False)
    for side,sign in (('L',-1),('R',1)):
        hip=actor.bones['Thigh'+side][0]
        knee=actor.bones['Shin'+side][0]
        x=hip.x+sign*(.052 if actor.name=='Eva' else .060)
        z=h*.476
        y=surface(x,z)+.030
        pouch((x,y,z),(.103,.036,.137),0,'Thigh'+side)
        if actor.name=='Eva' and side=='L':
            medical_x=x+sign*.025
            pouch((medical_x,y+.042,z+.013),(.086,.042,.090),1,'Thigh'+side)
            actor.panel((medical_x,y+.068,z+.013),(.048,.004,.010),16,'Thigh'+side)
            actor.panel((medical_x,y+.069,z+.013),(.010,.004,.048),16,'Thigh'+side)
        first=len(actor.vertices)
        near=sorted(range(len(body)),key=lambda i:(body[i].x-knee.x)**2+(body[i].z-knee.z)**2)[:16]
        mount=sorted(near,key=lambda i:body[i].y)[-4:]
        y=sum(body[i].y for i in mount)/4+.006
        actor.knee_mounts[side]=(mount,Vector((knee.x,y+.004,knee.z-.006)))
        actor.panel((knee.x,y,knee.z-.006),(.115,.012,.132),3,'Shin'+side)
        # A curved rigid shell over a soft backing, rather than stacked boxes.
        start=len(actor.vertices);nu,nv=6,6
        for j in range(nv+1):
            vz=j/nv*2-1
            for i in range(nu+1):
                u=i/nu*2-1
                x=knee.x+u*.052*math.sqrt(1-.20*vz*vz)
                z=knee.z-.006+vz*.058
                dome=.010*math.sqrt(max(0,1-u*u))+.004*(1-vz*vz)
                actor.vertices.append((x,y+.009+dome,z))
                actor.weights.append({'KneeGuard'+side:1.})
        for j in range(nv):
            for i in range(nu):
                a=start+j*(nu+1)+i
                actor.faces.append((a+nu+1,a+nu+2,a+1,a))
                tile=8 if 1<=i<nu-1 and 1<=j<nv-1 else 4
                actor.tiles.append((tile,((i/nu,(j+1)/nv),((i+1)/nu,(j+1)/nv),((i+1)/nu,j/nv),(i/nu,j/nv))))
        # Close the shell. A front-only curved surface reads as a floating fin
        # in the side view, even when its pivot follows the knee correctly.
        border=[start+i for i in range(nu+1)]
        border += [start+j*(nu+1)+nu for j in range(1,nv+1)]
        border += [start+nv*(nu+1)+i for i in range(nu-1,-1,-1)]
        border += [start+j*(nu+1) for j in range(nv-1,0,-1)]
        back=[]
        for front in border:
            x,_,z=actor.vertices[front]
            back.append(len(actor.vertices));actor.vertices.append((x,y+.004,z))
            actor.weights.append({'KneeGuard'+side:1.})
        for index,(a,b) in enumerate(zip(border,border[1:]+border[:1])):
            actor.faces.append((a,b,back[(index+1)%len(back)],back[index]))
            actor.tiles.append((4,((0,0),(1,0),(1,1),(0,1))))
        actor.faces.append(tuple(back))
        actor.tiles.append((3,tuple((.5+(actor.vertices[i][0]-knee.x)/.13,
                                   .5+(actor.vertices[i][2]-knee.z+.006)/.14) for i in back)))
        for index in range(first,len(actor.vertices)):
            actor.weights[index]={'KneeGuard'+side:1.}
        leg_webbing(actor,side,sign,hip,knee)


def append_field_boots(actor):
    """Extend the CC0 shoe's real open rim into fitted leather boot quarters.

    The shoe, ankle and collar share their border vertices. This replaces the
    detached shaft overlapping most of the existing shoe; lower footwear and
    its Foot/Forefoot weights are retained exactly.
    """
    from collections import Counter
    from mathutils.bvhtree import BVHTree
    from mathutils.geometry import barycentric_transform

    slot=33 if actor.name=='Eva' else 32
    actor.boot_details={}
    for side,sign in (('L',-1),('R',1)):
        source=[(face,coords) for face,(tile,coords) in zip(actor.faces,actor.tiles)
                if tile==slot and sum(actor.vertices[i][0] for i in face)*sign>0]
        assert source,(actor.name,side,'missing native footwear')
        counts=Counter(tuple(sorted((a,b))) for face,_ in source
                       for a,b in zip(face,face[1:]+face[:1]))
        border=[]
        for face,coords in source:
            for j,(a,b) in enumerate(zip(face,face[1:]+face[:1])):
                if counts[tuple(sorted((a,b)))]==1 and min(actor.vertices[i][2] for i in (a,b))>.20:
                    border.append((a,b,coords[j],coords[(j+1)%len(face)]))
        rim=sorted({i for a,b,_,_ in border for i in (a,b)})
        assert len(border)==len(rim)>=8,(actor.name,side,'native shoe collar is not one closed rim')
        neighbors={i:set() for i in rim}
        for a,b,_,_ in border:
            neighbors[a].add(b);neighbors[b].add(a)
        assert all(len(entries)==2 for entries in neighbors.values()),(actor.name,side,'branched shoe collar')
        points=[Vector(actor.vertices[i]) for i in rim]
        low=Vector(tuple(min(p[j] for p in points) for j in range(3)))
        high=Vector(tuple(max(p[j] for p in points) for j in range(3)))
        center=(low+high)*.5
        rx,ry=(high.x-low.x)*.5,(high.y-low.y)*.5
        ankle=actor.bones['Foot'+side][0]
        top=.268 if actor.name=='Eva' else .282
        leg=[actor.body.normalized_foot(p,side) for index,p in actor.body.geometry.items()
             if actor.body.bind_weights[index].get('Shin'+side,0.)>.75 and abs(p.z-(top-.012))<.025]
        assert leg,(actor.name,side,'missing ankle contour')
        target=Vector(((min(p.x for p in leg)+max(p.x for p in leg))*.5,
                       (min(p.y for p in leg)+max(p.y for p in leg))*.5,top))
        target_rx=min(.054 if actor.name=='Max' else .049,
                      max(.039,(max(p.x for p in leg)-min(p.x for p in leg))*.5+.006))
        target_ry=min(.052,max(.039,(max(p.y for p in leg)-min(p.y for p in leg))*.5+.006))
        rings=[{i:i for i in rim}]
        additions=[]
        # The ankle narrows above the heel counter, then opens slightly into a
        # rolled collar. Its rear concavity follows the Achilles rather than a
        # six-ring constant-radius gaiter centered on the generic Foot pivot.
        for t,scale,dz in ((.36,.93,0),(.80,.94,0),(1.,1.,0),(1.,.94,-.004)):
            row={}
            c=center.lerp(target,t)
            for index,p in zip(rim,points):
                x=c.x+(p.x-center.x)/rx*((1-t)*rx+t*target_rx)*scale
                y=c.y+(p.y-center.y)/ry*((1-t)*ry+t*target_ry)*scale
                z=(1-t)*p.z+t*top+dz
                row[index]=len(actor.vertices)
                actor.vertices.append((x,y,z))
                weights={key:value*(1-t) for key,value in actor.weights[index].items()}
                weights['Shin'+side]=weights.get('Shin'+side,0.)+t
                actor.weights.append({key:value for key,value in weights.items() if value>.00001})
            rings.append(row)
        for j in range(len(rings)-1):
            for a,b,ua,ub in border:
                face=(rings[j][b],rings[j][a],rings[j+1][a],rings[j+1][b])
                def upper(uv,t):
                    return (max(.02,min(.98,uv[0])),max(.02,min(.98,uv[1]+t*.055)))
                coords=(upper(ub,j/4),upper(ua,j/4),upper(ua,(j+1)/4),upper(ub,(j+1)/4))
                tile=3 if j==3 else slot
                actor.faces.append(face);actor.tiles.append((tile,coords))
                additions.append((face,coords))

        # Sample the actual shoe/quarter triangles for the tongue and laces;
        # neither fixed-depth boxes nor a broad max-depth window can fit them.
        triangles=[];uvs=[]
        for face,coords in source+additions:
            for j in range(1,len(face)-1):
                triangles.append((face[0],face[j],face[j+1]))
                uvs.append((coords[0],coords[j],coords[j+1]))
        surface=BVHTree.FromPolygons(actor.vertices,triangles,all_triangles=True)
        def sample(x,z):
            hit,_,triangle,_=surface.ray_cast(Vector((x,.50,z)),Vector((0,-1,0)),1.)
            assert hit is not None,(actor.name,side,'boot surface miss',x,z)
            ids=triangles[triangle]
            a,b,c=(Vector(actor.vertices[i]) for i in ids)
            uv=barycentric_transform(hit,a,b,c,*(Vector((u,v,0)) for u,v in uvs[triangle]))
            amounts=barycentric_transform(hit,a,b,c,Vector((1,0,0)),Vector((0,1,0)),Vector((0,0,1)))
            weights={}
            for index,amount in zip(ids,amounts):
                for key,value in actor.weights[index].items():weights[key]=weights.get(key,0.)+max(0.,amount)*value
            entries=sorted(weights.items(),key=lambda pair:pair[1],reverse=True)[:4]
            total=sum(value for _,value in entries)
            return hit,(uv.x,uv.y),{key:value/total for key,value in entries if value>.00001}
        tongue_start=len(actor.vertices);tongue_uv=[]
        profile=tuple(zip((.135,.171,.208,.239,top-.007),(.018,.021,.020,.018,.016)))
        tongue_rows=[tuple(a+(b-a)*step/2 for a,b in zip(start,end))
                     for start,end in zip(profile,profile[1:]) for step in range(2)]+[profile[-1]]
        for z,width in tongue_rows:
            t=smooth(center.z,top,z)
            xcenter=center.x+(target.x-center.x)*t
            for column in (-1,0,1):
                point,uv,weights=sample(xcenter+column*width,z)
                point.y+=.0045+(.0015 if column==0 else 0)
                actor.vertices.append(tuple(point));actor.weights.append(weights);tongue_uv.append(uv)
        for j in range(len(tongue_rows)-1):
            for i in range(2):
                a=tongue_start+j*3+i
                face=(a+3,a+4,a+1,a)
                actor.faces.append(face)
                actor.tiles.append((slot,tuple(tongue_uv[index-tongue_start] for index in face)))
        for z in (.170,.205,.239):
            xcenter=center.x+(target.x-center.x)*smooth(center.z,top,z)
            for direction in (-1,1):
                a,_,wa=sample(xcenter-.015,z+(.010 if direction<0 else 0))
                b,_,wb=sample(xcenter+.015,z+(.010 if direction>0 else 0))
                a.y+=.007;b.y+=.007
                actor.loft([(a,.0015,.0015,wa),(b,.0015,.0015,wb)],[8],3,0)
        boot_finish(actor, side, ankle, center, [face for face,_ in source])
        wrist_kit(actor, side)
        actor.boot_details[side]={'native_rim':rim,'rings':[list(row.values()) for row in rings],
                                  'tongue':list(range(tongue_start,tongue_start+len(tongue_rows)*3)),
                                  'native_width':high.x-low.x,'ankle_width':target_rx*2,
                                  'native_top':(low.z,high.z),'collar_top':top}
