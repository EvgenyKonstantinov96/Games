"""Render original fictional inventory weapon portraits with Blender.

Run with Blender, e.g. blender -b --python Tools/Art/render_arsenal_cards.py.
The accepted Artwork/Weapons illustrations are deliberately left untouched.
The portrait-only meshes refine the silhouettes beyond the lightweight combat
LODs. They are original non-branded visual props, not functional specifications.
These are studio asset renders, not screenshots of Unity gameplay.
"""
import math
from pathlib import Path

import bpy
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[2]
DEST = ROOT / "Assets/Resources/UI/Arsenal"
DEST.mkdir(parents=True, exist_ok=True)


def material(name, color, metallic, roughness, grain=0.0, longitudinal=False):
    result = bpy.data.materials.new(name)
    result.use_nodes = True
    nodes = result.node_tree.nodes
    shader = nodes.get("Principled BSDF")
    shader.inputs["Base Color"].default_value = (*color, 1)
    shader.inputs["Metallic"].default_value = metallic
    shader.inputs["Roughness"].default_value = roughness
    if grain:
        links = result.node_tree.links
        coordinates = nodes.new("ShaderNodeTexCoord")
        mapping = nodes.new("ShaderNodeVectorMath")
        mapping.operation = "MULTIPLY"
        mapping.inputs[1].default_value = (.20, 2.4, 3.8) if longitudinal else (1, 1, 1)
        links.new(coordinates.outputs["Object"], mapping.inputs[0])
        noise = nodes.new("ShaderNodeTexNoise")
        noise.inputs["Scale"].default_value = 95 if longitudinal else 150
        noise.inputs["Detail"].default_value = 2.5
        links.new(mapping.outputs["Vector"], noise.inputs["Vector"])
        bump = nodes.new("ShaderNodeBump")
        bump.inputs["Strength"].default_value = grain
        bump.inputs["Distance"].default_value = .0015
        links.new(noise.outputs["Fac"], bump.inputs["Height"])
        links.new(bump.outputs["Normal"], shader.inputs["Normal"])

        # A mild surface variation reads as brushed metal, polymer or grain
        # at menu scale without drawing speckles across the silhouette.
        tone = nodes.new("ShaderNodeValToRGB")
        tone.color_ramp.elements[0].position = .22
        tone.color_ramp.elements[0].color = (*(c * (.63 if longitudinal else .83) for c in color), 1)
        tone.color_ramp.elements[1].position = .80
        tone.color_ramp.elements[1].color = (*(c * (1.38 if longitudinal else 1.16) for c in color), 1)
        links.new(noise.outputs["Fac"], tone.inputs["Fac"])
        links.new(tone.outputs["Color"], shader.inputs["Base Color"])
    return result


def bolt(name, center, radius, mat):
    # Tiny sealed receiver fasteners are part of this original inventory portrait.
    bpy.ops.mesh.primitive_cylinder_add(vertices=16, radius=radius, depth=.006,
                                      location=center, rotation=(math.pi / 2, 0, 0))
    obj = bpy.context.object
    obj.name = name
    obj.data.materials.append(mat)
    bevel = obj.modifiers.new("Rounded fastener edge", "BEVEL")
    bevel.width = .0015
    bevel.segments = 2


def block(name, center, size, mat, radius=.005):
    bpy.ops.mesh.primitive_cube_add(size=1, location=center)
    obj = bpy.context.object
    obj.name = name
    obj.dimensions = size
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    obj.data.materials.append(mat)
    bevel = obj.modifiers.new("Soft manufactured edges", "BEVEL")
    bevel.width, bevel.segments = radius, 3
    obj.modifiers.new("Weighted face normals", "WEIGHTED_NORMAL")
    return obj


def stroke(name, points, width, mat):
    curve = bpy.data.curves.new(name, "CURVE")
    curve.dimensions = "3D"
    curve.bevel_depth, curve.bevel_resolution = width, 3
    spline = curve.splines.new("POLY")
    spline.points.add(len(points)-1)
    for point, position in zip(spline.points, points):
        point.co = (position[0],0,position[1],1) if len(position)==2 else (*position,1)
    obj = bpy.data.objects.new(name, curve)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(mat)


