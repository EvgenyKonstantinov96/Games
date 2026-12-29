"""Authored infected clothing, security armor and surface-bound mutation detail.

Every class keeps the fitted MakeHuman body and the existing deforming rig.
Additional flesh/keratin is sampled from that anatomy; primitive decorations do
not stand in for a body, a shoulder or a muscle.
"""
import math
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from character_hardware import buckle
from infected_surface import clamp_reduced_uvs, distress_garment, fitted_relief, mixed_weights, projected_ribbon, shell_patch, surface


def fitted_bib(actor, width, bottom, top, tile, stand_off=0.):
    """Thick garment/vest panel fitted to source chest triangles, including edges."""
    field = surface(actor)
    first = len(actor.vertices)
    nu, nv = 10, 7
    torso_only = actor.name == 'Armored'
    for layer in range(2):
        for j in range(nv + 1):
            t = j / nv
            for i in range(nu + 1):
                u = i / nu * 2 - 1
                # Neck relief and clipped lower corners keep a real torso
                # silhouette, rather than a flat rectangle in front of it.
                span = width * (1 - .13 * t - .08 * (1 - t) ** 5)
                z = actor.h * (bottom + (top - bottom) * t)
                z -= .027 * (1 - u * u) * t ** 7
                z += .014 * abs(u) ** 6 * (1 - t) ** 6
                if torso_only:
                    span = min(span, field.torso_halfwidth(z) * .88)
                x = u * span
                p, normal, weights = field.sample(x, z, torso=torso_only)
                if torso_only:
                    weights = mixed_weights((({bone: weight for bone, weight in weights.items()
                                               if bone in ('Chest', 'Spine', 'Pelvis')}, 1.),))
                p += normal * (stand_off + ((.031 + .010 * math.sin(math.pi * t) * (1 - u * u)) if layer == 0 else .012))
                actor.vertices.append(tuple(p))
                actor.weights.append(weights)
    count = (nu + 1) * (nv + 1)
    for layer in range(2):
        for j in range(nv):
            for i in range(nu):
                a = first + layer * count + j * (nu + 1) + i
                face = (a, a + 1, a + nu + 2, a + nu + 1)
                coords = ((i / nu, j / nv), ((i + 1) / nu, j / nv),
                          ((i + 1) / nu, (j + 1) / nv), (i / nu, (j + 1) / nv))
                actor.faces.append(face[::-1] if layer == 0 else face)
                actor.tiles.append((tile, coords[::-1] if layer == 0 else coords))
    border = list(range(nu + 1)) + [j * (nu + 1) + nu for j in range(1, nv + 1)]
    border += [nv * (nu + 1) + i for i in range(nu - 1, -1, -1)]
    border += [j * (nu + 1) for j in range(nv - 1, 0, -1)]
    for a, b in zip(border, border[1:] + border[:1]):
        actor.faces.append((first + a, first + b, first + b + count, first + a + count))
        actor.tiles.append((3, ((0, 0), (1, 0), (1, 1), (0, 1))))


def tank_harness(actor):
    h = actor.h
    fitted_bib(actor, .205, .555, .711, 20)
    field = surface(actor)
    for sign, upper in ((-1, .832), (1, .766)):
        path = [(sign * (.132 + .020 * t), h * (.58 + (upper - .58) * t)) for t in (0, .26, .56, .82, 1)]
        projected_ribbon(actor, path, .021, 20, offset=.029)
        projected_ribbon(actor, [(x + sign * .014, z) for x, z in path], .0017, 18, offset=.032)
        p, normal, _ = field.sample(sign * .143, h * .701)
        actor.panel(p + normal * .042, (.050, .014, .061), 4, 'Chest')
    # A distinct bib pocket with thick stitched opening, not a floating full vest.
    z = h * .649
    p, normal, _ = field.sample(-.032, z)
    actor.panel(p + normal * .051, (.133, .013, .091), 20, 'Chest', -.06)
    projected_ribbon(actor, [(-.094, z + .046), (-.03, z + .047), (.032, z + .044)],
                     .003, 18, offset=.063)


def _scar(actor, x, z, length=.095, width=.006, diagonal=.03, front=True, on_details=False):
    path = [(x - diagonal * .45, z + length * .50), (x + diagonal * .12, z + length * .24),
            (x - diagonal * .08, z + length * .02), (x + diagonal * .53, z - length * .24),
            (x + diagonal * .40, z - length * .50)]
    projected_ribbon(actor, path, width, 17, front, .004, rim=True, on_details=on_details)


def _claws(actor):
    for side, _ in (('L', -1), ('R', 1)):
        for digit in range(1, 6):
            key = f'Finger{digit}Tip{side}'
            a, b, _ = actor.bones[key]
            direction = (b - a).normalized()
            reach = .052 if actor.name == 'Boss' else .028
            actor.surface(b - direction * .007, b + direction * reach + Vector((0, .008, -.006)),
                          [(0, .009, .007), (.28, .008, .006), (.76, .004, .003), (1, .0007, .0007)],
                          19, key, 8)


