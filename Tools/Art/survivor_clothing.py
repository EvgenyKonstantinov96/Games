"""Fit the CC0 MakeHuman garments to the game's morphed bodies and existing rig."""
from collections import Counter, defaultdict
import re
import math


# Hero skin and clothing have dedicated 768 squares; enemies use 256/512.
WARDROBE = {
    "Max": ("male_casualsuit01", 40),
    "Eva": ("male_casualsuit05", 41),
    "Walker": ("male_casualsuit03", 42),
    "Runner": ("male_casualsuit02", 43),
    "Toxic": ("male_casualsuit05", 44),
    "Crawler": ("female_casualsuit01", 45),
}
OUTFITS={**WARDROBE,'Brute':('male_casualsuit03',42),'Boss':('male_casualsuit03',42)}
TORN = {'Walker':((-.095,.747,.058,.086),),
        'Runner':((.145,.772,.043,.058),),
        'Toxic':((-.075,.754,.055,.080),),
        'Crawler':((.075,.724,.046,.073),)}
SLEEVES={'Max':(.70,.70),'Eva':(1.12,1.12),'Walker':(.92,.58),
         'Runner':(1.25,1.12),'Toxic':(.85,.58),'Crawler':(.55,.75)}


def sleeve_cutoff(actor,side):
    return SLEEVES.get(actor.name,(1.08,1.08))[0 if side=='L' else 1]


def torn_opening(actor,point,margin=1.):
    if point.y < .055:return False
    openings=list(TORN.get(actor.name,()))
    if actor.name in ('Walker','Crawler'):
        side='L' if actor.name=='Walker' else 'R'
        knee=actor.bones['Shin'+side][0]
        openings.append((knee.x,knee.z/actor.h,.038,.055))
    for x,z,rx,rz in openings:
        u,v=(point.x-x)/rx,(point.z-z*actor.h)/rz
        jagged=1+.12*math.sin(math.atan2(v,u)*7)
        if u*u+v*v < (margin*jagged)**2:return True
    return False


def scout_opening(actor,point,margin=1.):
    if actor.name!='Eva' or point.y<.060:return False
    t=point.z/actor.h
    if not .60<t<.823:return False
    width=(.026+.029*math.sin(math.pi*(t-.60)/.223))*margin
    return abs(point.x)<width


def exposed_arm(actor, point, weights, overlap=0.):
    if actor.name not in SLEEVES:
        return False
    side = "L" if point.x < 0 else "R"
    arm_weight=sum(weights.get(part+side,0.) for part in
                   ("UpperArm","Forearm","Hand"))
    shoulder=actor.bones["UpperArm"+side][0]
    elbow=actor.bones["Forearm"+side][0]
    axis=elbow-shoulder
    reach=(point-shoulder).dot(axis)/axis.length_squared
    return arm_weight>.52 and reach>sleeve_cutoff(actor,side)-overlap


def read_proxy(pack, name, family="clothes"):
    from mathutils import Vector
    text = pack.read(f"{family}/{name}/{name}.mhclo").decode()
    lines = text.splitlines()
    mapping = []
    active = False
    scales = {}
    hidden = set()
    for line in lines:
        words = line.split()
        if not words or line.startswith("#"):
            continue
        if words[0] in ("x_scale", "y_scale", "z_scale"):
            scales["xyz".index(words[0][0])] = (int(words[1]), int(words[2]), float(words[3]))
        elif words[0] == "verts":
            active = True
        elif words[0] == "delete_verts":
            active = False
        elif active and len(words) == 9:
            mapping.append(([int(x) for x in words[:3]], [float(x) for x in words[3:6]],
                            Vector(tuple(float(x) for x in words[6:9]))))
        elif active and len(words) == 1 and words[0].isdigit():
            # MakeHuman also permits direct basemesh bindings. Its low-poly
            # eyes use this form rather than three barycentric references.
            mapping.append(([int(words[0])], [1.0], Vector((0, 0, 0))))
    if "delete_verts" in text:
        for match in re.finditer(r"(\d+)\s*-\s*(\d+)|(\d+)", text.split("delete_verts", 1)[1]):
            if match[3]:
                hidden.add(int(match[3]))
            else:
                hidden.update(range(int(match[1]), int(match[2]) + 1))
    return mapping, scales, hidden


