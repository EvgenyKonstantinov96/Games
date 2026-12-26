"""Blender 4.3: validate Pack and waist placement on shipped FBX poses and optionally render.

blender -b -t 2 --python-exit-code 1 -P Tools/Art/check_pack_gear.py -- --out /tmp/pack.jpg
Optional --before DIR reads reference pack_*.obj files for the left column
of each pair. --before-fbx DIR compares two versions of the skins with identical
gear. Each pair uses the same frame and lighting. Not Unity screenshots.
"""
import argparse
from math import radians
from pathlib import Path
import sys

import bpy
from mathutils import Vector, Matrix, Euler
from mathutils.bvhtree import BVHTree

sys.path.insert(0, str(Path(__file__).resolve().parent))
from character_atlas import uv, SLOTS

ROOT = Path(__file__).resolve().parents[2] / 'Assets/Resources'
FBX = ROOT/'ProductionArt'


def gear_mesh(name, directory=None):
    points, triangles, tex, indices, normals = [], [], [], [], []
    for line in ((directory or ROOT/'Meshes')/f'pack_{name.lower()}.obj').read_text().splitlines():
        if line.startswith('v '):
            x, y, z = map(float, line.split()[1:])
            points.append((x,z,y))
        if line.startswith('vt '):
            s,t = map(float, line.split()[1:])
            assert any(uv(i,0,0)[0] <= s <= uv(i,1,1)[0] and
                       uv(i,0,0)[1] <= t <= uv(i,1,1)[1] for i in SLOTS), 'Unsafe UV'
            tex.append((s,t))
        if line.startswith('vn '):
            x,y,z = map(float, line.split()[1:])
            normals.append((x,z,y))
        if line.startswith('f '):
            # The change from OBJ to FBX coordinates swaps Y/Z.
            corners = [tuple(int(t)-1 for t in c.split('/')) for c in reversed(line.split()[1:])]
            triangles.append([c[0] for c in corners])
            indices.extend(corners)
    mesh = bpy.data.meshes.new('Pack accessories '+name)
    mesh.from_pydata(points, [], triangles)
    layer = mesh.uv_layers.new()
    for i, (_,uv_index,_) in enumerate(indices):
        layer.data[i].uv = tex[uv_index]
    mesh.normals_split_custom_set([normals[n] for _,_,n in indices])
    assert not mesh.validate() and len(mesh.polygons)<=1000
    assert min(f.area for f in mesh.polygons)>1e-7
    assert all(f.normal.dot(mesh.corner_normals[i].vector) > .2 for f in mesh.polygons for i in f.loop_indices)
    # Writing custom split normals can relocate Blender's loop data.
    layer = mesh.uv_layers.active
    for face in mesh.polygons:
        a,b,c = [layer.data[i].uv.copy() for i in face.loop_indices]
        assert abs((b-a).cross(c-a)) > 1e-9, (name, face.index, 'UV singularity')
    if directory is None:
        # Position, texture and normal splits bound the source geometry.
        # Unity may still split other attributes at import (e.g. tangents).
        tri_cap,corner_cap = {'max':(800,1250),'eva':(786,1050),'waist':(226,440)}[name.lower()]
        assert len(mesh.polygons) <= tri_cap and len(set(indices)) <= corner_cap
    print(f'OBJ {name}: {len(set(indices))} distinct position/uv/normal combinations.')
    return mesh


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


def validate(name, rig, skin, geo):
    bones = rig.data.bones
    pelvis = bones['Pelvis'].head_local
    axis = bones['ForwardMarker'].head_local-pelvis
    assert (axis-Vector((0,.4,0))).length<1e-5
    pivot = bones['Pack']
    group = skin.vertex_groups['Pack'].index
    fabric = {v.index for v in skin.data.vertices if any(g.group==group and g.weight>.9 for g in v.groups)}
    body_faces = [p.vertices[:] for p in skin.data.polygons if not fabric.intersection(p.vertices)]
    pack_faces = [p.vertices[:] for p in skin.data.polygons if fabric.issuperset(p.vertices)]
    geo_faces = [p.vertices[:] for p in geo.polygons]
    local = [pivot.matrix_local.inverted() @ (pivot.head_local + v.co) for v in geo.vertices]
    frames = (1,10,33,36,39,42,45,48,51,54,59,66,73,81,85,101,117,121,147,156,166,171,
              178,189,198,206,212,219,228,236,244,253,255,263,272,280,289)
    contact = []
    if name == 'Eva':
        yoke = gear_mesh('waist')
        insert = BVHTree.FromPolygons([v.co[:] for v in yoke.vertices],
                                      [p.vertices[:] for p in yoke.polygons], all_triangles=True)
        rays = [(Vector((x*.001,-.18,z*.001)),Vector((0,1,0)))
                for x in range(-130,131,5) for z in range(8,56,4)]
        depths = [insert.ray_cast(origin,ray)[-1] for origin,ray in rays]
        skin_uv = [skin.data.uv_layers.active.data[p.loop_start].uv for p in skin.data.polygons]
        a,b=uv(25,0,0)
        c,d=uv(25,1,1)
        flesh = {i for i,(s,t) in enumerate(skin_uv) if a-.001<=s<=c+.001 and b-.001<=t<=d+.001}
        seen = remaining = 0
    for frame in frames:
        bpy.context.scene.frame_set(frame)
        deps = bpy.context.evaluated_depsgraph_get()
        samples = skin.evaluated_get(deps)
        verts = [samples.matrix_world @ v.co for v in samples.data.vertices]
        transform = rig.matrix_world @ rig.pose.bones['Pack'].matrix
        if name == 'Eva':
            tree = BVHTree.FromPolygons(verts,[p.vertices[:] for p in skin.data.polygons])
            anchor = (rig.matrix_world @ rig.pose.bones['Pelvis'].matrix
                      @ bones['Pelvis'].matrix_local.inverted() @ Matrix.Translation(pelvis))
            for (origin,ray),depth in zip(rays,depths):
                _,_,index,hit = tree.ray_cast(anchor @ origin, anchor.to_3x3() @ ray)
                if index in flesh:
                    seen += 1
                    remaining += int(depth is None or depth > hit)
        points = [transform @ p for p in local]
        gear = BVHTree.FromPolygons(points,geo_faces,all_triangles=True)
        body = BVHTree.FromPolygons(verts,body_faces)
        overlaps = gear.overlap(body)
        assert not overlaps,(name, frame, len(overlaps),'body intersects gear')
        # Stress both ends of the secondary-motion envelope. The held
        # FBX pose remains fixed and the accessories rotate about Pack.
        for pitch in (-2.2, 2.2):
            for bank in (-2.5, 2.5):
                swing = transform @ Matrix.Rotation(radians(pitch),4,'X') @ Matrix.Rotation(radians(bank),4,'Z')
                tilted = BVHTree.FromPolygons([swing@p for p in local],geo_faces,all_triangles=True)
                assert not tilted.overlap(body),(name,frame,pitch,bank,'body intersects tilted pack')
        contact.append(len(gear.overlap(BVHTree.FromPolygons(verts,pack_faces))))
    if name=='Eva':
        print(f'YOKE: {len(yoke.polygons)} triangles, {len(rays)*len(frames)} rear seam rays, exposed skin {seen} -> {remaining}.')
        assert seen>0 and remaining==0, (seen,remaining)
    assert min(contact)>0, (name,'gear lost pack contact')
    print(f'GEAR {name}: {len(geo.polygons)} triangles, {len(frames)} FBX poses, pack contact maintained, no body intersection.')
    print(f'GEAR TILT {name}: {4*len(frames)} pitch/bank limit combinations clear of body.')