def _shape_infection(actor, regions):
    """Displace continuous skin and existing cloth with the same local sculpt."""
    regions = [(Vector(center), radii, Vector(lift)) for center, radii, lift in regions]

    def deform(point):
        source = Vector(point)
        result = source.copy()
        for center, radii, lift in regions:
            delta = source - center
            edge = sum((delta[i] / radii[i]) ** 2 for i in range(3))
            if edge < 1:
                result += lift * (1 - edge) ** 2
        return result

    actor.vertices[:] = [tuple(deform(point)) for point in actor.vertices]
    actor.body.geometry = {index: deform(point) for index, point in actor.body.geometry.items()}


def _restraint_strap(actor, path, width, front):
    """Fitted torn webbing with folded edges and blended torso weights."""
    field = surface(actor)
    first = len(actor.vertices)
    cross = (-1., -.80, .80, 1.)
    for j, (x, z) in enumerate(path):
        a = Vector(path[max(0, j - 1)])
        b = Vector(path[min(len(path) - 1, j + 1)])
        tangent = (b - a).normalized()
        transverse = Vector((tangent.y, -tangent.x))
        taper = .76 if j in (0, len(path) - 1) else 1.
        for k, side in enumerate(cross):
            q = Vector((x, z)) + transverse * (side * width * taper)
            point, normal, weights = field.sample(q.x, q.y, front, torso=True)
            lift = .013 if k in (0, 3) else .022
            actor.vertices.append(tuple(point + normal * lift))
            actor.weights.append(weights)
    for j in range(len(path) - 1):
        for k in range(3):
            a = first + j * 4 + k
            face = (a, a + 1, a + 5, a + 4)
            uv = ((0, .1), (1, .1), (1, .9), (0, .9))
            actor.faces.append(face[::-1] if front else face)
            actor.tiles.append((20 if k == 1 else 23, uv[::-1] if front else uv))


def append_fitted_helmet(actor):
    from makehuman_body import append_reduced
    body = actor.body
    eye = body.joint('l-eye')
    cutoff = eye.z + .013
    scalp = [i for i, p in body.geometry.items() if p.z > cutoff]
    center = sum((body.geometry[i] for i in scalp), Vector()) / len(scalp)
    points = {i: body.geometry[i] + (body.geometry[i] - center) * .115 + Vector((0, 0, .020)) for i in scalp}
    faces, used = [], set()
    for face in body.faces:
        ids = [i for i, _ in face]
        if all(i in points for i in ids):
            faces.append(ids)
            used.update(ids)
    ordered = sorted(used)
    remap = {index: i for i, index in enumerate(ordered)}
    geometry = [(tuple(remap[i] for i in face),
                 tuple((max(.03, min(.97, .5 + points[i].x * 3)),
                        max(.03, min(.97, .5 + (points[i].z - cutoff) * 3))) for i in face)) for face in faces]
    first_face = len(actor.faces)
    append_reduced(actor, 'Fitted ballistic security helmet', [points[i] for i in ordered], geometry,
                   [4] * len(geometry), [{'Head': 1.} for _ in ordered], .60)
    clamp_reduced_uvs(actor, first_face)
    # Segmented helmet rim has a shallow peak and rounded temple protection.
    # It follows the real forehead surface all the way to the outer brows.
    path = [(-.103, cutoff + .006), (-.074, cutoff - .003), (-.034, cutoff - .005),
            (.012, cutoff - .004), (.059, cutoff - .003), (.102, cutoff + .005)]
    projected_ribbon(actor, path, .013, 3, offset=.035)
    projected_ribbon(actor, [(x, z + .008) for x, z in path], .004, 23, offset=.037)
    for x in (-.094, .094):
        p, n, _ = surface(actor).sample(x, cutoff + .050)
        actor.panel(p + n * .026, (.023, .009, .019), 23, 'Head')
    # A fitted chin strap follows jaw landmarks instead of crossing empty air.
    mouth = body.joint('mouth')
    for sign in (-1, 1):
        projected_ribbon(actor, [(sign * .103, cutoff), (sign * .096, mouth.z + .021),
                                 (sign * .068, mouth.z - .028)], .006, 3, offset=.009)


def _security_kit(actor):
    h = actor.h
    append_fitted_helmet(actor)
    fitted_bib(actor, .223, .648, .824, 3)
    # Staggered overlapping front plates have beveled edges and webbing between
    # them. Their widths follow the pectoral taper instead of a thin apron.
    for bottom, top, width in ((.735, .807, .207), (.683, .747, .211), (.650, .695, .191)):
        fitted_bib(actor, width, bottom, top, 4, .016)
    for j in range(3):
        z = h * (.668 + j * .047)
        for sign in (-1, 1):
            path = [(sign * .020, z), (sign * .071, z + .001), (sign * .130, z - .003)]
            projected_ribbon(actor, path, .006, 3, offset=.069, torso=True)
    chest = h * .773
    p, n, _ = surface(actor).sample(0, chest)
    actor.panel(p + n * .075, (.155, .009, .056), 48, 'Chest')
    for side, sign in (('L', -1), ('R', 1)):
        shoulder = actor.bones['UpperArm' + side][0]
        elbow = actor.bones['Forearm' + side][0]
        wrist = actor.bones['Hand' + side][0]
        shell_patch(actor, side + ' fitted deltoid armor', shoulder.lerp(elbow, .19),
                    (.135, .15, .15), 4, .012, .030, (sign * .7, .5, .2), .46,
                    crest_axis=elbow - shoulder, rim_tile=3)
        shell_patch(actor, side + ' shaped forearm guard', elbow.lerp(wrist, .55),
                    (.104, .125, .17), 4, .012, .026, (0, 1, 0), .44,
                    crest_axis=wrist - elbow, rim_tile=3)
        # Torso shoulder straps and lower vest buckles remain recognizable at
        # portrait distance and are weighted to the unchanged chest skeleton.
        projected_ribbon(actor, [(sign * .119, h * .824), (sign * .129, h * .788),
                                 (sign * .134, h * .747)], .015, 3, offset=.070, torso=True)
        p, n, _ = surface(actor).sample(sign * .122, h * .681, torso=True)
        buckle(actor, p + n * .075, (.044, .014, .036), 23, 'Chest')
    _scar(actor, .053, h * .927, .056, .004, -.018)


