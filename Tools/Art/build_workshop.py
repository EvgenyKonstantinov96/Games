"""Generate original field equipment. X across, Y up, Z forward, dimensions in mm.
Run with Python 3 to rebuild OBJ, or blender -b -P ... to render the same meshes as icons.
"""
import math
from pathlib import Path
import re
import sys
import uuid

import numpy as np

sys.path.insert(0,str(Path(__file__).parent))
from character_atlas import uv

ROOT=Path(__file__).resolve().parents[2]/'Assets/Resources'
BLACK, STEEL, COPPER, LENS, RUBBER, BRASS, BRIGHT, LAMP, ENAMEL = 3, 4, 5, 7, 17, 19, 16, 22, 1
X,Y,Z=np.eye(3)


class Mesh:
    def __init__(self):
        self.v={}
        self.faces=[]

    def face(self,slot,poly,normals=None):
        pts=np.array(poly)
        n=np.cross(pts[1]-pts[0],pts[2]-pts[0])
        assert np.linalg.norm(n)>1.e-6
        if normals is None:
            normals=[n/np.linalg.norm(n)]*len(pts)
        keys=[]
        for p,normal,st in zip(pts,normals,[(0,0),(1,0),(1,1),(0,1)]):
            key=(*p,*uv(slot,*st),*normal)
            keys.append(self.v.setdefault(key,len(self.v)))
        self.faces.append((slot,keys))

    def lathe(self,center,axis,profile,steps=12):
        # Profile is a continuous series of (depth,radius,finish) bands.
        axis=np.array(axis,dtype=float)
        axis/=np.linalg.norm(axis)
        ex=np.cross(axis,Y if abs(axis[1])<.9 else Z)
        ex/=np.linalg.norm(ex)
        ey=np.cross(axis,ex)
        radial=[ex*math.cos(t)+ey*math.sin(t) for t in np.arange(steps)*math.tau/steps]
        for (u,r,mat),(v,s,_) in zip(profile,profile[1:]):
            slope=math.hypot(v-u,s-r)
            for i,a in enumerate(radial):
                b=radial[(i+1)%steps]
                na,nb=[(e*(v-u)-axis*(s-r))/slope for e in (a,b)]
                start,end=center+u*axis,center+v*axis
                if r==0:self.face(mat,[start,end+s*b,end+s*a])
                elif s==0:self.face(mat,[start+r*a,start+r*b,end])
                else:self.face(mat,[start+r*a,start+r*b,end+s*b,end+s*a],[na,nb,nb,na])

    def plate(self,center,size,slot,cut=2,tilt=0):
        # Chamfered YZ outline extruded across the receiver.
        w,h,l=np.array(size)*.5
        a=min(cut,h*.8,l*.8)
        ring=[(-h,-l+a),(-h+a,-l),(h-a,-l),(h,-l+a),(h,l-a),(h-a,l),(-h+a,l),(-h,l-a)]
        left,right=[[(center[0]+x,center[1]+y,center[2]+z+y*tilt) for y,z in ring] for x in (-w,w)]
        for i in range(8):
            self.face(slot,[left[i-1],left[i],right[i],right[i-1]])
        for i in range(1,7):
            self.face(slot,[right[0],right[i],right[i+1]])
            self.face(slot,[left[0],left[i+1],left[i]])


