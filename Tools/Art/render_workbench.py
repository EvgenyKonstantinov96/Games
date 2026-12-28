"""Render nine aligned layers per gun with Blender. See docs/audit/LOFT_RU.md."""
import json
import math
from pathlib import Path
import sys
import bpy
from mathutils import Vector

sys.path.insert(0,str(Path(__file__).parent))
from build_workshop import ROOT,metadata,module,BLACK,STEEL,BRASS,COPPER,RUBBER,LAMP,LENS

# All layer origins are in grip space. Draw along X so the player can
# slide the whole end-cap stack with just a screen-space translation.
def render(data):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    name=data['weapon']
    scene=bpy.context.scene
    span=data['span']
    cell=640
    height=256
    row=height/cell
    left={'rifle':-.36,'minigun':-.288,'pistol':-.085,'shotgun':-.396}[name]
    center=(left+data['maxLength'])*.5
    size={'rifle':.51,'minigun':.60,'pistol':.37,'shotgun':.55}[name]
    # Keep one display scale across the whole atlas.
    lift={'rifle':.037,'minigun':.065,'shotgun':.021,'pistol':.036}[name]
    angle=.19
    colors={BLACK:(.023,.031,.042),STEEL:(.16,.22,.29),BRASS:(.69,.41,.13),COPPER:(.72,.19,.035),
            RUBBER:(.005,.006,.009),LAMP:(1,.026,.004),LENS:(.012,.57,.8),
            30:(.049,.064,.083),31:(.22,.265,.32)}
    materials={}
    for slot,col in colors.items():
        mat=bpy.data.materials.new(str(slot))
        mat.use_nodes=True
        bs=mat.node_tree.nodes.get('Principled BSDF')
        bs.inputs['Base Color'].default_value=(*col,1)
        bs.inputs['Metallic'].default_value=.5 if slot in (30,BLACK) else .74
        bs.inputs['Roughness'].default_value=.34 if slot in (30,BLACK) else .24
        if slot in (LAMP,LENS):
            bs.inputs['Emission Color'].default_value=(*col,1)
            bs.inputs['Emission Strength'].default_value=1.5
        materials[slot]=mat

    def layer(index,points,faces,finish):
        # Vector in the camera plane for the vertical step. Meshes in
        # adjacent tiles do not cast shadows on other parts of the gun.
        base=Vector((index%3-1,(1-index//3)*row*math.sin(angle),(1-index//3)*row*math.cos(angle)))
        verts=[base+Vector((z-center,-x,y-lift))/span for x,y,z in points]
        for point in verts:
            v=point-base
            assert abs(v.x)<.499 and abs(v.y*math.sin(angle)+v.z*math.cos(angle))<row*.5,(name,index,v)
        mesh=bpy.data.meshes.new('Layer '+str(index))
        mesh.from_pydata(verts,[],[list(reversed(p)) for p in faces])
        obj=bpy.data.objects.new(mesh.name,mesh)
        scene.collection.objects.link(obj)
        for mat in materials.values():mesh.materials.append(mat)
        for face,slot in zip(mesh.polygons,finish):
            face.material_index=list(materials).index(slot)
        if index==0:
            edge=obj.modifiers.new('Edges','BEVEL')
            edge.width=.003
            edge.segments=2
            obj.modifiers.new('Weighted normals','WEIGHTED_NORMAL')

    for suffix,slot in [('',30),('_steel',31)]:
        path=ROOT/'Meshes'/('lux_weapon_'+name+suffix+'.obj')
        points,faces=[],[]
        for line in path.read_text().splitlines():
            if line.startswith('v '):
                x,y,z=map(float,line.split()[1:])
                points.append((x*size,y*size+.065,z*size))
            if line.startswith('f '):
                faces.append([int(k.split('/')[0])-1 for k in line.split()[1:]])
        layer(0,points,faces,[slot]*len(faces))
    for i,pose in enumerate(data['pieces']):
        mod=module(i)
        points=[tuple(p+s*k*.001 for p,s,k in zip(pose['anchor'],pose['scale'],v[:3])) for v in mod.v]
        layer(i+1,points,[p for _,p in mod.faces],[m for m,_ in mod.faces])
    bpy.ops.object.camera_add(location=(0,-6*math.cos(angle),6*math.sin(angle)))
    cam=scene.camera=bpy.context.object
    cam.rotation_euler=(math.pi/2-angle,0,0)
    cam.data.type='ORTHO'
    cam.data.ortho_scale=3
    for pos,power,tint,width in [((0,-2,2.4),260,(1,.94,.87),4),((-1,1,1.3),285,(.42,.64,1),2),
                                  ((-2,-.5,-1),105,(1,.39,.11),1.5),((2,-1,.2),130,(.49,.73,1),1.7)]:
        bpy.ops.object.light_add(type='AREA',location=pos)
        lamp=bpy.context.object
        lamp.rotation_euler=(-Vector(pos)).to_track_quat('-Z','Y').to_euler()
        lamp.data.energy=power
        lamp.data.color=tint
        lamp.data.size=width
    scene.world=bpy.data.worlds.new('Studio')
    scene.world.color=(.21,.23,.27)
    scene.render.engine='CYCLES'
    scene.cycles.samples=12
    scene.cycles.use_denoising=False
    scene.render.film_transparent=True
    scene.render.resolution_x=3*cell
    scene.render.resolution_y=3*height
    scene.render.resolution_percentage=100
    scene.render.image_settings.file_format='PNG'
    scene.render.image_settings.color_mode='RGBA'
    out=ROOT/'UI'/('bench_'+name+'.png')
    scene.render.filepath=str(out)
    bpy.ops.render.render(write_still=True)
    metadata(out,ROOT/'UI/kit_drone.png')
    meta=Path(str(out)+'.meta')
    meta.write_text(meta.read_text().replace('textureCompression: 0','textureCompression: 1')
        .replace('alphaIsTransparency: 0','alphaIsTransparency: 1'))


for gun in json.loads(Path(sys.argv[-1]).read_text()):
    render(gun)
