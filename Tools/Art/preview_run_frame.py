"""Render the shipped models and road materials from the Unity camera's lens in Blender.

This is an asset and composition check. Unity is still needed to test the actual scene.
"""
import math
import re
import sys
from pathlib import Path

import bpy
from mathutils import Vector
from bpy_extras.object_utils import world_to_camera_view

ROOT = Path(sys.argv[sys.argv.index("--")+1]).resolve()
OUT = Path(sys.argv[sys.argv.index("--")+2]).resolve()
ART = ROOT/"Assets/Resources/ProductionArt"
MESHES = ROOT/"Assets/Resources/Meshes"
TEXTURES = ROOT/"Assets/Resources/Textures"
GAME_SOURCE = (ROOT/"Assets/Scripts/ZSRGame.cs").read_text()
PACE_SOURCE = (ROOT/"Assets/Scripts/ZSRRunPace.cs").read_text()
WORLD_SOURCE = (ROOT/"Assets/Scripts/ZSRWorld.cs").read_text()
CITY_SOURCE = (ROOT/"Assets/Scripts/ZSRCityArchitecture.cs").read_text()
CHARACTER_SOURCE = (ROOT/"Assets/Scripts/ZSRBundledCharacter.cs").read_text()
walking = "--walk" in sys.argv
hero_frame = 239 if walking else 42
chapter = int(sys.argv[sys.argv.index("--chapter")+1]) if "--chapter" in sys.argv else 0
landmark, horizon, guide_color, sun_key, sky_color = (
    ("ruins", "Horizon.jpg", (1.,.69,.30), (1.,.66,.41), (.22,.29,.43)),
    ("industrial", "Horizon_Industrial.jpg", (1.,.39,.24), (1.,.65,.44), (.44,.21,.19)),
    ("evacuation", "Horizon_Evacuation.jpg", (.37,.91,.91), (1.,.74,.52), (.22,.29,.38)),
)[chapter]


def number_setting(source, name):
    return float(re.search(r"\b" + name + r"\s*=\s*(-?[\d.]+)f;", source)[1])


def camera_setting(name):
    return number_setting(GAME_SOURCE,"RunCamera"+name)


def color_values(value):
    return tuple(float(component.strip().rstrip("f")) for component in value.split(","))


def emission_tint(source):
    return color_values(re.search(r'SetColor\("_EmissionColor",\s*new Color\(([^)]+)\)', source)[1])


city_tint_block = CITY_SOURCE.split("Color tint = chapter switch", 1)[1].split("};", 1)[0]
city_tints = {key: color_values(value) for key, value in
              re.findall(r'(\d+|_)\s*=>\s*new Color\(([^)]+)\)', city_tint_block)}
city_tint = city_tints.get(str(chapter), city_tints["_"])
city_smoothness = float(re.search(r'MatWithTexture\(tint,\s*"Textures/city_facades",\s*([\d.]+)f', CITY_SOURCE)[1])


ROAD_WIDTH = number_setting(WORLD_SOURCE,"DeckWidth")
RAIL_OFFSET = number_setting(WORLD_SOURCE,"RailX")

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene


def paint(name, color, path=None, rough=.62, emissive=False):
    material = bpy.data.materials.new(name)
    material.use_nodes = True
    nodes, links = material.node_tree.nodes, material.node_tree.links
    shader = nodes.get("Principled BSDF")
    shader.inputs["Base Color"].default_value = (*color,1)
    shader.inputs["Roughness"].default_value = rough
    if path:
        image = nodes.new("ShaderNodeTexImage")
        image.image = bpy.data.images.load(str(path),check_existing=True)
        links.new(image.outputs["Color"], shader.inputs["Emission Color" if emissive else "Base Color"])
        if emissive:
            shader.inputs["Base Color"].default_value = (0,0,0,1)
            shader.inputs["Emission Strength"].default_value = .85
        normal_path=path.with_stem(path.stem+"_normal")
        if not emissive and normal_path.exists():
            normal=nodes.new("ShaderNodeTexImage")
            normal.image=bpy.data.images.load(str(normal_path),check_existing=True)
            normal.image.colorspace_settings.name="Non-Color"
            unpack=nodes.new("ShaderNodeNormalMap")
            unpack.inputs["Strength"].default_value=.56 if name == "Character atlas" else .35
            links.new(normal.outputs["Color"],unpack.inputs["Color"])
            links.new(unpack.outputs[0],shader.inputs["Normal"])
        surface_path=path.with_stem(path.stem+"_surface")
        if not emissive and surface_path.exists():
            surface=nodes.new('ShaderNodeTexImage')
            surface.image=bpy.data.images.load(str(surface_path),check_existing=True)
            surface.image.colorspace_settings.name='Non-Color'
            surface.image.alpha_mode='CHANNEL_PACKED'
            split=nodes.new('ShaderNodeSeparateColor');links.new(surface.outputs['Color'],split.inputs['Color'])
            links.new(split.outputs['Red'],shader.inputs['Metallic'])
            inverse=nodes.new('ShaderNodeMath');inverse.operation='SUBTRACT';inverse.inputs[0].default_value=1
            links.new(surface.outputs['Alpha'],inverse.inputs[1]);links.new(inverse.outputs[0],shader.inputs['Roughness'])
    elif emissive:
        shader.inputs["Emission Color"].default_value = (*color,1)
        shader.inputs["Emission Strength"].default_value = 2
    return material


