"""Build the original city facade and window emission atlases for Unity."""

from argparse import ArgumentParser
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter


TILE = 256
PADDING = 16
SURFACE = TILE - 2 * PADDING
BRICK, CONCRETE, METAL, GLASS, RECESS, TIMBER, ROOF = range(7)
DEFAULT_OUTPUT = Path(__file__).resolve().parents[2] / "Assets/Resources/Textures"

# Each envelope has a different floor rhythm and mullion profile.
FACADES = (
    ((74, 84, 92), 5, 7, "office"),
    ((68, 80, 92), 4, 8, "office"),
    ((86, 77, 73), 4, 6, "brick"),
    ((79, 78, 77), 5, 7, "brick"),
    ((94, 98, 96), 4, 7, "concrete"),
    ((80, 87, 87), 5, 6, "concrete"),
    ((61, 74, 90), 6, 7, "glass"),
    ((58, 68, 82), 5, 9, "glass"),
)
SOLIDS = (
    ((94, 99, 100), "concrete"),
    ((57, 65, 71), "roof"),
    ((58, 65, 67), "storefront"),
    ((78, 66, 58), "roof"),
    ((57, 64, 64), "shutters"),
    ((59, 72, 85), "skylight"),
    ((65, 71, 74), "vent"),
    ((72, 76, 77), "service"),
)

# Damage is grouped by floor and riser. A handful of contiguous damaged bays
# reads at street distance more clearly than random cracks in every window.
FAILED_BAYS = {
    "office": {(0, 1), (0, 2), (1, 2), (1, 3), (0, 3)},
    "brick": {(1, 3), (2, 3), (2, 4), (3, 4)},
    "concrete": {(2, 1), (2, 2), (3, 2), (3, 3), (4, 3)},
    "glass": {(3, 2), (4, 2), (3, 3), (4, 3), (4, 4), (3, 5)},
}


def photograph_grain(rng, color):
    broad = Image.fromarray(rng.integers(0, 255, (7, 8), dtype=np.uint8))
    weather = np.asarray(broad.resize((SURFACE, SURFACE), Image.Resampling.BICUBIC), dtype=float)
    grain = rng.integers(-3, 4, (SURFACE, SURFACE))
    shade = np.round(0.08 * (weather - 127) + grain)
    return Image.fromarray(np.uint8(np.clip(np.asarray(color)[None, None, :] + shade[:, :, None], 0, 255)))


def shade(color, amount):
    return tuple(max(0, min(255, value + amount)) for value in color)


def brickwork(draw, rng, color):
    for top in range(0, SURFACE, 8):
        offset = 12 if top % 16 else 0
        for left in range(offset - 24, SURFACE, 24):
            tint = shade(color, int(rng.integers(-12, 8)))
            draw.rectangle((left, top, left + 22, top + 6), tint)
            draw.line((left, top + 6, left + 22, top + 6), shade(tint, -15))
    draw.line((0, 0, 0, SURFACE - 1), shade(color, -12), width=2)