def _mutated_boss(actor):
    h = actor.h
    shoulder = actor.bones['UpperArmL'][0]
    elbow, wrist = actor.bones['ForearmR'][0], actor.bones['HandR'][0]
    _shape_infection(actor, (
        (shoulder + Vector((-.095, -.025, .060)), (.235, .255, .225), (-.063, -.018, .080)),
        (elbow.lerp(wrist, .43), (.182, .184, .222), (.050, .030, -.008)),
        ((-.111, actor.body.back_at(h * .815), h * .815), (.188, .153, .187), (-.023, -.065, .030)),
    ))
    _claws(actor)
    # Continuous anatomical relief covers the scapula, deltoids and pectorals;
    # asymmetry comes from patch contours and depth, not loose balls on skin.
    for side, sign in (('L', -1), ('R', 1)):
        shoulder = actor.bones['UpperArm' + side][0]
        elbow = actor.bones['Forearm' + side][0]
        wrist = actor.bones['Hand' + side][0]
        shell_patch(actor, side + ' shoulder carapace', shoulder.lerp(elbow, .12),
                    (.194, .20, .185), 15 if sign < 0 else 14, .004,
                    .061 if sign < 0 else .042, (sign * .65, .34, .4), .34, .16,
                    crest_axis=elbow - shoulder, skin_border=True)
        z = h * (.784 if sign < 0 else .772)
        front = actor.body.chest_surface(sign * .138, z)
        shell_patch(actor, side + ' fused pectoral scar tissue', (sign * .137, front - .010, z),
                    (.146, .13, .135), None, .003, .024, (0, 1, .12), .29, .14)
        shell_patch(actor, side + ' enlarged scarred ulna', elbow.lerp(wrist, .52),
                    (.145, .16, .22), None, .003, .022 if sign < 0 else .014,
                    (sign * .3, .9, .1), .30, .14)
        axis = wrist - elbow
        # Separate, unequal overlapping scutes follow the ulna. Exposed skin
        # remains between them; no opaque material band encircles the forearm.
        for i, (t, width, length, height) in enumerate(((.23, .055, .072, .037),
                                                      (.48, .043, .064, .046),
                                                      (.73, .034, .052, .028))):
            point = elbow.lerp(wrist, t)
            point.x += sign * (.009 if i != 1 else .021)
            fitted_relief(actor, point, axis, width, length,
                          height * (1.22 if sign < 0 else .91), pigment=15 if i != 1 else 14,
                          pigment_width=.55, irregularity=.15)
        # Unequal ridges share the shoulder contour and retain skin at their roots.
        count = 3 if sign < 0 else 2
        for i in range(count):
            point = shoulder.lerp(elbow, .06 + .15 * i)
            point.z += .036 if sign < 0 else .010
            fitted_relief(actor, point, (elbow - shoulder) + Vector((sign * .13, 0, .12)),
                          .061 - .009 * i, .115 - .019 * i, .063 - .012 * i,
                          front=(i % 2 == 0), pigment=15 if sign < 0 else 14,
                          pigment_width=.61, irregularity=.17)
    # Remnants of a restraint give the torso an asymmetric, industrial silhouette.
    # Leave the sternum free so the hot fissures read against the darker gear.
    for sign, top in ((-1, .844), (1, .816)):
        front = [(sign * x, h * z) for x, z in ((.215, top), (.222, top - .041),
                                                (.241, .734), (.229, .680), (.192, .611))]
        _restraint_strap(actor, front, .024 if sign < 0 else .017, True)
        back = [(sign * x, h * z) for x, z in ((.184, top - .008), (.181, .785),
                                               (.150, .729), (.104, .669), (.057, .619))]
        _restraint_strap(actor, back, .019, False)
        spot, normal, _ = surface(actor).sample(sign * .225, h * .723, torso=True)
        buckle(actor, spot + normal * .030, (.054, .019, .040), 23, 'Chest')
    # A restrained broken sternum/rib fissure follows the contours of the chest.
    core = h * .734
    for sign in (-1, 1):
        path = [(0, core), (sign * .044, core + .026), (sign * .082, core + .018),
                (sign * .13, core + .065), (sign * .185, core + .088)]
        projected_ribbon(actor, path, .0054, 22, offset=.006, on_details=True)
        for j in range(3):
            z = core - .044 * j
            projected_ribbon(actor, [(sign * .018, z), (sign * .063, z - .022),
                                     (sign * .111, z - .019), (sign * .151, z - .041)],
                             .0023, 22, offset=.005, on_details=True)
        _scar(actor, sign * .215, h * .651, .14, .008, sign * .035)
    _scar(actor, -.057, h * .934, .090, .006, -.025)


