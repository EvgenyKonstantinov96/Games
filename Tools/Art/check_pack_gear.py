"""Verify the shipped harness in Blender 4.3, including skin deformation.

blender -b -t 2 --python-exit-code 1 -P Tools/Art/check_pack_gear.py
Optional --assets DIR, --before-fbx DIR (measure the old gap), --out FILE.jpg.
"""
import argparse
from math import radians
from pathlib import Path
import sys

import bpy
from mathutils import Vector, Matrix, Euler
from mathutils.bvhtree import BVHTree

sys.path.insert(0, str(Path(__file__).resolve().parent))
from character_atlas import uv

ROOT = Path(__file__).resolve().parents[2] / 'Assets/Resources'
FBX = ROOT/'ProductionArt'


def load(name, directory=None):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=str((directory or FBX)/(name+'.fbx')), use_anim=True, anim_offset=0)
    imported = set(bpy.data.objects) - before
    rig, = (o for o in imported if o.type=='ARMATURE')
    skin, = (o for o in imported if o.type=='MESH' and '_LOD0' in o.name)
    for obj in imported:
        if obj.type=='MESH':
            obj.hide_render = obj!=skin
    return rig, skin


def tile_ids(skin,tile):
    a,b=uv(tile,0,0)
    c,d=uv(tile,1,1)
    layer=skin.data.uv_layers.active.data
    return {p.index for p in skin.data.polygons
            if a-.0001<=layer[p.loop_start].uv.x<=c+.0001 and b-.0001<=layer[p.loop_start].uv.y<=d+.0001}


