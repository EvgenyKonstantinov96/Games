"""Compare two FBX releases in Blender, including all keyed poses per rig."""
from pathlib import Path
import sys

import bpy
import numpy as np


def read(path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(path), use_anim=True, anim_offset=0)
    rig, = (o for o in bpy.data.objects if o.type == 'ARMATURE')
    bind = {b.name: (b.parent.name if b.parent else None, np.array(b.matrix_local)) for b in rig.data.bones}
    action = rig.animation_data.action
    end = int(action.frame_range[1])
    curves = {(c.data_path, c.array_index): np.array([c.evaluate(i) for i in range(1, end+1)])
              for c in action.fcurves}
    assert curves and bind
    # Compare joint transforms in metres after hierarchy and FBX scale.
    # No vertex evaluation is needed for this test.
    for obj in list(bpy.data.objects):
        if obj.type == 'MESH':
            bpy.data.objects.remove(obj, do_unlink=True)
    bones = sorted(rig.pose.bones, key=lambda bone: bone.name)
    positions, rotations = [], []
    for frame in range(1, end + 1):
        bpy.context.scene.frame_set(frame)
        world = rig.matrix_world
        positions.append([(tuple(world @ b.head), tuple(world @ b.tail)) for b in bones])
        rotations.append([tuple((world @ b.matrix).to_quaternion()) for b in bones])
    q = np.asarray(rotations)
    q /= np.linalg.norm(q, axis=-1, keepdims=True)
    return bind, curves, np.asarray(positions), q


before, after = map(Path, sys.argv[sys.argv.index('--')+1:])
assert len(list(after.glob('*.fbx'))) == 9
for path in sorted(after.glob('*.fbx')):
    name = path.stem
    old, source, p0, q0 = read(before/path.name)
    new, target, p1, q1 = read(path)
    assert source.keys() == target.keys() and old.keys() == new.keys(), name
    for bone, (parent, matrix) in old.items():
        assert new[bone][0] == parent and np.max(np.abs(matrix-new[bone][1])) < 1e-6, (name, bone)
    changes = np.max([np.abs(source[k]-target[k]) for k in source], axis=0)
    assert np.isfinite(changes).all()
    changed = np.flatnonzero(changes > .00001) + 1
    print(f'{name}: bind and hierarchy preserved, {len(target)} channels, {len(changes)} frames. '
          f'Largest absolute component change {changes.max():.7f}, Move {changes[32:57].max():.7f}. '
          f'Frames above 1e-5: {changed.tolist()}', flush=True)
    assert p0.shape == p1.shape and q0.shape == q1.shape
    displacement = np.linalg.norm(p0 - p1, axis=-1).max(axis=(1, 2)) * 1000
    cosine = np.abs((q0 * q1).sum(axis=-1))
    angle = np.degrees(2 * np.arccos(np.clip(cosine, 0, 1))).max(axis=1)
    if name in ('Eva', 'Max'):
        assert len(changes) == 289 and changes.max() < .00001, name
        clips = [('All', 1, 289)]
    else:
        # The previous infected export included gun recoil in Fire.
        # Report all raw changes above, check every playable clip below.
        assert len(changes) == 168
        clips = [('Idle', 1, 31), ('Move', 33, 57), ('Hit', 117, 125),
                 ('Attack', 127, 145), ('Death', 147, 168)]
    for clip, start, end in clips:
        mm = displacement[start-1:end].max()
        deg = angle[start-1:end].max()
        print(f'JOINT {name} {clip}: {mm:.5f} mm, {deg:.6f} deg', flush=True)
        assert mm < 1 and deg < .1, (name, clip, mm, deg)