def hidden_body(actor, pack):
    if actor.name not in OUTFITS:
        return set()
    hidden = read_proxy(pack, OUTFITS[actor.name][0])[2]
    if actor.tank:
        hidden={i for i in hidden if i in actor.body.geometry and actor.h*.39<actor.body.geometry[i].z<actor.h*.54}
    for index in tuple(hidden):
        point=actor.body.geometry.get(index)
        if point is not None and (torn_opening(actor,point,1.45) or scout_opening(actor,point,1.65)):
            hidden.remove(index)
    if actor.name in SLEEVES:
        for index in tuple(hidden):
            point=actor.body.geometry.get(index)
            if point is not None and (exposed_arm(actor,point,actor.body.bind_weights[index],.20) or
               (actor.hero and actor.h*.54<point.z<actor.h*.615) or
               (actor.name=="Eva" and actor.h*.523<point.z<actor.h*.65)):
                hidden.remove(index)
    if actor.name in ("Runner","Toxic","Crawler"):
        for index in tuple(hidden):
            point = actor.body.geometry.get(index)
            if point is not None and ((actor.name=="Crawler" and point.z<.42) or
               (actor.name in ("Runner","Toxic") and point.x>.02 and point.z<.44)):
                hidden.remove(index)
    return hidden


def append_garment(actor, pack):
    from mathutils import Vector
    from makehuman_body import read_obj, append_reduced
    if actor.name not in OUTFITS:
        return
    name, slot = OUTFITS[actor.name]
    mapping, axes, _ = read_proxy(pack, name)
    source, uv, faces, _ = read_obj(pack.read(f"clothes/{name}/{name}.obj").decode().splitlines())
    assert len(source) == len(mapping), (actor.name, len(source), len(mapping))
    body = actor.body
    scale = Vector((1, 1, 1))
    for axis, (a, b, reference) in axes.items():
        scale[axis] = abs(body.source[a][axis] - body.source[b][axis]) / reference
    positions, weights = [], []
    for indices, amounts, offset in mapping:
        point = sum((body.source[i]*w for i, w in zip(indices, amounts)), Vector((0, 0, 0)))
        point += Vector(tuple(offset[i]*scale[i] for i in range(3)))
        fitted = body.shape(point)
        if fitted.z < .38:
            fitted = body.normalized_foot(fitted, "L" if fitted.x < 0 else "R")
        fitted.y += .004 if fitted.y > .04 else -.004
        positions.append(fitted)
        mixed = defaultdict(float)
        for index, amount in zip(indices, amounts):
            for bone, weight in body.bind_weights[index].items():
                mixed[bone] += max(0, amount)*weight
        ranked = sorted(mixed.items(), key=lambda item: item[1], reverse=True)[:4]
        total = sum(weight for _, weight in ranked)
        weights.append({bone: weight/total for bone, weight in ranked if weight > .00001})
    shirt=set()
    # Shirt and trousers are separate connected surfaces in the CC0 proxies.
    # Shorten only the torso hem; never lift trousers or the sleeve vertices.
    if actor.hero:
        parent=list(range(len(positions)))
        def root(index):
            while parent[index]!=index:
                parent[index]=parent[parent[index]]
                index=parent[index]
            return index
        for face in faces:
            first=root(face[0][0])
            for index,_ in face[1:]:parent[root(index)]=first
        components=defaultdict(list)
        for index in range(len(positions)):components[root(index)].append(index)
        for entries in components.values():
            if sum(positions[i].z for i in entries)/len(entries)<actor.h*.60:
                continue
            shirt.update(entries)
            hem=min(positions[i].z for i in entries)
            desired=actor.h*(.607 if actor.name=="Eva" else .568)
            if hem>=desired:continue
            for i in entries:
                p=positions[i]
                side="L" if p.x<0 else "R"
                if sum(weights[i].get(part+side,0) for part in ("UpperArm","Forearm","Hand"))>.35:
                    continue
                t=max(0,min(1,(p.z-hem)/(actor.h*.69-hem)))
                p.z+=(desired-hem)*(1-t*t*(3-2*t))
                # The field jacket has a sewn hem, not the source shirt's
                # long pointed tails. Preserve the upper torso and sleeves.
                if p.z<desired+.025:
                    p.z=max(p.z,desired+.008+.003*math.cos(p.x*14))
        # Remove the source casual shirt's bloused belly and flared rear hem.
        # Sample the same anatomical body used to fit the proxy. Leave sleeve
        # volume, joint positions and the open scout jacket's front intact.
        trunk=[point for index,point in body.geometry.items()
               if sum(body.bind_weights[index].get(bone,0.)
                      for bone in ('Pelvis','Spine','Chest'))>.72]
        for i in shirt:
            p=positions[i]
            side='L' if p.x<0 else 'R'
            if sum(weights[i].get(part+side,0.) for part in ('UpperArm','Forearm','Hand'))>.30:
                continue
            waist=math.exp(-((p.z/actor.h-.649)/.080)**2)
            samples=sorted(trunk,key=lambda q:abs(q.z-p.z))[:36]
            half_width=max(abs(q.x) for q in samples)+.020
            # Compress only excess ease, with a smooth transition into the
            # chest and hem; cloth retains clearance over the torso.
            if abs(p.x)>half_width:
                p.x+=(math.copysign(half_width,p.x)-p.x)*waist*.80
            near=sorted(samples,key=lambda q:abs(q.x-p.x))[:12]
            edge=(max(q.y for q in near)+.023 if p.y>.035
                  else min(q.y for q in near)-.020)
            if (p.y-edge)*(1 if p.y>.035 else -1)>0:
                p.y+=(edge-p.y)*waist*.76
    # Add restrained cloth volume and compression folds around real joints.
    # This deforms the fitted garment, never the anatomy or joint anchors.
    for p,entries in zip(positions,weights):
        side='L' if p.x<0 else 'R'
        knee=actor.bones['Shin'+side][0]
        leg=entries.get('Thigh'+side,0)+entries.get('Shin'+side,0)
        if leg>.65 and .23<p.z<actor.h*.54:
            radial=Vector((p.x-knee.x,p.y-knee.y,0))
            if radial.length>.02:
                zone=math.exp(-((p.z-knee.z)/.13)**2)
                fold=zone*(.005+.005*math.cos((p.z-knee.z)*76+(p.x-knee.x)*15))
                slack=.008*math.exp(-((p.z-(knee.z+.19))/.16)**2)
                # Stagger the gathering under the rear knee strap and at
                # the leather collar. Tension runs diagonally into the seam.
                if actor.hero:
                    calf = math.exp(-((p.z-.35)/.087)**2)
                    rear = min(1.,max(0.,-radial.y/.043))
                    angle = math.atan2(radial.x, -radial.y)
                    fold += calf*(.006+.005*math.sin(69*p.z+2.7*math.sin(angle)))
                    fold += rear*zone*.004*(1+math.cos(92*p.z-3.1*angle))
                # Keep the four contact points of each survivor knee guard fixed.
                # Weight-bearing folds converge towards the outer seam.
                # Follow both thigh centres up the leg, not the pelvis centre.
                hip = actor.bones['Thigh'+side][0]
                t = (p.z-knee.z)/(hip.z-knee.z)
                onset = .32 if actor.hero else .02
                if onset < t < .76 and (actor.name != "Walker" or p.x < 0):
                    delta = p-knee.lerp(hip,t)
                    angle = math.atan2(abs(delta.x),delta.y)
                    bias = .32 if side == 'L' else -.41
                    tension = math.sin(math.pi*(t-onset)/(.76-onset))**2
                    wave = t*22 + 2.8*math.cos(angle+bias)
                    fold += tension*(.004 if actor.hero else .007)*(1+math.sin(wave))
                p+=radial.normalized()*(fold+slack)
        if actor.hero and leg>.70 and .145<p.z<.39:
            # Gather the trouser hem into the field boot instead of a wide,
            # rigid bell around the ankle. Keep the leg joints unchanged.
            ankle=actor.bones['Foot'+side][0]
            taper=.20*math.exp(-((p.z-.215)/.105)**2)
            p.x+=(ankle.x-p.x)*taper
            p.y+=(ankle.y-p.y)*taper
        elbow=actor.bones['Forearm'+side][0]
        arm=entries.get('UpperArm'+side,0)+entries.get('Forearm'+side,0)
        if actor.hero and arm>.7:
            axis=actor.bones['Hand'+side][0]-actor.bones['UpperArm'+side][0]
            offset=p-elbow; along=offset.dot(axis.normalized())
            radial=offset-axis.normalized()*along
            if radial.length>.02:
                p+=radial.normalized()*(.004*math.exp(-(along/.075)**2)*(1+math.cos(along*105)))
    if actor.hero:
        # Gather the final sleeve section around the real arm before tracing
        # its cuff. The casual proxies otherwise leave a wide empty bell even
        # when a perfectly fitted rolled edge is added to that same opening.
        actor.sleeve_ease={}
        for side in ('L','R'):
            shoulder=actor.bones['UpperArm'+side][0]
            elbow=actor.bones['Forearm'+side][0]
            wrist=actor.bones['Hand'+side][0]
            upper=elbow-shoulder;cut=sleeve_cutoff(actor,side)
            axis=(upper if cut<1 else wrist-elbow).normalized()
            origin=shoulder if cut<1 else elbow
            anatomy=[point for index,point in body.geometry.items()
                     if sum(body.bind_weights[index].get(part+side,0.)
                            for part in ('UpperArm','Forearm','Hand'))>.65]
            maximum=0.
            for p,entries in zip(positions,weights):
                if sum(entries.get(part+side,0.) for part in ('UpperArm','Forearm','Hand'))<.60:
                    continue
                reach=(p-shoulder).dot(upper)/upper.length_squared
                if reach>cut+.18:continue
                blend=max(0,min(1,(reach-(cut-.28))/.265))
                if blend==0:continue
                center=origin+axis*(p-origin).dot(axis)
                radial=p-center
                if radial.length<.015:continue
                direction=radial.normalized()
                nearby=sorted(anatomy,key=lambda q:abs((q-center).dot(axis)))[:32]
                radius=max((q-center).dot(direction) for q in nearby)+.007
                radius=max(.025,min(.078,radius))
                adjustment=max(0,radial.length-radius)*blend
                p-=direction*adjustment;maximum=max(maximum,adjustment)
            actor.sleeve_ease[side]=maximum
            # Material gathers against the roll, with diagonal compression
            # lines across the triceps. Fade out at the sewn rim and armhole.
            for p,entries in zip(positions,weights):
                if entries.get("UpperArm"+side,0.)<.56:continue
                t=(p-shoulder).dot(upper)/upper.length_squared
                if not .12<t<cut-.045:continue
                radial=p-shoulder-upper*t
                if radial.length<.025:continue
                r=radial.normalized()
                a=math.atan2(r.z,-r.y)
                u=(t-.12)/(cut-.165)
                fold=math.sin(18*u+2.7*math.sin(a)+.9*r.x)
                p+=r*(.0047*(1+fold)*math.sin(math.pi*u)**1.3)
    if actor.name=='Eva':
        from mathutils.bvhtree import BVHTree
        from makehuman_body import smooth
        # The casual trousers' loose upper rim has an uneven stand-off from
        # the waist. Fit that narrow band before building the tactical belt;
        # leave the jacket and the main hip/leg silhouette untouched here.
        trunk=('Pelvis','Spine','Chest','ThighL','ThighR')
        body_faces=[tuple(index for index,_ in face) for face in body.faces
                    if all(sum(body.bind_weights[index].get(bone,0.) for bone in trunk)>.60
                           for index,_ in face)]
        used=sorted({index for face in body_faces for index in face})
        lookup={index:i for i,index in enumerate(used)}
        waist=BVHTree.FromPolygons([body.geometry[index] for index in used],
                                  [tuple(lookup[index] for index in face) for face in body_faces],all_triangles=False)
        for i,point in enumerate(positions):
            t=point.z/actor.h
            blend=smooth(.535,.553,t)*(1-smooth(.584,.612,t))
            if i in shirt or blend==0:continue
            front,_,_,_=waist.ray_cast(Vector((0,.5,point.z)),Vector((0,-1,0)),1.)
            back,_,_,_=waist.ray_cast(Vector((0,-.5,point.z)),Vector((0,1,0)),1.)
            assert front is not None and back is not None,(actor.name,'missing trouser waist section')
            center=Vector((0,(front.y+back.y)*.5,point.z));direction=(point-center).normalized()
            hit,_,_,_=waist.ray_cast(center+direction*.5,-direction,1.)
            assert hit is not None,(actor.name,'trouser waist misses torso')
            point+=((hit+direction*.004)-point)*blend
    # Proxy fitting can assign adjacent armpit or crotch vertices to dissimilar
    # base-body triangles. Smooth that transition before reducing the garment.
    neighbors=[set() for _ in positions]
    for face in faces:
        ids=[index for index,_ in face]
        for a,b in zip(ids,ids[1:]+ids[:1]):
            neighbors[a].add(b)
            neighbors[b].add(a)
    for _ in range(6):
        softened=[]
        for index,entries in enumerate(weights):
            nearby=neighbors[index]
            mixed=defaultdict(float)
            for bone,value in entries.items():mixed[bone]+=value*.50
            for adjacent in nearby:
                for bone,value in weights[adjacent].items():
                    mixed[bone]+=value*.50/max(1,len(nearby))
            ranked=sorted(mixed.items(),key=lambda pair:pair[1],reverse=True)[:4]
            total=sum(value for _,value in ranked)
            softened.append({bone:value/total for bone,value in ranked})
        weights=softened
    if actor.name == "Eva":
        # Newly cropped tails retain the old long shirt's thigh weights.
        # Let both sides of the hem ride on the pelvis through a split step.
        for index,entries in enumerate(weights):
            blend = smooth(.528,.562,positions[index].z/actor.h)
            if not blend:
                continue
            for key in ("ThighL", "ThighR"):
                if key in entries:
                    share = entries[key]*blend
                    entries[key] -= share
                    entries["Pelvis"] = entries.get("Pelvis",0) + share
    accepted = []
    for face in faces:
        center = sum((positions[i] for i, _ in face), Vector((0, 0, 0)))/len(face)
        if actor.tank:
            hem=actor.h*(.36 if actor.name=='Boss' else .22 if center.x<0 else .33)
            hem+=.016*math.sin(center.x*63+center.y*37)
            if not hem<center.z<actor.h*.55:continue
        mixed=defaultdict(float)
        for i,_ in face:
            for bone,value in weights[i].items():mixed[bone]+=value/len(face)
        if exposed_arm(actor,center,mixed):
            continue
        if torn_opening(actor,center):
            continue
        if scout_opening(actor,center):
            continue
        # Keep the previously authored shoes and clear their articulated ankle region.
        if center.z < .19:
            continue
        # Infected clothing has real missing sections and asymmetric ragged hems.
        if not actor.hero and center.z < actor.h*.64:
            if actor.name == "Crawler" and center.z < .42:
                continue
            if actor.name in ("Toxic", "Runner") and center.x > .02 and center.z < .44:
                continue
        accepted.append((tuple(i for i, _ in face), tuple(uv[j] for _, j in face)))
    garment_base,garment_face=append_reduced(actor, actor.name+" fitted garment", positions, accepted,
                                           [slot]*len(accepted), weights, .71 if actor.hero else .54)
    if actor.hero:
        append_tailoring(actor,garment_base,garment_face)