def tint_texture(material, socket, tint, name):
    """Apply the runtime map multiplier instead of replacing it with white."""
    nodes, links = material.node_tree.nodes, material.node_tree.links
    target = nodes.get("Principled BSDF").inputs[socket]
    original = target.links[0].from_socket
    multiply = nodes.new("ShaderNodeVectorMath")
    multiply.name = name
    multiply.operation = "MULTIPLY"
    multiply.inputs[1].default_value = tint
    links.new(original, multiply.inputs[0])
    links.new(multiply.outputs["Vector"], target)


def cube(name, loc, scale, mat):
    bpy.ops.mesh.primitive_cube_add(size=1,location=loc)
    o=bpy.context.object
    o.name=name
    o.scale=scale
    o.data.materials.append(mat)
    return o


def mesh_asset(name, position, material, yaw=0, scale=1):
    path=MESHES/(name+".obj")
    verts,texcoords,normals,faces=[],[],[],[]
    for line in path.read_text().splitlines():
        if line.startswith("v "):
            x,y,z=map(float,line.split()[1:4]);verts.append((x,z,y))
        if line.startswith("vt "):
            texcoords.append(tuple(map(float,line.split()[1:3])))
        if line.startswith("vn "):
            x,y,z=map(float,line.split()[1:4]);normals.append((x,z,y))
        if line.startswith("f "):
            faces.append([i.split("/") for i in line.split()[1:]][::-1])
    mesh=bpy.data.meshes.new(name)
    mesh.from_pydata(verts,[],[[int(i[0])-1 for i in face] for face in faces])
    if texcoords:
        uv_layer=mesh.uv_layers.new(name="Atlas")
        for polygon,face in zip(mesh.polygons,faces):
            for loop,corner in zip(polygon.loop_indices,face):
                if len(corner)>1 and corner[1]:
                    uv_layer.data[loop].uv=texcoords[int(corner[1])-1]
    if normals:
        split=[]
        for polygon,face in zip(mesh.polygons,faces):
            polygon.use_smooth=True
            split.extend(normals[int(corner[2])-1] for corner in face)
        mesh.normals_split_custom_set(split)
    o=bpy.data.objects.new(name,mesh)
    bpy.context.collection.objects.link(o)
    o.data.materials.append(material)
    o.location=position
    o.rotation_euler.z=yaw
    o.scale=scale if isinstance(scale,tuple) else (scale,)*3
    return o


atlas=paint("Character atlas",(1,1,1),ART/"CharacterAtlas.png",.73)
if (ART/"CharacterAtlas_emission.png").exists():
    nodes, links = atlas.node_tree.nodes, atlas.node_tree.links
    emission = nodes.new("ShaderNodeTexImage")
    emission.image = bpy.data.images.load(str(ART/"CharacterAtlas_emission.png"), check_existing=True)
    light = nodes.get("Principled BSDF")
    links.new(emission.outputs["Color"], light.inputs["Emission Color"])
    tint_texture(atlas, "Emission Color", emission_tint(CHARACTER_SOURCE), "Runtime character emission tint")
    light.inputs["Emission Strength"].default_value = 1.
    # Per-corner alpha shadowing from the game FBX. Cycles supplies GI.
    vertex = nodes.new("ShaderNodeVertexColor")
    vertex.layer_name = "Contact"
    shadow = nodes.new("ShaderNodeMath")
    shadow.operation = 'MULTIPLY_ADD'
    shadow.inputs[1].default_value = .32
    shadow.inputs[2].default_value = .68
    links.new(vertex.outputs['Alpha'],shadow.inputs[0])
    tint = nodes.new("ShaderNodeMixRGB")
    tint.blend_type = 'MULTIPLY'
    tint.inputs[0].default_value = 1.
    links.new(light.inputs["Base Color"].links[0].from_socket,tint.inputs[1])
    links.new(shadow.outputs[0],tint.inputs[2])
    links.new(tint.outputs[0],light.inputs["Base Color"])
    # Approximate the grazing light of ZSRCharacter with a facing ramp.
    facing = nodes.new("ShaderNodeLayerWeight")
    facing.inputs['Blend'].default_value = .42
    sky_rim = nodes.new("ShaderNodeMixRGB")
    sky_rim.inputs[2].default_value = (.115,.054,.024,1)
    sky_rim.inputs[1].default_value = (.003,.005,.009,1)
    falloff = nodes.new("ShaderNodeMath")
    falloff.operation = "POWER"
    falloff.inputs[1].default_value = 2.8
    links.new(facing.outputs["Facing"],falloff.inputs[0])
    links.new(falloff.outputs[0],sky_rim.inputs[0])
    combine = nodes.new("ShaderNodeVectorMath")
    combine.operation = 'ADD'
    links.new(light.inputs["Emission Color"].links[0].from_socket, combine.inputs[0])
    links.new(sky_rim.outputs[0],combine.inputs[1])
    links.new(combine.outputs[0],light.inputs["Emission Color"])