def validate(name, rig, skin, baseline=False):
    # Reconstruct the garment and both padded interfaces in the Chest
    # frame, so neither the camera nor a root translation can mask slip.
    mesh = skin.data
    bones = rig.data.bones
    group = skin.vertex_groups['Pack'].index
    fabric = {v.index for v in mesh.vertices if any(g.group==group and g.weight>.999 for g in v.groups)}
    sewn = [p.vertices[:] for p in mesh.polygons if fabric.issuperset(p.vertices)]
    mixed = [p.vertices[:] for p in mesh.polygons if fabric.intersection(p.vertices)
             and not fabric.issuperset(p.vertices)]
    # Include the inner faces of each pad that follow the shirt 100%.
    bridge = set(i for face in mixed for i in face)
    pads = [p.vertices[:] for p in mesh.polygons if bridge.issuperset(p.vertices)]
    shirt = [mesh.polygons[i].vertices[:] for i in tile_ids(skin,40 if name=='Max' else 41)]
    root = bones['Pack'].head_local
    selected = [f for f in shirt if all(abs(mesh.vertices[i].co.x)<.21 and
                abs(mesh.vertices[i].co.z-root.z)<.25 for i in f)]
    if not baseline:
        assert len(bridge)==56 and len(pads)>=52, (name,len(bridge),len(pads))
        assert tile_ids(skin,49) and tile_ids(skin,51),name
        for model in (o for o in bpy.context.scene.objects if o.type=='MESH'):
            mesh_data=model.data
            colors=mesh_data.color_attributes.active_color
            assert colors and colors.name=='Contact' and len(colors.data)==len(mesh_data.loops), (model.name,colors)
            alpha=[v.color[3] for v in colors.data]
            assert min(alpha)<.55 and max(alpha)>.97 and min(alpha)>.28,model.name
            print(f'CONTACT MAP {model.name}: {len(alpha)} corners, alpha {min(alpha):.3f}..{max(alpha):.3f}')
    # Select both sides and three heights across the lumbar support area.
    probes = [Vector((x*.001,0,z*.001)) for x in (-76,-52,-31,31,52,76) for z in (-108,-83,-60)]
    worst=slip=0.
    frames=range(1,290)
    graph=bpy.context.evaluated_depsgraph_get()
    chest=rig.pose.bones['Chest']
    def prepare(faces):
        ids=sorted({i for face in faces for i in face})
        lookup={k:i for i,k in enumerate(ids)}
        return ids, [tuple(lookup[k] for k in f) for f in faces]
    contact_ids,contact_faces=prepare(sewn+pads)
    body_ids,body_faces=prepare(selected)
    plate_ids,plate_faces=prepare(pads)
    rigid_ids,rigid_faces=prepare(sewn)
    rear = Vector((0,-1,0))
    rest = {i:mesh.vertices[i].co-root for i in fabric}
    errors=0
    for frame in frames:
        bpy.context.scene.frame_set(frame)
        sample=skin.evaluated_get(graph)
        to_bind = (Matrix.Translation(-root) @ bones['Chest'].matrix_local @
                   chest.matrix.inverted() @ rig.matrix_world.inverted() @ sample.matrix_world)
        vertices=sample.data.vertices
        coords={i:to_bind @ vertices[i].co for i in (*contact_ids,*body_ids)}
        slip=max(slip,max((coords[i]-target).length for i,target in rest.items()))
        def tree(ids,faces):
            return BVHTree.FromPolygons([coords[i] for i in ids],faces)
        contact=tree(contact_ids,contact_faces)
        body=tree(body_ids,body_faces)
        for probe in probes:
            inner=contact.ray_cast(probe-rear*.22,rear)[0]
            outer=body.ray_cast(probe+rear*.22,-rear)[0]
            assert inner and outer,(name,frame,probe)
            gap=outer.y-inner.y
            worst=max(worst,gap)
            errors+=int(gap>.001)
        if not baseline:
            # Both halves must stay stitched to the jacket AND embedded
            # in the pack. Check intersections on each side, every frame.
            cushion=tree(plate_ids,plate_faces)
            for other in (body,tree(rigid_ids,rigid_faces)):
                sides={coords[plate_ids[plate_faces[i][0]]].x>0 for i,_ in cushion.overlap(other)}
                assert len(sides)==2,(name,frame,sides,'detached support')
    print(f'FIT {"before" if baseline else "after"} {name}: {len(frames)} frames, {len(frames)*len(probes)} lumbar probes, '
          f'peak gap {worst*1000:.3f} mm, {errors} over 1 mm, {len(rest)} rigid vertices, '
          f'peak shift vs Chest {slip*1000:.4f} mm.',flush=True)
    if not baseline:
        assert worst<.001 and slip<.00005,(name,worst,slip)


def validate_waist(rig, skin):
    """Sample the rear belt seam on the actual skinned garment."""
    frames = (1,10,33,36,39,42,45,48,51,54,59,66,73,81,85,101,117,121,147,
              156,166,171,178,189,198,206,212,219,228,236,244,253,255,263,272,280,289)
    flesh = tile_ids(skin,25)
    assert flesh, 'Missing skin tile'
    faces = [p.vertices[:] for p in skin.data.polygons]
    rays = [Vector((x*.001,-.18,z*.001)) for x in range(-130,131,5) for z in range(8,56,4)]
    pelvis = rig.data.bones['Pelvis']
    graph = bpy.context.evaluated_depsgraph_get()
    for frame in frames:
        bpy.context.scene.frame_set(frame)
        sample = skin.evaluated_get(graph)
        tree = BVHTree.FromPolygons([sample.matrix_world @ v.co for v in sample.data.vertices],faces)
        anchor = (rig.matrix_world @ rig.pose.bones['Pelvis'].matrix
                  @ pelvis.matrix_local.inverted() @ Matrix.Translation(pelvis.head_local))
        ray = anchor.to_3x3() @ Vector((0,1,0))
        assert not any(tree.ray_cast(anchor @ p,ray)[2] in flesh for p in rays), frame
    print(f'YOKE Eva: {len(rays)*len(frames)} rays, no exposed skin in rear belt seam.')


