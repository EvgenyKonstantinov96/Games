"""Compile and inspect the actual relief vertices against all seven shipped FBXs.

blender -b -t 2 --python-exit-code 1 -P Tools/Art/check_infected_relief.py -- \
    --unity-data /path/to/Editor/Data --out /tmp/relief.jpg

Optional output pairs the original and augmented rigs per actor.
Use --wardrobe for Armored and Runner or --workers for Walker, Brute and Crawler. This uses
Blender with matching light/material settings, not Unity rendering or import.
"""
import argparse
import json
import math
import re
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

ROOT = Path(__file__).resolve().parents[2]
ART = ROOT / 'Assets/Resources/ProductionArt'
parser = argparse.ArgumentParser()
parser.add_argument('--unity-data', type=Path, required=True)
parser.add_argument('--out', type=Path)
parser.add_argument('--wardrobe', action='store_true')
parser.add_argument('--lineup', action='store_true',help='Show four approaching infected with their gameplay reliefs')
parser.add_argument('--samples', type=int, default=24)
parser.add_argument('--workers',action='store_true',help='Preview Walker, Brute and Crawler side by side')
args = parser.parse_args(sys.argv[sys.argv.index('--') + 1:])


references = {k:float(v) for k,v in re.findall(r'"(\w+)" => (\.\d+)f', (ROOT/'Assets/Scripts/ZSRInfectedRelief.cs').read_text())}
camera = {k:float(v) for k,v in re.findall(r'const float RunCamera(Height|Depth) = (-?[\d.]+)f', (ROOT/'Assets/Scripts/ZSRGame.cs').read_text())}


def geometry():
    runtime = args.unity_data / 'NetCoreRuntime'
    dotnet = runtime / ('dotnet.exe' if sys.platform == 'win32' else 'dotnet')
    shared = max((runtime / 'shared/Microsoft.NETCore.App').iterdir(),
                 key=lambda p: tuple(map(int, p.name.split('.'))))
    with tempfile.TemporaryDirectory() as directory:
        work = Path(directory)
        source = work / 'ReadRelief.cs'
        source.write_text("""
using System;
using System.Linq;
using UnityEngine;
using ZombieSurvivalRun;
class ZSRVisuals {
    public static Material Mat(Color c, float smooth, float emission) => throw new NotSupportedException();
}
class ReadRelief {
    static void Main() {
        foreach (string kind in new[]{ "Walker", "Brute", "Crawler", "Boss", "Toxic", "Armored", "Runner" }) {
            var r = new ZSRInfectedRelief.Relief(kind);
            var positions = r.vertices.Select(p => new[]{p.x,p.y,p.z});
            var uv = r.uv.Select(p => new[]{p.x,p.y});
            var colours = ZSRInfectedRelief.Relief.Pigment;
            var light = ZSRInfectedRelief.Relief.Light;
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(
                new {positions, uv, colours, light, indices=r.indices}));
        }
    }
}
""")
        target = work/'Inspect.dll'
        target.with_suffix('.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
            'framework': {'name': 'Microsoft.NETCore.App', 'version': shared.name}}}))
        engine = args.unity_data/'Managed/UnityEngine'
        core = shutil.copy(engine/'UnityEngine.CoreModule.dll', work)
        shutil.copy(engine/'UnityEngine.SharedInternalsModule.dll', work)
        subprocess.run([str(dotnet), str(args.unity_data/'DotNetSdkRoslyn/csc.dll'),
                        '-nologo', '-noconfig', '-nostdlib', '-langversion:10', '-out:'+str(target),
                        '-r:'+core, *['-r:'+str(f) for f in shared.glob('*.dll')],
                        str(source), str(ROOT/'Assets/Scripts/ZSRInfectedRelief.cs')], check=True)
        rows = subprocess.check_output([str(dotnet),str(target)], text=True).splitlines()
        assert len(rows) == 7
        return dict(zip(('Walker','Brute','Crawler','Boss','Toxic','Armored','Runner'), map(json.loads, rows)))


def import_actor(kind):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=str(ART/(kind+'.fbx')), use_anim=True, anim_offset=0)
    objects = set(bpy.data.objects)-before
    rig, = (o for o in objects if o.type=='ARMATURE')
    skins = [o for o in objects if o.type=='MESH']
    for skin in skins:
        skin.hide_render = not skin.name.split('.')[0].endswith('_LOD0')
    return rig, next(o for o in skins if not o.hide_render)


def anchor(rig, kind):
    def point(key):
        return rig.matrix_world @ rig.pose.bones[key].head
    origin = point('Chest')
    up = point('Head') - origin
    scale = up.length / references[kind]
    expected = rig.parent.scale.x if rig.parent else 1.
    assert abs(scale - expected) < .001, (kind, scale)
    up.normalize()
    normal = up.cross(point('ClavicleR') - point('ClavicleL')).normalized()
    right = normal.cross(up)
    basis = Matrix([right * scale, up * scale, normal * scale]).transposed().to_4x4()
    basis.translation = origin
    return basis