metal=paint("Weathered blue steel",(.079,.115,.161),rough=.54)
asphalt=paint("Highway",(.04,.045,.053),ART/"Highway.png",.49)
track_source = (ROOT/"Assets/Scripts/ZSRTrackArt.cs").read_text()
repeat_length = number_setting(track_source, "SurfaceRepeatLength")


def bridge_top(name, start, distance, y):
    half = ROAD_WIDTH / 2
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata([(-half,start,y), (half,start,y), (half,start+distance,y), (-half,start+distance,y)], [], [(0,1,2,3)])
    uv = mesh.uv_layers.new(name="Bridge metres")
    end = distance / repeat_length
    for index, coord in enumerate(((0,0),(1,0),(1,end),(0,end))):
        uv.data[index].uv = coord
    obj = bpy.data.objects.new(name,mesh)
    bpy.context.collection.objects.link(obj)
    mesh.materials.append(asphalt)


bridge_top("First four road sections",-46,184,-.025)
bridge_top("Distant bridge",86,156,-.06)
nodes,links=asphalt.node_tree.nodes,asphalt.node_tree.links
if (ART/"Highway_surface.png").exists():
    wetness = nodes.new("ShaderNodeTexImage")
    wetness.image = bpy.data.images.load(str(ART/"Highway_surface.png"),check_existing=True)
    wetness.image.colorspace_settings.name = "Non-Color"
    channels = nodes.new("ShaderNodeSeparateColor")
    links.new(wetness.outputs["Color"], channels.inputs["Color"])
    links.new(channels.outputs["Red"], nodes.get("Principled BSDF").inputs["Metallic"])
    roughness = nodes.new("ShaderNodeMath")
    roughness.operation = "MULTIPLY_ADD"
    roughness.inputs[1].default_value = -.66
    roughness.inputs[2].default_value = 1.
    links.new(wetness.outputs["Alpha"], roughness.inputs[0])
    links.new(roughness.outputs[0],nodes.get("Principled BSDF").inputs["Roughness"])

    # Approximate ZSRWetRoad with a broken specular streak along view X.
    incoming = nodes.new("ShaderNodeNewGeometry")
    axis = nodes.new("ShaderNodeSeparateXYZ")
    links.new(incoming.outputs["Incoming"],axis.inputs[0])
    angle = nodes.new("ShaderNodeMath")
    angle.operation="ABSOLUTE"
    links.new(axis.outputs[0],angle.inputs[0])
    stripe = nodes.new("ShaderNodeMapRange")
    stripe.inputs["From Max"].default_value=.125
    stripe.inputs["To Min"].default_value=1
    stripe.inputs["To Max"].default_value=0
    links.new(angle.outputs[0],stripe.inputs[0])
    hue = nodes.new("ShaderNodeMixRGB")
    hue.inputs[1].default_value=(.032,.059,.11,1)
    hue.inputs[2].default_value=(*[c*.36 for c in guide_color],1)
    links.new(stripe.outputs[0],hue.inputs[0])
    glass = nodes.get("Principled BSDF")
    paint_key = nodes.new("ShaderNodeMapRange")
    paint_key.inputs["From Min"].default_value=.11
    paint_key.inputs["From Max"].default_value=.37
    red = nodes.new("ShaderNodeSeparateColor")
    base = glass.inputs["Base Color"].links[0].from_socket
    links.new(base,red.inputs[0])
    links.new(red.outputs[0],paint_key.inputs[0])
    paint_mix = nodes.new("ShaderNodeMixRGB")
    links.new(paint_key.outputs[0],paint_mix.inputs[0])
    links.new(hue.outputs[0],paint_mix.inputs[1])
    links.new(base,paint_mix.inputs[2])
    links.new(paint_mix.outputs[0],glass.inputs["Emission Color"])
    wet = nodes.new("ShaderNodeMapRange")
    wet.inputs["From Min"].default_value=.18
    wet.inputs["From Max"].default_value=.70
    links.new(wetness.outputs["Alpha"],wet.inputs[0])
    response = nodes.new("ShaderNodeMath")
    response.operation="MULTIPLY_ADD"
    response.inputs[1].default_value=.23
    links.new(paint_key.outputs[0],response.inputs[0])
    links.new(wet.outputs[0],response.inputs[2])
    links.new(response.outputs[0],glass.inputs["Emission Strength"])

amber=paint("Chapter marker lights",guide_color,emissive=True)
props=paint("Track prop atlas",(1,1,1),ART/"TrackPropAtlas.png",.64)
fixtures = props.copy()
fixtures.name = "Chapter street fixtures"
nodes, links = fixtures.node_tree.nodes, fixtures.node_tree.links
optics = nodes.new("ShaderNodeTexImage")
optics.image = bpy.data.images.load(str(ART/"TrackPropAtlas_emission.png"), check_existing=True)
glass = nodes.get("Principled BSDF")
links.new(optics.outputs["Color"], glass.inputs["Emission Color"])
tint_texture(fixtures, "Emission Color", guide_color, "Chapter optics tint")
glass.inputs["Emission Strength"].default_value = 1.18
combat=paint("Reference combat kit",(1,1,1),ART/"CombatAtlas.png",.56)