def validate_ponytail(rig, skin):
    """Check actual animated mesh against both the sewn and rigid parts of Eva's pack."""
    groups = {skin.vertex_groups[key].index for key in ('HairTie','HairTail')}
    pack = skin.vertex_groups['Pack'].index
    moving = {v.index for v in skin.data.vertices
              if any(g.group in groups and g.weight > .01 for g in v.groups)}
    sewn = {v.index for v in skin.data.vertices
            if any(g.group == pack and g.weight > .9 for g in v.groups)}
    hair_faces = [p.vertices[:] for p in skin.data.polygons if moving.intersection(p.vertices)]
    sewn_faces = [p.vertices[:] for p in skin.data.polygons if sewn.issuperset(p.vertices)]
    assert hair_faces and sewn_faces
    kept = sorted({i for face in hair_faces for i in face})
    remap = {i:j for j,i in enumerate(kept)}
    faces = [tuple(remap[i] for i in f) for f in hair_faces]
    scene = bpy.context.scene
    graph = bpy.context.evaluated_depsgraph_get()
    tests = 0
    for frame in (1,33,39,45,51,59,101,121,156,171,206,244,272):
        scene.frame_set(frame)
        points = [v.co.copy() for v in skin.evaluated_get(graph).data.vertices]
        sewn_tree = BVHTree.FromPolygons(points,sewn_faces)
        for pitch,bank in ((-7,-9),(-7,9),(7,-9),(7,9)):
            for name,share in (('HairTie',.42),('HairTail',1.)):
                bone = rig.pose.bones[name]
                # Apply offsets to the keyed local orientation. Reset the frame
                # between cases so no previous rotation can accumulate.
                bone.rotation_mode = 'QUATERNION'
                bone.rotation_quaternion @= Euler((radians(pitch*share),0,radians(bank*share)),'ZXY').to_quaternion()
            bpy.context.view_layer.update()
            mesh = skin.evaluated_get(graph).data
            hair = BVHTree.FromPolygons([mesh.vertices[i].co.copy() for i in kept],faces)
            assert not hair.overlap(sewn_tree), (frame,pitch,bank,'ponytail intersects pack')
            tests += 1
            scene.frame_set(frame)
    print(f'PONYTAIL Eva: {tests} spring limit poses clear of fabric and rigid pack parts.')


def rescue_kit(name, rig, atlas):
    # OBJ is in Unity socket coordinates (x,y,z). In armature space
    # Blender's +Y is the forward marker and +Z is the vertical.
    src=ROOT/'Meshes'/('relic_'+name+'.obj')
    vertices,coords,indices=[],[],[]
    bone=rig.data.bones['Pack']
    for line in src.read_text().splitlines():
        if line.startswith('v '):
            x,y,z=map(float,line.split()[1:])
            vertices.append(bone.head_local+Vector((x,z,y)))
        elif line.startswith('vt '):
            coords.append(tuple(map(float,line.split()[1:])))
        elif line.startswith('f '):
            indices.append([int(k.split('/')[0])-1 for k in reversed(line.split()[1:])])
    geo=bpy.data.meshes.new('Rescue kit')
    geo.from_pydata(vertices,[],indices)
    layer=geo.uv_layers.new()
    for loop in geo.loops:
        layer.data[loop.index].uv=coords[loop.vertex_index]
    geo.materials.append(atlas)
    obj=bpy.data.objects.new('Clipped signal light and paper fish',geo)
    bpy.context.collection.objects.link(obj)
    obj.parent=rig
    obj.vertex_groups.new(name='Pack').add(list(range(len(vertices))),1.,'REPLACE')
    obj.modifiers.new('Pack bind','ARMATURE').object=rig