def _open_back(actor, tile, z_min, z_max, width):
    """Keep the crawler's wide opening and its exposed anatomical surface."""
    kept_faces, kept_tiles = [], []
    for face, entry in zip(actor.faces, actor.tiles):
        p = sum((Vector(actor.vertices[i]) for i in face), Vector()) / len(face)
        t = (p.z / actor.h - z_min) / (z_max - z_min)
        span = width * (.72 + .28 * math.sin(math.pi * max(0, min(1, t))))
        cut = (entry[0] == tile and p.y < -.018 and 0 < t < 1 and
               abs(p.x) < span * (1 + .09 * math.sin(p.z * 67 + p.x * 49)))
        if not cut:
            kept_faces.append(face)
            kept_tiles.append(entry)
    actor.faces, actor.tiles = kept_faces, kept_tiles
    z = actor.h * (z_min + z_max) * .5
    y = actor.body.back_at(z)
    shell_patch(actor, 'Exposed anatomical back beneath torn shirt', (0, y + .020, z),
                (width * 1.24, .20, actor.h * (z_max - z_min) * .63),
                None, .006, .006, (0, -1, 0), .45, .10)


def _open_toxic_back(actor, z_min, z_max, width):
    """Open two organic seams, with a folded bridge of original cloth between them."""
    kept_faces, kept_tiles = [], []
    for face, entry in zip(actor.faces, actor.tiles):
        p = sum((Vector(actor.vertices[i]) for i in face), Vector()) / len(face)
        t = (p.z / actor.h - z_min) / (z_max - z_min)
        edge = math.sin(math.pi * max(0, min(1, t))) ** .60
        center = -.070 + .071 * t
        span = width * edge * (1 + .11 * math.sin(p.z * 76 + p.x * 59))
        bridge = abs(t - (.41 + p.x * 1.6)) < .082
        cut = entry[0] == 44 and p.y < -.018 and abs(p.x - center) < span and not bridge
        if not cut:
            kept_faces.append(face)
            kept_tiles.append(entry)
    actor.faces, actor.tiles = kept_faces, kept_tiles
    z = actor.h * (z_min + z_max) * .5
    y = actor.body.back_at(z)
    shell_patch(actor, 'Anatomical back beneath split fabric', (-.035, y + .024, z),
                (width * 1.32, .20, actor.h * (z_max - z_min) * .63),
                None, .003, .005, (0, -1, 0), .48, .10)


def _toxic_growth(actor):
    h = actor.h
    center_z = h * .771
    _shape_infection(actor, (
        ((-.102, actor.body.back_at(center_z + .067), center_z + .067), (.123, .134, .157), (-.012, -.063, .021)),
        ((.031, actor.body.back_at(center_z - .042), center_z - .042), (.103, .127, .131), (.013, -.038, .006)),
    ))
    _open_toxic_back(actor, .683, .842, .117)
    # Narrow staggered channels leave fabric and native skin between them.
    for x, dz, rx, rz, height in ((-.081, .071, .052, .083, .047),
                                 (.050, -.017, .045, .078, .035),
                                 (-.067, -.067, .039, .061, .031)):
        z = center_z + dz
        y = actor.body.back_at(z)
        fitted_relief(actor, Vector((x, y, z)), Vector((.46 if x < 0 else -.32, 0, 1)),
                      rx, rz, height, False, pigment=21, pigment_width=.18)
    # The back growth must also have a readable front silhouette. Rupture one
    # existing lapel, restore the matching anatomical skin, then raise an
    # asymmetric collarbone/neck fold from those real source faces.
    kept_faces, kept_tiles = [], []
    for face, entry in zip(actor.faces, actor.tiles):
        p = sum((Vector(actor.vertices[i]) for i in face), Vector()) / len(face)
        opening = ((p.x + .095) / .079) ** 2 + ((p.z - h * .827) / .102) ** 2
        if entry[0] == 44 and p.y > .045 and opening < 1:
            continue
        kept_faces.append(face)
        kept_tiles.append(entry)
    actor.faces, actor.tiles = kept_faces, kept_tiles
    field = surface(actor)
    p, _, _ = field.sample(-.095, h * .820)
    shell_patch(actor, 'Exposed toxic clavicle beneath ruptured lapel', p,
                (.117, .18, .121), None, .005, .012, (0, 1, .3), .43, .13)
    p, _, _ = field.sample(-.077, h * .846)
    fitted_relief(actor, p, Vector((-.49, 0, 1)), .059, .091, .043,
                  pigment=21, pigment_width=.14)
    p, _, _ = field.sample(-.145, h * .811)
    fitted_relief(actor, p, Vector((-.4, 0, 1)), .034, .059, .033,
                  pigment=21, pigment_width=.21)
    _scar(actor, -.088, h * .827, .076, .004, -.023, on_details=True)
    # Narrow dark ruptures and slime rivulets conform to the new skin surface.
    for x, z, length in ((-.08, h * .773, .107), (.046, h * .748, .081)):
        _scar(actor, x, z, length, .007, .024, front=False, on_details=True)
    mouth = actor.body.joint('mouth')
    for i in range(3):
        p = mouth + Vector((-.018 + i * .015, .010, -.010))
        actor.surface(p, p + Vector((.006, .010, -.055 - .015 * i)),
                      [(0, .0032, .0032), (.65, .0042, .0035), (1, .0006, .0006)], 21, 'Head', 6)
    _scar(actor, -.061, h * .928, .066, .005, -.022)