def wet_reflection_material(fixture):
    material = paint(f"Reflected {fixture.lower()} light on water", guide_color,
                     ART/"RoadReflection.png", emissive=True)
    nodes, links = material.node_tree.nodes, material.node_tree.links
    shader = nodes.get("Principled BSDF")
    shader.inputs["Emission Strength"].default_value = number_setting(track_source, "ReflectionTintStrength")
    tint_texture(material, "Emission Color", guide_color, "Chapter optics tint")
    alpha = nodes.new("ShaderNodeMath")
    alpha.operation = "MULTIPLY"
    alpha.inputs[1].default_value = number_setting(track_source, fixture + "ReflectionStrength")
    links.new(next(node for node in nodes if node.type == "TEX_IMAGE").outputs["Alpha"], alpha.inputs[0])
    mix = nodes.new("ShaderNodeMixShader")
    links.new(alpha.outputs[0], mix.inputs[0])
    links.new(nodes.new("ShaderNodeBsdfTransparent").outputs[0], mix.inputs[1])
    links.new(shader.outputs[0], mix.inputs[2])
    links.new(mix.outputs[0], nodes.get("Material Output").inputs[0])
    return material


rail_reflection = wet_reflection_material("Rail")
lamp_reflection = wet_reflection_material("Lamp")
rail_length = number_setting(track_source, "RailReflectionLength")
module_length = number_setting(WORLD_SOURCE, "Length")


def reflected_light(fixture, side, z, material, mirror):
    inset = number_setting(track_source, fixture + "ReflectionInset")
    width = number_setting(track_source, fixture + "ReflectionWidth")
    length = number_setting(track_source, fixture + "ReflectionLength")
    bpy.ops.mesh.primitive_plane_add(size=1, location=(side * (RAIL_OFFSET - inset), z, -.015))
    glow = bpy.context.object
    glow.scale = (width * (-2 if mirror else 2), length * 2, 1)
    glow.data.materials.append(material)


facade=paint("Weathered city facade",(1,1,1),TEXTURES/"city_facades.png",1-city_smoothness)
tint_texture(facade, "Base Color", city_tint, "Runtime chapter facade tint")
emission=facade.node_tree.nodes.new("ShaderNodeTexImage")
emission.image=bpy.data.images.load(str(TEXTURES/"city_facades_emission.png"),check_existing=True)
facade_shader=facade.node_tree.nodes.get("Principled BSDF")
facade.node_tree.links.new(emission.outputs["Color"],facade_shader.inputs["Emission Color"])
tint_texture(facade, "Emission Color", emission_tint(CITY_SOURCE), "Runtime city emission tint")
facade_shader.inputs["Emission Strength"].default_value=1.
for direction in (-1,1):
    x=direction*RAIL_OFFSET
    for center in (19, 65, 111):
        mesh_asset("track_guardrail",(x,center,0),fixtures)
        for i in range(0,11,2):
            lens_z = center + module_length*((i+.5)/11-.5)-.69
            cube("Sill lens",(x-direction*.119,lens_z,.217),(.025,.85,.132),amber)
            marker_z = module_length*((i+.5)/11-.5)-number_setting(track_source,"RailReflectionOffset")
            marker_z = center + max(rail_length-module_length*.5, marker_z)
            reflected_light("Rail", direction, marker_z, rail_reflection, direction < 0)
        lamp_z = center + (-10. if direction < 0 else 12.)
        mesh_asset("track_streetlamp",(direction*6.37,lamp_z,0),fixtures,
                   math.pi if direction<0 else 0)
        mesh_asset("track_maintenance",(direction*7.9,center+(-8.5 if direction<0 else 13),0),
                   props,math.radians(direction*11))
        reflected_light("Lamp", direction, lamp_z-number_setting(track_source,"LampReflectionOffset"),
                        lamp_reflection, direction > 0)
    cube("Distant bridge parapet",(x,164,.39),(.082,156,.13),metal)
    for row in range(14):
        y=-4+9*row
        if row>2:
            h=7+2.6*((row*7+direction)%6)
            tower_x=x+direction*(4.6+(row%4)*2.4)
            profile=(row+direction)%4
            suffix = "_far" if row >= 7 else ""
            mesh_asset(f"zsr_city_{profile}_{row%2}{suffix}",(tower_x,y,0),facade,
                       0 if direction<0 else math.pi,(5.9,6.7,h))

