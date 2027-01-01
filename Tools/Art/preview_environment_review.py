"""Controlled Blender asset comparison of the shipped road and city geometry.

Not a Unity scene or Game View capture. Run Blender -b --python this.py --
RESOURCES OUTPUT --repeat 23 [--samples 24] [--hazards]. Old assets can be read from a
separate resources directory without swapping the live Unity project files.
"""
import hashlib
import math
import sys
from pathlib import Path

import bpy
from mathutils import Vector

args = sys.argv[sys.argv.index("--") + 1:]
resources, output = Path(args[0]), Path(args[1])
repeat = float(args[args.index("--repeat") + 1])
samples = int(args[args.index("--samples") + 1]) if "--samples" in args else 24
legacy = "--legacy-street" in args
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene


def material(name, texture, city=False):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nodes, links = mat.node_tree.nodes, mat.node_tree.links
    shader = nodes.get("Principled BSDF")
    color = nodes.new("ShaderNodeTexImage")
    color.image = bpy.data.images.load(str(texture), check_existing=True)
    links.new(color.outputs["Color"], shader.inputs["Base Color"])
    for suffix in ("_normal", "_surface", "_emission"):
        path = texture.with_stem(texture.stem + suffix)
        if not path.exists():
            continue
        tex = nodes.new("ShaderNodeTexImage")
        tex.image = bpy.data.images.load(str(path), check_existing=True)
        if suffix == "_normal":
            tex.image.colorspace_settings.name = "Non-Color"
            normal = nodes.new("ShaderNodeNormalMap")
            normal.inputs["Strength"].default_value = .35
            links.new(tex.outputs["Color"], normal.inputs["Color"])
            links.new(normal.outputs["Normal"], shader.inputs["Normal"])
        elif suffix == "_surface":
            tex.image.colorspace_settings.name = "Non-Color"
            channels = nodes.new("ShaderNodeSeparateColor")
            links.new(tex.outputs["Color"], channels.inputs["Color"])
            links.new(channels.outputs["Red"], shader.inputs["Metallic"])
            inverse = nodes.new("ShaderNodeMath")
            inverse.operation = "SUBTRACT"
            inverse.inputs[0].default_value = 1.
            links.new(tex.outputs["Alpha"], inverse.inputs[1])
            links.new(inverse.outputs[0], shader.inputs["Roughness"])
        else:
            links.new(tex.outputs["Color"], shader.inputs["Emission Color"])
            shader.inputs["Emission Strength"].default_value = .67
    if city:
        tint = nodes.new("ShaderNodeVectorMath")
        tint.operation = "MULTIPLY"
        tint.inputs[1].default_value = (.91, .95, 1.)
        links.new(color.outputs["Color"], tint.inputs[0])
        links.new(tint.outputs[0], shader.inputs["Base Color"])
    return mat


def obj(name, position, scale, mat, yaw=0):
    path = resources / "Meshes" / (name + ".obj")
    vertices, uv, faces = [], [], []
    for row in path.read_text().splitlines():
        key, *values = row.split()
        if key == "v":
            x, y, z = map(float, values)
            vertices.append((x, z, y))
        elif key == "vt":
            uv.append(tuple(map(float, values)))
        elif key == "f":
            faces.append([tuple(map(int, corner.split("/")[:2])) for corner in values][::-1])
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vertices, [], [[v - 1 for v, _ in face] for face in faces])
    layer = mesh.uv_layers.new()
    for polygon, face in zip(mesh.polygons, faces):
        for loop, (_, index) in zip(polygon.loop_indices, face):
            layer.data[loop].uv = uv[index - 1]
    mesh.materials.append(mat)
    part = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(part)
    part.location, part.scale = position, scale
    part.rotation_euler.z = yaw
    return part


road = material("Registered23m highway", resources / "ProductionArt/Highway.png")
facade = material("City facade", resources / "Textures/city_facades.png", city=True)
rail = material("Bridge rail", resources / "ProductionArt/TrackPropAtlas.png")
mesh = bpy.data.meshes.new("Road physical UV")
mesh.from_pydata([(-4.85, -8, 0), (4.85, -8, 0), (4.85, 72, 0), (-4.85, 72, 0)], [], [(0, 1, 2, 3)])
uv = mesh.uv_layers.new()
for index, point in enumerate(((0, 0), (1, 0), (1, 80 / repeat), (0, 80 / repeat))):
    uv.data[index].uv = point
mesh.materials.append(road)
deck = bpy.data.objects.new("Road", mesh)
bpy.context.collection.objects.link(deck)

for side in (-1, 1):
    for center in (0, 46):
        obj("track_guardrail", (side * 4.98, center, 0), (1, 1, 1), rail)

concrete = material("Street foundation", resources / "Textures/worn_concrete_v7.png")
for side in (-1, 1):
    mesh = bpy.data.meshes.new("Sidewalk and foundation")
    section = [(4.85, 0), (7.15, 0)]
    if not legacy:
        section += [(7.20, -.055), (7.28, -.055), (7.35, 0), (49., 0)]
    vertices = [(side*x, y, height) for x, height in section for y in (-12., 92.)]
    faces = [tuple([2*i, 2*i+2, 2*i+3, 2*i+1][::side]) for i in range(len(section)-1)]
    mesh.from_pydata(vertices, [], faces)
    uv = mesh.uv_layers.new()
    for polygon in mesh.polygons:
        for index in polygon.loop_indices:
            x, y, _ = vertices[mesh.loops[index].vertex_index]
            uv.data[index].uv = (x/2.3, y/2.3)
    mesh.materials.append(concrete)
    pavement = bpy.data.objects.new("Pavement", mesh)
    bpy.context.collection.objects.link(pavement)

