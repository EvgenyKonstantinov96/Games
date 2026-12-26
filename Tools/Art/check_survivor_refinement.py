"""Compare shipped hero FBXs before/after a tailoring or run-cycle refinement.

This checks exported data in Blender, not Unity import/rendering. Preserve the
old Max/Eva FBX files in a separate folder before running the art builder.
"""
import argparse
import hashlib
from pathlib import Path
import sys

import bpy

parser=argparse.ArgumentParser(description=__doc__)
parser.add_argument('--before',type=Path,required=True)
parser.add_argument('--assets',type=Path,required=True)
args=parser.parse_args(sys.argv[sys.argv.index('--')+1:])


def imported(path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(path),use_anim=True,anim_offset=0)
    rig,=(o for o in bpy.context.scene.objects if o.type=='ARMATURE')
    rest={b.name:(b.parent.name if b.parent else None,b.matrix_local.copy()) for b in rig.data.bones}
    poses={}
    for frame in (1,219,223,236,245,253,255,262,272,280,289):
        bpy.context.scene.frame_set(frame)
        poses[frame]={b.name:b.matrix.copy() for b in rig.pose.bones}
    skins=sorted((o for o in bpy.context.scene.objects if o.type=='MESH'),key=lambda o:o.name)
    assert len(skins)==3,path
    counts=[]
    for skin in skins:
        skin.data.calc_loop_triangles()
        counts.append((len(skin.data.vertices),len(skin.data.loop_triangles)))
    return rest,poses,counts


for name in ('Max','Eva'):
    before=args.before/(name+'.fbx');after=args.assets/(name+'.fbx')
    old,old_pose,old_counts=imported(before)
    new,new_pose,new_counts=imported(after)
    assert old.keys()==new.keys(),(name,'changed skeleton names')
    maximum=0.
    for key,(parent,matrix) in old.items():
        assert new[key][0]==parent,(name,key,'changed hierarchy')
        difference=max(abs(matrix[row][col]-new[key][1][row][col]) for row in range(4) for col in range(4))
        maximum=max(maximum,difference)
        assert difference<1e-6,(name,key,'rest transform changed',difference)
    pose_error=0.
    for frame,bones in old_pose.items():
        for key,matrix in bones.items():
            difference=max(abs(matrix[row][col]-new_pose[frame][key][row][col])
                           for row in range(4) for col in range(4))
            pose_error=max(pose_error,difference)
            assert difference<1e-5,(name,frame,key,'idle/walk pose changed',difference)
    assert new_counts[0][0]<16000 and new_counts[0][1]<30000,(name,new_counts)
    print(f'{name}: all {len(old)} rest bones/hierarchy preserved; max rest matrix error {maximum:.9g}; '
          f'{len(old_pose)} idle/walk/walk-fire frames unchanged, max matrix error {pose_error:.9g}; '
          f'LOD vertex/triangle counts {old_counts} -> {new_counts}; '
          f'FBX SHA256 {hashlib.sha256(after.read_bytes()).hexdigest()}',flush=True)

print('PASS exported survivor rest skeletons, idle/walk preservation and unchanged mobile budgets. '
      'Run-shape/contact and actual Unity playback require separate checks.',flush=True)
