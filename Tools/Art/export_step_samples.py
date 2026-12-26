"""Sample the lower-body frames of the two shipped FBXs in aligned Unity axes for an offline contact replay."""
import argparse
import hashlib
import json
from pathlib import Path
import sys
import bpy
from mathutils import Matrix

parser = argparse.ArgumentParser()
parser.add_argument("--assets", type=Path, required=True)
parser.add_argument("--out", type=Path, required=True)
args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
basis = Matrix(((1, 0, 0, 0), (0, 0, 1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))
models = []
for name, height in (("Max", 1.94), ("Eva", 1.81)):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    file = args.assets / (name + ".fbx")
    bpy.ops.import_scene.fbx(filepath=str(file), use_anim=True, anim_offset=0)
    rig, = (obj for obj in bpy.context.scene.objects if obj.type == "ARMATURE")
    scene = bpy.context.scene
    bones = rig.data.bones

    def rest(key):
        return rig.matrix_world @ bones[key].head_local

    ankles = (rest("FootL") + rest("FootR")) * .5
    rise = rest("Head") - ankles
    up = rise.normalized()
    forward = rest("ForwardMarker") - rest("Pelvis")
    forward = (forward - up * forward.dot(up)).normalized()
    right = forward.cross(up)
    scale = (height * .86 - .095) / rise.length
    align = Matrix((right, up, forward)).to_4x4()
    for i, axis in enumerate((right, up, forward)):
        align[i][3] = -axis.dot(ankles)
    align = Matrix.Scale(scale, 4) @ align
    align[1][3] += .095
    selected = ("Pelvis", "ThighL", "ShinL", "FootL", "ThighR", "ShinR", "FootR")

    def snapshot(resting):
        result, global_pose = [], {}
        for bone in selected:
            source = bones[bone].matrix_local if resting else rig.pose.bones[bone].matrix
            mat = align @ rig.matrix_world @ source @ basis
            # The actor's uniform import scale is already applied to the positions.
            loc, quat, _ = mat.decompose()
            global_pose[bone] = Matrix.Translation(loc) @ quat.to_matrix().to_4x4()
            parent = bones[bone].parent
            local = global_pose[parent.name].inverted() @ global_pose[bone] if parent and parent.name in global_pose else global_pose[bone]
            pos, rot, _ = local.decompose()
            result.append([*pos, rot.x, rot.y, rot.z, rot.w])
        return result

    data = {"name": name, "sha256": hashlib.sha256(file.read_bytes()).hexdigest(), "bind": snapshot(True)}
    for mode, start, count in (("run", 33, 24), ("walk", 219, 34)):
        frames = []
        for tick in range(count * 4 + 1):
            frame = start + tick / 4
            scene.frame_set(int(frame), subframe=frame % 1)
            frames.append(snapshot(False))
        data[mode] = frames
    models.append(data)
args.out.parent.mkdir(parents=True, exist_ok=True)
args.out.write_text(json.dumps(models, separators=(",", ":")))
print("STEP POSES: quarter-frame samples, seven bones per survivor; Blender FBX coordinates aligned to the game.")
