"""Blender FBX round-trip. Check toe-off, loop closure and actual ponytail deformation."""
import argparse
import math
import sys
from pathlib import Path

import bpy
from mathutils import Quaternion

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('--assets', type=Path, required=True)
parser.add_argument('--report-only', action='store_true', help='Measure the old exports without new thresholds')
args = parser.parse_args(sys.argv[sys.argv.index('--')+1:])


def require(ok, *data):
    if not ok and not args.report_only:
        raise AssertionError(data)


def hair_response(scene, rig):
    # Disable the take before testing manual joint input, as in LateUpdate.
    rig.animation_data_clear()
    scene.frame_set(1)
    meshes = sorted((o for o in scene.objects if o.type == 'MESH'), key=lambda o: o.name)
    assert len(meshes) == 3
    graph = bpy.context.evaluated_depsgraph_get()

    def positions(mesh):
        return [v.co.copy() for v in mesh.evaluated_get(graph).data.vertices]

    for joint in ('HairTie', 'HairTail'):
        bone = rig.pose.bones[joint]
        saved = bone.matrix_basis.copy()
        rest = [positions(mesh) for mesh in meshes]
        bone.rotation_mode = 'QUATERNION'
        bone.rotation_quaternion @= Quaternion((1,0,0), math.radians(7))
        bpy.context.view_layer.update()
        for mesh, initial in zip(meshes, rest):
            group = mesh.vertex_groups.get(joint)
            count = sum(1 for v in mesh.data.vertices for g in v.groups
                        if group and g.group == group.index and g.weight > .01)
            travel = [(a-b).length*1000 for a,b in zip(initial,positions(mesh))]
            head = mesh.vertex_groups['Head'].index
            skull = max(travel[v.index] for v in mesh.data.vertices
                        if any(g.group == head and g.weight > .9999 for g in v.groups))
            print(f'HAIR {mesh.name} {joint}: {count} weighted vertices, peak {max(travel):.2f} mm, rigid head {skull:.3f} mm')
            require(count >= 5 and 6 < max(travel) < 44 and skull < .05, mesh.name, joint)
        bone.matrix_basis = saved
        bpy.context.view_layer.update()


for name in ('Max','Eva'):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(args.assets/(name+'.fbx')), anim_offset=0)
    scene = bpy.context.scene
    rig, = (o for o in scene.objects if o.type == 'ARMATURE')
    bones = rig.pose.bones
    for start, duration in ((33,24),(59,24),(219,34),(255,34)):
        scene.frame_set(start)
        upper = {key:bones[key].matrix.copy() for key in ('Chest','Head','HandR','HandL','WeaponGrip')}
        tracks = {side:[] for side in 'LR'}
        for i in range(duration):
            scene.frame_set(start+i)
            for side,track in tracks.items():
                track.append(bones['Shin'+side].head.copy())
        scene.frame_set(start+duration)
        angle = max(math.degrees(matrix.to_quaternion().rotation_difference(
            bones[key].matrix.to_quaternion()).angle) for key,matrix in upper.items())
        gap = max((matrix.translation-bones[key].head).length*1000 for key,matrix in upper.items())
        knee = max((track[i-1]+track[(i+1)%duration]-2*p).length*1000
                   for track in tracks.values() for i,p in enumerate(track))
        print(f'CYCLE {name} {start}-{start+duration}: upper closure {angle:.3f} deg / {gap:.3f} mm, knee second difference {knee:.2f} mm')
        require(gap < .6 and angle < .3, name, start, 'upper loop seam', gap, angle)
        if duration == 24:
            require(knee < 50, name, start, 'knee acceleration', knee)
    if name == 'Eva':
        hair_response(scene,rig)