def _civilian_clothing(actor):
    h = actor.h
    # Finishing the real open tear boundaries makes the silhouette legible
    # without disconnected triangular sheets in front of the shirt.
    if actor.name != 'Crawler':
        distress_garment(actor)
    if actor.name == 'Walker':
        for sign in (-1, 1):
            projected_ribbon(actor, [(sign * .070, h * .824), (sign * .094, h * .789),
                                     (sign * .050, h * .745)], .022, 6, offset=.026)
        # One dangling placket and a rolled uneven sleeve distinguish the worker.
        projected_ribbon(actor, [(-.026, h * .784), (-.020, h * .744), (-.037, h * .697),
                                 (-.033, h * .671), (-.052, h * .642)],
                         .013, 18, offset=.022, rim=True)
        shoulder = actor.bones['UpperArmR'][0]
        elbow = actor.bones['ForearmR'][0]
        shell_patch(actor, 'Worn right sleeve cuff', shoulder.lerp(elbow, .37),
                    (.105, .12, .043), 6, .018, .009, (0, 1, 0), .48,
                    crest_axis=elbow - shoulder, rim_tile=18)
        _scar(actor, -.061, h * .929, .073, .005, .024)
    elif actor.name == 'Runner':
        _hood(actor)
        for x in (-.047, .045):
            path = [(x, h * .826), (x * 1.16, h * .779), (x * 1.50, h * .739)]
            projected_ribbon(actor, path, .003, 18, offset=.032)
        # Diagonal gathered hoodie fold and the ragged surviving pocket opening.
        projected_ribbon(actor, [(-.125, h * .690), (-.081, h * .704), (-.023, h * .687)],
                         .005, 18, offset=.025)
        _scar(actor, .063, h * .931, .061, .004, -.022)
    elif actor.name == 'Crawler':
        _open_back(actor, 45, .638, .838, .125)
        distress_garment(actor)
        # Continuous tendons/scapular relief replace the old string of spheres.
        z = h * .742
        back = actor.body.back_at(z)
        shell_patch(actor, 'Exposed crawler scapulae', (0, back + .018, z),
                    (.147, .18, .190), None, .007, .018, (0, -1, .15), .36)
        for sign in (-1, 1):
            projected_ribbon(actor, [(sign * .025, h * .661), (sign * .032, h * .722),
                                     (sign * .052, h * .777), (sign * .085, h * .813)],
                             .0032, 15, False, .009)
        _scar(actor, .054, h * .928, .071, .004, -.018)


def _hood(actor):
    """A closed crown, open face and thick ragged rim on the existing head."""
    h = actor.h
    first = len(actor.vertices)
    rings = ((h * .839, .132, .132, -.004), (h * .889, .147, .150, -.012),
             (h * .951, .149, .154, -.017), (h * .995, .119, .135, -.020),
             (h * 1.018, .056, .068, -.020), (h * 1.023, .002, .004, -.020))
    columns = 20
    for j, (z, rx, ry, cy) in enumerate(rings):
        for i in range(columns + 1):
            u = i / columns
            sag = (max(0., 1. - u * 3.) - max(0., u * 3. - 2.))
            a = math.pi * (.77 + 1.46 * u) + sag * (.18, .13, .08, -.03, -.09, 0)[j]
            uneven = 1 + .018 * math.sin(i * 1.9 + j * .7)
            hood_sag = sag * (-.011, -.008, .004, .010, .004, 0)[j]
            actor.vertices.append((rx * math.cos(a) * uneven - .010 * j / 5,
                                   cy + ry * math.sin(a) * uneven, z + hood_sag))
            actor.weights.append({'Chest': .52, 'Head': .48} if j == 0 else {'Head': 1.})
    for j in range(len(rings) - 1):
        for i in range(columns):
            a = first + j * (columns + 1) + i
            actor.faces.append((a, a + 1, a + columns + 2, a + columns + 1))
            actor.tiles.append((1, ((i / columns, j / 5), ((i + 1) / columns, j / 5),
                                   ((i + 1) / columns, (j + 1) / 5), (i / columns, (j + 1) / 5))))
    # Share the original hood rim and weights. The folded lining follows the
    # hood from throat to crown as one surface with a nick on one edge.
    for edge, sign in ((0, -1), (columns, 1)):
        lip = []
        for j in range(len(rings) - 1):
            outer = first + j * (columns + 1) + edge
            x, y, z = actor.vertices[outer]
            width = .007 if edge == 0 and j == 2 else .017
            lip.append((outer, len(actor.vertices), len(actor.vertices) + 1))
            actor.vertices.extend(((x - sign * width * .65, y + .005, z - .001),
                                   (x - sign * width, y - .008, z - .003)))
            actor.weights.extend((dict(actor.weights[outer]), dict(actor.weights[outer])))
        for j, (row, following) in enumerate(zip(lip, lip[1:])):
            for layer, tile in ((0, 8), (1, 3)):
                face = (row[layer], following[layer], following[layer + 1], row[layer + 1])
                uv = ((0, j * .25), (0, (j + 1) * .25), (1, (j + 1) * .25), (1, j * .25))
                actor.faces.append(face if edge == 0 else face[::-1])
                actor.tiles.append((tile, uv if edge == 0 else uv[::-1]))
    # Cowl bridges the hood to the fitted garment at the rear neck, weighted
    # across neck/chest so it follows the same existing attack and run cycles.
    rings = []
    for t, rx, ry in ((0, .113, .105), (.35, .139, .120), (1, .152, .121)):
        rings.append((Vector((0, -.017, h * (.845 - t * .048))), rx, ry,
                      {'Head': .30 * (1 - t), 'Chest': .70 + .30 * t}))
    # Only the rear half is needed: the face and throat remain unobstructed.
    base = len(actor.vertices)
    for p, rx, ry, weights in rings:
        for i in range(13):
            a = math.pi + math.pi * i / 12
            actor.vertices.append(tuple(p + Vector((rx * math.cos(a), ry * math.sin(a), 0))))
            actor.weights.append(weights)
    for j in range(2):
        for i in range(12):
            a = base + j * 13 + i
            actor.faces.append((a + 13, a + 14, a + 1, a))
            actor.tiles.append((1, ((i / 12, (j + 1) / 2), ((i + 1) / 12, (j + 1) / 2),
                                   ((i + 1) / 12, j / 2), (i / 12, j / 2))))