def append_tailoring(actor,garment_base,garment_face):
    """Rolled cuffs and shaped jacket facings, on the existing garment/rig."""
    from mathutils import Vector
    h=actor.h
    cloth=0 if actor.name=='Max' else 1
    # Trace the actual reduced sleeve cut, including its fitted shape and
    # blended weights. A separately guessed ellipse leaves a black open ring
    # and separates from the cloth when the elbow bends.
    edge_count=Counter(tuple(sorted((a,b))) for face in actor.faces[garment_face:]
                       for a,b in zip(face,face[1:]+face[:1]))
    boundary=[edge for edge,count in edge_count.items() if count==1]
    actor.cuff_fit={}
    for side in ('L','R'):
        shoulder=actor.bones['UpperArm'+side][0]
        elbow=actor.bones['Forearm'+side][0]
        axis=(elbow-shoulder).normalized()
        target=sleeve_cutoff(actor,side)
        def matches(index):
            point=Vector(actor.vertices[index]);weights=actor.weights[index]
            reach=(point-shoulder).dot(axis)/(elbow-shoulder).length
            arm=sum(weights.get(part+side,0.) for part in ('UpperArm','Forearm','Hand'))
            return arm>.52 and abs(reach-target)<.24
        edges=[(a,b) for a,b in boundary if matches(a) and matches(b)]
        ids=sorted({index for edge in edges for index in edge})
        assert len(ids)>=6,(actor.name,side,'missing sleeve cut loop',len(ids))
        center=sum((Vector(actor.vertices[i]) for i in ids),Vector())/len(ids)
        width=Vector((0,1,0));width=(width-axis*width.dot(axis)).normalized()
        depth=axis.cross(width)
        ids.sort(key=lambda i:math.atan2((Vector(actor.vertices[i])-center).dot(depth),
                                        (Vector(actor.vertices[i])-center).dot(width)))
        # Use every existing edge vertex: the seam is exact, with no resampling
        # error or independent rigid weights. The inner return closes the fold.
        first=len(actor.vertices);count=len(ids)
        for along,radial in ((0,.0007),(.008,.0030),(.010,-.0035),(0,-.0035)):
            for index in ids:
                point=Vector(actor.vertices[index]);offset=point-center
                normal=(offset-axis*offset.dot(axis)).normalized()
                actor.vertices.append(tuple(point+axis*along+normal*radial))
                actor.weights.append(dict(actor.weights[index]))
        for ring in range(4):
            following=(ring+1)%4
            for j in range(count):
                next_j=(j+1)%count
                a=first+ring*count+j;b=first+ring*count+next_j
                c=first+following*count+next_j;d=first+following*count+j
                actor.faces.append((a,b,c,d))
                actor.tiles.append((cloth,((j/count,ring/4),(next_j/count,ring/4),
                                          (next_j/count,(ring+1)/4),(j/count,(ring+1)/4))))
        actor.cuff_fit[side]={'boundary':ids,'vertices':(first,len(actor.vertices)),
                              'maximum_seam_gap':.0007}
    # Max already has a closed collar in his native shirt. A second
    # unattached facing used to protrude above it during the aiming pose.
    if actor.name == "Max":
        return
    # Front collar/facing edges frame the neck; the scout's open red jacket
    # remains separate from her pale undershirt. Surface sampling prevents
    # the facings from floating over a generic fixed-depth chest.
    for sign in (-1,1):
        outline=((.045,.746),(.088,.770),(.101,.827),(.068,.848),(.042,.815))
        first=len(actor.vertices)
        for x,z in outline:
            x*=sign;z*=h
            y=actor.body.chest_surface(x,z)+.024
            actor.vertices.append((x,y,z))
            actor.weights.append({'Chest':1.})
        face=tuple(first+i for i in range(len(outline)))
        # Outline is counter-clockwise in XZ on the right side, hence -Y.
        actor.faces.append(face[::-1] if sign>0 else face)
        coords=tuple((x/.12,(z-.74)/.12) for x,z in outline)
        actor.tiles.append((cloth,coords[::-1] if sign>0 else coords))