def profile(name, outline, width, mat):
    # A shaped side silhouette, extruded in depth and rounded for studio lighting.
    count = len(outline)
    vertices = [(x, y, z) for y in (-width, width) for x, z in outline]
    faces = [list(reversed(range(count))), list(range(count, 2*count))]
    faces += [[i, (i+1)%count, (i+1)%count+count, i+count] for i in range(count)]
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vertices, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(mat)
    bevel = obj.modifiers.new("Rounded silhouette edges", "BEVEL")
    bevel.width, bevel.segments = .007, 4
    obj.modifiers.new("Weighted studio normals", "WEIGHTED_NORMAL")
    return obj


def barrel(name, x0, x1, y, z, radius, mat):
    bpy.ops.mesh.primitive_cylinder_add(vertices=40, radius=radius, depth=x1-x0,
                                      location=((x0+x1)/2,y,z), rotation=(0,math.pi/2,0))
    obj = bpy.context.object
    obj.name = name
    obj.data.materials.append(mat)
    bevel = obj.modifiers.new("Machined end radius", "BEVEL")
    bevel.width, bevel.segments = .002, 2
    obj.modifiers.new("Weighted cylindrical normals", "WEIGHTED_NORMAL")
    return obj


def portrait(key, housing, steel, rubber, detail):
    first = set(bpy.context.scene.objects)
    if key == "pistol":
        profile("Slim steel slide", [(-.23,.055),(-.23,.135),(-.20,.157),(.32,.157),
                (.39,.13),(.39,.058)], .042, steel)
        profile("Contoured polymer frame", [(-.23,.045),(-.20,-.010),(-.12,-.020),
                (-.19,-.255),(-.17,-.278),(-.075,-.29),(-.045,-.265),(.015,-.045),
                (.32,-.025),(.345,.045)], .038, housing)
        # A separate grip inset follows the swept grip, avoiding a rectangular stick.
        profile("Ergonomic rubber grip panel", [(-.125,-.055),(-.055,-.065),
                (-.10,-.248),(-.166,-.235)], .042, rubber)
        stroke("Trigger guard", [(-.01,-.035),(.14,-.035),(.145,-.113),
               (.12,-.14),(.015,-.143),(-.05,-.10)], .010, housing)
        stroke("Curved trigger", [(.052,-.038),(.04,-.085),(.065,-.104)], .006, steel)
        for i in range(7):
            block("Slide grasp recess", (-.205+i*.017,-.044,.092), (.006,.004,.065), rubber,.002)
        block("Slide flat machined facet", (.16,-.044,.092), (.22,.004,.031), steel,.006)
        block("Rear sight", (-.19,0,.169), (.026,.055,.022), rubber,.003)
        block("Front sight", (.32,0,.170), (.019,.016,.023), rubber,.003)
        barrel("Dark recessed muzzle", .389,.391,0,.094,.023,rubber)
        bolt("Grip pin",(-.11,-.047,-.135),.007,detail)
        bolt("Frame takedown pin",(-.065,-.044,.018),.008,detail)
    elif key in ("rifle", "shotgun"):
        if key == "rifle":
            profile("Shaped upper receiver", [(-.30,-.045),(-.30,.095),(-.25,.125),
                   (.22,.125),(.28,.089),(.27,-.015),(.14,-.065),(-.14,-.06)], .050, housing)
            profile("Swept pistol grip", [(-.16,-.04),(-.072,-.055),(-.13,-.245),
                   (-.225,-.22)], .034,rubber)
            profile("Curved magazine", [(.045,-.045),(.15,-.045),(.18,-.16),
                   (.235,-.275),(.17,-.31),(.105,-.275),(.068,-.16)], .037,housing)
            barrel("Stock buffer tube",-.61,-.27,0,.057,.024,steel)
            profile("Adjustable shoulder stock", [(-.72,.11),(-.69,.13),(-.41,.10),
                   (-.46,.025),(-.61,-.075),(-.72,-.105)], .043,housing)
            block("Rubber shoulder pad",(-.723,0,.004),(.020,.091,.216),rubber,.008)
            profile("Slim vented handguard",[(.25,-.026),(.25,.105),(.58,.105),
                    (.65,.071),(.65,-.013)],.046,housing)
            barrel("Rifle barrel",.63,1.02,0,.045,.019,steel)
            barrel("Muzzle device",1.01,1.08,0,.045,.028,housing)
            barrel("Muzzle dark opening",1.079,1.081,0,.045,.017,rubber)
            for i in range(6):
                block("Handguard recessed vents",(.29+i*.054,-.048,.055),(.030,.005,.021),rubber,.004)
            for i in range(7):
                block("Top rail teeth",(-.23+i*.067,0,.139),(.035,.050,.015),steel,.002)
            block("Front sight blade",(.62,0,.123),(.018,.021,.065),rubber,.003)
            block("Rear sight body",(-.21,0,.164),(.048,.039,.037),rubber,.004)
            stroke("Trigger guard",[(-.075,-.055),(.035,-.055),(.024,-.128),(-.09,-.13),(-.125,-.09)],.009,housing)
            stroke("Trigger",[(-.017,-.06),(-.025,-.104),(-.004,-.11)],.005,steel)
        else:
            wood=material("Oiled walnut stock",(.18,.062,.025),.02,.37,.11, longitudinal=True)
            profile("Walnut shoulder stock",[(-.77,.105),(-.70,.126),(-.30,.071),
                   (-.23,.036),(-.31,-.025),(-.44,-.072),(-.76,-.14)],.047,wood)
            profile("Walnut grip neck",[(-.33,.04),(-.20,.025),(-.265,-.156),(-.35,-.135)],.034,wood)
            block("Recoil pad",(-.77,0,-.013),(.023,.102,.247),rubber,.008)
            profile("Tapered steel receiver",[(-.27,-.035),(-.27,.094),(-.22,.13),
                   (.22,.13),(.27,.079),(.23,-.025)],.049,housing)
            barrel("Shotgun barrel",.18,1.20,0,.076,.022,steel)
            barrel("Magazine tube",.20,.88,0,.013,.024,housing)
            profile("Walnut fore-end",[(.30,-.035),(.30,.056),(.65,.056),
                    (.68,.02),(.66,-.045),(.34,-.05)],.055,wood)
            for i in range(8):
                block("Fore-end grip cuts",(.33+i*.042,-.057,.001),(.008,.004,.068),rubber,.002)
            block("Side loading recess",(.09,-.051,.071),(.17,.004,.040),rubber,.007)
            block("Front bead sight",(1.13,0,.105),(.018,.012,.014),detail,.004)
            stroke("Shotgun trigger guard",[(-.20,-.03),(-.065,-.03),(-.055,-.112),(-.18,-.128),(-.25,-.07)],.009,housing)
            stroke("Trigger",[(-.13,-.03),(-.15,-.08),(-.12,-.095)],.005,steel)
        for x in (-.18,.01):
            bolt("Receiver retaining pin",(x,-.053,.040),.007,detail)
    else:
        profile("Rotary motor body",[(-.44,-.105),(-.47,.10),(-.40,.17),(.10,.17),
                (.22,.11),(.22,-.09),(.12,-.13),(-.37,-.13)],.116,housing)
        block("Motor side service plate",(-.14,-.122,.023),(.42,.010,.20),steel,.018)
        for i in range(7):
            block("Motor cooling recess",(-.32+i*.056,-.13,.061),(.020,.007,.08),rubber,.004)
        for angle in range(6):
            a=angle*math.tau/6
            y,z=.091*math.cos(a),.04+.091*math.sin(a)
            barrel("Rotary barrel",.15,1.03,y,z,.022,steel)
            barrel("Dark muzzle",1.029,1.032,y,z,.013,rubber)
        barrel("Rear barrel support",.21,.26,0,.04,.132,housing)
        barrel("Front barrel support",.87,.91,0,.04,.128,housing)
        stroke("Upper carrying handle",[(-.30,0,.16),(-.27,0,.27),(.02,0,.27),(.06,0,.16)],.021,rubber)
        profile("Rear control grip",[(-.38,-.09),(-.27,-.10),(-.32,-.29),(-.41,-.26)],.034,rubber)
        block("Ammunition feed housing",(-.03,-.17,-.10),(.25,.10,.10),rubber,.015)
        for x in (-.30,.07):
            bolt("Service plate screw",(x,-.134,-.037),.009,detail)
    return [obj for obj in bpy.context.scene.objects if obj not in first and obj.type in ("MESH","CURVE")]