def append_infection(actor):
    """The single build hook for all seven authored infected variants."""
    if actor.name == 'Armored':
        _security_kit(actor)
    elif actor.name == 'Boss':
        _mutated_boss(actor)
    elif actor.name == 'Brute':
        shoulder, elbow = actor.bones['UpperArmL'][0], actor.bones['ForearmL'][0]
        wrist = actor.bones['HandL'][0]
        _shape_infection(actor, (
            (shoulder.lerp(elbow, .14) + Vector((-.065, -.011, .036)),
             (.182, .177, .200), (-.045, -.017, .050)),
            (elbow.lerp(wrist, .42), (.158, .150, .180), (-.030, .018, .006)),
        ))
        _claws(actor)
        tank_harness(actor)
        # Torn workwear wraps one forearm, leaving the other bare.
        for t, extent in ((.40, .061), (.58, .048)):
            shell_patch(actor, 'Rolled workwear forearm wrap', elbow.lerp(wrist, t),
                        (.145, .15, extent), 20, .007, .011, (-.52, .86, .15),
                        .63, .075, crest_axis=wrist - elbow, rim_tile=18)
        # Dense healed wounds sit on actual chest/forearm anatomy.
        z = actor.h * .789
        front = actor.body.chest_surface(-.144, z)
        shell_patch(actor, 'Brute shoulder scar tissue', (-.143, front - .009, z),
                    (.128, .15, .116), None, .004, .015, (0, 1, .25), .34, .15)
        _scar(actor, -.136, z, .137, .009, -.044)
        _scar(actor, .166, actor.h * .721, .149, .006, .039)
        _scar(actor, -.061, actor.h * .932, .077, .005, -.017)
    elif actor.name == 'Toxic':
        _toxic_growth(actor)
        distress_garment(actor)
    else:
        _civilian_clothing(actor)


def facial_ridges(actor):
    """Follow the actual eye sockets and zygomatic plane, clear of the jaw."""
    scale = actor.h/1.94
    heavy = actor.tank
    # Uneven brow and hollow lower orbit cast short shadows without
    # painting the whites of the eyes or moving eyelids out of register.
    for sign, side in ((-1,'r-eye'),(1,'l-eye')):
        eye = actor.body.joint(side)
        size = scale * (1.14 if sign < 0 else .90)
        brow = eye+Vector((.004*sign,0,.022))*scale
        ridge = Vector((sign,0,.22 if sign<0 else .12))
        fitted_relief(actor,brow,ridge,.012*scale,.027*scale,
                      (.012 if heavy else .007)*size,pigment=None)
        cheek = eye+Vector((.016*sign,0,-.024))*scale
        fitted_relief(actor,cheek,Vector((sign,0,.42)),
                      .010*scale,.020*scale,.007*size,
                      pigment=21 if actor.name=='Toxic' and sign<0 else None,
                      pigment_width=.24)


