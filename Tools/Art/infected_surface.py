"""Surface details sampled from the CC0 anatomy, with the original skinning.

These are additions to a real fitted body, not replacement primitive bodies.
The small shell patches keep their source topology and the narrow scars are
projected onto source triangles rather than placed at guessed chest depths.
"""
from collections import Counter, defaultdict
import math

from mathutils import Vector


def mixed_weights(entries):
    values = defaultdict(float)
    for weights, amount in entries:
        for bone, weight in weights.items():
            values[bone] += weight * amount
    ranked = sorted(((bone, value) for bone, value in values.items() if value > .00001),
                    key=lambda item: item[1], reverse=True)[:4]
    total = sum(value for _, value in ranked)
    assert total > 0, 'Surface sample has no deforming weights'
    return {bone: value / total for bone, value in ranked}


class AnatomicalSurface:
    def __init__(self, actor):
        self.actor = actor
        body = actor.body
        self.points = body.geometry
        self.torso_widths = {}
        self.normals = {index: Vector((0, 0, 0)) for index in self.points}
        self.triangles = []
        self.triangle_uv = {}
        self.vertex_uv = {}
        for face in body.faces:
            ids = [index for index, _ in face]
            coords = [body.uv[index] for _, index in face]
            self.vertex_uv.update(zip(ids, coords))
            a = self.points[ids[0]]
            for i in range(1, len(ids) - 1):
                indices = (ids[0], ids[i], ids[i + 1])
                b, c = (self.points[index] for index in indices[1:])
                normal = (b - a).cross(c - a)
                for index in indices:
                    self.normals[index] += normal
                self.triangles.append((indices, normal.normalized()))
                self.triangle_uv[indices] = (coords[0], coords[i], coords[i + 1])
        for normal in self.normals.values():
            normal.normalize()
        # The source surface has thousands of triangles. A fixed spatial grid
        # makes repeated projected seams cheap without a Blender raycast mesh.
        self.projected = defaultdict(list)
        for indices, normal in self.triangles:
            points = [self.points[index] for index in indices]
            for x in range(math.floor(min(p.x for p in points) / .06),
                           math.floor(max(p.x for p in points) / .06) + 1):
                for z in range(math.floor(min(p.z for p in points) / .06),
                               math.floor(max(p.z for p in points) / .06) + 1):
                    self.projected[x, z].append((indices, normal))

    @staticmethod
    def torso_weight(weights):
        return sum(weights.get(bone, 0.) for bone in ('Chest', 'Spine', 'Pelvis'))

    def torso_halfwidth(self, z):
        """Measure the chest cross-section without admitting adjacent upper arms."""
        key = round(z, 5)
        if key in self.torso_widths:
            return self.torso_widths[key]
        widths = []
        for indices, normal in self.triangles:
            if normal.y < .08:
                continue
            amounts = [self.torso_weight(self.actor.body.bind_weights[i]) for i in indices]
            if min(amounts) < .50 or sum(amounts) / 3 < .72:
                continue
            points = [self.points[i] for i in indices]
            for a, b in zip(points, points[1:] + points[:1]):
                if (a.z - z) * (b.z - z) > 0 or abs(b.z - a.z) < 1e-8:
                    continue
                p = a.lerp(b, (z - a.z) / (b.z - a.z))
                if p.y > .025:
                    widths.append(abs(p.x))
        assert widths, ('No torso cross-section', self.actor.name, z)
        self.torso_widths[key] = max(widths)
        return self.torso_widths[key]

    def sample(self, x, z, front=True, torso=False, with_uv=False):
        hits = []
        for indices, normal in self.projected[math.floor(x / .06), math.floor(z / .06)]:
            a, b, c = (self.points[index] for index in indices)
            determinant = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z)
            if abs(determinant) < 1e-10:
                continue
            u = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / determinant
            v = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / determinant
            amounts = (u, v, 1 - u - v)
            if min(amounts) < -.0001:
                continue
            point = sum((p * t for p, t in zip((a, b, c), amounts)), Vector())
            n = sum((self.normals[i] * t for i, t in zip(indices, amounts)), Vector()).normalized()
            weights = mixed_weights((self.actor.body.bind_weights[i], t) for i, t in zip(indices, amounts))
            if torso and self.torso_weight(weights) < .65:
                continue
            hit = (point, n, weights)
            if with_uv:
                coords = self.triangle_uv[indices]
                hit += (tuple(sum(t * uv[k] for t, uv in zip(amounts, coords)) for k in range(2)),)
            hits.append(hit)
        if hits:
            return (max if front else min)(hits, key=lambda entry: entry[0].y)
        # Outline endpoints can fall just outside the projected mesh. Snap to
        # the nearest source vertex, retaining that vertex's real skin weights.
        candidates = self.points if not torso else [i for i in self.points
                         if self.torso_weight(self.actor.body.bind_weights[i]) >= .75]
        index = min(candidates, key=lambda i: (self.points[i].x - x) ** 2 + (self.points[i].z - z) ** 2)
        hit = (self.points[index].copy(), self.normals[index].copy(),
               mixed_weights(((self.actor.body.bind_weights[index], 1.),)))
        return hit + (self.vertex_uv[index],) if with_uv else hit