sky=paint("Distant panorama",(1,1,1),ART/horizon,emissive=True)
mesh=bpy.data.meshes.new("Atmosphere UV")
# Use the shipped world-space panorama mapping rather than mapping the
# entire texture across a fixed rectangle. Cycles does not run URP fog.
framing = (ROOT/"Assets/Scripts/ZSRVisuals.cs").read_text().split('SetVector("_SkyFraming"',1)[1]
values = re.findall(r'new Vector4\(([^)]+)\)',framing)
span, ratio, u, v = (float(n.strip().rstrip('f')) for n in values[int(chapter!=0)].split(','))
span = max(span, (112 * max(390/844, .45) + 16) / min(u, 1-u))
corners=[(-150,175,-155),(150,175,-155),(150,175,155),(-150,175,155)]
mesh.from_pydata(corners,[],[(0,1,2,3)])
layer=mesh.uv_layers.new(name="Panorama")
for i,(x,_,z) in enumerate(corners):
    layer.data[i].uv=(x/span+u,z*ratio/span+v)
for node in sky.node_tree.nodes:
    if node.type=="TEX_IMAGE":
        node.extension="EXTEND"
sky.node_tree.nodes.get("Principled BSDF").inputs["Emission Strength"].default_value=1.18
obj=bpy.data.objects.new("Horizon texture",mesh)
bpy.context.collection.objects.link(obj)
mesh.materials.append(sky)

for depth in (19., 119.):
    mesh_asset("track_checkpoint",(0,depth,0),fixtures)

for depth in (24., 99.):
    mesh_asset("track_chapter_"+landmark,(0,depth,0),props)
    for side in (-1,1):
        x, height, offset = ((5.93,5.32,-.49),(7.25,6.83,-1.63),(6.20,7.07,-1.14))[chapter]
        cube("Chapter lens",(side*x,depth+offset,height),(.59,.055,.13),amber)

def character(name, pos, yaw, scale=1):
    old=set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=str(ART/(name+".fbx")),anim_offset=0)
    parts=set(bpy.data.objects)-old
    rig,=[o for o in parts if o.type=="ARMATURE"]
    skins=[o for o in parts if o.type=="MESH"]
    skin=next((o for o in skins if o.name.endswith("_LOD0")),skins[0])
    for lod in skins:
        if lod != skin: lod.hide_render=True
    skin.data.materials.clear()
    skin.data.materials.append(atlas)
    pivot=bpy.data.objects.new(name+" actor",None)
    bpy.context.collection.objects.link(pivot)
    rig.parent=pivot
    pivot.rotation_euler.z=yaw
    pivot.location=pos
    pivot.scale=(scale,)*3
    return rig, skin

eva,eva_skin=character("Eva",(0,0,0),0)
max_rig,max_skin=character("Max",(0,0,0),0)
max_skin.hide_render=True
if "--boss" in sys.argv:
    boss, _ = character("Boss",(.15,12,0),math.pi,2.6)
    scene.frame_set(141)
    boss_pose = [bone.matrix_basis.copy() for bone in boss.pose.bones]
    boss.animation_data_clear()
    for bone, pose in zip(boss.pose.bones, boss_pose):
        bone.matrix_basis = pose
    warn = paint("Boss strike boundaries",(1,.17,.042),emissive=True)
    for x in (-2.75,3.05):
        cube("Strike boundary",(x,5.50,.026),(.060,12.2,.011),warn)
    cube("Strike boundary near",(.15,-.6,.026),(5.8,.060,.011),warn)
else:
    character("Walker",(-.8,11.4,0),math.pi)
    character("Runner",(2.65,16.7,0),math.pi,.97)
    character("Armored",(-2.7,19.5,0),math.pi,1.14)
    if "--contact-review" in sys.argv:
        character("Brute",(1.85,8.5,0),math.pi,1.22)
# Fit each solid to the same scene metres and centred base as ZSRObstacle.
hazard_source = (ROOT/"Assets/Scripts/ZSRPickupContact.cs").read_text()
def hazard(kind, x, depth, yaw):
    name = ("wreck", "barrier", "spikes", "rubble")[kind]
    key = "_" if kind == 3 else str(kind)
    dims = re.search(rf"{key} => new Vector3\(([^)]+)\)", hazard_source)[1]
    width, height, length = (float(t.strip().rstrip("f")) for t in dims.split(","))
    offsets = (-.5, .5) if kind == 2 else (0,)
    for offset in offsets:
        obj = mesh_asset("track_" + name, (x, depth, 0), fixtures if kind == 0 else props, yaw)
        lo, hi = Vector(obj.bound_box[0]), Vector(obj.bound_box[6])
        obj.scale = tuple(a/b for a,b in zip((width, length, height), hi - lo))
        center = (lo + hi) * .5 * obj.scale
        obj.location += obj.rotation_euler.to_matrix() @ (Vector((offset * width, 0, height * .5)) - center)

    c, s = abs(math.cos(yaw)), abs(math.sin(yaw))
    half_width = len(offsets)*width*.5
    return half_width*c + length*.5*s, depth - (length*.5*c + half_width*s)

hazard(0, 2.9, 13, .13)
trap_width, trap_front = hazard(2, -2.9, 8.5, -.06)
hazard(1, 2.9, 31, .04)
mark = paint("Amber hazard edges",(1,.28,.075),emissive=True)
for side in (-1,1):
    for row in range(3):
        warning = cube("Projected danger stroke",(-2.9+side*.76*trap_width,trap_front-4.76+row*.86,.024),
                       (.059,math.hypot(.30*trap_width,.52),.013),mark)
        warning.rotation_euler.z = side*math.atan2(.30*trap_width,.52)

