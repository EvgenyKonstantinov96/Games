"""Blender 4.3 offline cutaway using the coordinates exported by check_interface.
blender -b -t 2 -P Tools/Art/preview_apartment.py -- path/to/layout 150
Uses studio lighting, illustrative poses and materials. No URP or Unity capture.
"""
import sys
import bpy,json,math
from mathutils import Vector, Matrix
from pathlib import Path
V=Path(sys.argv[sys.argv.index('--')+1])
level=int(sys.argv[sys.argv.index('--')+2])
art=Path(__file__).resolve().parents[2]/'Assets/Resources/ProductionArt'
bpy.ops.wm.read_factory_settings(use_empty=True)
sc=bpy.context.scene
plan=json.loads((V/f'overview-{level}.json').read_text())
width,height=plan['Width'],plan['Height']
pitch=math.radians(plan['Pitch'])
sc.render.engine='CYCLES'
sc.cycles.samples=12
sc.cycles.max_bounces=1
sc.cycles.use_denoising=False
sc.render.resolution_x=3*plan['ViewWidth']
sc.render.resolution_y=3*plan['ViewHeight']
sc.render.resolution_percentage=100
sc.world=bpy.data.worlds.new("Sky")
sc.world.use_nodes=True
sc.world.node_tree.nodes['Background'].inputs[0].default_value=(.12,.15,.22,1)
sc.view_settings.view_transform="Standard"
def mat(c):
 m=bpy.data.materials.new(str(c));m.use_nodes=True
 p=m.node_tree.nodes['Principled BSDF']
 rgb=tuple(((c>>s&255)/255)**2.2 for s in (16,8,0))+(1,)
 p.inputs['Base Color'].default_value=rgb
 if c in [0xffdb87,0x78d6ed]:
  p.inputs['Emission Color'].default_value=rgb;p.inputs['Emission Strength'].default_value=1
 return m
mats={}
for x,y,z,w,h,d,c,rot in plan['parts']:
 c=int(c)
 if c not in mats:mats[c]=mat(c)
 bpy.ops.mesh.primitive_cube_add(size=1,location=(x,z,y+h/2))
 ob=bpy.context.object;ob.scale=(w,d,h);ob.rotation_euler.z=-math.radians(rot);ob.data.materials.append(mats[c])
def light(x,y,z,c,p,sz):
 bpy.ops.object.light_add(type='AREA',location=(x,y,z));o=bpy.context.object;o.data.color=c;o.data.energy=p;o.data.size=sz
light(0,-2,8,(.68,.78,1),375,7)
light(-1,-5,4,(.83,.91,1),140,4)
light(1,2.4,4,(1,.68,.43),225,3)
bpy.ops.object.camera_add()
cam=bpy.context.object
sc.camera=cam
cam.data.type='ORTHO'
cam.data.ortho_scale=height
cam.rotation_euler.x=math.pi/2-pitch
cam.location=cam.rotation_euler.to_matrix()@Vector((0,0,17))

# One UV-registered set with the same clear walkways, thresholds and footprints.
# Compute lighting on the floor mesh; leave the production texture untouched.
material=bpy.data.materials.new('Apartment')
material.use_nodes=True
nodes=material.node_tree.nodes
link=material.node_tree.links.new
tex=nodes.new('ShaderNodeTexImage')
tex.image=bpy.data.images.load(str(art/'Floor17.png'))
tex.extension='EXTEND'
shade=nodes.new('ShaderNodeVertexColor')
shade.layer_name='Light'
mul=nodes.new('ShaderNodeMixRGB')
mul.blend_type='MULTIPLY'
mul.inputs[0].default_value=1
link(tex.outputs[0],mul.inputs[1])
link(shade.outputs[0],mul.inputs[2])
em=nodes.new('ShaderNodeEmission')
link(mul.outputs[0],em.inputs[0])
link(em.outputs[0],nodes['Material Output'].inputs[0])
vertices=[]
faces=[]
uv=[]
tints=[]
nx,ny=132,196
for row in range(ny+1):
 v=row/ny
 y=(v-.5)*height/math.sin(pitch)
 for col in range(nx+1):
  u=col/nx
  x=(u-.5)*width
  uv.append((u,v))
  vertices.append((x,y,-.002))
  def ramp(a,b,x):
   u=max(0,min(1,(x-a)/(b-a)))
   return u*u*(3-2*u)
  shadow=0
  for person in plan['occupants']:
   dx=x-person['X']
   dy=y-person['Z']
   core=max(0,1-(dx*2.4)**2-(dy*4)**2)
   fall=max(0,1-((dx+.08)*1.63)**2-((dy+.27)*1.3)**2)
   shadow=max(shadow,.56*core+.42*fall**2)
  top=ramp(plan['Partition']-.022,plan['Partition']+.035,v)*(1-ramp(.92,.944,v))
  bay=ramp(.048,.080,u)*(1-ramp(.746,.79,u))
  right=ramp(plan['Divider']-.008,plan['Divider']+.008,u)
  locked=top*bay*((1-right)*int(level<25)+right*int(level<115))
  tints.append(tuple((1-shadow)*(1-locked+locked*c) for c in (.062,.098,.165))+(1,))
  if row and col:
   i=len(vertices)-1
   faces.append((i-nx-2,i-nx-1,i,i-1))
