"""Blender 4.3 offline cutaway using the coordinates exported by check_interface.
blender -b -t 2 -P Tools/Art/preview_apartment.py -- path/to/layout 150
Uses studio lighting, illustrative poses and materials. No URP or Unity capture.
"""
import sys
import bpy,json,math
from mathutils import Vector
from pathlib import Path
V=Path(sys.argv[sys.argv.index('--')+1])
level=int(sys.argv[sys.argv.index('--')+2])
art=Path(__file__).resolve().parents[2]/'Assets/Resources/ProductionArt'
bpy.ops.wm.read_factory_settings(use_empty=True)
sc=bpy.context.scene
sc.render.engine='CYCLES';sc.cycles.samples=24;sc.cycles.use_denoising=False;sc.render.resolution_x=732;sc.render.resolution_y=680;sc.render.resolution_percentage=100
sc.world=bpy.data.worlds.new("Sky");sc.world.use_nodes=True;sc.world.node_tree.nodes['Background'].inputs[0].default_value=(.05,.08,.14,1)
sc.view_settings.view_transform="AgX";sc.view_settings.look="AgX - Medium High Contrast"
def mat(c):
 m=bpy.data.materials.new(str(c));m.use_nodes=True
 p=m.node_tree.nodes['Principled BSDF']
 rgb=tuple(((c>>s&255)/255)**2.2 for s in (16,8,0))+(1,)
 p.inputs['Base Color'].default_value=rgb
 if c in [0xffdb87,0x78d6ed]:
  p.inputs['Emission Color'].default_value=rgb;p.inputs['Emission Strength'].default_value=3
 return m
mats={}
for x,y,z,w,h,d,c,rot in json.load(open(V/f'apartment-{level}.json')):
 c=int(c)
 if c not in mats:mats[c]=mat(c)
 bpy.ops.mesh.primitive_cube_add(size=1,location=(x,z,y+h/2))
 ob=bpy.context.object;ob.scale=(w,d,h);ob.rotation_euler.z=-math.radians(rot);ob.data.materials.append(mats[c])
def light(x,y,z,c,p,sz):
 bpy.ops.object.light_add(type='AREA',location=(x,y,z));o=bpy.context.object;o.data.color=c;o.data.energy=p;o.data.size=sz
light(0,-2,8,(.56,.74,1),390,8)
for x in [-3.6,-1.7,1.7,3.6]:
 for z in [3.1,-1.7]:light(x,z,2.4,(1,.56,.26) if x>0 or z<0 else (.4,.9,1),42,1.7)
for x in (-2.67,2.67):light(x,4.35,2.2,(.48,.65,1),95,2.2)
bpy.ops.object.camera_add();cam=bpy.context.object;sc.camera=cam;cam.data.type='ORTHO';cam.data.ortho_scale=11.4
cam.rotation_euler.x=math.radians(35);cam.location=Vector((0,0,.60))+cam.rotation_euler.to_matrix()@Vector((0,0,17))
atlas=mat(0xffffff);node=atlas.node_tree.nodes.new('ShaderNodeTexImage');node.image=bpy.data.images.load(str(art/'CharacterAtlas.png'));atlas.node_tree.links.new(node.outputs['Color'],atlas.node_tree.nodes['Principled BSDF'].inputs['Base Color'])
for j,(x,z,name,angle) in enumerate([(-3.64,-2.58,"Eva",0),(2.09,-2.58,"Max",-90),(-1.74,2.22,"Eva",0),(1.74,2.22,"Max",0)]):
 if j>=2 and level<115:continue
 old=set(bpy.data.objects)
 bpy.ops.import_scene.fbx(filepath=str(art/(name+".fbx")),anim_offset=0)
 actors=set(bpy.data.objects)-old
 rig=next(o for o in actors if o.type=='ARMATURE')
 rig.location=(x,z,0);rig.rotation_euler.z=math.radians(angle)
 for ob in actors:
  if ob.type=='MESH':
   ob.hide_render=not '_LOD1' in ob.name
   ob.data.materials.clear();ob.data.materials.append(atlas)
 sc.frame_set(226 if j==1 else 12)
 bpy.context.view_layer.update()
 pose=[b.matrix_basis.copy() for b in rig.pose.bones]
 rig.animation_data_clear()
 for b,m in zip(rig.pose.bones,pose):b.matrix_basis=m
 bpy.context.view_layer.update()
 if j>=2:
  bone=rig.data.bones['Pack']
  for x,y,z,w,h,d,c,rot in json.load(open(V/f'insignia-{j}.json')):
   bpy.ops.mesh.primitive_cube_add(size=1,location=(0,0,0))
   ob=bpy.context.object
   ob.parent=rig
   ob.location=bone.head_local+Vector((x,z,y+h/2))
   ob.scale=(w,d,h)
   bpy.context.view_layer.objects.active=ob
   bpy.ops.object.transform_apply(location=True,rotation=False,scale=True)
   ob.vertex_groups.new(name="Pack").add(list(range(8)),1.,'REPLACE')
   ob.modifiers.new("Service gear",'ARMATURE').object=rig
   ob.data.materials.append(mat(int(c)))
sc.render.filepath=str(V/{24:'vacant.png',150:'full.png',1000:'end.png'}[level])
bpy.ops.render.render(write_still=True)
