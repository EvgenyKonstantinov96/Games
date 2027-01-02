"""Blender asset comparison. Pass old mesh directory and output PNG after --."""
import bpy
import sys
from pathlib import Path
from mathutils import Vector

old, output = map(Path, sys.argv[sys.argv.index('--')+1:])
resources = Path(__file__).resolve().parents[2]/'Assets/Resources'
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.render.engine='CYCLES'
scene.cycles.samples=18
scene.cycles.use_denoising=False
scene.render.resolution_x,scene.render.resolution_y=1000,620
scene.world=bpy.data.worlds.new('Studio')
scene.world.color=(.038,.052,.085)
mat=bpy.data.materials.new('Kit')
mat.use_nodes=True
nodes=mat.node_tree.nodes
tex=nodes.new('ShaderNodeTexImage')
tex.image=bpy.data.images.load(str(resources/'ProductionArt/CombatAtlas.png'))
mat.node_tree.links.new(tex.outputs['Color'],nodes.get('Principled BSDF').inputs['Base Color'])

def part(base,name,x,z,size):
    bpy.ops.wm.obj_import(filepath=str(base/('combat_'+name+'.obj')),forward_axis='NEGATIVE_Z',up_axis='Y')
    obj=bpy.context.object
    obj.data.materials.clear()
    obj.data.materials.append(mat)
    obj.location=(x,0,z)
    obj.scale=(size,)*3
    return obj

for base,z in ((old,.54),(resources/'Meshes',-.54)):
    part(base,'drone',-1.08,z,1.08)
    for x in (-1,1):
        for y in (-1,1):
            blade=part(base,'rotor',-1.08+x*.45*1.08,z+.108*1.08,1.08)
            blade.location.y=y*.38*1.08
            blade.rotation_euler.z=x*y*.48
    part(base,'grenade',.17,z-.05,3.8).rotation_euler.z=.26
    part(base,'medkit',1.25,z-.065,3.0).rotation_euler.z=-.42
for pos,warm,power in [((-3,-4,5),(1,.84,.69),650),((3,-3,2),(.6,.78,1),380),((1,3,4),(.77,.85,1),850)]:
    bpy.ops.object.light_add(type='AREA',location=pos)
    lamp=bpy.context.object
    lamp.data.energy=power
    lamp.data.color=warm
    lamp.data.size=3
    lamp.rotation_euler=(-Vector(pos)).to_track_quat('-Z','Y').to_euler()
bpy.ops.object.camera_add(location=(0,-8,3.3))
scene.camera=bpy.context.object
scene.camera.rotation_euler=(-scene.camera.location).to_track_quat('-Z','Y').to_euler()
scene.camera.data.type='ORTHO'
scene.camera.data.ortho_scale=3.88
scene.render.filepath=str(output.resolve())
bpy.ops.render.render(write_still=True)