mesh=bpy.data.meshes.new("Floor")
mesh.from_pydata(vertices,[],faces)
mesh.uv_layers.new()
mesh.color_attributes.new(name="Light",type="FLOAT_COLOR",domain="CORNER")
for loop in mesh.loops:
 mesh.uv_layers.active.data[loop.index].uv=uv[loop.vertex_index]
 mesh.color_attributes["Light"].data[loop.index].color=tints[loop.vertex_index]
floor=bpy.data.objects.new("Floor",mesh)
sc.collection.objects.link(floor)
mesh.materials.append(material)
floor.visible_diffuse=floor.visible_glossy=False
atlas=mat(0xffffff)
node=atlas.node_tree.nodes.new('ShaderNodeTexImage')
node.image=bpy.data.images.load(str(art/'CharacterAtlas.png'))
atlas.node_tree.links.new(node.outputs['Color'],atlas.node_tree.nodes['Principled BSDF'].inputs['Base Color'])
# Match the game shader's inexpensive sky fill and warm/cool shoulder light.
def shade_actor(material,role):
 tree=material.node_tree
 new=tree.nodes.new
 connect=tree.links.new
 color=tree.nodes['Principled BSDF'].inputs['Base Color'].links[0].from_socket
 normal=new('ShaderNodeNewGeometry').outputs['Normal']
 def dot(direction):
  light=new('ShaderNodeVectorMath')
  light.operation='DOT_PRODUCT'
  connect(normal,light.inputs[0])
  light.inputs[1].default_value=direction
  return light.outputs['Value']
 def ramp(value,dark,bright):
  curve=new('ShaderNodeValToRGB')
  curve.color_ramp.elements[0].color=(*dark,1)
  curve.color_ramp.elements[1].color=(*bright,1)
  connect(value,curve.inputs[0])
  return curve.outputs[0]
 key=ramp(dot((-.32,-.48,.81)),(.82,.74,.66),(1.72,1.52,1.23))
 rim=ramp(dot((.57,.79,.24)),(0,0,0),(.15,.084,.032) if role!=2 else (.032,.12,.17))
 def rgb(mode,a,b):
  mix=new('ShaderNodeMixRGB')
  mix.blend_type=mode
  mix.inputs[0].default_value=1
  connect(a,mix.inputs[1])
  connect(b,mix.inputs[2])
  return mix.outputs[0]
 output=new('ShaderNodeEmission')
 connect(rgb('ADD',rgb('MULTIPLY',color,key),rim),output.inputs[0])
 connect(output.outputs[0],tree.nodes['Material Output'].inputs[0])
