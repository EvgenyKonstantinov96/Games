"""Recombine attack/hit and signed ground stride samples on each shipped infected skeleton.

Use Blender -b --python-exit-code 1 -P Tools/Art/check_infected_layers.py -- Assets/Resources/ProductionArt
"""
import sys
from pathlib import Path
import bpy

folder = Path(sys.argv[sys.argv.index("--") + 1])
for kind in ("Walker", "Runner", "Armored", "Brute", "Toxic", "Crawler", "Boss"):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(folder / (kind + ".fbx")), use_anim=True, anim_offset=0)
    rig, = (obj for obj in bpy.context.scene.objects if obj.type == "ARMATURE")
    scene, bones = bpy.context.scene, rig.pose.bones
    mask = {"Pelvis", *(bone.name for bone in bones["Pelvis"].children_recursive)}
    mask -= {"Spine", *(bone.name for bone in bones["Spine"].children_recursive)}
    points = ["FootL", "FootR", "ForefootL", "ForefootR"]
    if kind == "Crawler":
        paw = bones["ClavicleL"]
        mask.update(b.name for b in (*paw.parent_recursive, paw, *paw.children_recursive))
        points.append("HandL")
    action = rig.animation_data.action

    def snapshot(frame):
        scene.frame_set(int(frame), subframe=frame % 1)
        return {bone.name: bone.matrix_basis.copy() for bone in bones}

    comparisons = []
    for phase in range(12):
        # The anchored boss faces the runner while retreating on the moving pavement.
        frame = 33 + 2 * ((-phase) % 12 if kind == "Boss" else phase)
        run = snapshot(frame)
        planted = {key: bones[key].head.copy() for key in points}
        for start, count in ((117, 8), (127, 18)):
            event = snapshot(start + phase / 12 * count)
            comparisons.append((run, event, planted))
    rig.animation_data_clear()
    worst = largest_raw = 0.
    for gait, event, reference in comparisons:
        for bone in bones:
            bone.matrix_basis = event[bone.name]
        bpy.context.view_layer.update()
        largest_raw = max(largest_raw, max((bones[key].head-ref).length for key,ref in reference.items()))
        hand = bones["HandR"].matrix_basis.copy()
        for key in mask:
            bones[key].matrix_basis = gait[key]
        bpy.context.view_layer.update()
        worst = max(worst, max((bones[key].head-ref).length for key,ref in reference.items()))
        assert max(abs(x-y) for ra,rb in zip(hand,bones["HandR"].matrix_basis) for x,y in zip(ra,rb)) < .00001
    assert worst < .0001 and largest_raw > .01, (kind, worst, largest_raw)
    print(f"INFECTED LOWER LAYER {kind}: {len(comparisons)} attack/hit poses, {len(points)} support landmarks, "
          f"unlayered mismatch {largest_raw*1000:.1f} mm, layered {worst*1000:.3f} mm.", flush=True)