def surface(actor):
    if not hasattr(actor, '_infected_surface'):
        actor._infected_surface = AnatomicalSurface(actor)
    return actor._infected_surface


def clamp_reduced_uvs(actor, first_face):
    """Decimate can extrapolate a seam UV past a source edge by a few percent."""
    for i in range(first_face, len(actor.tiles)):
        tile, coords = actor.tiles[i]
        actor.tiles[i] = (tile, tuple((max(0., min(1., u)), max(0., min(1., v)))
                                     for u, v in coords))


def fitted_relief(actor, center, axis, width, length, height, front=True,
                  pigment=19, pigment_width=.22, irregularity=.11):
    """Dense local relief projected onto real anatomy, with native skin at its roots.

    Rings describe only the bounded skin detail's footprint. Every point and
    skin weight is sampled from an original anatomical triangle; the actor's
    body is never replaced. Dense interior samples retain an actual crest even
    where the source patch has only a few broad torso polygons.
    """
    field = surface(actor)
    center = Vector(center)
    along = Vector((axis.x, axis.z)).normalized()
    across = Vector((-along.y, along.x))
    count = 18
    rings = (.20, .40, .64, .83, 1.)
    first = len(actor.vertices)
    coords = [(0., 0.)]
    for r in rings:
        for i in range(count):
            angle = math.tau * i / count
            edge = 1 + irregularity * (math.sin(angle * 3 + .8) + .3 * math.sin(angle * 7))
            coords.append((r * math.cos(angle) * edge, r * math.sin(angle) * edge))
    native_uv = []
    for u, v in coords:
        q = Vector((center.x, center.z)) + across * (u * width) + along * (v * length)
        point, normal, weights, uv = field.sample(q.x, q.y, front, with_uv=True)
        radius = min(1., math.hypot(u, v))
        crest = .25 + .75 * max(0., 1 - abs(u)) ** 2
        point += normal * (.001 + height * (1 - radius * radius) ** 1.25 * crest)
        actor.vertices.append(tuple(point))
        actor.weights.append(weights)
        native_uv.append(tuple(max(0., min(1., value)) for value in uv))
    faces = [(0, 1 + i, 1 + (i + 1) % count) for i in range(count)]
    for j in range(len(rings) - 1):
        for i in range(count):
            a, b = 1 + j * count + i, 1 + j * count + (i + 1) % count
            faces.append((a, a + count, b + count, b))
    for face in faces:
        u = sum(coords[i][0] for i in face) / len(face)
        v = sum(coords[i][1] for i in face) / len(face)
        # Keep the entire root/perimeter in the same registered skin texture.
        # Only the high, narrow ridge receives keratin or wet acid pigment.
        colored = pigment is not None and abs(u) < pigment_width and u * u + v * v < .50
        tile = pigment if colored else actor.body.skin_slot
        uv = tuple((.5 + coords[i][0] * .46, .5 + coords[i][1] * .46)
                   if colored else native_uv[i] for i in face)
        ids = tuple(first + i for i in face)
        actor.faces.append(ids if front else ids[::-1])
        actor.tiles.append((tile, uv if front else uv[::-1]))