def glazing(draw, emission, finish, rng, box, active, fractured):
    left, top, right, bottom = box
    glass = (43, 56, 70)
    glow = (184, 112, 60) if rng.random() < .86 else (89, 137, 161)
    if active:
        glass = shade(glow, -18)
    draw.rectangle(box, shade(glass, -18))
    finish.rectangle(box, fill=METAL)
    finish.rectangle((left+1, top+1, right-1, bottom-1), fill=GLASS)
    if right - left > 5 and bottom - top > 5:
        for y in range(top + 1, bottom):
            amount = int((bottom - y) * (22 if active else 13) / (bottom - top))
            draw.line((left + 1, y, right - 1, y), shade(glass, amount - 8))
    if active:
        emission.rectangle((left + 1, top + 1, right - 1, bottom - 1), glow)
        if bottom - top > 8:
            emission.line((left + 1, top + 1, right - 1, top + 1), shade(glow, 18))
        # Light comes from an interior, with an unlit sill and partially drawn
        # blinds, rather than a uniformly emissive rectangle on the facade.
        if right-left>10 and rng.random()<.62:
            blind_bottom=top+max(3,(bottom-top)//3)
            for y in range(top+2,blind_bottom,3):
                draw.line((left+1,y,right-1,y),(61,58,51))
                emission.line((left+1,y,right-1,y),(19,13,8))
        if right-left>12 and rng.random()<.38:
            edge=left+max(3,(right-left)//4)
            draw.rectangle((left+1,top+1,edge,bottom-1),(51,48,43))
            emission.rectangle((left+1,top+1,edge,bottom-1),(13,8,5))
        draw.line((left+1,bottom-1,right-1,bottom-1),shade(glass,-32))
        emission.line((left+1,bottom-1,right-1,bottom-1),(0,0,0))
    elif fractured:
        # Glazed splinters stay against the frame, while the recess reads as a dark hole.
        hole = ((left + 2, top + 1), (right - 1, top + 1), (right - 1, bottom - 2),
                (right - 5, (top + bottom) // 2))
        draw.polygon(hole, (31, 38, 46))
        finish.polygon(hole, fill=RECESS)
        draw.line((left + 3, top + 2, left + 6, (top + bottom) // 2, right - 2, bottom - 3),
                  (82, 100, 115))
        if right-left>12 and bottom-top>10 and rng.random()<.42:
            # A few boarded openings distinguish abandoned floors without
            # changing the building's geometry or hiding the street silhouette.
            draw.line((left+2,bottom-3,right-2,top+3),(71,62,51),width=3)
            finish.line((left+2,bottom-3,right-2,top+3), fill=TIMBER, width=3)
            draw.line((left+3,bottom-4,right-3,top+2),(102,87,68))
    else:
        draw.line((left + 2, top + 2, right - 2, top + 2), shade(glass, 19))
    # Bake each room independently of the structural damage RNG. The
    # bottom silhouette and warm ceiling give lit bays depth at low mip.
    if active and right-left>=10 and bottom-top>=9:
        key=(left*31 + top*7 + right) % 7
        lamp=shade(glow,47)
        draw.line((left+3,top+2,right-3,top+2),lamp)
        emission.line((left+3,top+2,right-3,top+2),lamp)
        if key<=4:
            corner=right-2-(right-left)//(2+key%2)
            cap=bottom-max(3,(bottom-top)//(3+key%2))
            bounds=(corner,cap,right-1,bottom-1)
            draw.rectangle(bounds,(37,39,44))
            emission.rectangle(bounds,(0,0,0))
            finish.rectangle(bounds,fill=RECESS)
            draw.line((corner,cap,right-1,cap),(114,78,53))
        if key%2==0:
            x=left+(right-left)//3
            draw.line((x,top,x,bottom),(37,42,49),width=2)
            finish.line((x,top,x,bottom),fill=METAL,width=2)
            emission.line((x,top,x,bottom),0,width=2)
    if right - left > 17:
        center = (left + right) // 2
        draw.line((center, top, center, bottom), (31, 37, 42))
        finish.line((center, top, center, bottom), fill=METAL)
        emission.line((center, top, center, bottom), (0, 0, 0))


def failed_glazing(draw, emission, finish, rng, box, color, kind):
    left, top, right, bottom = box
    # Keep the frame geometry and the rough inside of the damaged opening in
    # the same UV cell. Broken glass remains only on selected edges.
    draw.rectangle(box, shade(color, -28))
    finish.rectangle(box, METAL)
    inner = (left + 1, top + 1, right - 1, bottom - 1)
    draw.rectangle(inner, (24, 29, 34))
    finish.rectangle(inner, RECESS)
    emission.rectangle(box, (0, 0, 0))
    middle = (left + right) // 2
    sliver = ((left + 1, top + 1), (middle, top + 1),
              (left + 3, top + (bottom - top) // 2), (left + 1, bottom - 1))
    draw.polygon(sliver, (56, 73, 82))
    finish.polygon(sliver, GLASS)
    draw.line((left + 3, top + (bottom - top) // 2, middle, top + 1), (91, 109, 113))
    if kind in ("brick", "concrete") and rng.random() < .62:
        for offset in (0, 5):
            y = min(bottom - 2, top + 6 + offset)
            draw.line((left + 1, y + 2, right - 1, y - 1), (83, 71, 57), width=3)
            finish.line((left + 1, y + 2, right - 1, y - 1), fill=TIMBER, width=3)
    elif right - left > 12:
        # A few damaged curtains block the void unevenly. Window borders are
        # still dark enough to separate the lit rooms next to them.
        draw.line((right - 3, top + 3, right - 3, bottom - 1), (47, 49, 45), width=2)


def facade_tile(rng, color, columns, floors, kind, worn=False):
    albedo = photograph_grain(rng, color)
    mask = Image.new("RGB", albedo.size)
    material = Image.new("L", albedo.size, BRICK if kind == "brick" else CONCRETE)
    draw, emit, finish = ImageDraw.Draw(albedo), ImageDraw.Draw(mask), ImageDraw.Draw(material)
    if kind == "brick":
        brickwork(draw, rng, color)

    top_trim = 9 if kind in ("brick", "concrete") else 6
    span = SURFACE - top_trim * 2
    for floor in range(floors):
        top = top_trim + floor * span // floors
        bottom = top_trim + (floor + 1) * span // floors
        if kind in ("concrete", "glass"):
            draw.line((0, top, SURFACE - 1, top), shade(color, -19), width=2)
            draw.line((0, top + 2, SURFACE - 1, top + 2), shade(color, 13))
        for col in range(columns):
            left = 8 + col * (SURFACE - 16) // columns
            right = 8 + (col + 1) * (SURFACE - 16) // columns
            inset = 8 if kind == "brick" else 4 if kind in ("office", "concrete") else 1
            head, sill = top + (4 if kind == "glass" else 6), bottom - (3 if kind == "glass" else 5)
            pane = (left + inset, head, right - inset, sill)
            draw.rectangle((pane[0] - 2, head - 1, pane[2] + 2, sill + 2), shade(color, -27))
            active = rng.random() < .255
            damaged = worn and (col, floor) in FAILED_BAYS[kind]
            if damaged:
                # A plume stains the lintel above each blown-out bay.
                for k in range(min(head-top,6)):
                    inset=k*2
                    draw.line((pane[0]+inset,head-1-k,pane[2]-inset,head-1-k),
                              shade(color,-min(47,44-k*6)))
                failed_glazing(draw, emit, finish, rng, pane, color, kind)
            else:
                glazing(draw, emit, finish, rng, pane, active, rng.random() < .24)
            if kind in ("brick", "concrete"):
                draw.line((pane[0] - 2, sill + 2, pane[2] + 2, sill + 2), shade(color, 18), width=2)
                # Recessed reveal and runoff shadow follow the architecture.
                draw.line((pane[0]-2,head,pane[0]-2,sill+1),shade(color,-36))
                for x in (pane[0],pane[2]):
                    draw.line((x,sill+4,x,min(bottom-1,sill+8)),shade(color,-21 if damaged else -13))

    if kind in ('office','glass'):
        for col in range(1,columns):
            x=8+col*(SURFACE-16)//columns
            draw.line((x-1,top_trim,x-1,SURFACE-top_trim),shade(color,-24))
            draw.line((x+1,top_trim,x+1,SURFACE-top_trim),shade(color,10))
            emit.line((x-1,top_trim,x-1,SURFACE-top_trim),(0,0,0),width=2)
            finish.rectangle((x-1,top_trim,x+1,SURFACE-top_trim), fill=METAL)

    draw.rectangle((0, 0, SURFACE - 1, top_trim - 2), shade(color, -7))
    draw.line((0, 2, SURFACE - 1, 2), shade(color, 16), width=2)
    draw.rectangle((0, SURFACE - top_trim + 1, SURFACE - 1, SURFACE - 1), shade(color, -15))
    finish.rectangle((0, 0, SURFACE-1, top_trim-2), fill=CONCRETE)
    finish.rectangle((0, SURFACE-top_trim+1, SURFACE-1, SURFACE-1), fill=CONCRETE)
    # Mineral and smoke deposits collect beneath lintels and down the
    # exterior piers. Roughen masonry and exposed metal only.
    yy, xx = np.mgrid[:SURFACE, :SURFACE]
    column_width = (SURFACE - 16) / columns
    pier = (xx - 8 + column_width*.5) % column_width - column_width*.5
    ripples = .7 + .30*np.cos(.17*yy + .20*np.sin(xx*.25))
    streak = np.exp(-((pier - .7*np.sin(.07*yy)) / 3.2)**2)
    weather = (streak * ripples * (1 if worn else .52) *
               np.clip(yy / 48, 0, 1))
    ids = np.asarray(material)
    wall = (ids == BRICK) | (ids == CONCRETE) | (ids == METAL)
    color_pixels = np.asarray(albedo,dtype=float)
    color_pixels -= (weather*wall)[...,None] * np.array([18, 19, 18])
    # Dark runnels and a warm, scorched lintel follow only failed bays.
    # Mask by surface ID so the glass and the interior light keep their hue.
    if worn:
        for col,floor in sorted(FAILED_BAYS[kind]):
            center = 8+(col+.5)*column_width
            distance = top_trim + floor*span/floors + 6 - yy
            skew = (xx-center+2.7*np.sin(.27*yy)+.11*distance)
            width = column_width*(.30+.032*np.sin(xx*2))
            soot = np.exp(-(skew/width)**2-np.abs(distance)/15.0)*wall
            color_pixels *= 1-.64*soot[...,None]
            color_pixels += soot[...,None]*np.array([17,5,0])
    albedo = Image.fromarray(np.uint8(np.clip(color_pixels, 0, 255)))
    return albedo, mask, material


def street_podium(rng, color, kind):
    albedo = photograph_grain(rng, color)
    emission = Image.new("RGB", albedo.size)
    material = Image.new("L", albedo.size, CONCRETE)
    draw, emit, finish = (ImageDraw.Draw(layer) for layer in (albedo, emission, material))
    # A stone base, a cast lintel and a drip course stay continuous at the
    # corners. Frame the interior bays above the boot-scuffed kick plates.
    for y, tint in ((15, 19), (19, -21), (30, -14), (193, 16), (200, -20)):
        draw.line((0, y, SURFACE-1, y), shade(color, tint), width=3)
    if kind == "storefront":
        for bay, (left, right) in enumerate(((9, 72), (78, 144), (150, 214))):
            opening = (left, 37, right, 186)
            glazing(draw, emit, finish, rng, opening, active=bay == 1, fractured=bay == 2)
            if bay == 1:
                # The battery-lit shop has a dark shelf and silhouettes of
                # discarded stock behind the glass. Only the room emits.
                for x, top, width in ((83, 130, 12), (100, 116, 9), (115, 136, 17)):
                    draw.rectangle((x, top, x+width, 159), (44, 43, 38))
                    emit.rectangle((x, top, x+width, 159), (0, 0, 0))
                draw.rectangle((left+2, 159, right-2, 168), (52, 46, 37))
                emit.rectangle((left+2, 159, right-2, 168), (0, 0, 0))
            # Metal security shutters stop at three different heights.
            stop = (149, 68, 117)[bay]
            draw.rectangle((left, 37, right, stop), (63, 67, 68))
            finish.rectangle((left, 37, right, stop), METAL)
            emit.rectangle((left, 37, right, stop), (0, 0, 0))
            for y in range(42, stop-2, 8):
                draw.line((left+1, y, right-1, y), (89, 90, 86), width=2)
                draw.line((left+1, y+2, right-1, y+2), (45, 49, 50))
    else:
        # A service entrance has two banks of recessed louvers, a bolted
        # inspection door and a faded amber double-chevron on its housing.
        for left, right in ((10, 68), (74, 133)):
            box = (left, 44, right, 161)
            draw.rectangle(box, (34, 39, 42), outline=(92, 91, 84), width=3)
            finish.rectangle(box, RECESS)
            for y in range(54, 151, 13):
                louver = [(left+4, y), (right-4, y), (right-5, y+7), (left+6, y+7)]
                draw.polygon(louver, (71, 78, 79))
                finish.polygon(louver, METAL)
                draw.line((left+5, y+1, right-5, y+1), (99, 101, 95))
        door = (146, 36, 211, 188)
        draw.rectangle(door, (57, 64, 62), outline=(31, 37, 37), width=3)
        finish.rectangle(door, METAL)
        for offset in (0, 13):
            draw.line((157+offset, 87, 165+offset, 100, 157+offset, 113), (155, 117, 65), width=4)
        draw.rectangle((197, 116, 201, 135), (101, 102, 95))
        for x in (152, 205):
            for y in (44, 179):
                draw.ellipse((x-2, y-2, x+2, y+2), fill=(45, 47, 46), outline=(96, 98, 91))
    return albedo, emission, material


# The old shutter occupies the left 88 pixels. The rest holds four vertical
# blade signs with black gutters, from the hospital to the evacuation lift.
SIGN_X = (94, 127, 160, 193)


def frontage_signs(draw, emit, finish):
    for i, x in enumerate(SIGN_X):
        lamp = ((255,145,54), (255,91,44), (97,203,235), (255,182,72))[i]
        bg = (28,36,43)
        draw.rectangle((x,3,x+29,220), bg, outline=(125,125,116),width=2)
        finish.rectangle((x,3,x+29,220),METAL)
        def tube(coords, width=3):
            points=[(x+u,v) for u,v in coords]
            draw.line(points,lamp,width=width,joint="curve")
            emit.line(points,lamp,width=width,joint="curve")
            finish.line(points,GLASS,width=width,joint="curve")
        # A first-aid cross, hotel H, parking P or high-voltage bolt.
        if i==0:
            tube([(15,31),(15,68)],6)
            tube([(6,49),(23,49)],9)
        elif i==1:
            for u in (8,21):
                tube([(u,26),(u,75)],4)
            tube([(8,50),(20,50)],4)
        elif i==2:
            tube([(8,74),(8,27),(18,27),(22,32),(22,46),(18,51),(8,51)],4)
        else:
            tube([(20,24),(7,53),(20,48),(10,77)],4)
        for u in (5,24):
            tube([(u,96),(u,190)],2)
        for y in (110,133,156):
            if i==1 and y==133:
                continue
            tube([(9,y),(15,y+9),(20,y)],3)
        for y in (14,201):
            tube([(7,y),(22,y)],2)


def solid_tile(rng, color, kind):
    if kind in ("storefront", "service"):
        return street_podium(rng, color, kind)
    albedo = photograph_grain(rng, color)
    material = Image.new("L", albedo.size, METAL if kind in ("vent","shutters","skylight") else
                         ROOF if kind == "roof" else CONCRETE)
    draw, finish = ImageDraw.Draw(albedo), ImageDraw.Draw(material)
    if kind in ("roof", "vent"):
        for x in range(10, SURFACE, 28):
            draw.line((x, 0, x, SURFACE - 1), shade(color, -23), width=2)
            draw.line((x + 2, 0, x + 2, SURFACE - 1), shade(color, 14))
    if kind in ("vent", "shutters"):
        for y in range(4, SURFACE, 10):
            draw.line((2, y, SURFACE - 3, y), shade(color, -20), width=2)
            draw.line((2, y + 2, SURFACE - 3, y + 2), shade(color, 12))
    if kind == "skylight":
        for col in range(3):
            left = 9 + col * 76
            draw.rectangle((left, 24, left + 62, SURFACE - 20), shade(color, -23),
                           outline=shade(color, -32), width=3)
            finish.rectangle((left+3, 27, left+59, SURFACE-23), fill=GLASS)
            for y in range(32, SURFACE - 22, 16):
                draw.line((left + 4, y, left + 58, y + 3), shade(color, -9))
    if kind == "concrete":
        for y in (60, 119, 178):
            draw.line((0, y, SURFACE - 1, y), shade(color, -17))
    emission = Image.new("RGB", albedo.size)
    if kind == "shutters":
        frontage_signs(draw,ImageDraw.Draw(emission),finish)
    return albedo, emission, material


def weather_tile(albedo, rng):
    streaks = Image.new("L", albedo.size)
    draw = ImageDraw.Draw(streaks)
    for _ in range(32):
        x, y = rng.integers(0, SURFACE, 2)
        length = int(rng.integers(12, 96))
        draw.polygon(((int(x) - 2, int(y)), (int(x) + 2, int(y)),
                      (int(x) + 1, min(int(y) + length, SURFACE - 1))),
                     int(rng.integers(12, 33)))
    grime = np.asarray(streaks.filter(ImageFilter.GaussianBlur(1.4)), dtype=float)
    pixels = np.asarray(albedo, dtype=float) - grime[:, :, None] * np.asarray((.75, .9, 1.0))
    return Image.fromarray(np.uint8(np.clip(pixels, 0, 255)))


def with_padding(tile):
    pixels = np.pad(np.asarray(tile), ((PADDING, PADDING), (PADDING, PADDING), (0, 0)), mode="edge")
    return Image.fromarray(pixels)


def relief_and_finish(color, material):
    # Material IDs come from the exact strokes that drew the wall, glass, cracked
    # openings and mullions. Window lighting is independent of the pane surface.
    ids = np.asarray(material)
    gray = np.asarray(color.convert("L"), dtype=float) / 255
    low = np.asarray(color.convert("L").filter(ImageFilter.GaussianBlur(1.8)), dtype=float) / 255
    detail = gray - low
    # Heights in bake-space texels, not a displacement of the building.
    height = np.choose(ids, [.08, .13, .46, -.29, -.61, .19, .10])
    bevel = Image.fromarray(np.uint8(np.clip((height+.65)*178, 0, 255))).filter(ImageFilter.GaussianBlur(.6))
    height = np.asarray(bevel, dtype=float)/178 + detail*np.choose(ids, [1.2, .73, .52, .035, .03, 1.1, .65])
    dy, dx = np.gradient(height)
    normal = np.stack((-dx*1.85, dy*1.85, np.ones_like(dx)), axis=-1)
    normal /= np.linalg.norm(normal, axis=-1, keepdims=True)
    # Glass is a polished dielectric. Oxidized metal profiles have a lower gloss.
    metal = np.choose(ids, [0, 0, 156, 0, 0, 0, 14])
    gloss = np.choose(ids, [38, 49, 114, 208, 22, 57, 64]) + np.clip(detail*41, -10, 10)
    packed = np.zeros((*ids.shape,4), dtype=np.uint8)
    packed[...,0] = metal
    packed[...,3] = np.uint8(gloss)
    return Image.fromarray(np.uint8(normal*127.5+127.5)), Image.fromarray(packed)


def save_atlases(output):
    albedo = Image.new("RGB", (TILE * 4, TILE * 4))
    emission = Image.new("RGB", albedo.size)
    normals = Image.new("RGB", albedo.size)
    finish = Image.new("RGBA", albedo.size)
    for index in range(16):
        rng = np.random.default_rng(1027 + index * 11)
        if index < len(FACADES):
            color, mask, material = facade_tile(rng, *FACADES[index], worn=bool(index % 2))
        else:
            color, mask, material = solid_tile(rng, *SOLIDS[index - len(FACADES)])
        origin = index % 4 * TILE, index // 4 * TILE
        colored = weather_tile(color, rng)
        normal, packed = relief_and_finish(colored, material)
        albedo.paste(with_padding(colored), origin)
        normals.paste(with_padding(normal), origin)
        finish.paste(with_padding(packed), origin)
        emission.paste(with_padding(mask), origin)
    output.mkdir(parents=True, exist_ok=True)
    albedo.save(output / "city_facades.png", optimize=True)
    emission.save(output / "city_facades_emission.png", optimize=True)
    normals.save(output / "city_facades_normal.png", optimize=True)
    finish.save(output / "city_facades_surface.png", optimize=True)


if __name__ == "__main__":
    parser = ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, default=DEFAULT_OUTPUT)
    save_atlases(parser.parse_args().output)