def alpha_plane(name, center, size, material, uv):
    x,y,z=center
    w,h=(a*.5 for a in size)
    mesh=bpy.data.meshes.new(name)
    mesh.from_pydata([(x-w,y,z-h),(x+w,y,z-h),(x+w,y,z+h),(x-w,y,z+h)],[],[(0,1,2,3)])
    layer=mesh.uv_layers.new(name="Atlas")
    for i,value in enumerate(uv):
        layer.data[i].uv=value
    plane=bpy.data.objects.new(name,mesh)
    bpy.context.collection.objects.link(plane)
    mesh.materials.append(material)


def make_gate(x, y, slot, color):
    for side in (-1,1):
        mesh_asset("track_gate_pylon",(x+side*1.33,y,0),props)
        cube("Head light",(x+side*1.33,y-.201,2.43),(.218,.025,.074),paint("Halo",color,emissive=True))
        cube("Pylon signal",(x+side*1.27,y-.19,1.42),(.06,.04,1.89),paint("Gate signal",color,emissive=True))
    # Follow the luminous chamfer and the two chevrons in ZSRBonusGate.
    edge = paint("Gate chamfer",color,emissive=True)
    for side in (-1,1):
        cube("Inner rail",(x+side*.981,y-.036,.855),(.05,.024,1.47),edge)
        cut = cube("Bevel",(x+side*.798,y-.036,1.77),(.052,.026,.51),edge)
        cut.rotation_euler.y = -side*.806
        for z in (.70,1.13):
            tick = cube("Veil chevron",(x+side*.207,y-.041,z-.158),(.089,.035,.54),edge)
            tick.rotation_euler.y = -side*.93
    cube("Inner cap",(x,y-.036,1.945),(1.24,.024,.052),edge)
    veil=paint("Gate veil",color,emissive=True)
    nodes,links=veil.node_tree.nodes,veil.node_tree.links
    output=nodes.get("Material Output")
    transparent=nodes.new("ShaderNodeBsdfTransparent")
    mixed=nodes.new("ShaderNodeMixShader")
    mixed.inputs[0].default_value=.12
    links.new(transparent.outputs[0],mixed.inputs[1])
    links.new(nodes.get("Principled BSDF").outputs[0],mixed.inputs[2])
    links.new(mixed.outputs[0],output.inputs[0])
    full_uv=((0,0),(1,0),(1,1),(0,1))
    alpha_plane("Veil",(x,y-.015,1.26),(2.38,2.28),veil,full_uv)

    plaque=paint("Gate label atlas",(1,1,1),ART/"TrackGateLabels.png",emissive=True)
    nodes,links=plaque.node_tree.nodes,plaque.node_tree.links
    tex=next(node for node in nodes if node.type=="TEX_IMAGE")
    transparent=nodes.new("ShaderNodeBsdfTransparent")
    mixed=nodes.new("ShaderNodeMixShader")
    links.new(tex.outputs["Alpha"],mixed.inputs[0])
    links.new(transparent.outputs[0],mixed.inputs[1])
    links.new(nodes.get("Principled BSDF").outputs[0],mixed.inputs[2])
    links.new(mixed.outputs[0],nodes.get("Material Output").inputs[0])
    col,row=slot%2,slot//2
    uv=tuple(((col+u)*.5,1-(row+1-v)*.125) for u,v in full_uv)
    alpha_plane("Bonus plaque",(x,y-.26,2.65),(2.42,1.20),plaque,uv)


# Field previews use the same event width, depth and chevron layout as
# ZSRFieldEvents and ZSRDangerZone. Cycles approximates the URP shader.
rescue, breach = "--rescue" in sys.argv, "--breach" in sys.argv
if rescue or breach:
    make_gate(-2.5,22,6,(1,.22,.13))
    make_gate(2.5,22,10,(.19,.74,1))
    x, y = 2.45, 5.6
    ink = paint("Route ink",(.16,1,.48) if rescue else (1,.18,.05),emissive=True)
    for side in (-1,1):
        cube("Boundary",(x+1.23*side,y,.048),(.05,3.8,.008),ink)
        cube("Boundary",(x,y+1.88*side,.048),(2.5,.05,.008),ink)
        for row in (-1,0,1):
            for tip in (-1,1):
                line = cube("Direction",(x+side*(.5075 if rescue else .7425),
                    y+row*3.8/3+tip*3.8/12,.05),(.085,.735,.008),ink)
                line.rotation_euler.z = tip*side*(-1 if rescue else 1)*math.atan2(.375,3.8/6)
    if rescue:
        cube("Beacon housing",(x,y,1.3),(.9,.075,.9),metal)
        cube("Aid",(x,y-.05,1.3),(.7,.042,.17),ink)
        cube("Aid",(x,y-.05,1.3),(.17,.042,.7),ink)
    else:
        bpy.ops.mesh.primitive_cylinder_add(radius=1,depth=.028,location=(x,y,.016))
        pit = bpy.context.object
        pit.scale=(1.2,1.775,1)
        pit.data.materials.append(paint("Breach",(.005,.004,.008)))
        rubble = paint("Broken road",(.16,.15,.13))
        for i in range(9):
            a = i*math.tau/9
            block = cube("Debris",(x+1.02*math.cos(a),y+1.68*math.sin(a),.05),(.42,.32,.17),rubble)
            block.rotation_euler.z = math.radians(i*37)
