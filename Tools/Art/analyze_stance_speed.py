"""Measure source-implied foot/pavement drift, not native Unity foot sliding.

Use export_runtime_cadence.py first. No physical pass/fail is asserted: this
diagnostic records mismatch even when geometry/loop/contact checks pass.
"""
import argparse
import hashlib
import math
import json
from pathlib import Path
import sys
import bpy
from mathutils import Matrix, Vector
sys.path.insert(0, str(Path(__file__).resolve().parent))
from gait import PROFILES, stance_share

parser = argparse.ArgumentParser()
parser.add_argument('--assets', type=Path, required=True)
parser.add_argument('--cadence', type=Path, required=True)
parser.add_argument('--out', type=Path, required=True)
args = parser.parse_args(sys.argv[sys.argv.index('--') + 1:])
runtime = json.loads(args.cadence.read_text())
samples, results = [], []
models = [('Max', 1.94, 1.), ('Eva', 1.81, 1.), ('Walker', 1.89, 1.), ('Runner', 1.86, .97),
          ('Armored', 1.98, 1.14), ('Brute', 2.10, 1.22), ('Toxic', 1.84, 1.09),
          ('Crawler', 1.72, .70), ('Boss', 2.14, 2.60)]


def frame_for(start, count, phase):
    frame = start + count * phase
    scene.frame_set(int(frame), subframe=frame % 1)


def measure(stance, phase_offset, foot_matrix, pivots, up, forward, scale):
    positions = []
    for sample in range(201):
        phase = (stance * sample / 200 - phase_offset) % 1
        matrix = foot_matrix(phase)
        positions.append((matrix.translation, [matrix @ pivot for pivot in pivots]))
    ankle_travel = -(positions[-1][0] - positions[0][0]).dot(forward) * scale
    sole_travel = [0.]
    changes, previous = 0, None
    for (_, a), (_, b) in zip(positions, positions[1:]):
        # Measure the same physical patch at both ends of a sample interval.
        patch = min(range(2), key=lambda k: (a[k] + b[k]).dot(up))
        changes += previous is not None and patch != previous
        previous = patch
        sole_travel.append(sole_travel[-1] - (b[patch] - a[patch]).dot(forward) * scale)
    return ankle_travel, sole_travel, changes


def mixed_foot(phase, weight, chain):
    # Both Playables sample the same normalized phase. Mix local transforms before
    # composing the pelvis, thigh, shin and foot. Interpolating world-space
    # foot positions would miss the arc made by the two rotating leg segments.
    def local_pose(start, frames):
        frame_for(start, frames, phase)
        transforms = []
        for bone in chain:
            local = bone.parent.matrix.inverted() @ bone.matrix if bone.parent else bone.matrix
            transforms.append(local.decompose())
        return transforms

    run = local_pose(33, 24)
    walk = local_pose(219, 34)
    world = rig.matrix_world.copy()
    for (a, r, s), (b, q, t) in zip(run, walk):
        world = world @ Matrix.LocRotScale(a.lerp(b, weight), r.slerp(q, weight), s.lerp(t, weight))
    return world


def result(settings, foot, stance, seconds, sole, source):
    direction = math.copysign(1., settings['runtime_cadence'])
    road = settings['road_speed'] * seconds
    observed = sole if direction > 0 else [point - sole[-1] for point in reversed(sole)]
    residuals = [road * i / (len(sole) - 1) - point for i, point in enumerate(observed)]
    results.append(dict(**settings, foot=foot, stance_share=stance, stance_s=seconds,
                        pose_source=source, sole_virtual_travel_mm=observed[-1] * 1000,
                        pavement_travel_mm=road * 1000, residual_sole_mm=residuals[-1] * 1000,
                        pre_ik_peak_drift_mm=max(map(abs, residuals)) * 1000))