for member in plan['occupants']:
 j=member['room']
 name=['Eva','Max','Eva','Max'][j]
 x,z,angle=member['X'],member['Z'],-member['Yaw']
 old=set(bpy.data.objects)
 bpy.ops.import_scene.fbx(filepath=str(art/(name+".fbx")),anim_offset=0)
 actors=set(bpy.data.objects)-old
 rig=next(o for o in actors if o.type=='ARMATURE')
 rig.location=(x,z,0);rig.rotation_euler.z=math.radians(angle)
 for ob in actors:
  if ob.type=='MESH':
   ob.hide_render=not '_LOD1' in ob.name
   ob.data.materials.clear();ob.data.materials.append(atlas)
 t=1.15
 sc.frame_set(round(30*(.5-.47*math.cos(2.4*t+j))))
 bpy.context.view_layer.update()
 pose=[b.matrix_basis.copy() for b in rig.pose.bones]
 sc.frame_set(round(218+member['Stride']%1*34))
 pose=[a.lerp(b.matrix_basis,member['Walk']) for a,b in zip(pose,rig.pose.bones)]
 rig.animation_data_clear()
 for b,m in zip(rig.pose.bones,pose):b.matrix_basis=m
 bpy.context.view_layer.update()
 def turn(bone,q):
  m=bone.matrix.copy()
  target=q@m
  target.translation=m.translation
  bone.matrix=target
  bpy.context.view_layer.update()
 work=member['Work']
 beat=math.sin(t*(2.5+.63*j)+j)
 turn(rig.pose.bones['Spine'],Matrix.Rotation(-math.radians(work*(11+2.2*beat)),4,'X'))
 # Reach to the workstation with fixed segment lengths in rig coordinates.
 for sign,side in ((-1,'L'),(1,'R')):
  arm,elbow,hand=[rig.pose.bones[n+side] for n in ('UpperArm','Forearm','Hand')]
  a,b,c=arm.head.copy(),elbow.head.copy(),hand.head.copy()
  rest=Vector((.26*sign,.11+sign*.16*math.sin(member['Stride']*math.tau)*member['Walk'],.88))
  station=Vector((.19*sign,.52,.91))
  if side=='R':
   station.x+=.11*beat
   if j==0:station=Vector((.16+.15*beat,.55+.06*beat,.90))
   if j==2:station.z+=.05*(1+beat)
   if j==3:station.z+=.19*(1+beat)
  direction=rest.lerp(station,work)-a
  u=direction.normalized()
  l1,l2=(a-b).length,(c-b).length
  reach=min(direction.length,l1+l2-.02*min(l1,l2))
  d=(l1*l1-l2*l2+reach*reach)/(2*reach)
  pole=Vector((.34*sign,-.23,-.33))
  joint=a+d*u+(pole-u*u.dot(pole)).normalized()*math.sqrt(max(0,l1*l1-d*d))
  turn(arm,(b-a).rotation_difference(joint-a).to_matrix().to_4x4())
  turn(elbow,(hand.head-elbow.head).rotation_difference(a+u*reach-elbow.head).to_matrix().to_4x4())
 if j<2:
  costume=atlas.copy()
  shade_actor(costume,j)
  for ob in actors:
   if ob.type=='MESH' and not ob.hide_render:ob.data.materials[0]=costume
 if j>=2:
  costume=atlas.copy()
  tree=costume.node_tree
  tint=tree.nodes.new('ShaderNodeVertexColor')
  tint.layer_name="Coat"
  mix=tree.nodes.new('ShaderNodeMixRGB')
  mix.inputs[2].default_value=(.048,.31,.28,1) if j==2 else (.43,.18,.029,1)
  tree.links.new(tint.outputs[0],mix.inputs[0])
  tree.links.new(tree.nodes[node.name].outputs[0],mix.inputs[1])
  tree.links.new(mix.outputs[0],tree.nodes['Principled BSDF'].inputs['Base Color'])
  shade_actor(costume,j)
  for ob in actors:
   if ob.type=='MESH' and not ob.hide_render:
    mesh=ob.data
    color=mesh.color_attributes.new(name='Coat',type='FLOAT_COLOR',domain='CORNER')
    for loop in mesh.loops:
     u,v=mesh.uv_layers.active.data[loop.index].uv
     h=(ob.matrix_world@mesh.vertices[loop.vertex_index].co).z
     coat=min(1.,max(0.,(h-.88)/.20)) if .25<v<.625 and u<.75 else 0.
     color.data[loop.index].color=(.87*coat*coat*(3-2*coat),)*3+(1.,)
    ob.data.materials[0]=costume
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
sc.render.filepath=str(V/{24:'vacant.png',25:'medic.png',114:'locked.png',115:'arrival.png',150:'full.png',1000:'end.png'}[level])
bpy.ops.render.render(write_still=True)
