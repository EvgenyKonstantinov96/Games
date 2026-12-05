"""Low-profile metal fittings cut from geometry and shared by the character kits."""


def buckle(actor, center, size, tile, bone, *, front=True):
    """Bevel an eight-sided frame around a real opening for the webbing."""
    x, y, z = center
    width, depth, height = (value * .5 for value in size)
    first = len(actor.vertices)
    direction = 1 if front else -1

    for offset, scale_x, scale_z in ((-1, 1, 1), (1, .92, .91),
                                     (1, .61, .50), (-1, .54, .43)):
        w, h = width * scale_x, height * scale_z
        corner = min(w, h) * .32
        outline = ((-w + corner, -h), (w - corner, -h), (w, -h + corner),
                   (w, h - corner), (w - corner, h), (-w + corner, h),
                   (-w, h - corner), (-w, -h + corner))
        for a, b in outline:
            actor.vertices.append((x + a, y + direction * depth * offset, z + b))
            actor.weights.append({bone: 1.})

    for ring in range(4):
        a = first + ring * 8
        b = first + (ring + 1) % 4 * 8
        for index in range(8):
            next_index = (index + 1) % 8
            face = (a + index, a + next_index, b + next_index, b + index)
            if front:
                face = face[::-1]
            uv = tuple((.5 + (actor.vertices[i][0] - x) / width * .47,
                        .5 + (actor.vertices[i][2] - z) / height * .47) for i in face)
            actor.faces.append(face)
            actor.tiles.append((tile, uv))