for name, height, spawn_scale in models:
    hero = name in ('Max', 'Eva')
    bpy.ops.wm.read_factory_settings(use_empty=True)
    path = args.assets / f'{name}.fbx'
    bpy.ops.import_scene.fbx(filepath=str(path), use_anim=True, anim_offset=0)
    rig, = (o for o in bpy.context.scene.objects if o.type == 'ARMATURE')
    bones, pose, scene = rig.data.bones, rig.pose.bones, bpy.context.scene
    def rest(key): return rig.matrix_world @ bones[key].head_local
    ankles = (rest('FootL') + rest('FootR')) * .5
    rise = rest('Head') - ankles
    up = rise.normalized()
    forward = rest('ForwardMarker') - rest('Pelvis')
    forward = (forward - up * forward.dot(up)).normalized()
    scale = (height * .86 - .095) / rise.length * spawn_scale
    digest = hashlib.sha256(path.read_bytes()).hexdigest()
    settings_for_model = [row for row in runtime if row['model'] == name]
    for side in ('L', 'R'):
        foot = pose['Foot' + side]
        pivots = [foot.bone.matrix_local.inverted() @ (foot.bone.head_local + Vector(point))
                  for point in ((0, -.073, -.085), (0, .163, -.085))]
        # Retain isolated take measurements as a calibration independent of Game speed.
        takes = {}
        for motion, start, count in [('Run', 33, 24), ('Walk', 219, 34)]:
            if not hero and motion == 'Walk':
                continue
            stance = stance_share(name, side, motion == 'Walk')
            phase_offset = (0.5 if motion == 'Walk' else PROFILES[name][4]) if side == 'R' else 0.

            def pure_foot(phase):
                frame_for(start, count, phase)
                return rig.matrix_world @ foot.matrix

            ankle, sole, changes = measure(stance, phase_offset, pure_foot, pivots, up, forward, scale)
            takes[motion] = (stance, count, sole)
            samples.append(dict(model=name, motion=motion, foot=side, stance_share=stance,
                                frames=count, align_scale=scale, patch_changes=changes,
                                ankle_stance_distance_m=ankle, sole_virtual_contact_distance_m=sole[-1],
                                fbx_sha256=digest))
        chain = [*reversed(foot.parent_recursive), foot]
        for settings in settings_for_model:
            if not hero:
                stance, count, sole = takes['Run']
                seconds = count / 30 * stance / abs(settings['runtime_cadence'])
                result(settings, side, stance, seconds, sole, 'Run')
                continue
            blend = settings['walk_blend']
            stance = settings['runtime_stance_share']
            if 0 < blend < 1:
                if PROFILES[name][4] != .5:
                    raise ValueError(f'{name} has different Run and Walk foot phasing')
                _, sole, _ = measure(stance, .5 if side == 'R' else 0.,
                                     lambda phase: mixed_foot(phase, blend, chain), pivots, up, forward, scale)
                source = 'Run + Walk (local transforms)'
            else:
                source = 'Walk' if blend == 1 else 'Run'
                authored_stance, _, sole = takes[source]
                if not math.isclose(stance, authored_stance, abs_tol=.00001):
                    raise ValueError(f'{name} runtime contact interval differs from {source}: {stance} vs {authored_stance}')
            result(settings, side, stance, stance / settings['cycles_per_second'], sole, source)

metadata = dict(method='Blender FBX before runtime foot IK; geometric AlignRig normalization; 201 virtual sole samples '
                'per stance; actual managed steady-state pace and zero lateral speed. Hero cycles/s, contact interval and '
                'Run/Walk layer weights come from the runtime. Mixed poses use local translation/scale interpolation '
                'and quaternion slerp before forward kinematics. Signed NPC road_speed is pursuit relative to pavement. '
                'For managed after-IK replay use check_step_contact.py; this is not native Unity import or rendering.',
                samples=samples, results=results)
args.out.parent.mkdir(parents=True, exist_ok=True)
args.out.write_text(json.dumps(metadata, indent=2) + '\n')
print('MODEL FOOT LEVEL MODE CADENCE STANCE_MS SOLE_MM ROAD_MM RESIDUAL_MM')
for row in results:
    print(f"{row['model']} {row['foot']} {row['level']} {row['mode']} "
          f"{row['runtime_cadence']:.5f} {row['stance_s']*1000:.2f} "
          f"{row['sole_virtual_travel_mm']:.1f} {row['pavement_travel_mm']:.1f} "
          f"{row['residual_sole_mm']:.1f}", flush=True)