def module(index):
    m=Mesh()
    plate,turn=m.plate,m.lathe
    if index==0:
        plate((0,-28,0),(36,12,120),STEEL)
        for z in (-33,33):
            plate((0,-19,z),(26,16,19),BLACK)
            turn((0,0,z),Z,[(-5,21,STEEL),(5,21,BLACK),(5,17,BLACK)])
        turn((0,0,0),Z,[(-65,0,LENS),(-65,16,BLACK),(-68,21,STEEL),(-65,23,BLACK),
            (-50,23,COPPER),(-47,23,STEEL),(-39,17,BLACK),(34,17,STEEL),(47,26,BLACK),
            (65,26,BRASS),(68,26,BLACK),(69,21,STEEL),(64,19,LENS),(64,0,LENS)],16)
        for a in (X,Y):
            turn((0,0,0),a,[(13,11,STEEL),(20,13,COPPER),(22,13,BLACK),(27,13,STEEL),(28,8,BLACK),(28,0,BLACK)])
    elif index==1:
        plate((0,-34,6),(44,84,68),BLACK,6,-.17)
        for y in (4,-9,-57,-73):
            plate((0,y,-.17*y),(48,7,72),STEEL if y!=-57 else COPPER,3,-.17)
        for z in (-19,-5,9,23):
            plate((0,-32,6+z),(46,33,6),STEEL,2,-.17)
        plate((0,-73,12),(50,4,36),RUBBER)
    elif index==2:
        turn((0,0,0),Z,[(-5,0,BLACK),(-5,20,STEEL),(4,24,BLACK),(10,24,COPPER),(13,24,STEEL),
            (19,30,BLACK),(125,30,STEEL),(132,30,BLACK),(141,30,STEEL),(145,26,BLACK),
            (145,12,RUBBER),(134,9,RUBBER),(134,0,RUBBER)],16)
        for z in (25,34,43,52):
            turn((0,0,z),Z,[(0,29,STEEL),(1,32,STEEL),(5,32,BLACK),(6,29,BLACK)],16)
        for d in (-1,1):
            plate((d*30,0,91),(1.6,6,40),STEEL)
            plate((d*30,0,73),(2,6,5),BRASS)
    elif index==3:
        # Split brake with daylight between the cross baffles.
        turn((0,0,0),Z,[(-4,0,BLACK),(-4,18,STEEL),(1,24,BLACK),(8,24,COPPER),(10,24,STEEL),(10,0,STEEL)])
        for y in (-17,17):plate((0,y,26),(26,9,36),STEEL)
        for z in (21,38):
            turn((0,0,z),Z,[(-3,10,BLACK),(-3,24,STEEL),(3,24,BRASS),(6,21,STEEL),(6,10,BLACK),(-3,10,BLACK)])
    elif index==4:
        turn((0,0,0),Z,[(-3,0,BLACK),(-3,22,STEEL),(9,22,COPPER),(13,22,BLACK),
            (16,16,STEEL),(68,16,BLACK),(71,20,STEEL),(81,20,BRASS),(84,18,BLACK),
            (84,9,RUBBER),(73,8,RUBBER),(73,0,RUBBER)])
        for z in (24,35,46):
            turn((0,0,z),Z,[(0,15,BLACK),(2,18,STEEL),(6,18,BLACK),(8,15,BLACK)])
    elif index==5:
        plate((0,0,0),(10,40,58),BLACK)
        for z in (-20,0,20):
            turn((8,0,z),Y,[(-27,0,COPPER),(-27,8,COPPER),(-24,8,BLACK),(-22,7,BRASS),
                (9,7,COPPER),(13,5,STEEL),(22,4,LAMP),(29,0,LAMP)],8)
        plate((10,-4,0),(13,9,59),STEEL)
    elif index==6:
        plate((0,0,0),(51,56,60),BLACK,7,.28)
        for y in (-17,-6,5,16):
            plate((0,y,.28*y),(55,6,62),STEEL,2,.28)
        plate((0,-25,-7),(58,8,69),COPPER,3,.28)
    else:
        plate((-12,0,0),(23,19,64),STEEL)
        turn((0,0,0),Z,[(-46,0,STEEL),(-46,15,BLACK),(-32,15,COPPER),(-29,15,STEEL),
            (26,15,BLACK),(32,19,BLACK),(47,19,STEEL),(49,16,BLACK),(49,10,LAMP),(47,8,LAMP),(47,0,LAMP)])
        for z in (-14,0,14):plate((14,0,z),(4,11,6),BLACK)
    return m


def relic(eva):
    # The signal torch latches onto the existing two storm-flap straps.
    m=Mesh()
    y=128 if eva else 145
    ox=94 if eva else 109
    for side in (-1,1):
        m.plate((side*ox,y,-122),(29,36,22),BLACK,6)
        m.plate((side*ox,y,-137),(22,28,12),STEEL,5)
        m.plate((side*ox,y,-144),(12,4,4),BRASS)
    # A caged rescue lamp and two contrasting side clips, all on the same pack bone.
    m.plate((ox,48,-119),(36,74,26),BLACK,8)
    m.lathe((ox,42,-134),Y,[(-39,0,BLACK),(-39,18,STEEL),(-35,20,BLACK),(-28,20,
        ENAMEL if eva else COPPER),(-24,20,STEEL),(-22,15,BRIGHT),(6,15,LAMP),
        (13,15,BLACK),(18,20,STEEL),(24,20,BLACK),(24,13,BLACK),(31,12,COPPER),(31,0,COPPER)])
    for dx in (-12,12):
        m.plate((ox+dx,35,-146),(4,39,7),STEEL)
    m.plate((ox,38,-150),(31,4,5),STEEL)
    # A folded paper fish from the lock. A ridge gives each facet its own normal.
    px,py,pz=-ox,34,-149
    m.plate((px,62,-134),(6,49,7),BRASS)
    m.plate((px,67,-128),(8,9,32),STEEL)
    m.lathe((px,52,pz),Z,[(-3,6,STEEL),(-3,10,BRASS),(3,10,STEEL),(3,6,STEEL),(-3,6,STEEL)],10)
    points=[(-35,15),(-10,6),(6,21),(33,0),(6,-21),(-10,-6),(-35,-15),(-29,0)]
    for i,slot in enumerate((BRASS,BRIGHT,BRASS,BRIGHT,COPPER,BRASS,BRIGHT,COPPER)):
        a,b=points[i-1],points[i]
        p,q=(px+a[0],py+a[1],pz),(px+b[0],py+b[1],pz)
        m.face(slot,[p,q,(px,py,pz-14)])
        m.face(BLACK,[q,p,(px,py,pz+3)])
    return m