else:
    make_gate(-2.5,22,0,(1,.35,.06))
    make_gate(2.5,22,3,(.08,.9,.43))

if walking and "--boss" not in sys.argv:
    for name, position in (("Walker", (-1.5, 10.3, 0)), ("Runner", (2.1, 13.1, 0)), ("Toxic", (.05, 14.5, 0))):
        rig = bpy.data.objects.get(name + " actor")
        if rig is None:
            rig, _ = character(name, position, math.pi)
            rig = rig.parent
        rig.location = position
    # Keep the infected in their existing gait while the hero switches to the
    # independently authored hero-only walking range.
    for name in ("Walker", "Runner", "Armored", "Toxic"):
        for rig in bpy.data.objects.get(name + " actor").children:
            if rig.type != "ARMATURE":
                continue
            scene.frame_set(41)
            pose = [bone.matrix_basis.copy() for bone in rig.pose.bones]
            rig.animation_data_clear()
            for bone, matrix in zip(rig.pose.bones, pose):
                bone.matrix_basis = matrix
scene.frame_set(hero_frame)
bpy.context.view_layer.update()
active_hero=max_rig if "--max" in sys.argv else eva
if "--max" in sys.argv:
    max_skin.hide_render=False
    eva_skin.hide_render=True
grip=active_hero.matrix_world@active_hero.pose.bones["WeaponGrip"].head
forward=active_hero.matrix_world@active_hero.pose.bones["WeaponForward"].head-grip
gun_yaw=math.atan2(-forward.x,forward.y)
for part in ("lux_weapon_rifle", "lux_weapon_rifle_steel"):
    weapon = mesh_asset(part,grip+Vector((0,0,.065)),metal,gun_yaw)
    weapon.scale = (.51,)*3

if "--combat" in sys.argv:
    mesh_asset("combat_drone",(-.65,1.48,2.31),combat)
    for x in (-1,1):
        for y in (-1,1):
            mesh_asset("combat_rotor",(-.65+x*.45,1.48+y*.38,2.418),combat,(x+y)*.42)
    beacon=paint("Drone lamps",(.1,.70,1),emissive=True)
    cube("Rear beacon",(-.65,1.131,2.327),(.19,.022,.032),beacon)
    cube("Port beacon",(-1.10,.987,2.34),(.058,.026,.038),beacon)
    grenade=mesh_asset("combat_grenade",(.91,5.6,2.40),combat,.2)
    grenade.rotation_euler.x=.72
    fuse=paint("Grenade fuse",(1,.43,.1),emissive=True)
    cube("Fuse",(.91,5.55,2.49),(.045,.045,.037),fuse)
    for i in range(4):
        t=i/4
        cube("Grenade flight trace",(.87-.56*t,5.4-1.44*t,2.39-.36*t),
             (.065-.047*t,.22-.12*t,.049-.031*t),fuse)

if "--aircraft" in sys.argv:
    # Freeze one approach pose with the same handedness as the game.
    t=.36
    fall=1-t
    body=mesh_asset("track_rescue_aircraft",(2.45-5*t,9+1.5*t,8*(1-fall*fall)+.76),props)
    body.rotation_mode="ZXY"
    body.rotation_euler=tuple(map(math.radians,(-7-17*fall,8+51*fall*fall,-36+54*fall)))
    hub=mesh_asset("track_rescue_rotor",(0,0,1.04),props,.54)
    hub.parent=body

bpy.ops.object.camera_add()
scene.camera=bpy.context.object
scene.camera.data.sensor_fit="VERTICAL"
scene.camera.data.clip_end=230
scene.render.resolution_percentage=100

def frame_camera(hero_x, width, height):
    cam=scene.camera
    cam.location=(hero_x*camera_setting("Follow"),camera_setting("Depth"),camera_setting("Height"))
    focus=Vector((hero_x*camera_setting("Lead"),camera_setting("LookDepth"),camera_setting("LookHeight")))
    cam.rotation_euler=(focus-cam.location).to_track_quat("-Z","Y").to_euler()
    fov = camera_setting("Fov")
    if walking:
        fov += (number_setting(PACE_SOURCE, "WalkScale") - 1) * camera_setting("PaceFov")
    widening=max(1,camera_setting("ReferenceAspect")/(width/height))
    cam.data.angle_y=2*math.atan(math.tan(math.radians(fov)/2)*widening)
    scene.render.resolution_x,scene.render.resolution_y=width,height
    bpy.context.view_layer.update()