for side in (-1, 1):
    for index in range(5):
        depth = 4 + index * 16 + (4 if side > 0 else 0)
        profile = (index + (1 if side > 0 else 0)) % 4
        obj(f"zsr_city_{profile}_{index % 2}", (side * (9.5 + index % 2), depth, 0),
            (6.2, 6.7, 13 + index % 3 * 3.2), facade, 0 if legacy else -side * math.pi / 2)

# Use the actual chapter panorama behind the inspection scene. It does not
# contribute light or shadows to the comparison.
sky = bpy.data.meshes.new("Chapter one backdrop")
sky.from_pydata([(-130, 103, -27), (130, 103, -27), (130, 103, 103), (-130, 103, 103)], [], [(0, 1, 2, 3)])
sky_uv = sky.uv_layers.new()
for index, corner in enumerate(((0, 0), (1, 0), (1, 1), (0, 1))):
    sky_uv.data[index].uv = corner
backdrop = bpy.data.materials.new("Campaign skyline")
backdrop.use_nodes = True
nodes, links = backdrop.node_tree.nodes, backdrop.node_tree.links
emission = nodes.new("ShaderNodeEmission")
texture = nodes.new("ShaderNodeTexImage")
texture.image = bpy.data.images.load(str(resources/"Skyline/city_chapter_1_v100.png"))
links.new(texture.outputs["Color"], emission.inputs["Color"])
links.new(emission.outputs[0], nodes.get("Material Output").inputs["Surface"])
sky.materials.append(backdrop)
back = bpy.data.objects.new("Chapter one panorama", sky)
bpy.context.collection.objects.link(back)
back.visible_shadow = back.visible_diffuse = back.visible_glossy = False

if "--hazards" in args:
    # Fixed comparison camera and game-world envelopes for the barricade and both vehicle bodies.
    def fit(name, size, x, y, angle):
        part = obj(name, (x, y, 0), (1, 1, 1), rail, angle)
        lo, hi = Vector(part.bound_box[0]), Vector(part.bound_box[6])
        part.scale = [a/b for a,b in zip(size,hi-lo)]
        part.location -= part.rotation_euler.to_matrix() @ (Vector(((lo.x+hi.x)/2,(lo.y+hi.y)/2,lo.z))*part.scale)

    fit('track_wreck', (1.94,4.08,1.44),-1.70, .3, .19)
    fit('track_wagon' if (resources/'Meshes/track_wagon.obj').exists() else 'track_wreck',
        (1.94,4.08,1.44),1.77,1.3,-.17)
    fit('track_barrier',(2.16,.70,.94),1.28,-1.47,-.09)
    bpy.ops.object.camera_add(location=(3.85,-7.2,2.14))
    scene.camera = bpy.context.object
    scene.camera.rotation_euler = (Vector((.12,0,1.30)) - scene.camera.location).to_track_quat("-Z", "Y").to_euler()
    scene.camera.data.type = "PERSP"
    scene.camera.data.lens = 36
else:
    bpy.ops.object.camera_add(location=(0, -9.5, 5.2))
    scene.camera = bpy.context.object
    scene.camera.rotation_euler = (Vector((0, 22, 7.0)) - scene.camera.location).to_track_quat("-Z", "Y").to_euler()
    scene.camera.data.type = "PERSP"
    scene.camera.data.lens = 24
for rotation, energy, color in (((32, -25, -122), 1.65, (1., .68, .43)),
                                ((38, 21, 33), 1.05, (.50, .68, 1.))):
    bpy.ops.object.light_add(type="SUN", rotation=tuple(map(math.radians, rotation)))
    bpy.context.object.data.energy = energy
    bpy.context.object.data.color = color
    bpy.context.object.data.angle = .07
scene.world = bpy.data.worlds.new("Controlled dusk")
scene.world.use_nodes = True
scene.world.node_tree.nodes["Background"].inputs[0].default_value = (.13, .20, .32, 1)
scene.world.node_tree.nodes["Background"].inputs[1].default_value = .6
scene.render.engine = "CYCLES"
scene.cycles.samples = samples
scene.cycles.use_denoising = False
scene.render.resolution_x, scene.render.resolution_y = (1120,600) if "--hazards" in args else (500,760)
scene.render.resolution_percentage = 100
scene.render.filepath = str(output)
scene.render.image_settings.file_format = "PNG"
for path in sorted(resources.glob("Meshes/zsr_city_*.obj")):
    print("ENV INPUT", path.name, hashlib.sha256(path.read_bytes()).hexdigest(), flush=True)
print("ENV INPUT", "Highway.png", hashlib.sha256((resources / "ProductionArt/Highway.png").read_bytes()).hexdigest(), flush=True)
bpy.ops.render.render(write_still=True)