def centre_camera(rig, kind):
    # Invert AlignRig for a centred encounter 8 m in front of the player.
    # This is a geometry line-of-sight check. It does not model fog or HUD.
    def pos(key):
        return rig.matrix_world @ rig.data.bones[key].head_local
    ankles = (pos('FootL') + pos('FootR')) * .5
    rise = pos('Head') - ankles
    up = rise.normalized()
    f = pos('ForwardMarker') - pos('Pelvis')
    front = (f - up * f.dot(up)).normalized()
    height, scale = {'Boss':(2.14,2.60), 'Toxic':(1.84,1.09),
                     'Armored':(1.98,1.14), 'Runner':(1.86,.97),
                     'Walker':(1.89,1.),'Brute':(2.10,1.22),'Crawler':(1.72,.70)}[kind]
    world_unit = (height * .86 - .095) / rise.length
    return ankles + (up * (camera['Height']/scale - .095) + front * ((8 - camera['Depth'])/scale)) / world_unit


def inspect(kind, data):
    points = [Vector(v) for v in data['positions']]
    indices = data['indices']
    # Z-up Blender to Y-up Unity swaps the second and third axes.
    faces = [indices[i:i+3][::-1] for i in range(0,len(indices),3)]
    assert len(data['uv']) == len(points) and len(faces) < 1200
    # Limits within the source shoulders and well below the top of the head.
    wardrobe = kind not in ('Boss','Toxic')
    half_width, max_rise = {'Boss':(.46,.51),'Toxic':(.32,.44),
                            'Armored':(.36,.41),'Runner':(.18,.35),
                            'Walker':(.18,.34),'Brute':(.24,.42),'Crawler':(.17,.26)}[kind]
    assert all(abs(p.x)<half_width and -.14<p.y<max_rise and -.27<p.z<.43 for p in points)
    if wardrobe:
        assert len(faces) <= 320
        # Each triangle remains in a single padded atlas cell even at mip 5.
        for face in faces:
            coords = [(2048*u-512, 2048*(1-v)-1536) for u,v in (data['uv'][k] for k in face)]
            assert len({(x//64,y//64) for x,y in coords}) == 1
            assert all(0 < x < 512 and 0 < y < 192 and 16 <= x%64 <= 48 and 16 <= y%64 <= 48
                       for x,y in coords)
    else:
        assert all(0 < u < 1 and v == (.25 if kind == 'Boss' else .75) for u,v in data['uv'])
    # Every physically separate patch has to intersect the actual skin and
    # the complete set must retain exposed highlight vertices.
    # Weld positions across UV seams for this connectivity check only.
    seen = {}
    parent = list(range(len(faces)))

    def component(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i

    for i,face in enumerate(faces):
        a,b,c = [points[k] for k in face]
        assert (b-a).cross(c-a).length_squared > 1.e-14, (kind,i,'degenerate face')
        for k in face:
            key = tuple(points[k])
            parent[component(i)] = component(seen.setdefault(key, i))
    patches = {component(i) for i in range(len(faces))}
    bpy.ops.wm.read_factory_settings(use_empty=True)
    rig, skin = import_actor(kind)
    scene = bpy.context.scene
    graph = bpy.context.evaluated_depsgraph_get()
    relief = BVHTree.FromPolygons(points,faces,all_triangles=True)
    lower, = (obj for obj in scene.objects if obj.type=='MESH' and obj.name.endswith('_LOD1'))
    frames = (1,33,39,45,51,117,121,128,132,138,142,146)
    frames += tuple(range(147,169)) if wardrobe else (151,159,168)
    camera = centre_camera(rig, kind)
    min_sighted = len(points)
    min_clearance = 1.
    min_exposed = len(points)
    for frame in frames:
        scene.frame_set(frame)
        basis = anchor(rig,kind)
        min_clearance = min(min_clearance, min((basis @ p).z for p in points))
        for target in ((skin,) if wardrobe else (skin, lower)):
            model = target.evaluated_get(graph)
            local = basis.inverted() @ model.matrix_world
            # The change from Z-up to Y-up reflects the coordinate system.
            # Reverse winding so find_nearest returns outward normals.
            assert local.to_3x3().determinant() < 0
            body = BVHTree.FromPolygons([local @ v.co for v in model.data.vertices],
                                        [p.vertices[:][::-1] for p in model.data.polygons])
            hits = {component(i) for i,j in relief.overlap(body)}
            assert hits == patches, (kind,frame,patches-hits,'floating')
            # Check both skin clearance and actual lines of sight through the
            # moving arms and crest geometry on four approach frames.
            eye = basis.inverted() @ camera
            visible = 0
            exposed = 0
            for p,(u,v) in zip(points, data['uv']):
                if kind != 'Crawler' and (p.z < .1 or (not wardrobe and u < .80)):
                    continue
                nearest, normal, idx, dist = body.find_nearest(p)
                if normal.z * (-1 if kind == 'Crawler' else 1) > .1 and normal.dot(p-nearest) > .002:
                    exposed += 1
                if frame in (33,39,45,51):
                    ray = p - eye
                    if all(b.ray_cast(eye, ray.normalized(), ray.length-.001)[0] is None
                           for b in (body,relief)):
                        visible += 1
            if frame in (33,39,45,51):
                min_sighted = min(min_sighted, visible)
            min_exposed = min(exposed, min_exposed)
    levels = 'LOD0' if wardrobe else 'LOD0/1'
    print(f'{kind}: {len(points)} vertices, {len(faces)} triangles, {len(patches)} patch(es) '
          f'attached across {len(frames)} FBX poses at {levels}. Minimum exposed samples '
          f'{min_exposed}, approach line of sight {min_sighted}, road clearance {min_clearance:.3f}m.',flush=True)
    assert min_clearance > .01 and min_exposed > 0 and min_sighted > 0


data = geometry()
for name, model in data.items():
    inspect(name, model)


def preview():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = args.samples
    scene.cycles.use_denoising = False
    scene.render.resolution_x, scene.render.resolution_y = 1536, 566
    scene.render.resolution_percentage = 100
    scene.view_settings.view_transform = 'AgX'
    scene.world = bpy.data.worlds.new('Neutral ambient')
    scene.world.use_nodes = True
    scene.world.node_tree.nodes['Background'].inputs[0].default_value = (.018,.032,.058,1)

    def material(label):
        m = bpy.data.materials.new(label)
        m.use_nodes = True
        return m, m.node_tree.nodes, m.node_tree.links, m.node_tree.nodes['Principled BSDF']

    atlas, nodes, links, shader = material('Character atlas')
    for suffix, field in (('', 'Base Color'), ('_normal','Normal'), ('_emission','Emission Color')):
        tex = nodes.new('ShaderNodeTexImage')
        tex.image = bpy.data.images.load(str(ART/('CharacterAtlas'+suffix+'.png')))
        if suffix == '_normal':
            tex.image.colorspace_settings.name = 'Non-Color'
            normal = nodes.new('ShaderNodeNormalMap')
            links.new(tex.outputs['Color'],normal.inputs['Color'])
            links.new(normal.outputs['Normal'],shader.inputs[field])
        else:
            links.new(tex.outputs['Color'],shader.inputs[field])
    shader.inputs['Emission Strength'].default_value = 1.0
    shader.inputs['Roughness'].default_value = .65
    if args.lineup:
        # Preserve the measured albedo attenuation under the facial ridges.
        # Cycles computes indirect light separately from the Unity shader.
        normal.inputs['Strength'].default_value=.56
        occlusion = nodes.new('ShaderNodeVertexColor')
        occlusion.layer_name = 'Contact'
        shade = nodes.new('ShaderNodeMath')
        shade.operation = 'MULTIPLY_ADD'
        shade.inputs[1].default_value = .32
        shade.inputs[2].default_value = .68
        links.new(occlusion.outputs['Alpha'],shade.inputs[0])
        mix = nodes.new('ShaderNodeMixRGB')
        mix.blend_type = 'MULTIPLY'
        mix.inputs[0].default_value = 1.
        links.new(shader.inputs['Base Color'].links[0].from_socket,mix.inputs[1])
        links.new(shade.outputs[0],mix.inputs[2])
        links.new(mix.outputs[0],shader.inputs['Base Color'])
        gloss = nodes.new('ShaderNodeTexImage')
        gloss.image = bpy.data.images.load(str(ART/'CharacterAtlas_surface.png'))
        gloss.image.colorspace_settings.name = 'Non-Color'
        gloss.image.alpha_mode = 'CHANNEL_PACKED'
        split = nodes.new('ShaderNodeSeparateColor')
        links.new(gloss.outputs['Color'],split.inputs['Color'])
        links.new(split.outputs['Red'],shader.inputs['Metallic'])
        inverse = nodes.new('ShaderNodeMath')
        inverse.operation = 'SUBTRACT'
        inverse.inputs[0].default_value = 1
        links.new(gloss.outputs['Alpha'],inverse.inputs[1])
        links.new(inverse.outputs[0],shader.inputs['Roughness'])

    def linear(c):
        v = (c & 255) / 255.
        return v / 12.92 if v <= .04045 else ((v+.055)/1.055)**2.4

    mat, nodes, links, shader = material('Lit membrane')
    for target, field in (('Base Color','colours'), ('Emission Color','light')):
        tex = nodes.new('ShaderNodeTexImage')
        tex.image = bpy.data.images.new(field, width=8, height=2, float_buffer=True)
        tex.image.colorspace_settings.name = 'Non-Color'
        tex.image.pixels[:] = [v for rgb in data['Boss'][field] for v in
                               (linear(rgb >> 16),linear(rgb >> 8),linear(rgb),1)]
        tex.extension = 'EXTEND'
        links.new(tex.outputs['Color'], shader.inputs[target])
    shader.inputs['Emission Strength'].default_value = 1.65
    shader.inputs['Roughness'].default_value = .46

    pair = ('Armored','Armored','Runner','Runner') if args.wardrobe else ('Boss','Boss','Toxic','Toxic')
    if args.workers:
        pair = ('Walker','Walker','Brute','Brute','Crawler','Crawler')
    if args.lineup:
        pair = ('Runner','Toxic','Boss','Armored')
        scene.view_settings.look = 'AgX - Medium High Contrast'
        scene.render.resolution_y = 760
    for i,name in enumerate(pair):
        rig, skin = import_actor(name)
        skin.data.materials.clear()
        skin.data.materials.append(atlas)
        offset = bpy.data.objects.new('Placement', None)
        bpy.context.collection.objects.link(offset)
        rig.parent = offset
        offset.rotation_euler.z = math.pi * (.91 if name=='Crawler' else 1.075)
        offset.scale *= 1.15 if args.wardrobe else (1 if name=='Boss' else 1.35)
        if args.lineup:
            offset.scale = (1.,1.,1.)
            offset.location = ((-1.94,-.83,.56,1.98)[i],0,(.12,.16,-.10,.01)[i])
        elif args.workers:
            offset.scale = (1.,1.,1.)
            offset.location = ((-2.10,-1.38,-.54,.43,1.25,2.03)[i],0, .65 if name=='Crawler' else -.14 if name=='Brute' else 0)
        elif args.wardrobe:
            offset.location = ((-1.89,-.56,.74,1.83)[i], 0, -.16 if name=='Armored' else -.07)
        else:
            offset.location = ((-1.77,-.48,.78,1.73)[i], 0, 0 if name=='Boss' else -.30)
        scene.frame_set(39)
        bpy.context.view_layer.update()
        if i % 2 == 0 and not args.lineup:
            continue
        model = data[name]
        indices = model['indices']
        faces = [indices[k:k+3][::-1] for k in range(0,len(indices),3)]
        basis = anchor(rig,name)
        mesh = bpy.data.meshes.new(name+' Relief')
        mesh.from_pydata([basis @ Vector(v) for v in model['positions']],[],faces)
        uv = mesh.uv_layers.new()
        for loop in mesh.loops:
            uv.data[loop.index].uv = model['uv'][loop.vertex_index]
        for poly in mesh.polygons:
            poly.use_smooth = True
        if args.lineup and name not in ('Boss','Toxic'):
            # These separate static attachments have no baked darkening.
            mesh.color_attributes.new(name='Contact',type='BYTE_COLOR',domain='POINT')
            mesh.color_attributes['Contact'].data.foreach_set('color',[1.]*(4*len(mesh.vertices)))
        mesh.materials.append(mat if name in ('Boss','Toxic') else atlas)
        obj = bpy.data.objects.new(name+' Relief',mesh)
        bpy.context.collection.objects.link(obj)
    for pos, colour, strength, size in (((-3,-5,5),(.78,.84,1),600,4),
                                        ((4,-3,3),(.56,.70,1),210,4),
                                        ((0,2,4),(1,.37,.09),810,3)):
        bpy.ops.object.light_add(type='AREA', location=pos)
        lamp = bpy.context.object
        lamp.data.color = colour
        lamp.data.energy = strength
        lamp.data.size = size
        lamp.rotation_euler = (Vector((0,0,1.5))-lamp.location).to_track_quat('-Z','Y').to_euler()
    bpy.ops.object.camera_add(location=(0,-8,2.63))
    scene.camera = cam = bpy.context.object
    if args.workers:
        cam.location.z = 4.45
    if args.lineup:
        cam.location.z = 1.77
    cam.rotation_euler = (Vector((0,0,1.16 if args.workers or args.lineup else 1.46))-cam.location).to_track_quat('-Z','Y').to_euler()
    cam.data.type = 'ORTHO'
    cam.data.ortho_scale = 5.14 if args.lineup else 5.08
    scene.render.image_settings.file_format = 'JPEG'
    scene.render.image_settings.quality = 93
    scene.render.filepath = str(args.out)
    bpy.ops.render.render(write_still=True)


if args.out:
    preview()