def append_hair(actor, pack):
    from mathutils import Vector
    from makehuman_body import read_obj, append_reduced, smooth
    name = "short01" if actor.name in ("Max","Walker") else "ponytail01"
    mapping, axes, _ = read_proxy(pack,name,"hair")
    _, uv, faces, _ = read_obj(pack.read(f"hair/{name}/{name}.obj").decode().splitlines())
    body = actor.body
    scale = Vector((1,1,1))
    for axis,(a,b,reference) in axes.items():
        scale[axis] = abs(body.source[a][axis]-body.source[b][axis])/reference
    weights=[]
    if actor.name=='Eva':
        from hair_detail import tail_sweep
        tie=actor.bones['HairTie'][0]
        tail=actor.bones['HairTail'][0]
    points=[]
    for indices,amounts,offset in mapping:
        point=sum((body.source[i]*weight for i,weight in zip(indices,amounts)),Vector((0,0,0)))
        point += Vector(tuple(offset[i]*scale[i] for i in range(3)))
        fitted=body.shape(point)
        if actor.name=='Max':
            # Sculpt the existing groom instead of stacking tubular locks on
            # top of it. Its original cards supply the fine broken silhouette.
            crown=smooth(actor.h*.962,actor.h*.997,fitted.z)
            sweep = smooth(.038, .132, fitted.y)
            fitted.x-=.018*crown+.009*crown*sweep
            fitted.y+=.010*crown
            crest = 1-smooth(-.045,.065,fitted.x)*.60
            fitted.z+=crown*(.006+.012*sweep)*crest
        elif actor.name=='Eva' and fitted.z>actor.h*.945:
            crown=smooth(actor.h*.945,actor.h*.994,fitted.z)
            fitted.x-=.008*crown
            front=smooth(.065,.122,fitted.y)*(1-smooth(.035,.082,abs(fitted.x)))
            fitted.z+=.009*front*(1-crown)
            fitted.z+=.012*crown*smooth(.018,.075,fitted.x)*smooth(-.035,.10,fitted.y)
        if actor.name=='Eva':
            # Evaluate the nape mask before sculpting. The fitted ponytail is
            # in front of y=-.10, so a fixed world-space cutoff missed it.
            down=tie.z-fitted.z
            loose=(smooth(-.010,.066,down)*(1-smooth(.036,.060,abs(fitted.x)))*
                   (1-smooth(-.004,.012,fitted.y)))
            t=min(1.,max(0.,down/(.128*actor.h)))
            arch=math.sin(math.pi*t)
            end=loose*smooth(-.035,.074,tail.z-fitted.z)
            weights.append({'Head':1-loose,'HairTie':loose-end,'HairTail':end})
            # Sweep clear of the collar, keeping the roots on the scalp.
            fitted.x+=loose*(.154*t+.012*arch)
            fitted.y-=loose*(.052*t+.022*arch)
            fitted.z+=loose*.113*t*t
            extension = max(0.,min(1.,(fitted.x-.018)/.142))
            fitted += tail_sweep(extension)*loose
        else:
            weights.append({'Head':1.})
        points.append(fitted)
    geometry=[(tuple(i for i,_ in face),tuple(uv[j] for _,j in face)) for face in faces]
    if not actor.hero:
        # Sparse, irregular remaining locks rather than the survivor's groomed cap.
        geometry=[face for index,face in enumerate(geometry) if index%7 not in (0,1)]
    tile=34 if name=="short01" else 35
    append_reduced(actor,actor.name+" swept hair",points,geometry,[tile]*len(geometry),weights,
                   .31 if actor.name=="Max" else .58)
    if actor.name=='Eva':
        append_groomed_locks(actor)
    if actor.hero:
        append_crown_locks(actor,points,geometry)
        from hair_detail import eva_locks, max_nape
        if actor.name == "Eva":
            eva_locks(actor)
        else:
            max_nape(actor,points,geometry)