def shell_patch(actor, name, center, radii, tile=None, lift=.004, bulge=.018,
                facing=(0, 1, 0), ratio=.42, irregularity=.10, crest_axis=None, rim_tile=None,
                skin_border=False):
    """Raise a bounded region of the anatomy, with optional native skin at its edge."""
    from makehuman_body import append_reduced
    field = surface(actor)
    center, radii, facing = Vector(center), Vector(radii), Vector(facing).normalized()
    if crest_axis is not None:
        crest_axis = Vector(crest_axis).normalized()
        across = facing.cross(crest_axis).normalized()
        crest_width = max(.012, sum(abs(across[i]) * radii[i] for i in range(3)))

    def distance(point):
        d = point - center
        angle = math.atan2(d.z / radii.z, d.x / radii.x)
        edge = 1 + irregularity * (math.sin(angle * 5 + .8) + .4 * math.sin(angle * 9))
        return sum((d[i] / radii[i]) ** 2 for i in range(3)) ** .5 / edge

    chosen = []
    edge_counts = Counter()
    uv_by_id = {}
    for face in actor.body.faces:
        ids = tuple(index for index, _ in face)
        point = sum((field.points[i] for i in ids), Vector()) / len(ids)
        normal = sum((field.normals[i] for i in ids), Vector()).normalized()
        if distance(point) > 1 or normal.dot(facing) < .04:
            continue
        chosen.append(face)
        for index, uv_index in face:
            uv_by_id[index] = actor.body.uv[uv_index]
        for a, b in zip(ids, ids[1:] + ids[:1]):
            edge_counts[tuple(sorted((a, b)))] += 1
    if not chosen:
        return 0
    used = sorted(uv_by_id)
    remap = {index: i for i, index in enumerate(used)}
    boundary = {i for edge, count in edge_counts.items() if count == 1 for i in edge}
    points, weights = [], []
    for index in used:
        p = field.points[index]
        t = max(0, 1 - min(1, distance(p)) ** 2)
        # Irregular low relief is strongest in the center; the contour returns
        # to the skin so the growth reads as fused tissue rather than a bead.
        ridges = 1 + .13 * math.sin(p.x * 66 + p.z * 31) * math.cos(p.z * 54 - p.y * 33)
        height = lift + bulge * t * t * ridges
        if crest_axis is not None:
            # A narrow angular ridge down a real anatomical surface, with
            # different slopes on its two sides. This avoids a round nodule.
            side = (p - center).dot(across) / crest_width
            crest = max(0., 1 - abs(side) * (1.4 if side < 0 else .9)) ** 1.35
            height = lift + bulge * t * crest
        if index in boundary:
            height = lift
        points.append(p + field.normals[index] * height)
        weights.append(actor.body.bind_weights[index])
    geometry, tiles = [], []
    for face in chosen:
        ids = tuple(index for index, _ in face)
        use_skin = tile is None
        if skin_border and tile is not None:
            center_of_face = sum((field.points[i] for i in ids), Vector()) / len(ids)
            use_skin = distance(center_of_face) > .76
        if use_skin:
            coords = tuple(actor.body.uv[uv_index] for _, uv_index in face)
        else:
            coords = tuple((.5 + (field.points[i].x - center.x) / (radii.x * 2.2),
                            .5 + (field.points[i].z - center.z) / (radii.z * 2.2)) for i in ids)
            coords = tuple((max(.025, min(.975, u)), max(.025, min(.975, v))) for u, v in coords)
        geometry.append((tuple(remap[i] for i in ids), coords))
        tiles.append(actor.body.skin_slot if use_skin else tile)
    # Close each cut edge down to the unraised skin; no exposed wafer edges.
    lower = {}
    for index in sorted(boundary):
        lower[index] = len(points)
        points.append(field.points[index] + field.normals[index] * .001)
        weights.append(actor.body.bind_weights[index])
    for face in chosen:
        ids = tuple(index for index, _ in face)
        for a, b in zip(ids, ids[1:] + ids[:1]):
            if edge_counts[tuple(sorted((a, b)))] == 1:
                if (tile is None or skin_border) and rim_tile is None:
                    native_uv = {index: actor.body.uv[uv_index] for index, uv_index in face}
                    coords = (native_uv[b], native_uv[a], native_uv[a], native_uv[b])
                else:
                    coords = ((1, 1), (0, 1), (0, 0), (1, 0))
                geometry.append(((remap[b], remap[a], lower[a], lower[b]),
                                 coords))
                tiles.append(rim_tile if rim_tile is not None else
                             actor.body.skin_slot if tile is None or skin_border else tile)
    before = len(actor.faces)
    append_reduced(actor, name, points, geometry, tiles, weights, ratio)
    clamp_reduced_uvs(actor, before)
    return len(actor.faces) - before


def detail_projection(actor):
    """Ray sampler of the currently authored flesh/keratin, retaining its weights."""
    from mathutils.bvhtree import BVHTree
    points = [Vector(point) for point in actor.vertices]
    triangles = []
    for face, (tile, _) in zip(actor.faces, actor.tiles):
        if tile not in (9, 10, 11, 12, 13, 14, 15, 19, 21, 24, 25, 26, 27, 28, 29, 30, 31):
            continue
        triangles.extend((face[0], face[i], face[i + 1]) for i in range(1, len(face) - 1))
    tree = BVHTree.FromPolygons(points, triangles, all_triangles=True)

    def sample(x, z, front=True, torso=False):
        direction = Vector((0, -1 if front else 1, 0))
        point, normal, index, _ = tree.ray_cast(Vector((x, 2 if front else -2, z)), direction, 4)
        if point is None:
            return surface(actor).sample(x, z, front, torso)
        ids = triangles[index]
        a, b, c = (points[i] for i in ids)
        v0, v1, v2 = b - a, c - a, point - a
        aa, ab, bb = v0.dot(v0), v0.dot(v1), v1.dot(v1)
        det = aa * bb - ab * ab
        if abs(det) < 1e-12:
            return surface(actor).sample(x, z, front, torso)
        v = (bb * v2.dot(v0) - ab * v2.dot(v1)) / det
        w = (aa * v2.dot(v1) - ab * v2.dot(v0)) / det
        weights = mixed_weights((actor.weights[i], t) for i, t in zip(ids, (1 - v - w, v, w)))
        return point, normal, weights
    return sample


