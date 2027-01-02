"""Bake a seamless, lane-aligned bridge surface. Requires NumPy and Pillow."""
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ART = Path(__file__).resolve().parents[2] / "Assets/Resources/ProductionArt"
SIZE = 1024
HEIGHT = 2048
WIDTH = 9.7
LENGTH = 23.0
DASH_PERIOD = 11.5 / 3


def periodic_noise(rng, grid_x, grid_y):
    """Smoothly interpolate the last lattice point back to the first on either axis."""
    lattice = rng.normal(0, 1, (grid_y, grid_x))
    x = np.arange(SIZE) * grid_x / SIZE
    y = np.arange(HEIGHT) * grid_y / HEIGHT
    ix, iy = x.astype(int), y.astype(int)
    fx, fy = x - ix, y - iy
    fx, fy = fx * fx * (3 - 2 * fx), fy * fy * (3 - 2 * fy)
    upper = lattice[iy[:, None], ix] * (1 - fx) + lattice[iy[:, None], (ix + 1) % grid_x] * fx
    lower = lattice[(iy[:, None] + 1) % grid_y, ix] * (1 - fx) + lattice[(iy[:, None] + 1) % grid_y, (ix + 1) % grid_x] * fx
    return upper * (1 - fy[:, None]) + lower * fy[:, None]


def fractures():
    """Hand-position main fissures; midpoint displacement and tapered branches erode their edges."""
    rng = np.random.default_rng(371)
    canvas = Image.new("L", (SIZE, HEIGHT))
    draw = ImageDraw.Draw(canvas)

    def stroke(start, end, width, intensity):
        points = [np.array(start) * (SIZE, HEIGHT), np.array(end) * (SIZE, HEIGHT)]
        for _ in range(6):
            refined = [points[0]]
            for p, q in zip(points, points[1:]):
                direction = (q - p)[::-1] * [-1, 1]
                mid = (p + q) * .5 + direction * rng.uniform(-.25, .25)
                refined.extend((mid, q))
            points = refined
        for shift in (-HEIGHT, 0, HEIGHT):
            path = [(p[0], p[1] + shift) for p in points]
            draw.line(path, fill=intensity, width=width)
        return points

    for start, end, width in [
        ((.06, .06), (.34, .44), 3), ((.34, .44), (.45, .5), 2),
        ((.54, .72), (.97, .86), 3), ((.84, .22), (1.02, .31), 3),
        ((.29, .83), (.18, 1.12), 2), ((.49, .05), (.63, .20), 2),
    ]:
        points = stroke(start, end, width, 240)
        for i in (16, 34, 50):
            p = points[i] / (SIZE, HEIGHT)
            q = p + (np.array(end) - start)[::-1] * rng.uniform(.13, .30) * [-1, 1]
            stroke(p, q, 1, 170)
    return np.asarray(canvas.filter(ImageFilter.GaussianBlur(.5)), dtype=float) / 255


def pooled_water(rng, x, z):
    # Shallow hollows have a defined shoreline. Put most of them against the
    # drains and shoulders, with a few small pockets in the wheel paths.
    # The low-amplitude wet film continues across the road independently.
    edge_noise = periodic_noise(rng, 27, 44) * .10 + periodic_noise(rng, 69, 96) * .065
    edge_distance = np.full_like(x, 2.)
    depressions = (
        (-3.82, 2.90, .64, 1.21, -.18), (-3.46, 4.12, .32, .91, -.13),
        (3.94, 8.53, .59, 1.30, .23), (3.44, 9.46, .32, .75, .10),
        (-3.95, 15.38, .56, 1.39, .03), (3.82, 20.82, .64, 1.13, -.22),
        (-.53, 5.78, .35, .91, .21), (.71, 13.72, .21, .64, -.12),
        (2.54, 17.73, .37, .88, .18), (-2.77, 21.93, .26, .68, -.29),
        (3.16, .08, .28, .76, .10),
    )
    for center_x, center_z, width, length, skew in depressions:
        dz = (z - center_z + LENGTH / 2) % LENGTH - LENGTH / 2
        dx = x - center_x - skew * dz
        radius = np.hypot(dx / width, dz / length)
        edge_distance = np.minimum(edge_distance, radius - 1 + edge_noise)
    core = np.clip(-edge_distance / .095, 0, 1)
    rim = np.clip(1 - np.abs(edge_distance - .018) / .16, 0, 1)
    return core * core * (3 - 2 * core), rim