def append_groomed_locks(actor):
    """Tapered solid forelocks fitted over the forehead, with no flat band."""
    from mathutils import Vector
    from mathutils.bvhtree import BVHTree
    h=actor.h
    paths=(((.055,.982,.0015),(.024,.980,.0045),(-.018,.972,.0050),
            (-.052,.960,.0035),(-.073,.948,.0004)),
           ((.062,.976,.0015),(.040,.969,.0030),(.010,.963,.0034),
            (-.017,.955,.0023),(-.037,.949,.0003)))
    # Keep the authored outline, but follow the forehead's curvature between
    # its long spans; projecting five rows alone leaves their chords inside skin.
    # Project each corner onto its actual head triangle. The torso helper's
    # wide maximum-depth window picks the nose for temple points, pushing a
    # narrow forelock several centimetres away from the face.
    head_faces=[tuple(index for index,_ in face) for face in actor.body.faces
                if all(actor.body.geometry[index].z>h*.88 for index,_ in face)]
    used=sorted({index for face in head_faces for index in face})
    lookup={index:i for i,index in enumerate(used)}
    skin=BVHTree.FromPolygons([actor.body.geometry[index] for index in used],
                             [tuple(lookup[index] for index in face) for face in head_faces],
                             all_triangles=False)
    for path in paths:
        rows=[tuple(a+(b-a)*step/5 for a,b in zip(start,end))
              for start,end in zip(path,path[1:]) for step in range(5)]+[path[-1]]
        first=len(actor.vertices)
        for i,(x,z,width) in enumerate(rows):
            previous=rows[max(0,i-1)];following=rows[min(len(rows)-1,i+1)]
            tangent=Vector((following[0]-previous[0],0,(following[1]-previous[1])*h)).normalized()
            lateral=Vector((-tangent.z,0,tangent.x))
            # The rebuilt cheek and brow increase the curvature under the
            # lock. Keep its rear surface clear without moving the visible crest.
            for across,lift in ((-1,.00325),(0,.00525),(1,.00325),(1,.00290),(0,.00290),(-1,.00290)):
                px=x+lateral.x*width*across;height=z*h+lateral.z*width*across
                hit,_,_,_=skin.ray_cast(Vector((px,h*.4,height)),Vector((0,-1,0)),h*.8)
                if hit is None:
                    raise ValueError(f"{actor.name} forelock misses head at {(px,height)}")
                actor.vertices.append((px,hit.y+lift,height));actor.weights.append({'Head':1.})
        for i in range(len(rows)-1):
            for j in range(6):
                a=first+i*6+j;b=first+i*6+(j+1)%6
                c=b+6;d=a+6
                actor.faces.append((a,b,c,d))
                u=.15+i/(len(rows)-1)*.14;next_u=.15+(i+1)/(len(rows)-1)*.14
                v=.62+(j/5)*.11;next_v=.62+((j+1)/5)*.11
                actor.tiles.append((35,((u,v),(next_u,v),(next_u,next_v),(u,next_v))))
        actor.faces.append(tuple(first+i for i in reversed(range(6))))
        actor.tiles.append((35,tuple((.17+.008*math.cos(math.tau*i/6),
                                      .68+.018*math.sin(math.tau*i/6)) for i in reversed(range(6)))))
        end=first+(len(rows)-1)*6
        actor.faces.append(tuple(end+i for i in range(6)))
        actor.tiles.append((35,tuple((.29+.008*math.cos(math.tau*i/6),
                                      .68+.018*math.sin(math.tau*i/6)) for i in range(6))))


