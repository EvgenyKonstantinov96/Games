"""Create the shared transparent armor icon for Items and Arsenal in Blender."""
import argparse
from math import sin, cos, pi
from pathlib import Path
import sys

import bpy
from mathutils import Vector

parser = argparse.ArgumentParser()
parser.add_argument('--out', type=Path, required=True)
parser.add_argument('--samples', type=int, default=48)
args = parser.parse_args(sys.argv[sys.argv.index('--')+1:])
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene


def fabric(name, color, metal=0):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    shader = mat.node_tree.nodes.get('Principled BSDF')
    shader.inputs['Base Color'].default_value = (*color, 1.)
    shader.inputs['Metallic'].default_value = metal
    shader.inputs['Roughness'].default_value = .34 if metal else .64
    return mat


cloth = fabric('Cordura', (.16, .086, .043))
binding = fabric('Binding', (.34, .224, .127))
plate = fabric('Ballistic insert', (.026, .036, .052))
steel = fabric('Steel', (.26, .27, .28), .73)


def finish(obj, material, radius):
    obj.data.materials.append(material)
    bevel = obj.modifiers.new('Rolled edges', 'BEVEL')
    bevel.width, bevel.segments = radius, 4
    obj.modifiers.new('Weighted normals', 'WEIGHTED_NORMAL')


def pad(location, size, mat, edge=.015, angle=0.):
    bpy.ops.mesh.primitive_cube_add(size=1., location=location)
    obj = bpy.context.object
    obj.dimensions = size
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    obj.rotation_euler.z = angle
    finish(obj, mat, edge)


def strip(name, loops, mat, thickness):
    # Wrap a section of the original vest around the hollow carrier.
    vs = [v for ring in loops for v in ring]
    n = len(loops[0])
    faces = [(i+j, i+(j+1)%n, i+(j+1)%n+n, i+j+n)
             for i in range(0, len(vs)-n, n) for j in range(n)]
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vs, [], faces)
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    shell = obj.modifiers.new('Padded backing', 'SOLIDIFY')
    shell.thickness = thickness
    finish(obj, mat, .008)


root = Path(__file__).resolve().parents[2]
source = root / 'Assets/Resources/Meshes/max_vest.obj'
verts = [tuple(map(float, s.split()[1:])) for s in source.read_text().splitlines() if s.startswith('v ')]
rings = []
for k in range(13, 31):
    ring = verts[64*k:64*(k+1)]
    assert len(ring)==64 and len({v[1] for v in ring})==1
    width, depth = max(v[0] for v in ring), max(v[2] for v in ring)
    # Leave shoulder cut-outs above the cummerbund.
    taper = max(k-22, 0) / 8
    rings.append([(x*(.50-.125*taper)/width, z*.326/depth, -.48+(k-13)*.045) for x,_,z in ring])
strip('Vest shell', rings, plate, .04)
for row in (0, 5, 10):
    belt = [[(x*1.04, y*1.08, z) for x, y, z in ring] for ring in rings[row:row+3]]
    strip('Side webbing', belt, cloth, .022)

for side in (-1, 1):
    x = side*.263
    # Shoulder loop in the vertical plane, with visible opening and buckle.
    strap = []
    for i in range(2):
        strap.append([(x+(i-.5)*.154, .293*cos(t*pi/20), .265+.404*sin(t*pi/20)) for t in range(40)])
    strip('Shoulder strap', strap, binding, .047)
    pad((x,-.29,.30),(.169,.076,.249),cloth)
    pad((x,-.345,.30),(.162,.048,.109),steel)
    pad((x,-.369,.30),(.132,.032,.062),plate)
    pad((x,-.389,.30),(.077,.021,.097),binding)

pad((0,-.28,-.077),(.781,.217,.745),cloth,.063)
pad((0,-.387,.099),(.658,.075,.287),plate,.033)
for z in (.034,.149):
    pad((0,-.427,z),(.596,.036,.045),cloth,.007)
for i in (-1,0,1):
    x = .256*i
    pad((x,-.414,-.26),(.248,.146,.39),cloth,.042)
    pad((x,-.480,-.163),(.238,.069,.168),binding,.024)
    pad((x,-.488,-.352),(.08,.018,.195),binding)
    pad((x,-.524,-.265),(.091,.041,.112),plate)
    pad((x,-.55,-.246),(.068,.013,.021),steel,.004)

center = Vector((0,-.08,.073))
for loc, power, size, rgb in (((-2,-3,4),540,2.5,(1,.82,.64)), ((3,-2,2),220,2.1,(.62,.77,1)),
                              ((0,3,2),860,1.9,(.88,.94,1)), ((-3,2,1),470,1,(1,.46,.18))):
    bpy.ops.object.light_add(type='AREA', location=loc)
    lamp = bpy.context.object
    lamp.data.energy, lamp.data.size, lamp.data.color = power, size, rgb
    lamp.rotation_euler = (center-lamp.location).to_track_quat('-Z','Y').to_euler()
bpy.ops.object.camera_add(location=(1.35,-3.8,1.24))
cam = scene.camera = bpy.context.object
cam.rotation_euler = (center-cam.location).to_track_quat('-Z','Y').to_euler()
cam.data.type, cam.data.ortho_scale = 'ORTHO', 1.64
scene.render.engine = 'CYCLES'
scene.cycles.samples, scene.cycles.use_denoising = args.samples, False
scene.render.film_transparent = True
scene.render.resolution_x = scene.render.resolution_y = 384
scene.render.resolution_percentage = 100
scene.render.image_settings.file_format = 'PNG'
scene.render.image_settings.color_mode = 'RGBA'
scene.render.filepath = str(args.out.resolve())
bpy.ops.render.render(write_still=True)
