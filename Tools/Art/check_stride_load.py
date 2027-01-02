"""Measure weight transfer and mandibular motion on real FBX reimports.

blender -b -t 2 --python-exit-code 1 -P Tools/Art/check_stride_load.py -- \
    --assets Assets/Resources/ProductionArt [--before OLD_FBX_DIR] [--report-only]
"""
import argparse
import math
from pathlib import Path
import sys
import bpy
from mathutils import Vector

sys.path.insert(0,str(Path(__file__).resolve().parent))
from gait import PROFILES, stance_share

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('--assets',type=Path,required=True)
parser.add_argument('--before',type=Path,help='Optional baseline FBXs to check bind pose compatibility')
parser.add_argument('--report-only',action='store_true',help='Measure a baseline without enforcing new limits')
args = parser.parse_args(sys.argv[sys.argv.index('--')+1:])


def require(ok, *info):
    if not args.report_only and not ok:
        raise AssertionError((name,*info))


def abruptness(points):
    # Include the 56→33 seam. This is a finite difference in authored
    # rig millimetres, not acceleration measured on a running phone.
    return 1000*max((points[i-1]+points[(i+1)%len(points)]-2*p).length for i,p in enumerate(points))


def imported(directory, name):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(directory/(name+'.fbx')),anim_offset=0)
    rig, = (o for o in bpy.context.scene.objects if o.type=='ARMATURE')
    return rig


def bind_snapshot(rig):
    return {bone.name:(bone.parent.name if bone.parent else None, bone.matrix_local.copy())
            for bone in rig.data.bones}


for name, (front,back,stance,_,offset) in PROFILES.items():
    before = bind_snapshot(imported(args.before,name)) if args.before else None
    rig = imported(args.assets,name)
    scene = bpy.context.scene
    if before is not None:
        after = bind_snapshot(rig)
        additions = set(after)-set(before)
        require(not additions-{'Jaw'} and set(before)<=set(after), 'unexpected bone changes', additions)
        peak = 0.
        for key,(parent,bind) in before.items():
            current_parent, current = after[key]
            require(current_parent==parent, 'changed parent', key)
            peak = max(peak, max(abs(current[r][c]-bind[r][c]) for r in range(4) for c in range(4)))
        require(peak<1e-6, 'changed bind matrix', peak)
        print(f'BIND {name} retained {len(before)} bones, maximum matrix delta {peak:.3g}, added {sorted(additions)}',flush=True)
    bones = rig.pose.bones
    skin, = (o for o in scene.objects if o.name.endswith('_LOD0'))
    loose = len(skin.data.vertices) - len({k for f in skin.data.polygons for k in f.vertices})
    hero = name in ('Max','Eva')
    require(loose==0, 'unreferenced LOD0 vertices', loose)
    poses = []
    for frame in range(33,57):
        scene.frame_set(frame)
        poses.append({key:bones[key].head.copy() for key in
                      ('Pelvis','Head','ShinL','ShinR','HandL','HandR')})
    pelvis,head = (abruptness([pose[key] for pose in poses]) for key in ('Pelvis','Head'))
    knee = max(abruptness([pose['Shin'+side] for pose in poses]) for side in 'LR')
    require(max(pelvis,head) < (5 if hero else 7),'body discontinuity',pelvis,head)
    require(knee < (95 if hero else 60),'knee discontinuity',knee)
    for side,shift,sign in (('L',0,-1),('R',offset,1)):
        mid = poses[round((.50*stance_share(name,side)-shift)*24)%24]
        require(mid['Pelvis'].x*sign > .008, 'load on opposite foot',side)
    print(f'STRIDE {name} loose {loose}, peak second difference (mm) pelvis {pelvis:.2f} head {head:.2f} knee {knee:.2f}',flush=True)
    if hero:
        # At maximum flexion the firing wrist must still clear the
        # shoulder. Report the interior angle between the two arm links.
        angles = []
        for start,count in ((33,24),(59,24),(219,34),(255,34)):
            curve = []
            for index in range(count):
                scene.frame_set(start+index)
                curve.append(bones['Pelvis'].head.copy())
                elbow = bones['ForearmR'].head
                angles.append(math.degrees((bones['UpperArmR'].head-elbow).angle(bones['HandR'].head-elbow)))
            require(abruptness(curve)<5, 'stride or fire seam',start,abruptness(curve))
        print(f'ELBOW {name} {len(angles)} stride samples, firing arm {min(angles):.1f}..{max(angles):.1f} deg',flush=True)
        require(min(angles)>32, 'firing wrist folds against shoulder',min(angles))
        continue
    if name == 'Crawler':
        for side,shift in (('L',0),('R',offset)):
            path = []
            for i,pose in enumerate(poses):
                u = (i/24+shift+.5)%1
                if .035<u<.55:
                    path.append(pose['Hand'+side]+Vector((0,u*(front+back)/stance,0)))
            drift = max((a-b).length for a in path for b in path)*1000
            print(f'PALM {side} {len(path)} inner support samples, spread {drift:.3f} mm',flush=True)
            require(len(path)>=11 and drift < 3, 'palm drift',side,drift)
    if args.report_only and 'Jaw' not in bones:
        continue
    require(bones['Jaw'].parent.name=='Head','incorrect jaw hierarchy')
    group = skin.vertex_groups['Jaw'].index
    moving = sum(any(g.group==group and g.weight>.75 for g in v.groups) for v in skin.data.vertices)
    require(moving>=60,'unbound jaw',moving)
    angles = []
    for frame in range(127,146):
        scene.frame_set(frame)
        angles.append(bones['Jaw'].matrix_basis.to_quaternion())
    aperture = [math.degrees(angles[0].rotation_difference(q).angle) for q in angles]
    peak = max(aperture)
    require(5<peak<16 and aperture[-1]<.3,'bite range/return',peak,aperture[-1])
    print(f'BITE {name} {moving} strongly bound vertices, peak {peak:.2f} deg, recovery {aperture[-1]:.2f} deg',flush=True)