def append_crown_locks(actor,points,geometry):
    """Low sculpted strand groups on the native groom, not raised tubes."""
    from mathutils import Vector
    from mathutils.bvhtree import BVHTree
    h=actor.h;center=Vector((0,.035,h*.946))
    cap=[face for face,_ in geometry if all(points[i].z>h*.90 for i in face)]
    groom=BVHTree.FromPolygons(points,cap,all_triangles=False)
    body_faces=[tuple(index for index,_ in face) for face in actor.body.faces
                if all(actor.body.geometry[index].z>h*.88 for index,_ in face)]
    used=sorted({index for face in body_faces for index in face});lookup={index:i for i,index in enumerate(used)}
    scalp=BVHTree.FromPolygons([actor.body.geometry[index] for index in used],
                              [tuple(lookup[index] for index in face) for face in body_faces],all_triangles=False)
    if actor.name=='Max':
        paths=(((.070,-.005,.982),(.045,.035,1.003),(.008,.077,1.002),(-.044,.104,.975)),
               ((.044,-.052,.989),(.017,-.007,1.006),(-.026,.049,1.003),(-.061,.088,.978)),
               ((-.005,-.062,.990),(-.026,-.014,1.005),(-.057,.036,.991),(-.081,.064,.963)),
               ((.052,-.057,.958),(.032,-.041,.991),(-.012,-.011,1.005),(-.048,.020,.992)),
               ((.070,-.021,.955),(.062,-.018,.978),(.041,.003,.994),(.025,.038,.997)))
        widths=(.008,.007,.006,.010,.007);tile=34
    else:
        paths=(((.025,.090,.986),(-.018,.055,1.001),(-.061,-.002,.984),(-.060,-.068,.956)),
               ((.065,.070,.975),(.062,.026,.993),(.063,-.033,.975),(.037,-.090,.944)),
               ((-.030,.078,.981),(-.064,.043,.984),(-.083,-.012,.961),(-.057,-.070,.943)),
               ((.003,.064,.997),(.016,.006,.999),(.011,-.051,.974),(.003,-.069,.945)),
               ((-.022,.033,.997),(-.034,-.012,.988),(-.041,-.052,.967),(-.020,-.069,.945)))
        widths=(.009,.008,.007,.010,.009);tile=35
    for path,width in zip(paths,widths):
        guides=[Vector((x,y,z*h)) for x,y,z in path]
        rows=[start.lerp(end,step/3) for start,end in zip(guides,guides[1:])
              for step in range(3)]+[guides[-1]]
        first=len(actor.vertices)
        for i,point in enumerate(rows):
            direction=(point-center).normalized()
            tangent=rows[min(len(rows)-1,i+1)]-rows[max(0,i-1)]
            lateral=direction.cross(tangent).normalized()
            taper=.12+.88*math.sin(math.pi*i/(len(rows)-1))**.55
            for across,lift in ((-1,.0005),(-.4,.006*taper),(.4,.004*taper),(1,.0005),(.5,-.0008),(-.5,-.0008)):
                ray=(point+lateral*width*taper*across-center).normalized()
                hit,normal,_,_=groom.ray_cast(center+ray*.38,-ray,.55)
                if hit is None:
                    # Follow the anatomical scalp beyond an open card edge;
                    # nearest-point clamping collapses an entire tapered ring.
                    hit,normal,_,_=scalp.ray_cast(center+ray*.38,-ray,.55)
                    assert hit is not None,(actor.name,'crown guide misses scalp',tuple(point))
                    if normal.dot(ray)<0:normal=-normal
                    hit+=normal*.006
                if normal.dot(ray)<0:normal=-normal
                actor.vertices.append(tuple(hit+normal*lift));actor.weights.append({'Head':1.})
        for i in range(len(rows)-1):
            for j in range(6):
                a=first+i*6+j;b=first+i*6+(j+1)%6
                actor.faces.append((a,a+6,b+6,b))
                u=.16+i/(len(rows)-1)*.17;next_u=.16+(i+1)/(len(rows)-1)*.17
                v=.61+j/6*.13;next_v=.61+(j+1)/6*.13
                actor.tiles.append((tile,((u,v),(u,next_v),(next_u,next_v),(next_u,v))))
        actor.faces.append(tuple(first+i for i in reversed(range(6))))
        actor.tiles.append((tile,tuple((.18+.008*math.cos(math.tau*i/6),
                                        .68+.018*math.sin(math.tau*i/6)) for i in reversed(range(6)))))
        end=first+(len(rows)-1)*6
        actor.faces.append(tuple(end+i for i in range(6)))
        actor.tiles.append((tile,tuple((.31+.008*math.cos(math.tau*i/6),
                                        .68+.018*math.sin(math.tau*i/6)) for i in range(6))))