def metadata(p,source):
    meta=Path(str(p)+'.meta')
    if not meta.exists():
        text=re.sub(r' +$', '', Path(str(source)+'.meta').read_text(),flags=re.M)
        meta.write_text(re.sub(r'^guid: .*','guid: '+uuid.uuid5(uuid.NAMESPACE_URL,'zsr/'+p.name).hex,text,flags=re.M))


def write(name,m):
    path=ROOT/'Meshes'/(name+'.obj')
    with path.open('w') as f:
        f.write('o '+name+'\n')
        for label,lo,hi in [('v',0,3),('vt',3,5),('vn',5,8)]:
            for vertex in m.v:
                f.write(label+' '+' '.join(f'{v/(1000 if label=="v" else 1):.6f}' for v in vertex[lo:hi])+'\n')
        for slot,poly in m.faces:
            for i in range(1,len(poly)-1):
                f.write('f '+' '.join(f'{k+1}/{k+1}/{k+1}' for k in (poly[0],poly[i],poly[i+1]))+'\n')
    metadata(path,ROOT/'Meshes/lux_weapon_rifle.obj')
    print(name,len(m.v),'vertices',sum(len(p)-2 for _,p in m.faces),'triangles')


def render(i,m):
    import bpy
    from mathutils import Vector
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene=bpy.context.scene
    geo=bpy.data.meshes.new('Equipment')
    # Convert the forward axis to screen right and up to Blender Z.
    coords=[(z/50,x/50,y/50) for x,y,z,*_ in m.v]
    geo.from_pydata(coords,[],[p for _,p in m.faces])
    obj=bpy.data.objects.new('Part',geo)
    scene.collection.objects.link(obj)
    colors={BLACK:(.034,.046,.066),STEEL:(.16,.22,.29),BRASS:(.69,.41,.13),COPPER:(.72,.19,.035),
            RUBBER:(.005,.006,.009),LAMP:(1,.026,.004),LENS:(.012,.57,.8)}
    slots={}
    for face,(slot,poly) in zip(geo.polygons,m.faces):
        if slot not in slots:
            mat=bpy.data.materials.new(str(slot))
            mat.use_nodes=True
            bs=mat.node_tree.nodes.get('Principled BSDF')
            bs.inputs['Base Color'].default_value=(*colors[slot],1)
            bs.inputs['Metallic'].default_value=.65
            bs.inputs['Roughness'].default_value=.29
            if slot in (LAMP,LENS):
                bs.inputs['Emission Color'].default_value=(*colors[slot],1)
                bs.inputs['Emission Strength'].default_value=1.35
            slots[slot]=len(geo.materials)
            geo.materials.append(mat)
        face.material_index=slots[slot]
    # Rotate the custom normals just like the mesh positions.
    verts=list(m.v)
    geo.normals_split_custom_set([(verts[k][7],verts[k][5],verts[k][6]) for _,poly in m.faces for k in poly])
    center=Vector((np.min(coords,axis=0)+np.max(coords,axis=0))*.5)
    bpy.ops.object.camera_add(location=center+Vector((5,-8,3.8) if i not in (5,7) else (5,8,3.8)))
    cam=scene.camera=bpy.context.object
    cam.rotation_euler=(center-cam.location).to_track_quat('-Z','Y').to_euler()
    cam.rotation_euler.rotate_axis('Z',-.25 if i not in (1,5,6) else .18)
    cam.data.type='ORTHO'
    local=[cam.rotation_euler.to_matrix().inverted()@(Vector(p)-center) for p in coords]
    cam.data.ortho_scale=2.16*max(max(abs(p.x),abs(p.y)) for p in local)
    for pos,power,tint,size in [((1,-3,4),410,(1,.84,.69),3),((-2,2,2),570,(.52,.68,1),2),
                                  ((-3,-2,-1),140,(1,.42,.18),2),((4,2,1),200,(1,.7,.41),3)]:
        bpy.ops.object.light_add(type='AREA',location=center+Vector(pos))
        light=bpy.context.object
        light.rotation_euler=(-Vector(pos)).to_track_quat('-Z','Y').to_euler()
        light.data.energy=power
        light.data.color=tint
        light.data.size=size
    scene.world=bpy.data.worlds.new('Studio')
    scene.world.color=(.28,.32,.41)
    scene.render.engine='CYCLES'
    scene.cycles.samples=16
    scene.cycles.use_denoising=False
    scene.render.film_transparent=True
    scene.render.resolution_x=scene.render.resolution_y=192
    scene.render.resolution_percentage=100
    scene.render.image_settings.file_format='PNG'
    scene.render.image_settings.color_mode='RGBA'
    out=ROOT/'UI'/f'mod_{i}.png'
    scene.render.filepath=str(out)
    bpy.ops.render.render(write_still=True)
    metadata(out,ROOT/'UI/kit_drone.png')


if __name__=='__main__':
    for i in range(8):
        if 'bpy' in sys.modules:render(i,module(i))
        else:write('mod_'+str(i),module(i))
    if 'bpy' not in sys.modules:
        for actor in ('Max','Eva'):write('relic_'+actor,relic(actor=='Eva'))