def projected_ribbon(actor, path, width, tile, front=True, offset=.004, rim=False, torso=False,
                     on_details=False):
    """A tapered skin crease, wound or fissure hugging sampled anatomical triangles."""
    field = surface(actor)
    sample = detail_projection(actor) if on_details else field.sample
    first = len(actor.vertices)
    count = len(path)
    for j, (x, z) in enumerate(path):
        previous = Vector(path[max(0, j - 1)])
        following = Vector(path[min(count - 1, j + 1)])
        tangent = (following - previous).normalized()
        sideways = Vector((tangent.y, -tangent.x))
        taper = .20 + .80 * math.sin(math.pi * j / (count - 1)) ** .5
        for side in (-1, 1):
            q = Vector((x, z)) + sideways * (side * width * taper)
            point, normal, weights = sample(q.x, q.y, front, torso)
            if torso:
                weights = mixed_weights((({bone: weight for bone, weight in weights.items()
                                          if bone in ('Chest', 'Spine', 'Pelvis')}, 1.),))
            actor.vertices.append(tuple(point + normal * offset))
            actor.weights.append(weights)
    for j in range(count - 1):
        a = first + j * 2
        face = (a, a + 1, a + 3, a + 2)
        actor.faces.append(face[::-1] if front else face)
        uv = ((0, j / (count - 1)), (1, j / (count - 1)),
              (1, (j + 1) / (count - 1)), (0, (j + 1) / (count - 1)))
        actor.tiles.append((tile, uv[::-1] if front else uv))
    if rim:
        for side in (-1, 1):
            shifted = []
            for j, point in enumerate(path):
                previous = Vector(path[max(0, j - 1)])
                following = Vector(path[min(count - 1, j + 1)])
                tangent = (following - previous).normalized()
                shifted.append(tuple(Vector(point) + Vector((tangent.y, -tangent.x)) * side * width * .94))
            projected_ribbon(actor, shifted, width * .20, 15, front, offset + .001,
                             torso=torso, on_details=on_details)


def distress_garment(actor):
    """Pull and finish the actual garment tear boundaries, preserving body/rig."""
    edges = Counter()
    directions = {}
    for face, (tile, _) in zip(actor.faces, actor.tiles):
        if tile not in (42, 43, 44, 45):
            continue
        for a, b in zip(face, face[1:] + face[:1]):
            edge = tuple(sorted((a, b)))
            edges[edge] += 1
            directions[edge] = (a, b)
    boundary = []
    for edge, count in edges.items():
        if count != 1:
            continue
        a, b = directions[edge]
        p, q = Vector(actor.vertices[a]), Vector(actor.vertices[b])
        middle = (p + q) * .5
        # Finish torso tears, the shirt hem and the exposed shortened sleeves;
        # leave the original neck, waistband and ankle openings unobstructed.
        if not actor.h * .55 < middle.z < actor.h * .82 or abs(middle.y) < .04:
            continue
        boundary.append((a, b))
    for index in {i for edge in boundary for i in edge}:
        p = Vector(actor.vertices[index])
        p.z += .006 * math.sin(p.x * 91 + p.z * 57)
        p.y += .004 * math.sin(p.x * 58 - p.z * 81)
        actor.vertices[index] = tuple(p)
    # An irregular folded edge uses one narrow quad per source edge. Frayed
    # thread ends are sparse and short, not large freestanding triangle flaps.
    for j, (a, b) in enumerate(boundary):
        p, q = Vector(actor.vertices[a]), Vector(actor.vertices[b])
        first = len(actor.vertices)
        actor.vertices.extend((tuple(p), tuple(q), tuple(q + Vector((0, .002, -.004))),
                               tuple(p + Vector((0, .002, -.004)))))
        actor.weights.extend((dict(actor.weights[a]), dict(actor.weights[b]),
                              dict(actor.weights[b]), dict(actor.weights[a])))
        actor.faces.append((first, first + 1, first + 2, first + 3))
        actor.tiles.append((18, ((0, 1), (1, 1), (1, 0), (0, 0))))
        if j % 7 == 0 and (p - q).length > .012:
            weights = actor.weights[a]
            bone = max(weights, key=weights.get)
            actor.surface(p, p + Vector((.003, .002, -.012 - .005 * (j % 3))),
                          [(0, .0012, .0012), (1, .0005, .0005)], 18, bone, 4)