def append_fitted_head_part(actor,pack,family,name,tile,ratio):
    from mathutils import Vector
    from makehuman_body import read_obj,append_reduced
    mapping,axes,_=read_proxy(pack,name,family)
    source,uv,faces,_=read_obj(pack.read(f'{family}/{name}/{name}.obj').decode().splitlines())
    label=(actor.name,family,name)
    assert source and len(mapping)==len(source),(label,'proxy/OBJ vertex count',len(mapping),len(source))
    assert all(0<=index<len(actor.body.source) for ids,_,_ in mapping for index in ids),(label,'basemesh index')
    assert faces and all(len(face)>=3 and all(0<=i<len(source) and 0<=j<len(uv)
                                             for i,j in face) for face in faces),(label,'OBJ face/UV index')
    scale=Vector((1,1,1))
    for axis,(a,b,reference) in axes.items():
        scale[axis]=abs(actor.body.source[a][axis]-actor.body.source[b][axis])/reference
    points=[]
    for ids,amounts,offset in mapping:
        point=sum((actor.body.source[i]*weight for i,weight in zip(ids,amounts)),Vector((0,0,0)))
        point+=Vector(tuple(offset[i]*scale[i] for i in range(3)))
        points.append(actor.body.shape(point))
    assert len(points)==len(source),(label,'fitted vertex count')
    geometry=[(tuple(i for i,_ in face),tuple(uv[j] for _,j in face)) for face in faces]
    weights = [{'Head':1.} for _ in points]
    tiles = [tile]*len(geometry)
    if family == 'teeth':
        # The proxy contains 32 separate teeth AND a continuous soft
        # inner mouth. Use the helper bindings to drive the lower arcade.
        # Treating the gums as enamel creates a solid white rectangle.
        adjacent = [set() for _ in points]
        for face,_ in geometry:
            for i in face:
                adjacent[i].update(face)
        components = []
        unseen = set(range(len(points)))
        while unseen:
            group = set()
            pending = {unseen.pop()}
            while pending:
                i = pending.pop()
                group.add(i)
                other = adjacent[i] & unseen
                pending.update(other)
                unseen.difference_update(other)
            components.append(group)
        gums = max(components,key=len)
        assert len(components) == 33, label
        tiles = [15 if ids[0] in gums else tile for ids,_ in geometry]
        for i,(ids,amounts,_) in enumerate(mapping):
            jaw = sum(actor.body.bind_weights[j].get('Jaw',0.)*w for j,w in zip(ids,amounts))
            if jaw > .5:
                weights[i] = {'Jaw':1.}
        # Preserve the rigidity of each tooth across the entire bite.
        assert all(len({next(iter(weights[j])) for j in c}) == 1 for c in components if c != gums), label
    append_reduced(actor,actor.name+' '+name,points,geometry,tiles,weights,ratio)
