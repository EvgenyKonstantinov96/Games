"""Original contoured field equipment fitted to the exported CC0 clothing, not proxy people."""
import math
from mathutils import Vector
from character_hardware import buckle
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
        for edge, falloff in ((-.006, .0018), (-.004, 0.), (.004, 0.), (.006, .0018)):
            actor.vertices.append((x + across * width, y - lift + falloff, z + edge))
            actor.weights.append({'Chest': 1.})
    for section in range(3):
        for edge in range(3):
            first = start + section * 4 + edge
            uv = ((section / 3, edge / 3), ((section + 1) / 3, edge / 3),
                  ((section + 1) / 3, (edge + 1) / 3), (section / 3, (edge + 1) / 3))
            actor.faces.append((first, first + 4, first + 5, first + 1))
            actor.tiles.append((3 if edge != 1 else 8, uv))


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
        first=len(actor.vertices)
        nu,nv=6,6
        for j in range(nv+1):
            t=j/nv
            z=z0+(z1-z0)*t
            for i in range(nu+1):
                u=i/nu
                edge=math.sin(math.pi*t)*.008
                taper=1-.26*smooth(.68,1,t)-.07*(1-smooth(0,.18,t))
                x=(x0+x1)*.5+(x1-x0)*(u-.5)*taper
                height=z-.030*(1-abs(u*2-1))**2*smooth(.82,1,t)
                y=surface(x,height,back)+(-1 if back else 1)*(offset+edge*math.sin(math.pi*u))
                actor.vertices.append((x,y,height))
                chest=smooth(h*.65,h*.77,height)
                actor.weights.append({'Spine':1-chest,'Chest':chest})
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
                face(ids,((i/count,ring*.5),(n/count,ring*.5),
                          (n/count,(ring+1)*.5),(i/count,(ring+1)*.5)),tile)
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
        patch(-.175,.175,h*.646,h*.827,0)
        patch(-.158,.158,h*.655,h*.821,0,True)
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

    for side in ('L','R'):
        sleeve_patch(actor, side)

    # Shoulder straps follow a rounded route across the real shoulders.
    for side in (-1,1):
        x=side*w*.245
        front=surface(x,h*.80)+.027
        rear=surface(x,h*.80,True)-.025
        points=[Vector((x,front,h*.705)),Vector((x,front,h*.790)),
                Vector((x,front*.42,h*.844)),Vector((x,rear*.42,h*.844)),
                Vector((x,rear,h*.792)),Vector((x,rear,h*.707))]
        actor.loft([(p,.021 if i in (0,len(points)-1) else .022,.008,{'Chest':1.})
                    for i,p in enumerate(points)],[3]*(len(points)-1),8,0,
                   Vector((1,0,0)))
        actor.panel((x,front+.012,h*.790),(.043,.016,.052),4,'Chest')

    # Backpack side gussets, lid, zip and three real webbing straps.
    pack_start=len(actor.vertices)
    z=h*.735
    y=surface(0,z,True)-.085
    width=.295 if actor.name=='Max' else .255
    height=.338 if actor.name=='Max' else .303
    is_scout=actor.name=='Eva'
    pouch((0,y,z),(width,.155,height),3 if is_scout else 0,'Chest')
    for side in (-1,1):
        pouch((side*width*.55,y+.012,z-.039),(.071,.105,.167),3 if is_scout else 0,'Chest')
        strap_x=side*width*.30
        actor.panel((strap_x,y-.084,z),(.018,.014,height*.87),8 if is_scout else 3,'Chest')
        buckle(actor,(strap_x,y-.092,z+.023),(.029,.008,.030),4,'Chest',front=False)
    for row in range(2 if is_scout else 3):
        row_z=z-.003+row*.042 if is_scout else z-.055+row*.047
        for column in (-1,0,1):
            webbing_loop(actor,(column*width*.235,y-.082,row_z),width*.198)
    if is_scout:
        # Rear-access medical pouch matches Eva's existing thigh first-aid kit.
        pouch((0,y-.084,z-.067),(.126,.035,.070),1,'Chest')
        actor.panel((0,y-.113,z-.071),(.032,.003,.007),16,'Chest')
        actor.panel((0,y-.114,z-.071),(.007,.003,.032),16,'Chest')
    # A zip channel and a small hanging pull replace the broad decorative
    # bar. Low raised seams follow the actual pouch face and remain attached
    # to Pack along with the rest of the equipment after the weight remap.
    zip_z=z+height*.31
    actor.panel((0,y-.087,zip_z),(width*.62,.005,.009),3,'Chest')
    for tooth in range(9):
        x=(tooth/8-.5)*width*.56
        # These tiny teeth lie on the zip tape. A surface quad has the same
        # visible outline as a rounded solid at this size, avoiding needless
        # hidden faces/skin vertices in the mobile mesh.
        first=len(actor.vertices)
        actor.vertices.extend((x+dx,y-.091,zip_z+dz)
                              for dx,dz in ((-.0015,-.003),(.0015,-.003),(.0015,.003),(-.0015,.003)))
        actor.weights.extend({'Chest':1.} for _ in range(4))
        actor.faces.append(tuple(first+i for i in range(4)))
        actor.tiles.append((4,((0,0),(1,0),(1,1),(0,1))))
    buckle(actor,(width*.23,y-.094,zip_z-.014),(.014,.005,.026),4,'Chest',front=False)
    piping=[]
    for sx,sz,angle in ((1,-1,-90),(1,1,0),(-1,1,90),(-1,-1,180)):
        for step in range(4):
            turn=math.radians(angle+step*30)
            px=sx*(width*.43-.018)+.018*math.cos(turn)
            pz=sz*(height*.43-.018)+.018*math.sin(turn)
            piping.append(Vector((px,y-.081,z+pz)))
    piping.append(piping[0])
    actor.loft([(p,.0017,.0017,{'Chest':1.}) for p in piping],
               [8]*(len(piping)-1),4,0)
    # The handle rises above the lid, with short sewn ends, rather than a
    # new ornament floating beside the silhouette.
    handle=[Vector((x,y-.018,z+height*.48+rise)) for x,rise in
            ((-.043,0),(-.040,.018),(-.020,.030),(.020,.030),(.040,.018),(.043,0))]
    actor.loft([(p,.007,.003,{'Chest':1.}) for p in handle],[3]*5,6,0)
    if actor.name=='Max':
        actor.surface((-.147,y,z+.10),(-.157,y-.008,z+.282),
                      [(0,.009,.009),(.85,.006,.006),(1,.003,.003)],4,'Chest',8)
    for index in range(pack_start,len(actor.vertices)):
        actor.weights[index]={'Pack':1.}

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
            actor.vertices[index]=tuple(hit+direction*.006)
        front,_,_,_=waist.ray_cast(Vector((0,.5,h*.568)),Vector((0,-1,0)),1.)
        assert front is not None,(actor.name,'buckle misses waist')
        for index in range(belt_end,len(actor.vertices)):
            point=actor.body.pelvis_form(Vector(actor.vertices[index]))
            point.y+=front.y+.006+.0115+.001-.152
            actor.vertices[index]=tuple(point)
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
        shell_end=len(actor.vertices)
        for z in (knee.z-.050,knee.z+.040):
            rings=[(Vector((knee.x,knee.y,z+dz)),.078,.077,{'Shin'+side:1.}) for dz in (-.007,.007)]
            actor.loft(rings,[3],12,0)
        for index in range(first,len(actor.vertices)):
            if index<shell_end:
                actor.weights[index]={'KneeGuard'+side:1.}
                continue
            t=smooth(knee.z-.065,knee.z+.070,actor.vertices[index][2])*.65
            actor.weights[index]={'Shin'+side:1-t,'Thigh'+side:t}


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
        actor.boot_details[side]={'native_rim':rim,'rings':[list(row.values()) for row in rings],
                                  'tongue':list(range(tongue_start,tongue_start+len(tongue_rows)*3)),
                                  'native_width':high.x-low.x,'ankle_width':target_rx*2,
                                  'native_top':(low.z,high.z),'collar_top':top}