def validate_ponytail(rig, skin, geo):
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
    rigid = [p.vertices[:] for p in geo.polygons]
    pivot = rig.data.bones['Pack']
    local = [pivot.matrix_local.inverted() @ (pivot.head_local + v.co) for v in geo.vertices]
    scene = bpy.context.scene
    graph = bpy.context.evaluated_depsgraph_get()
    tests = 0
    for frame in (1,33,39,45,51,59,101,121,156,171,206,244,272):
        scene.frame_set(frame)
        points = [v.co.copy() for v in skin.evaluated_get(graph).data.vertices]
        transform = rig.pose.bones['Pack'].matrix
        sewn_tree = BVHTree.FromPolygons(points,sewn_faces)
        detail = BVHTree.FromPolygons([transform @ v for v in local],rigid)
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
            assert not hair.overlap(sewn_tree) and not hair.overlap(detail), (frame,pitch,bank,'ponytail intersects pack')
            tests += 1
            scene.frame_set(frame)
    print(f'PONYTAIL Eva: {tests} spring limit poses clear of fabric and rigid pack parts.')


def review(out):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene=bpy.context.scene
    scene.render.engine='CYCLES'
    scene.cycles.samples=args.samples
    scene.cycles.use_denoising=False
    scene.render.resolution_x,scene.render.resolution_y=1280,660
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
    for i,name in enumerate(('Max','Max','Eva','Eva')):
        rig,skin=load(name, args.before_fbx if i%2==0 else None)
        skin.data.materials.clear()
        skin.data.materials.append(atlas)
        scene.frame_set(41)
        if i%2 or args.before or args.before_fbx:
            for key,bone in ([(name,'Pack'),('Waist','Pelvis')] if name=='Eva' else [(name,'Pack')]):
                obj=bpy.data.objects.new('Field kit',gear_mesh(key, None if i%2 else args.before))
                obj.data.materials.append(atlas)
                bpy.context.collection.objects.link(obj)
                obj.parent=rig
                obj.matrix_local=(rig.pose.bones[bone].matrix @ rig.data.bones[bone].matrix_local.inverted()
                                  @ Matrix.Translation(rig.data.bones[bone].head_local))
        rig.location.x=(i-1.5)*.74
        rig.rotation_euler.z=.45 if args.before_fbx else .25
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
    bpy.ops.object.camera_add(location=(0,-6,1.90 if args.before_fbx else 2.9))
    cam=bpy.context.object
    cam.rotation_euler=(Vector((0,0,.79 if args.before_fbx else 1.21))-cam.location).to_track_quat('-Z','Y').to_euler()
    cam.data.type='ORTHO'
    cam.data.ortho_scale=3.02
    scene.camera=cam
    scene.render.image_settings.file_format='JPEG'
    scene.render.image_settings.quality=94
    scene.render.filepath=str(out)
    bpy.ops.render.render(write_still=True)


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--out', type=Path)
    parser.add_argument('--before', type=Path)
    parser.add_argument('--before-fbx', type=Path, help='Compare the old and new skins with the same field kit')
    parser.add_argument('--samples',type=int,default=14)
    args = parser.parse_args(sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else [])
    for hero in ('Max','Eva'):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        rig,skin = load(hero)
        geo = gear_mesh(hero)
        validate(hero,rig,skin,geo)
        if hero == 'Eva':
            validate_ponytail(rig,skin,geo)
    if args.out:
        review(args.out.resolve())