def area(name, location, energy, color, size, target):
    light = bpy.data.lights.new(name, "AREA")
    light.energy, light.color, light.shape, light.size = energy, color, "DISK", size
    obj = bpy.data.objects.new(name, light)
    bpy.context.collection.objects.link(obj)
    obj.location = location
    obj.rotation_euler = (Vector(target) - obj.location).to_track_quat("-Z", "Y").to_euler()


for key in ("pistol", "rifle", "shotgun", "minigun"):
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete(use_global=False)
    for collection in (bpy.data.meshes, bpy.data.materials, bpy.data.lights, bpy.data.cameras):
        for item in list(collection):
            if item.users == 0:
                collection.remove(item)

    housing_color = {
        "pistol": (.034, .047, .054), "rifle": (.053, .067, .055),
        "shotgun": (.044, .052, .063), "minigun": (.062, .069, .074),
    }[key]
    housing = material("Matte housing", housing_color, .30, .35, .10)
    steel = material("Satin machined steel", (.16, .19, .23), .80, .28, .065, longitudinal=True)
    detail = material("Receiver fasteners", (.30, .34, .35), .86, .22)
    rubber = material("Black rubber inserts", (.010, .015, .020), .06, .48, .30)
    objects = portrait(key,housing,steel,rubber,detail)
    bpy.context.view_layer.update()
    bounds = [obj.matrix_world @ Vector(v) for obj in objects for v in obj.bound_box]
    low = Vector(tuple(min(v[i] for v in bounds) for i in range(3)))
    high = Vector(tuple(max(v[i] for v in bounds) for i in range(3)))
    target = (low + high) * .5
    target.z += .01
    width = high.x - low.x
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 96
    # Debian's headless Blender build can lack OpenImageDenoise.
    scene.cycles.use_denoising = False
    scene.cycles.seed = 3801
    scene.render.resolution_x, scene.render.resolution_y = 1200, 520
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.film_transparent = True
    scene.world.use_nodes = True
    scene.world.node_tree.nodes.get("Background").inputs["Color"].default_value = (.20, .25, .32, 1)
    scene.world.node_tree.nodes.get("Background").inputs["Strength"].default_value = .42
    scene.view_settings.view_transform = "AgX"
    area("Soft neutral studio key", target + Vector((-.8, -2.2, 2.6)), 255, (.89, .94, 1), 2.8, target)
    area("Warm upper edge", target + Vector((.6, 1.2, 1.8)), 225, (1, .72, .46), 1.75, target)
    area("Front shape fill", target + Vector((1.5, -1.6, .6)), 150, (.61, .79, 1), 2.25, target)
    area("Low soft bounce", target + Vector((0, -1.6, -1.2)), 26, (.75, .83, 1), 2.5, target)
    data = bpy.data.cameras.new("Arsenal product camera")
    camera = bpy.data.objects.new("Arsenal product camera", data)
    bpy.context.collection.objects.link(camera)
    camera.location = target + Vector((1.15, -4.5, 1.32))
    camera.rotation_euler = (target - camera.location).to_track_quat("-Z", "Y").to_euler()
    data.type = "ORTHO"
    # Frame the full evaluated silhouette in camera space after yaw and tilt.
    # The long silhouettes fill the card width. The compact pistol uses height.
    right, up = (camera.rotation_euler.to_matrix() @ axis for axis in (Vector((1, 0, 0)), Vector((0, 1, 0))))
    projected_x = [right.dot(v - target) for v in bounds]
    projected_y = [up.dot(v - target) for v in bounds]
    camera.location += right * ((max(projected_x) + min(projected_x)) * .5)
    camera.location += up * ((max(projected_y) + min(projected_y)) * .5)
    data.ortho_scale = 1.14 * max(max(projected_x) - min(projected_x),
                                   (max(projected_y) - min(projected_y)) * 1200 / 520)
    scene.camera = camera
    scene.render.filepath = str(DEST / (key + ".png"))
    bpy.ops.render.render(write_still=True)
    print("ARSENAL PORTRAIT:", key, "1200x520 RGBA; portrait bounds", tuple(low), tuple(high))