def leg_damage(actor):
    """Folds and wear on the moving leg. Rays sample only its own clothing."""
    from field_finish import sampler
    # The guard has a fitted undersuit rather than a separate clothing proxy.
    guard = actor.name == "Armored"
    for side, sign in (('L', -1), ('R', 1)):
        thigh = 'Thigh'+side
        hip, knee, _ = actor.bones[thigh]
        faces = [f for f,(tile,_) in zip(actor.faces,actor.tiles)
                 if tile in ((2,) if guard else (42,43,44,45))
                 and all(actor.weights[i].get(thigh,0.) > .30 for i in f)]
        project = sampler(actor, faces)
        # One torn seam on the loaded side, doubled ballistic bands on
        # the guard. Use folded cloth, with the ends turned into the thigh.
        count = 2 if guard or sign == (1 if actor.name in ('Runner','Brute') else -1) else 1
        for layer in range(count):
            first = len(actor.vertices)
            for j,(rise, height) in enumerate(((-.019,-.002),(-.014,.005),
                                              (.002,.010),(.009,.005),(.013,-.001))):
                for i in range(10):
                    u = i/9
                    angle = -1.02+2.42*u
                    # Keep the landing hip free when the walker rolls onto its right side.
                    if actor.name == "Walker" and sign > 0:
                        angle = -.68+1.22*u
                    ray = Vector((sign*math.sin(angle),math.cos(angle),0))
                    slope = (.028 if guard else .10)*math.sin(angle+layer*2.9)
                    t = .38+layer*.20+slope+rise/(hip.z-knee.z)
                    if not guard:
                        t += .014*math.cos(i*2.7+sign)
                    h = height if 0<i<9 else -.002
                    project(knee.lerp(hip,t),ray,h)
            for j in range(4):
                for i in range(9):
                    a = first+j*10+i
                    face = (a,a+1,a+11,a+10)
                    uv = ((i/9,j/4),((i+1)/9,j/4),((i+1)/9,(j+1)/4),(i/9,(j+1)/4))
                    if guard:
                        tile = 4 if j==1 and i in (5,6) else 51
                    elif layer:
                        tile = 3 if j==1 else 18
                    else:
                        tile = 15 if j==1 and i in (2,3,4) else 20 if j<2 else 8
                    actor.faces.append(face[::-1] if sign>0 else face)
                    actor.tiles.append((tile,uv[::-1] if sign>0 else uv))


def append_infected_details(actor, pack):
    leg_damage(actor)
    forearm_crests(actor)
    append_limb_detail(actor)
    facial_ridges(actor)
    if actor.name in ('Walker', 'Crawler'):
        from survivor_clothing import append_hair
        append_hair(actor, pack)
    # Teeth are fitted to the existing open-mouth morph, never a replacement jaw.
    from survivor_clothing import append_fitted_head_part
    append_fitted_head_part(actor, pack, 'teeth', 'teeth_base', 16, .25)


def append_limb_detail(actor):
    """Class details away from the torso attachments, fitted to the deforming skin."""
    if actor.name == 'Boss':
        # The keratin fans out over the left shoulder and continues down
        # the upper arm. Each blade grows out of an anatomical ridge.
        field = surface(actor)
        ids = sorted(field.points)
        lookup = {id_:i for i,id_ in enumerate(ids)}
        tree = BVHTree.FromPolygons([field.points[j] for j in ids],
            [tuple(lookup[j] for j in tri) for tri,_ in field.triangles], all_triangles=True)
        for side, sign in (('L', -1), ('R', 1)):
            shoulder, elbow, _ = actor.bones['UpperArm'+side]
            for i in range(3 if sign < 0 else 2):
                anchor = shoulder.lerp(elbow, .16 + .18*i)
                if sign < 0:
                    anchor += Vector((-.072,-.015,.057))*(1-i*.25)
                direction = Vector((sign*(.57+i*.28), .26-.17*i, 1-.22*i)).normalized()
                # Project the root along the actual outward direction.
                root,_,idx,_ = tree.ray_cast(anchor, direction, .32)
                assert root is not None, (actor.name, side, i, 'missing shoulder surface')
                triangle = field.triangles[idx][0]
                weights = mixed_weights((actor.body.bind_weights[j],1/3) for j in triangle)
                length = (.155 if sign < 0 else .109) * (1-.24*i)
                rings = []
                for along, width in ((-.23,.039),(.04,.043),(.19,.035),(.58,.019),(1,.0015)):
                    p = root + direction*(along*length) + Vector((0,-.020,.012))*along**2
                    rings.append((p,width,width*.74,weights))
                actor.loft(rings,[15,14,18,19],8,.054,Vector((0,1,0)))
        return
    if actor.name == 'Crawler':
        # Tendons fan out from the exposed spine under the torn shirt.
        for sign in (-1, 1):
            z = actor.h*.760
            fitted_relief(actor, Vector((sign*.070, actor.body.back_at(z), z)),
                          Vector((sign*.46,0,1)), .037, .103, .030, front=False,
                          pigment=15, pigment_width=.24)
        return
    for side, sign in (('L',-1),('R',1)):
        elbow,wrist,_ = actor.bones['Forearm'+side]
        axis = wrist-elbow
        if actor.name == 'Armored':
            knee = actor.bones['Shin'+side][0]
            shell_patch(actor, 'Patella cup with binding', knee,
                        (.096,.149,.112),4,.012,.029,(.24*sign,1,.08),.67,.02,
                        crest_axis=(0,0,1),rim_tile=3)
        elif actor.name == 'Brute':
            # Raised extensor tendons follow the stretched forearm.
            for j in (-1,1):
                center = elbow.lerp(wrist,.46) + Vector((j*.038,0,0))
                fitted_relief(actor, center, axis, .034, .128, .024,
                              pigment=15 if j==sign else None,pigment_width=.21)
        elif actor.name == 'Toxic':
            for j in range(3 if sign>0 else 1):
                center = elbow.lerp(wrist, .25+.24*j)
                fitted_relief(actor,center,axis,.035-.004*j,.053-.006*j,.032-.004*j,
                              pigment=21,pigment_width=.68)
        elif (actor.name == 'Runner' and sign<0) or (actor.name == 'Walker' and sign>0):
            # One bound arm, visible on the forward reach; the other is bare.
            for j in range(2):
                shell_patch(actor, 'Frayed wrist wrap', elbow.lerp(wrist,.63+j*.14),
                            (.075,.106,.037), 18 if j else 8, .006, .008,
                            (.35*sign,1,0), .75, .06, rim_tile=3)