def check_framing():
    # Project all the actual vertices as before. Cache world positions
    # once per evaluated pose. Camera changes do not deform the skeleton.
    import numpy as np
    lane_limit=number_setting(GAME_SOURCE,"RunLaneLimit")
    for name,rig,skin in (("Eva",eva,eva_skin),("Max",max_rig,max_skin)):
        frames = range(219,290,4) if walking else range(1,97,4)
        rig.parent.location.x=0.
        poses=[]
        for frame in frames:
            scene.frame_set(frame)
            evaluated=skin.evaluated_get(bpy.context.evaluated_depsgraph_get())
            vertices=evaluated.data.vertices
            xyz=np.ones((len(vertices),4))
            coords=np.empty(len(vertices)*3,dtype=np.float32)
            vertices.foreach_get("co",coords)
            xyz[:,:3]=coords.reshape(-1,3)
            poses.append(xyz @ np.array(evaluated.matrix_world).T)
        world=np.concatenate(poses)
        for width,height in ((390,844),(1080,2400),(1080,2640)):
            for hero_x in (-lane_limit,0,lane_limit):
                frame_camera(hero_x,width,height)
                camera=scene.camera
                proj=camera.calc_matrix_camera(bpy.context.evaluated_depsgraph_get(),x=width,y=height)
                matrix=np.array(proj @ camera.matrix_world.inverted())
                offset=matrix[:,0]*hero_x
                clip=world @ matrix.T + offset
                assert (clip[:,3]>0).all()
                screen=.5+.5*clip[:,:2]/clip[:,3,None]
                left,low=screen.min(axis=0)
                right,high=screen.max(axis=0)
                # Cross-check the camera transform against Blender itself.
                for i in (0,len(screen)//2,len(screen)-1):
                    sample=Vector((world[i,0]+hero_x,world[i,1],world[i,2]))
                    point=world_to_camera_view(scene,camera,sample)
                    assert max(abs(screen[i,0]-point.x),abs(screen[i,1]-point.y))<1e-5
                assert .015<left<right<.985 and .15<low<high<.70,(width,height,hero_x,left,right,low,high)
                assert .18<high-low<.36,(high-low)
                viewing_depth=16 if hero_x==0 else 20
                edges=[world_to_camera_view(scene,scene.camera,Vector((x,viewing_depth,.72))).x
                       for x in (-RAIL_OFFSET,RAIL_OFFSET)]
                assert .01<edges[0]<edges[1]<.99,(width,height,hero_x,edges)
                print(f"FRAME CHECK {name} {width}x{height} x={hero_x:+.1f}: "
                      f"silhouette x={left:.3f}..{right:.3f} y={low:.3f}..{high:.3f}, "
                      f"rails at {viewing_depth}m={edges[0]:.3f}..{edges[1]:.3f}.",flush=True)


check_framing()
if "--check-only" in sys.argv:
    sys.exit(0)
eva.parent.location.x=0
max_rig.parent.location.x=0
scene.frame_set(hero_frame)
frame_camera(0,390,844)

def sun(rotation, energy, color):
    bpy.ops.object.light_add(type="SUN",rotation=tuple(map(math.radians,rotation)))
    lamp=bpy.context.object
    lamp.data.energy=energy;lamp.data.color=color;lamp.data.angle=.07

def unity_sun(pitch,yaw,energy,color):
    # Convert Unity's directional forward ray (Y-up) into Blender Z-up.
    pitch,yaw=math.radians(pitch),math.radians(yaw)
    direction=Vector((math.sin(yaw)*math.cos(pitch),math.cos(yaw)*math.cos(pitch),-math.sin(pitch)))
    bpy.ops.object.light_add(type='SUN')
    lamp=bpy.context.object;lamp.rotation_euler=direction.to_track_quat('-Z','Y').to_euler()
    lamp.data.energy=energy;lamp.data.color=color;lamp.data.angle=.07

# WreckFire is a particle system in Unity. Only preview its local spill.
bpy.ops.object.light_add(type="POINT", location=(3.02,11.43,1.55))
bonnet=bpy.context.object.data
bonnet.energy=155
bonnet.color=(1,.31,.06)
bonnet.shadow_soft_size=.7
unity_sun(29,-136,1.45 if chapter==1 else 1.36,sun_key)
unity_sun(31,27,1.10,(.72,.76,.91) if chapter==1 else (.53,.70,1.))
scene.world=bpy.data.worlds.new("Blue hour")
scene.world.use_nodes=True
background=scene.world.node_tree.nodes.get("Background")
background.inputs[0].default_value=(*sky_color,1)
background.inputs[1].default_value=.60
scene.render.engine="CYCLES"
# Avoid coloured speckle from small emissive signs on wet pavement.
scene.cycles.sample_clamp_indirect=1.5
scene.cycles.max_bounces=4
scene.cycles.diffuse_bounces=2
scene.cycles.glossy_bounces=2
scene.cycles.use_adaptive_sampling=True
scene.cycles.samples = int(sys.argv[sys.argv.index('--samples')+1]) if '--samples' in sys.argv else 64
scene.cycles.use_denoising = False
scene.render.filepath=str(OUT)
bpy.ops.render.render(write_still=True)
