"""Blender 4.3.2 • original equipment miniatures for the HUD."""
import sys, math, uuid, re
from pathlib import Path
import bpy
from mathutils import Vector
out=Path(__file__).resolve().parents[2]/'Assets/Resources/UI'


def model(kind):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene=bpy.context.scene
    mats=[]
    for i,c in enumerate(((.042,.059,.08),(.44,.52,.57),(.89,.22,.025),(.04,.77,1),(.083,.16,.09),(.67,.034,.024),(.65,.94,1))):
        mat=bpy.data.materials.new(str(i)); mat.use_nodes=True;mats.append(mat)
        bs=mat.node_tree.nodes.get('Principled BSDF')
        bs.inputs['Base Color'].default_value=(*c,1)
        bs.inputs['Roughness'].default_value=.31
        bs.inputs['Metallic'].default_value=.6
        if i in (3,6):
            bs.inputs['Emission Color'].default_value=(*c,1)
            bs.inputs['Emission Strength'].default_value=1.6
    def piece(pos,size,m,shape=0,rot=0):
        if shape==0:bpy.ops.mesh.primitive_cube_add(size=1,location=pos)
        elif shape==1:bpy.ops.mesh.primitive_cylinder_add(radius=.5,depth=1,vertices=32,location=pos)
        elif shape==2:bpy.ops.mesh.primitive_uv_sphere_add(radius=.5,location=pos)
        else:bpy.ops.mesh.primitive_cone_add(radius1=.5,radius2=.04,depth=1,location=pos)
        o=bpy.context.object;o.scale=size;bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
        o.rotation_euler.y=rot;o.data.materials.append(mats[m])
        if shape!=2:
            mod=o.modifiers.new('Fillet','BEVEL');mod.width=min(.065,min(size)*.21);mod.segments=3
            o.modifiers.new('Normals','WEIGHTED_NORMAL')
    if kind==3:
        for i,(r,c) in enumerate(((1.55,0),(1.6,4),(1.44,2),(1.39,4),(.92,0),(.68,5))):piece((0,0,i*.108),(r,r,.125),c,1)
        for i in range(8):piece((.58*math.cos(.785*i),.58*math.sin(.785*i),.419),(.10,.10,.10),1,1)
    if kind in (4,5,6):
        w={4:.69,5:.87,6:.43}[kind]
        piece((0,0,0),(w,w,1.22),{4:2,5:0,6:3}[kind],1)
        for z in (-.58,-.34,.34,.58):piece((0,0,z),(w+.07,w+.07,.11),1,1)
        piece((0,0,.7),(.38,.38,.28),0,1)
        if kind==4:
            piece((.23,0,.93),(.18,.18,.69),1,1,-1.03)
            piece((.55,0,1.20),(.29,.29,.62),2,3,-.56)
        if kind==5:
            for i in range(7):
                piece((w*.5*math.cos(i*.9),w*.5*math.sin(i*.9),0),(.12,.12,.58),3,1)
        if kind==6:
            piece((0,0,1),(.61,.26,.12),5);piece((0,0,-.94),(.055,.055,.73),1,1)
            for i in range(5):piece((0,-.225,.21-i*.102),(.18,.04,.027),0)
    if kind in (7,10):
        piece((0,0,.1),(1,.73,.60),0);piece((0,-.38,.14),(.59,.12,.23),3)
        for d in (-1,1):
            piece((.56*d,0,.1),(.28,.91,.46),2)
            if kind==7:
                piece((.39*d,0,-.47),(.19,.25,.89),1,0,-.42*d)
                piece((.42*d,0,.56),(.16,.16,1.52),0,1,1.48)
            else:
                piece((.65*d,0,-.15),(.39,.39,.66),1,1)
                piece((.65*d,0,-.50),(.35,.35,.17),3,1)
                piece((.37*d,0,.66),(.06,.06,.65),1,1)
    if kind==8:
        for y,w,c in ((0,1.44,1),(-.13,1.31,0),(-.20,1.17,3),(-.24,1.08,0)):
            piece((0,y,.10),(w,.14,w*.9),c)
            piece((0,y,-.19),(w*.71,.14,w*.71),c,0,.785)
        for a,b in ((.66,.19),(.19,.66)):piece((0,-.36,0),(a,.09,b),6)
    if kind==9:
        piece((0,0,0),(.55,.55,1.55),4,1)
        piece((0,0,.97),(.55,.55,.69),5,3)
        for i in (-1,1):
            piece((i*.31,0,-.65),(.30,.14,.59),1,0,-i*.38)
            piece((0,0,.40*i),(.59,.59,.13),2,1)
    if kind==11:
        piece((0,0,0),(.36,2.1,.42),1,2)
        for d in (-1,1):
            piece((.43*d,0,.01),(.95,.47,.12),0,0,d*.08)
            piece((.42*d,0,-.11),(.22,.74,.22),2,2)
            piece((.24*d,.77,.15),(.12,.50,.44),1,0,d*.45)
        piece((0,-.49,.14),(.29,.69,.21),3,2)
    if kind==12:
        piece((0,0,0),(.5,.5,1.35),0,1)
        for i in range(8):
            piece((0,0,.1*i),(.64,.64,.078),1 if i%2 else 3,1)
        piece((0,0,.92),(.49,.49,.5),3,2)
        for d in (-1,1):piece((.35*d,0,.89),(.12,.12,.72),1,1,d*.35)
        piece((0,0,-.61),(.62,.62,.27),2,1)
    bpy.context.view_layer.update()
    points=[o.matrix_world@Vector(c) for o in bpy.data.objects if o.type=='MESH' for c in o.bound_box]
    lo=Vector(tuple(min(p[i] for p in points) for i in range(3)));hi=Vector(tuple(max(p[i] for p in points) for i in range(3)))
    center=(lo+hi)*.5;span=max(hi-lo)
    for direction,power,size,color in (((-2,-3,5),500,3,(1,.94,.86)),((3,-2,2),250,3,(.72,.83,1)),((0,3,3),450,2,(.82,.91,1))):
        bpy.ops.object.light_add(type='AREA',location=center+Vector(direction)*span)
        lamp=bpy.context.object;lamp.data.energy=power*span*span;lamp.data.size=size*span;lamp.data.color=color
        lamp.rotation_euler=(center-lamp.location).to_track_quat('-Z','Y').to_euler()
    scene.world=bpy.data.worlds.new('Neutral');scene.world.use_nodes=True
    scene.world.node_tree.nodes.get('Background').inputs[1].default_value=.35
    bpy.ops.object.camera_add(location=center+Vector((1.5,-3,2.3 if kind in (3,11) else 1.35))*span)
    cam=bpy.context.object;cam.rotation_euler=(center-cam.location).to_track_quat('-Z','Y').to_euler();cam.data.type='ORTHO'
    scene.camera=cam
    bpy.context.view_layer.update()
    view=[cam.matrix_world.inverted()@point for point in points]
    cam.data.ortho_scale=max(max(p[i] for p in view)-min(p[i] for p in view) for i in (0,1))*1.16
    scene.render.engine='CYCLES';scene.cycles.samples=16;scene.cycles.use_denoising=False
    scene.render.film_transparent=True;scene.render.resolution_x=scene.render.resolution_y=192;scene.render.resolution_percentage=100
    scene.render.image_settings.file_format='PNG';scene.render.image_settings.color_mode='RGBA'

    path=out/f'tool_{kind}.png'
    scene.render.filepath=str(path)
    bpy.ops.render.render(write_still=True)
    meta=Path(str(path)+'.meta')
    if not meta.exists():
        template=(out/'kit_drone.png.meta').read_text()
        meta.write_text(re.sub(r'^guid: .*','guid: '+uuid.uuid5(uuid.NAMESPACE_URL,'zsr/'+path.name).hex,template,flags=re.M))
for n in range(3,13):model(n)