def forearm_crests(actor):
    """Build the rim and raised centre on the actual articulated forearm.

    The long axis follows radius/ulna. Sample from inside the limb so existing
    hooked spikes, a folded sleeve or a nearby thumb cannot become the binding.
    Keep the underside free for crawlers and the wrist free for attack poses.
    """
    from mathutils.geometry import barycentric_transform
    guard = actor.name == "Armored"
    for side, sign in (('L', -1), ('R', 1)):
        origin, wrist, _ = actor.bones['Forearm'+side]
        axis = (wrist-origin).normalized()
        front = Vector((.45*sign,1,0))
        front = (front-axis*front.dot(axis)).normalized()
        lateral = axis.cross(front)
        # Rays on the forearm never sample clothing from a different limb.
        triangles = [(f[0], f[i], f[i+1]) for f in actor.faces
                     if all(actor.weights[k].get('Forearm'+side,0.)>.25 for k in f)
                     for i in range(1,len(f)-1)]
        tree = BVHTree.FromPolygons(actor.vertices,triangles,all_triangles=True)
        # The guard has a rolled vambrace with a dark strap. Others have
        # asymmetric tendon ridges, tapering into the extensor at each end.
        rows = (0,.08,.23,.47,.66,.82,.94,1)
        columns = (-1,-.82,-.49,-.19,0,.19,.49,.82,1)
        length = .47 if actor.name in ('Walker','Runner') else .61
        offset = .155 if actor.name == 'Boss' else .075 if actor.tank else 0.
        for row,t in enumerate(rows):
            rise = math.sin(math.pi*t)
            for col,s in enumerate(columns):
                u=.18+offset*(1-t)+length*t+.033*sign*s
                center=origin.lerp(wrist,u)
                turn=s*1.50 if guard else s*(.23+.72*rise)+sign*(t-.45)*.84
                ray=front*math.cos(turn)+lateral*math.sin(turn)
                p,_,idx,_=tree.ray_cast(center,ray,.32)
                assert p is not None, (actor.name,side,row,col,'no skin beneath forearm')
                a,b,c=triangles[idx]
                weights=barycentric_transform(p,*(Vector(actor.vertices[k]) for k in (a,b,c)),
                                            Vector((1,0,0)),Vector((0,1,0)),Vector((0,0,1)))
                if guard:
                    lift=(0,.010,.014,.017,.017,.011,.014,0)[row]*(1-s**8)
                else:
                    peak = .027 if actor.tank else .019 if actor.name=='Toxic' else .012
                    # A split central ridge and a lower tendon alongside it.
                    cross = (1-s*s)*(.48+.52*math.cos(5*s+.8*sign)**2)
                    lift=peak*cross*rise*(1+.17*math.sin(11*t+sign))
                actor.vertices.append(tuple(p+ray*(lift-.0015)))
                binding=mixed_weights((actor.weights[k],max(0.,w))
                                      for k,w in zip((a,b,c),weights))
                if actor.name in ('Runner','Boss'):
                    # At deep elbow flexion adjacent source triangles can
                    # switch upper-arm influence sharply. Let the raised
                    # tendon track the forearm, retaining skin at the border.
                    tension=.68 if actor.name=='Runner' else .52
                    binding=mixed_weights(((binding,1-tension),({'Forearm'+side:1.},tension)))
                actor.weights.append(binding)
                if not row or not col:continue
                end=len(actor.vertices)-1
                ids=(end-10,end-9,end,end-1)
                if guard:
                    tile=3 if row in (1,5,7) or col in (1,8) else 5 if row==6 and col in (4,5) else 4
                elif actor.name=='Boss':
                    tile=22 if row in (3,4) and col==4 else 15 if 3<=col<=6 else 14
                elif actor.name=='Toxic':
                    tile=21 if col in (4,5) and 2<row<6 else 12
                else:
                    tile=15 if col==(5 if sign<0 else 4) and 2<=row<=5 else 13 if actor.tank else 11
                uv=tuple((.5+.47*columns[k],.03+.94*rows[j])
                         for j,k in ((row-1,col-1),(row-1,col),(row,col),(row,col-1)))
                actor.faces.append(ids)
                actor.tiles.append((tile,uv))