def review(out):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene=bpy.context.scene
    scene.render.engine='CYCLES'
    scene.cycles.samples=args.samples
    scene.cycles.use_denoising=False
    scene.render.resolution_x,scene.render.resolution_y=1280,816
    scene.render.resolution_percentage=100
    scene.view_settings.view_transform='AgX'
    scene.view_settings.look='AgX - Medium High Contrast'
    atlas=bpy.data.materials.new('Character Atlas')
    atlas.use_nodes=True
    nodes, links=atlas.node_tree.nodes, atlas.node_tree.links
    shader=nodes.get('Principled BSDF')
    for suffix in ('','_normal','_surface','_emission'):
        tex=nodes.new('ShaderNodeTexImage')
        tex.image=bpy.data.images.load(str(FBX/('CharacterAtlas'+suffix+'.png')))
        if suffix in ('_normal','_surface'):
            tex.image.colorspace_settings.name='Non-Color'
        if suffix=='_normal':
            bump=nodes.new('ShaderNodeNormalMap')
            bump.inputs['Strength'].default_value=.35
            links.new(tex.outputs['Color'],bump.inputs['Color'])
            links.new(bump.outputs['Normal'],shader.inputs['Normal'])
        elif suffix=='_surface':
            split=nodes.new('ShaderNodeSeparateColor')
            links.new(tex.outputs['Color'],split.inputs['Color'])
            links.new(split.outputs['Red'],shader.inputs['Metallic'])
            inv=nodes.new('ShaderNodeMath')
            inv.operation='SUBTRACT'
            inv.inputs[0].default_value=1
            links.new(tex.outputs['Alpha'],inv.inputs[1])
            links.new(inv.outputs[0],shader.inputs['Roughness'])
        else:
            links.new(tex.outputs['Color'],shader.inputs['Emission Color' if suffix else 'Base Color'])
    shader.inputs['Emission Strength'].default_value=.8
    for i,name in enumerate(('Max','Eva')):
        rig,skin=load(name, FBX)
        skin.data.materials.clear()
        skin.data.materials.append(atlas)
        rescue_kit(name,rig,atlas)
        scene.frame_set(41)
        rig.location.x=(i-.5)*.64
        rig.rotation_euler.z=.16 if i==0 else -.14
    scene.world=bpy.data.worlds.new("Studio")
    scene.world.use_nodes=True
    bg=scene.world.node_tree.nodes.get("Background")
    bg.inputs[0].default_value=(.025,.050,.08,1)
    bg.inputs[1].default_value=.8
    for pos,color,power,size in (((0,-4,4),(.78,.88,1),600,5),((-2,1,3),(1,.35,.075),1100,2),
                                 ((3,1,2),(.38,.69,1),850,1.5)):
        bpy.ops.object.light_add(type='AREA',location=pos)
        lamp=bpy.context.object
        lamp.data.energy=power
        lamp.data.color=color
        lamp.data.size=size
        lamp.rotation_euler=(Vector((0,0,1.3))-lamp.location).to_track_quat('-Z','Y').to_euler()
    bpy.ops.object.camera_add(location=(0,-6,1.90))
    cam=bpy.context.object
    cam.rotation_euler=(Vector((0,0,1.40))-cam.location).to_track_quat('-Z','Y').to_euler()
    cam.data.type='ORTHO'
    cam.data.ortho_scale=1.53
    scene.camera=cam
    scene.render.image_settings.file_format='JPEG'
    scene.render.image_settings.quality=94
    scene.render.filepath=str(out)
    bpy.ops.render.render(write_still=True)


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--out', type=Path)
    parser.add_argument('--assets',type=Path,default=FBX)
    parser.add_argument('--before-fbx',type=Path)
    parser.add_argument('--samples',type=int,default=14)
    args = parser.parse_args(sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else [])
    FBX=args.assets.resolve()
    for hero in ('Max','Eva'):
        if args.before_fbx:
            bpy.ops.wm.read_factory_settings(use_empty=True)
            validate(hero,*load(hero,args.before_fbx),baseline=True)
        bpy.ops.wm.read_factory_settings(use_empty=True)
        rig,skin=load(hero)
        validate(hero,rig,skin)
        if hero == 'Eva':
            validate_waist(rig,skin)
            validate_ponytail(rig,skin)
    if args.out:
        review(args.out.resolve())