def aggregate_detail():
    """Bake the scanned-looking ImageGen aggregate without a runtime detail texture."""
    path = Path(__file__).with_name("Sources") / "asphalt_aggregate.jpg"
    grain = Image.open(path).convert("L").resize((SIZE, HEIGHT), Image.Resampling.LANCZOS)
    coarse = grain.filter(ImageFilter.GaussianBlur(12))
    contrast = np.asarray(grain, dtype=float) - np.asarray(coarse, dtype=float)
    # Fade the contribution near the tile limits. Lane paint and the
    # existing periodic road relief can cross the wrap unobstructed.
    ny, nx = np.mgrid[:HEIGHT, :SIZE]
    distance = np.minimum(np.minimum(ny, HEIGHT - 1 - ny), np.minimum(nx, SIZE - 1 - nx))
    weight = np.clip(distance / 72, 0, 1)
    return np.clip(contrast, -28, 28) * weight * weight * (3 - 2 * weight)


def build():
    rng = np.random.default_rng(5489)
    v, u = (np.mgrid[:HEIGHT, :SIZE] + .5) / np.array([HEIGHT, SIZE])[:, None, None]
    x, z = (u - .5) * WIDTH, v * LENGTH
    broad = periodic_noise(rng, 8, 18)
    stones = periodic_noise(rng, 182, 394)
    grain = rng.normal(size=(HEIGHT, SIZE))
    freckle = np.maximum(grain - .72, 0)
    cracks = fractures()
    # Sealer darkens the ragged lip around an open fissure.
    expanded = Image.fromarray(np.uint8(cracks * 255)).filter(ImageFilter.MaxFilter(7)).filter(ImageFilter.GaussianBlur(1.6))
    seal = np.asarray(expanded, dtype=float) / 255
    wheel_tracks = np.zeros_like(u)
    wheel_sheen = np.zeros_like(u)
    tyre_weather = periodic_noise(rng, 12, 41)
    for wheel in (-3.36, -2.13, -.64, .64, 2.13, 3.36):
        wander = .050 * np.sin(v * np.pi * 2 + wheel) + .020 * np.cos(v * np.pi * 4)
        distance = x - wheel + wander
        wear = np.clip(.64 + .40 * tyre_weather, .10, 1)
        wheel_tracks += wear * np.exp(-(distance / .205) ** 2)
        wheel_sheen += wear * np.exp(-(distance / .087) ** 2)
    shoulder = np.clip((abs(x) - 3.7) / .9, 0, 1)
    water, shoreline = pooled_water(rng, x, z)
    damp = np.clip(.27 + .16 * periodic_noise(rng, 11, 23) + .13 * shoulder, .035, .60)
    compaction = 1 - .30 * wheel_tracks
    # Preserve the road's aggregate under the damp film. Only standing water
    # suppresses the macro relief, so wet/dry contrast is not a giant soft blob.
    grit = 6.3 * stones + 3.2 * grain + 5.8 * freckle
    base = (71 + 6.6 * broad + grit * compaction * (1 - .62 * water) - 4.5 * wheel_tracks
            - 7 * water - 4 * damp - 3 * shoreline - 13 * seal - 23 * cracks)
    # Cold aggregate separates the driving surface from its warm lamp glints.
    road = np.stack((base - 13 + 4 * shoulder, base - 4, base + 12 + 3.5 * water), axis=-1)
    rough_height = ((stones * .17 + grain * .061) * compaction - .66 * cracks) * (1 - .93 * water)
    dry_aggregate = aggregate_detail() * (1 - .97 * water) * compaction
    road += dry_aggregate[..., None] * .62
    rough_height += dry_aggregate * .013
    gloss = .16 + .085 * np.clip(stones, 0, 1) + .16 * damp + .09 * wheel_sheen + .12 * seal
    gloss += water * (.895 - gloss)
    gloss += .07 * shoreline * (1 - water)

    # A long shallow resurfacing repair breaks up the aggregate without a black
    # rectangular decal. Ragged feathered lips, mineral colour and relief stay
    # registered in all three maps; lane paint is applied afterwards.
    patch_edge = (abs((x + .16 + (z - 12.35) * .065) / .63) ** 4 +
                  abs((z - 12.35) / 2.06) ** 4) ** .25
    patch_edge += .049 * periodic_noise(rng, 51, 91)
    repair = np.clip((1.015 - patch_edge) * 25, 0, 1)
    join = np.clip(1 - abs(patch_edge - .98) / .045, 0, 1)
    repair_colour = np.stack((base - 5, base - 2, base + 1), axis=-1) + stones[..., None] * 1.4
    road += repair[..., None] * .71 * (repair_colour - road) - join[..., None] * 5
    rough_height += repair * (.055 + .036 * stones) - .15 * join
    gloss += repair * (.24 + .57 * water - gloss) * .47

    # Intermittent braking marks turn toward the wreck lane. The rubber
    # covers only dry peaks. The same curved paths drive albedo, normal
    # and smoothness before painting, so no transparent overlay is needed.
    for start, span, center, bend in ((1.2,6.8,-2.62,-.63),(13.7,7.6,1.97,1.08)):
        t = np.clip((z-start)/span,0,1)
        pressure = np.sin(np.pi*t)**1.4
        for offset in (-.66,.66):
            local = x-center-bend*t*t-offset + .009*stones
            trace = np.clip((.113-abs(local))*51,0,1)
            grooves = .58+.42*np.cos(152*local+.74*np.sin(23*z))**2
            skid = trace*pressure*grooves*np.clip(.75+.16*stones+.10*grain,0,1)*(1-water)
            road -= skid[...,None]*np.array([17,19,21])
            gloss += .15*skid
            rough_height -= .055*skid

    # Shattered pale stone and tar at the outer verge. Wet areas keep
    # their existing reflection and the clear lane edges are painted last.
    chips = np.clip((shoulder-.19)*1.25,0,1)*np.clip((stones-.86)*2.1,0,1)
    chips *= np.clip(.74+grain*.38,0,1)*(1-water)
    road += chips[...,None]*np.array([32,23,14])
    rough_height += chips*.18
    gloss -= chips*.09

    # Water runs through the grooves of the concrete apron. The russet
    # sediment and exposed fine aggregate follow the actual sloping shore.
    silt = shoreline * (.36 + .64 * shoulder) * np.clip(.54+.29*stones+.16*grain,0,1)
    road += silt[...,None]*np.array([24,11,1])
    rough_height += .15*silt
    # Patched utility trenches with a broken, tarred perimeter. Leave the
    # wheel paths visible through the infill. No UV discontinuity at the join.
    for cx,cz,dx,dz,bend in ((-1.09,4.35,1.63,.32,.14),(1.36,17.45,1.94,.39,-.21)):
        u=x-cx
        v=z-cz-u*bend
        lip=np.maximum(abs(u)-dx,abs(v)-dz)+.032*stones+.043*broad
        inside=np.clip(-lip*33,0,1)
        tar=np.clip(1-abs(lip+.025)*17,0,1)*(1-.83*water)
        road -= inside[...,None]*np.array([7,9,13])+tar[...,None]*np.array([23,24,28])
        rough_height -= tar*.33
        gloss += .21*tar
    # Weathered amber hatching marks the outer shoulders.
    edge=np.abs(x)
    band=np.clip((edge-4.02)*20,0,1)*np.clip((4.55-edge)*22,0,1)
    stripe=np.abs((z-.83*edge+1.15)%2.3-1.15)
    coat=band*np.clip((.158-stripe)*33,0,1)*np.clip(.77+.25*stones+.17*grain,0,1)*(1-.78*water)*(1-.81*cracks)
    road += coat[...,None]*(np.array([196,139,56])-road)
    gloss += coat*(.32-gloss)
    rough_height += .15*coat

    # Six dashes in the longer tile: physical paint widths and spacing stay fixed.
    wear = periodic_noise(rng, 112, 190) + .36 * grain + .22 * broad
    jitter = periodic_noise(rng, 9, 198) * .006
    dashed = (abs(abs(x) - 1.80 + jitter) < .052) & (np.abs((z + DASH_PERIOD / 2) % DASH_PERIOD - DASH_PERIOD / 2) < .79)
    edges = abs(abs(x) - 4.65 + jitter) < .044
    opacity = (dashed | edges) * np.clip(1.06 + .36 * wear, .20, 1) * (1 - .84 * cracks)
    paint = np.clip((180 + 15 * stones + 10 * grain - 28 * water)[..., None] * np.array([1., .965, .86]), 0, 245)
    road += opacity[..., None] * (paint - road)
    # Mineral bloom and broken lips make the larger branching splits
    # legible at running distance, even on compressed mobile textures.
    lip = np.clip(seal-cracks,0,1)*(1-water)*(.65+.25*stones)
    road += lip[...,None]*np.array([30,25,18])
    rough_height += .20 * opacity + .19 * lip
    gloss += opacity * (.36 + .40 * water - gloss)

    metallic = np.zeros_like(gloss)
    # One sealed bridge expansion joint per 23 m deck panel. The oblique cut
    # interrupts painted stripes and aggregate in exactly the same place in all
    # three maps. Its battered concrete nosing is flush with the driving surface.
    joint = abs(z - (10.28 + .055 * x))
    lip = joint - .122 - .013 * stones
    nosing = np.clip(-lip * 65, 0, 1)
    slot = np.clip((.025 - joint) * 166, 0, 1)
    steel = np.clip(1 - abs(joint - .034) / .013, 0, 1)
    mix = np.stack((base + 14, base + 12, base + 9), axis=-1)
    road += nosing[..., None] * (mix - road)
    road += slot[..., None] * (np.array([33, 36, 39]) - road)
    road += steel[..., None] * (np.array([97, 102, 104]) - road)
    rough_height += nosing * (-.08 - rough_height) - .56 * slot + .10 * steel
    gloss += nosing * (.26 + .12 * water - gloss) + .27 * steel
    metallic += .58 * steel

    # Cast-iron drainage pockets stay outside the wheel paths. Bent oxidation and wet
    # sediment collect in each recess, with reflected cool metal on the slat edges.
    for side, center in ((-1, 3.15), (1, 8.85), (-1, 15.6), (1, 20.4)):
        dx, dz = x - side * 4.35, z - center
        edge = np.maximum(abs(dx) - .165, abs(dz) - .398)
        frame = edge < 0
        pocket = (abs(dx) < .137) & (abs(dz) < .368)
        slat = ((dz + .36) % .062 < .023) | (abs(dx) < .015)
        shade = np.where(pocket & ~slat, 28 + 2.9 * stones,
                         70 + 4.8 * stones + 4 * grain + 9 * (dz % .062 < .014))
        iron = np.stack((shade + 4, shade + 2, shade + 1), axis=-1)
        road[frame] = iron[frame]
        metallic[frame] = np.where(pocket & ~slat, .03, .48)[frame]
        gloss[frame] = np.where(pocket & ~slat, .23, .57)[frame]
        rough_height[frame] = np.where(pocket & ~slat, -.58, .15)[frame]

    nx = (np.roll(rough_height, 1, 1) - np.roll(rough_height, -1, 1)) * 1.12
    ny = (np.roll(rough_height, -1, 0) - np.roll(rough_height, 1, 0)) * .97
    # Filter slopes before normalizing and encoding the half-resolution map.
    def half(a):
        return a.reshape(HEIGHT // 2, 2, SIZE // 2, 2).mean(axis=(1, 3))
    normals = np.stack((half(nx), half(ny), np.ones((HEIGHT // 2, SIZE // 2))), axis=-1)
    normals /= np.linalg.norm(normals, axis=-1, keepdims=True)
    packed = np.zeros((HEIGHT // 2, SIZE // 2, 4), dtype=np.uint8)
    packed[:, :, 0] = np.uint8(half(metallic) * 255)
    packed[:, :, 3] = np.uint8(half(np.clip(gloss, .12, .94)) * 255)
    Image.fromarray(np.uint8(np.clip(road, 0, 255))).save(ART / "Highway.png", optimize=True)
    Image.fromarray(np.uint8(normals * 127.5 + 127.5)).save(ART / "Highway_normal.png", optimize=True)
    Image.fromarray(packed).save(ART / "Highway_surface.png", optimize=True)

    build_reflection()


def build_reflection():
    """Bake a dark water edge and broken transverse reflections in one RGBA map."""
    n = 128
    sy, sx = (np.mgrid[:n, :n] + .5 - n / 2) / (n / 2)
    wobble = .11 * np.sin(5.8 * sy) + .05 * np.cos(20 * sy)
    radius = np.hypot((sx + wobble) / (.80 + .05 * np.cos(26 * sy)), sy / .96)
    ragged = .048 * np.sin(31 * sx + 20 * sy) * np.cos(32 * sy - 9 * sx)
    shoreline = np.clip((1 - radius + ragged) / .16, 0, 1)
    shoreline *= np.clip((.97 - np.maximum(abs(sx), abs(sy))) / .09, 0, 1)
    phase = 70 * sy + 2.6 * np.sin(16 * sy + 8.2 * sx) + 1.5 * np.cos(22 * sx - 13 * sy)
    ripples = .5 + .5 * np.sin(phase)
    flecks = (.5 + .5 * np.sin(57 * sx - 24 * sy) * np.cos(71 * sy + 23 * sx)) ** 1.7
    fragments = .54 + .46 * np.sin(18 * sx + 27 * sy) * np.cos(25 * sx - 31 * sy)
    glint = np.clip(np.exp(-4.1 * (sx + wobble) ** 2 - 1.85 * sy ** 2)
                    * (.045 + ripples ** 1.9 * (.66 + .47 * flecks) * (.54 + .65 * fragments)), 0, 1)
    alpha = shoreline * (.15 + .85 * glint)
    spill = np.full((n, n, 4), 255, dtype=np.uint8)
    spill[:, :, :3] = np.uint8(22 + 233 * glint[..., None] ** .57)
    spill[:, :, 3] = np.uint8(alpha * 255)
    Image.fromarray(spill).save(ART / "RoadReflection.png", optimize=True)



if __name__ == "__main__":
    build()
