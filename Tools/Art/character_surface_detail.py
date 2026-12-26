"""Registered surface maps for the existing CC0 MakeHuman UVs.

No atlas rectangles or model UVs are changed here. Garment wear follows the
source proxy's actual knee/elbow/hem positions and authored AO/normal seams.
Skin landmarks were measured on data/3dobjs/base.obj, not guessed in atlas space.
"""
from io import BytesIO
from character_atlas import PAD
import numpy as np
from PIL import Image, ImageDraw, ImageFilter


def pixels(image):
    return np.asarray(image, dtype=np.float32)


def rgb(array):
    return Image.fromarray(np.uint8(np.clip(array, 0, 255)))


def read_image(pack, path, size, mode="RGB"):
    return Image.open(BytesIO(pack.read(path))).convert(mode).resize(size, Image.Resampling.LANCZOS)


def blur(field, radius):
    # Pillow's floating point mode does not support GaussianBlur. Rescale signed
    # fields explicitly so this helper also works for normal-map components.
    low, high = float(field.min()), float(field.max())
    if high-low < 1e-7:
        return np.full_like(field, low)
    image = Image.fromarray(np.uint8(np.clip((field-low)*255/(high-low), 0, 255)))
    return pixels(image.filter(ImageFilter.GaussianBlur(radius)))*(high-low)/255+low


def grain(size, seed, radius):
    field = np.random.default_rng(seed).random((size[1], size[0]), dtype=np.float32)
    field = blur(field, radius)
    return (field-field.mean()) / max(float(field.std()), .0001)


def normal_from_height(height, strength=3):
    dy, dx = np.gradient(height)
    vectors = np.stack((-dx*strength, dy*strength, np.ones_like(height)), axis=-1)
    vectors /= np.linalg.norm(vectors, axis=-1, keepdims=True)
    return rgb(vectors*127.5+127.5)


def normalize_normal(image):
    vectors = pixels(image)/127.5-1
    # Some CC0 normal maps contain black/white unused UV background. They are
    # not tangent normals and must not bleed into a mipmapped seam border.
    invalid = (vectors[:, :, 2] < .20) | (vectors.min(axis=-1) > .95)
    vectors[invalid] = (0, 0, 1)
    vectors /= np.maximum(np.linalg.norm(vectors, axis=-1, keepdims=True), .0001)
    return rgb(vectors*127.5+127.5)


def relief(source, strength=.07):
    gray = pixels(source.convert("L"))/255
    return (gray-blur(gray, 1.7))*strength


def combine_normal(source, height, strength=2):
    original = pixels(source)/127.5-1
    bump = pixels(normal_from_height(height, strength))/127.5-1
    combined = np.dstack((original[:, :, 0]+bump[:, :, 0],
                          original[:, :, 1]+bump[:, :, 1],
                          original[:, :, 2]*bump[:, :, 2]))
    combined /= np.maximum(np.linalg.norm(combined, axis=-1, keepdims=True), .0001)
    return rgb(combined*127.5+127.5)


def surface(metallic, smoothness):
    packed = np.zeros((*smoothness.shape, 4), dtype=np.uint8)
    packed[:, :, 0] = np.uint8(np.clip(metallic, 0, 255))
    packed[:, :, 3] = np.uint8(np.clip(smoothness, 0, 255))
    return Image.fromarray(packed)


def proxy_fields(pack, garment, size):
    """Rasterize native OBJ UVs to source physical XYZ; no Blender dependency.

    The atlas inset rescales these UVs uniformly during export. Its
    coordinates must be applied to the image too (see inset()).
    """
    points, uvs, faces = [], [], []
    for line in pack.read(f"clothes/{garment}/{garment}.obj").decode().splitlines():
        words = line.split()
        if not words:
            continue
        if words[0] == "v":
            points.append(tuple(map(float, words[1:4])))
        elif words[0] == "vt":
            uvs.append(tuple(map(float, words[1:3])))
        elif words[0] == "f":
            face = [tuple(int(x)-1 for x in word.split("/")[:2]) for word in words[1:]]
            faces.extend((face[0], face[i], face[i+1]) for i in range(1, len(face)-1))
    # Identify genuinely separate trouser components before rasterizing. The
    # scout's source has a red waist facing above the old height cutoff; a
    # global higher cutoff would also recolor the overlapping jacket hem.
    parents=list(range(len(points)))
    def root(index):
        while parents[index]!=index:
            parents[index]=parents[parents[index]];index=parents[index]
        return index
    for triangle in faces:
        first=root(triangle[0][0])
        for index,_ in triangle[1:]:parents[root(index)]=first
    tops={}
    for index,point in enumerate(points):tops[root(index)]=max(tops.get(root(index),-100),point[1])
    lower={index for index in range(len(points)) if tops[root(index)]<2.5}
    points, uvs = np.array(points), np.array(uvs)
    xyz = np.zeros((size[1], size[0], 3), dtype=np.float32)
    covered = np.zeros((size[1], size[0]), dtype=bool)
    trousers = np.zeros((size[1], size[0]), dtype=bool)
    for triangle in faces:
        ids, indices = zip(*triangle)
        coords = uvs[list(indices)] * np.array([size[0]-1, -(size[1]-1)])
        coords[:, 1] += size[1]-1
        a, b, c = coords
        left, top = np.maximum(np.floor(coords.min(axis=0)).astype(int), 0)
        right, bottom = np.minimum(np.ceil(coords.max(axis=0)).astype(int), np.array(size)-1)
        if left > right or top > bottom:
            continue
        yy, xx = np.mgrid[top:bottom+1, left:right+1]
        denominator = (b[1]-c[1])*(a[0]-c[0])+(c[0]-b[0])*(a[1]-c[1])
        if abs(denominator) < 1e-7:
            continue
        wa = ((b[1]-c[1])*(xx-c[0])+(c[0]-b[0])*(yy-c[1])) / denominator
        wb = ((c[1]-a[1])*(xx-c[0])+(a[0]-c[0])*(yy-c[1])) / denominator
        wc = 1-wa-wb
        mask = (wa >= -.001) & (wb >= -.001) & (wc >= -.001)
        positions = (wa[:, :, None]*points[ids[0]]+wb[:, :, None]*points[ids[1]]+
                     wc[:, :, None]*points[ids[2]])
        xyz[top:bottom+1, left:right+1][mask] = positions[mask]
        covered[top:bottom+1, left:right+1] |= mask
        if ids[0] in lower:trousers[top:bottom+1,left:right+1] |= mask
    return xyz, covered, trousers


def field_seams(xyz, coverage, denim):
    """Cut lines in the 3D pattern, so they meet across native UV seams."""
    x,y,z = np.moveaxis(xyz,2,0)
    # A shallow back yoke runs shoulder to shoulder. The V at the seat
    # follows the belt; outward panels turn down the sides of each leg.
    across = abs(x)
    rear = np.clip((.3-z)*1.6,0,1)
    yoke = abs(y-(5.06+.20*across+.07*z))
    seat = abs(y-(.14+.26*across-.20*z))
    behind = abs(across-(1.26-.16*y)+.12*z)
    panel = np.where(y < -.48, behind, seat)
    outside = np.minimum(abs(z-.25)+np.maximum(1.7-across,0),panel)
    distance = np.where(denim, outside, yoke)
    band = np.where(denim,np.clip((y+6.9)*3,0,1),
                    np.clip((2.72-across)*2.8,0,1))
    fade = coverage*rear*band
    piping = np.exp(-((distance-.054)/.031)**2)*fade
    welt = np.exp(-(distance/.025)**2)*fade
    phase = np.where(denim & (y < -.48),y,x)
    stitch = np.clip(.52+.94*np.sin(phase*58),0,1)*piping
    return piping, welt, stitch


def garment_maps(pack, garment, size, color, infected, seed):
    path = f"clothes/{garment}/{garment}"
    source = read_image(pack, path+"_diffuse.png", size)
    source_pixels = pixels(source)/255
    gray = source_pixels @ np.array([.26, .58, .16])
    ao = pixels(read_image(pack, path+"_ao.png", size, "L"))/255
    normal = normalize_normal(read_image(pack, path+"_normal.png", size))
    normal_vectors = pixels(normal)/127.5-1
    xyz, coverage, trouser_component = proxy_fields(pack, garment, size)
    # Native +Y is up. Values are measured on the CC0 base's helper joints.
    height = xyz[:, :, 1]
    front = np.clip((xyz[:, :, 2]-.05)*1.4, 0, 1)
    knees = np.exp(-((height+3.694825)/.58)**2)*front*(abs(xyz[:, :, 0]) < 2.6)
    elbows = np.exp(-((height-3.493188)/.48)**2)*(abs(xyz[:, :, 0]) > 2.6)
    hem = np.clip((-5.3-height)/2.2, 0, 1)
    pressure = np.clip(knees+elbows+.28*hem, 0, 1)*coverage
    # The source's denim islands are retained as trousers; its seam/pocket/lapel
    # shading is preserved instead of replacing it with a flat silhouette tint.
    denim = ((source_pixels[:, :, 2] > source_pixels[:, :, 0]*1.12) &
             (source_pixels[:, :, 2] > source_pixels[:, :, 1]*1.03) & (height < 1.2))
    if not infected:
        # Native source trousers include a red/olive waist facing which did
        # not pass the blue-denim test. Keep their actual seams/folds, but use
        # one charcoal trouser fabric up to the waistband on both survivors.
        denim |= (height < 1.2) | trouser_component
    fabric_color = np.where(denim[:, :, None], np.array([43, 49, 51]), np.array(color))
    paint = gray[:, :, None]*fabric_color*2.18
    source_chroma = source_pixels-gray[:, :, None]
    paint += source_chroma*18
    # Existing source normals and AO identify actual folded and sewn edges. A
    # small high pass makes their thread and worn crest readable after mipmaps.
    seam = np.clip(np.linalg.norm(normal_vectors[:, :, :2], axis=-1)-.12, 0, .55)
    ridge = np.maximum(gray-blur(gray, max(1, size[0]/230)), 0)
    wrinkle = np.clip(1-ao, 0, 1)
    weave = grain(size, seed, .40)
    patina = np.clip(.48+grain(size, seed+1, size[0]/60)*.20, 0, 1)
    abrasion = pressure*(.42+.58*patina)+ridge*2.4+seam*.35
    paint += abrasion[:, :, None]*np.array([17, 17, 14])
    paint *= (1-wrinkle*.22)[:, :, None]
    paint += weave[:, :, None]*1.05
    dirt = (hem*.22+wrinkle*.20+pressure*.08)*patina*coverage
    folds = np.zeros_like(height)
    trim = 0.
    wear_gloss = 0.
    if infected:
        dirt += (np.clip(patina-.43, 0, .6)*(.45+.55*hem)+wrinkle*.24)*coverage
        paint *= (1-dirt*.78)[:, :, None]
        # Mud desaturates fibres. Dried blood is confined to the source's chest
        # fabric, near the existing torn-open torso region, not screen stripes.
        chest = np.exp(-((height-4.2)/1.0)**2)*front
        stain = chest*np.clip(patina-.38, 0, .6)*.50
        paint = paint*(1-stain[:, :, None])+np.array([54, 30, 26])*stain[:, :, None]
        # Worn canvas darkens under the chest and at the cuff. Contrast
        # follows the original stitching and is broken up by dried dust.
        edge = np.maximum(0.,gray-blur(gray,3.8))
        rust = np.clip(patina*1.6-.77+weave*.055,0,1)*coverage
        stain = rust*(.16+.42*hem+.32*pressure+.18*wrinkle)
        paint += edge[:,:,None]*[39,33,26]
        paint += stain[:,:,None]*[39,21,6]
        folds = (gray-blur(gray,3.8))*coverage
        trim = edge*.038-stain*.031
        wear_gloss = edge*24-12*stain
    else:
        # Broad compression folds follow the fitted garment's physical
        # coordinates across UV seams. Keep them at the knees and sleeves,
        # with small worn crests and darker valleys under the same relief.
        # Pull lines run across the back of the knee and fan out from
        # the two shoulder straps. Work in garment space across UV islands.
        rear = np.clip((.10-xyz[:,:,2])*1.9,0,1)
        bend = np.exp(-((height+3.68)/.65)**2)*rear
        ankle = np.exp(-((height+5.9)/.78)**2)
        shoulder = np.exp(-((height-4.6)/1.2)**2)*rear
        fold_zone = (.72*knees+.82*elbows+.95*bend+.68*ankle)*coverage
        folds = np.sin((height + .23*abs(xyz[:, :, 0]) - .31*xyz[:, :, 2])*18)*fold_zone
        folds += .66*shoulder*np.sin((height-.58*abs(xyz[:,:,0]))*13+patina)*coverage
        creases = (gray-blur(gray, max(2,size[0]/85))) + .24*(ao-blur(ao,5))
        paint += np.clip(creases*104,-20,22)[:,:,None]
        # Distinguish worn denim from the jacket in the shaded chase view.
        paint *= np.where(denim,1.10,1.16)[:,:,None]
        paint += (patina-.5)[:,:,None]*np.array([10,8,7])
        paint *= (1-dirt*.50)[:, :, None]
        paint += folds[:, :, None]*np.array([8, 8, 7])
        paint += (seam*3 + ridge*6)[:, :, None]*np.array([1., .94, .84])
        piping,welt,stitch = field_seams(xyz,coverage,denim)
        x,y,z = np.moveaxis(xyz,2,0)
        # Diagonal twill, broader fade at stress points and warm road
        # dust. Retain the source lapels and folds instead of tinting them.
        twill = np.sin(45*(y+.42*abs(x)-z*.22)+.38*weave)*coverage
        rub = np.clip(.20+patina*.55+weave*.11,0,1)
        wear = coverage*(np.clip(pressure+seam*.85+wrinkle*.26,0,1)*rub+.28*hem)
        highlight = np.clip(.35+gray*.75+seam,0,1)
        paint += (24*piping-35*welt+28*stitch+2.6*twill)[:,:,None]*[1,.89,.73]
        paint += (wear*highlight)[:,:,None]*[32,24,17]
        paint *= np.where(denim[:,:,None],[.93,1.,1.09],
                          [1.23,.94,.90] if garment=='male_casualsuit05' else [.92,.99,1.04])
        trim = .067*piping-.081*welt+.034*stitch+.011*twill+.016*wear
        wear_gloss = 14*piping-11*welt+9*stitch+wear*13
    fine_height = weave*.0028+ridge*.026-seam*.008+folds*.024+trim
    final_normal = combine_normal(normal, fine_height, 2.5)
    gloss = np.clip(37+abrasion*13-dirt*25+gray*5+folds*4+wear_gloss, 18, 83)
    return rgb(paint), final_normal, surface(0, gloss)


# UVs on MakeHuman data/3dobjs/base.obj, bottom-left convention. The face island
# is rotated: UV u is approximately anatomical height, v runs across the face.
FACE = {"eye_l": (.83350, .51523), "eye_r": (.83350, .45111),
        "cheek_l": (.87502, .52945), "cheek_r": (.87502, .43688),
        "temple": (.83406, .58209), "nose": (.87184, .48317),
        "chin": (.95704, .48317), "forearm_l": (.70787, .81846),
        "forearm_r": (.05319, .81846)}


def spot(size, uv, radii, angle=0):
    yy, xx = np.mgrid[:size[1], :size[0]]
    dx, dy = xx/size[0]-uv[0], 1-yy/size[1]-uv[1]
    cosine, sine = np.cos(angle), np.sin(angle)
    a, b = (dx*cosine+dy*sine)/radii[0], (-dx*sine+dy*cosine)/radii[1]
    return np.exp(-(a*a+b*b)*2)


def stroke(size, coords, width):
    image = Image.new("L", size)
    draw = ImageDraw.Draw(image)
    line = [(round(u*size[0]), round((1-v)*size[1])) for u, v in coords]
    draw.line(line, fill=255, width=max(1, round(width*size[0])), joint="curve")
    return pixels(image.filter(ImageFilter.GaussianBlur(max(.35, size[0]*width*.30))))/255


def infection_map(size,slot):
    """Asymmetric capillaries from the orbit to the temple on the head UV."""
    rng = np.random.default_rng(815+slot)
    mask = np.zeros(size[::-1],np.float32)
    for side in (-1,1):
        if side == 1 and slot in (27,29,30):
            continue
        uv = np.array([.84,.483+side*.048])
        for angle in (-.98,.12,.87):
            point = uv.copy()
            branches = [point]
            for i in range(5):
                heading = angle+rng.uniform(-.6,.6)
                point = point+.009*np.array([np.sin(heading),side*np.cos(heading)])
                branches.append(point)
                if i == 2:
                    fork = heading + 1.18
                    end = point+.012*np.array([np.sin(fork),side*np.cos(fork)])
                    mask = np.maximum(mask,stroke(size,(point,end),.002)*.68)
            mask = np.maximum(mask,stroke(size,branches,.003))
    return mask


def infected_eyes(source):
    """Keep the original cornea and pupil placement; cloud only the iris."""
    rgb_data = pixels(source)
    luma = rgb_data @ np.array([.26,.58,.16])
    # Native iris islands use opposite diagonals on the source texture.
    yy,xx = np.mgrid[:source.height,:source.width]
    u,v = (xx+.5)/source.width,(yy+.5)/source.height
    radius = np.minimum(np.hypot(u-.302,v-.701),np.hypot(u-.698,v-.299))
    iris = np.clip((.158-radius)/.054,0,1)
    pupil = np.clip((.049-radius)/.019,0,1)
    ring = np.exp(-((radius-.10)/.021)**2)
    haze = np.clip(iris*.92-pupil*.78,0,1)
    cloudy = np.array([214,176,97])*(.84+.25*ring+.15*luma/255)[:,:,None]
    return rgb(rgb_data*(1-haze[:,:,None])+cloudy*haze[:,:,None])


def skin_maps(source, size, tint, slot):
    source = source.resize(size, Image.Resampling.LANCZOS)
    paint = pixels(source)*np.array(tint)
    source_gray = pixels(source.convert("L"))/255
    # Native pores, folds, age marks and lip detail stay registered to the mesh.
    detail = source_gray-blur(source_gray, max(1.0, size[0]/250))
    paint += detail[:, :, None]*np.array([28, 24, 21])
    pores = grain(size, 1890+slot, .35)
    height = relief(source, .12)+pores*.0013
    gloss = np.full((size[1], size[0]), 82, dtype=np.float32)+detail*32
    if slot < 26:
        # Tangent-space microrelief belongs to the cheekbones, brow ridge,
        # nasal wings and lips on the rotated native skin island. Keep large
        # head volume on the actual mesh and leave the separate iris tiles alone.
        midline = FACE["nose"][1]
        cheeks = sum(spot(size, FACE[key], (.027, .032)) for key in ("cheek_l", "cheek_r"))
        brows = np.zeros_like(height)
        orbital = np.zeros_like(height)
        nasal_fold = np.zeros_like(height)
        jaw = np.zeros_like(height)
        for side in (-1, 1):
            brows += spot(size, (.821, midline + side*.035), (.012, .034), side*.15)
            orbital += spot(size, (.843, midline + side*.034), (.011, .022))
            nasal_fold += stroke(size, ((.875, midline+side*.011), (.885, midline+side*.020),
                                        (.899, midline+side*.023)), .0021)
            jaw += spot(size, (.927, midline + side*.031), (.036, .028), -side*.40)
        bridge = spot(size, (.850, midline), (.033, .009))
        nose_tip = spot(size, FACE["nose"], (.013, .016))
        lips = spot(size, (.908, midline), (.011, .028))
        face = np.clip(brows + orbital + cheeks + bridge + nose_tip + lips, 0, 1)
        source_fold = source_gray-blur(source_gray, max(1.6, size[0]/140))
        height += (.10*brows - .07*orbital + .085*cheeks + .15*bridge + .10*nose_tip
                   + .05*lips - .031*nasal_fold + .21*source_fold*face)
        paint += cheeks[:, :, None]*np.array([9, 2, -3])
        paint -= orbital[:, :, None]*np.array([8, 7, 4])
        paint -= nasal_fold[:, :, None]*np.array([7, 6, 4])
        paint += lips[:, :, None]*np.array([2, -3, -4])
        # Dust and dry creases collect along the jaw, rather than washing the
        # whole skin island with a uniform tint. Keep nose and lip highlights.
        dust = np.clip(jaw*.65 + .25*orbital, 0, 1)*np.clip(.45 + pores*.18, 0, 1)
        paint -= dust[:, :, None]*np.array([13, 11, 6])
        gloss -= dust*14
        gloss += 19*nose_tip + 12*bridge + 10*lips - 6*brows
        if slot == 24:
            # Broken stubble darkens the jaw, but does not follow or emboss the mouth.
            stubble = np.clip((pores-.20)*.76, 0, 1) * np.clip(jaw + .6*spot(size, FACE["chin"], (.023,.028)), 0, 1)
            paint -= stubble[:, :, None]*np.array([23, 19, 15])
            height += stubble*.003
        if slot == 24:
            scar = stroke(size, ((.855, .541), (.869, .545), (.882, .543), (.892, .548)), .0021)
            scar_halo = blur(scar, size[0]/340)
            paint += scar_halo[:, :, None]*np.array([9, -3, -4])
            paint += scar[:, :, None]*np.array([17, 9, 6])
            height += scar*.014
    else:
        # Coherent source features remain visible under diffuse, nonperiodic
        # discoloration; the previous global sine waves crossed eyes and lips.
        patina = grain(size, 1900+slot, size[0]/70)
        fine = grain(size, 2950+slot, size[0]/180)
        mottling = np.clip(patina*.55+fine*.20, -1.5, 1.5)
        paint += mottling[:, :, None]*np.array([10, 8, 4])
        eyes = sum(spot(size, FACE[key], (.014, .022)) for key in ("eye_l", "eye_r"))
        cheeks = sum(spot(size, FACE[key], (.029, .023), -.25) for key in ("cheek_l", "cheek_r"))
        paint -= eyes[:, :, None]*np.array([33, 32, 25])
        paint -= cheeks[:, :, None]*np.array([16, 16, 11])
        # Nasolabial folds follow the source's rotated face UV, from either
        # side of the nose towards the mouth. These are skin folds, not decals.
        fold = stroke(size, ((.869, .499), (.891, .507), (.915, .500)), .0025)
        fold += stroke(size, ((.869, .467), (.891, .459), (.915, .466)), .0025)
        paint -= fold[:, :, None]*np.array([24, 22, 15])
        height -= fold*.018
        scar_uv = ((.848, .553), (.866, .545), (.884, .553), (.901, .549))
        if slot in (27, 29, 31):
            scar_uv = ((.859, .434), (.879, .427), (.899, .435), (.921, .426))
        lesion = stroke(size, scar_uv, .0045)
        halo = blur(lesion, max(.9, size[0]/160))
        paint = paint*(1-lesion[:, :, None]*.68)+np.array([66, 34, 30])*lesion[:, :, None]*.68
        paint += halo[:, :, None]*np.array([8, -8, -6])
        height -= lesion*.035
        # Forearm abrasion uses the original source arm UV islands; it will
        # remain on the arm when the character raises its weapon or attacks.
        arm = spot(size, FACE["forearm_l" if slot%2 else "forearm_r"], (.035, .016), .3)
        arm *= np.clip(.65+fine*.22, 0, 1)
        paint += arm[:, :, None]*np.array([-18, -27, -20])
        height -= arm*.016
        veins = infection_map(size,slot)
        bruise = blur(veins, max(1.,size[0]/110))
        cheekbone = sum(spot(size, (.856,.483+i*.046), (.019,.021),i*.5)
                        for i in (-1,1))
        sockets = sum(spot(size, (.843,.483+i*.033), (.024,.03)) for i in (-1,1))
        paint += cheekbone[:,:,None]*[24,21,14]
        paint *= (1-.32*sockets-.18*bruise)[:,:,None]
        paint += veins[:,:,None]*[6,-22,-17]
        paint += bruise[:,:,None]*[12,-17,-10]
        # Broken, cool mottling on exposed skin with a warmer inflamed lip.
        paint += np.clip(mottling-.18,0,1)[:,:,None]*[4,5,11]
        height += veins*.019+cheekbone*.031-sockets*.045
        gloss = 60+detail*28+lesion*41+eyes*7+veins*19
        if slot == 29:
            paint += halo[:, :, None]*np.array([-3, 12, -3])
            gloss += halo*25
    return rgb(paint), normal_from_height(height, 9), surface(0, np.clip(gloss, 36, 126))


def hair_maps(pack, name, size):
    source = read_image(pack, f"hair/{name}/{name}_diffuse.png", size, "RGBA")
    data = pixels(source)
    alpha = data[:, :, 3]/255
    gray = data[:, :, :3] @ np.array([.26, .58, .16])
    # One opaque URP material cannot express source hair-card transparency.
    # Match the under-scalp pigment, and remove the original light matte before
    # compositing. Eva retains the source's warm chestnut highlights and swept
    # strands instead of sharing Max's near-black crop. The matching anatomical
    # scalp underlay samples this same ponytail region, so it cannot look bald.
    chestnut = name == "ponytail01"
    pigment = np.array([82, 48, 31] if chestnut else [42, 28, 22])
    level = (np.clip(.32+gray/118, .40, 1.90) if chestnut
             else np.clip(gray/58, .28, 1.65))
    strands = pigment*level[:, :, None]
    base = pigment*((.72 if chestnut else .76)+.05*grain(size, 9371, 1))[:, :, None]
    paint = base*(1-alpha[:, :, None])+strands*alpha[:, :, None]
    # The source already records the direction of swept locks. A medium band
    # retains bundles after downsampling, the finer band lights individual ridges.
    bundles = (blur(gray, .65) - blur(gray, 2.8)) * alpha / 255
    strand_ridge = (gray - blur(gray, .80)) * alpha / 255
    paint += bundles[:, :, None]*np.array([47, 33, 22] if chestnut else [34, 28, 23])
    hair_height = .34*bundles + .24*strand_ridge
    gloss = (74 if chestnut else 69) + alpha*25 + 60*bundles
    # Longitudinal fibres for the sculpted locks. Also shade the opaque
    # support under the legacy cards, which otherwise reads as a solid cap.
    y,x = np.mgrid[:size[1],:size[0]]
    flow = y+2.6*np.sin(x*.033+y*.046)+.9*np.sin(x*.072-y*.101)
    fibre = .50*np.sin(flow*1.33)+.24*np.sin(flow*2.35)+.26*np.cos(flow*.53)
    sheen = np.cos(.31*flow-.3*np.sin(.043*x))
    hair_height += .018*fibre+.034*sheen
    paint *= (1+(.22*fibre+.145*sheen)*(.30+.70*alpha))[:,:,None]
    # Keep umber detail above the black floor after filtering and mip generation.
    paint = np.maximum(paint, (15,10,7) if chestnut else (12,9,7))
    paint = np.minimum(paint, np.where(alpha>.06, 156 if chestnut else 82,
                                       89 if chestnut else 49)[:,:,None])
    gloss += 25*fibre+24*sheen
    return rgb(paint), normal_from_height(hair_height, 9), surface(0, gloss)


def inset(image, pad=PAD):
    """Match atlas_uv's inset and extend border texels into the reserved gutter.

    Source UV(0,0) was previously sampled 3px inside an unscaled texture, causing
    a visible offset at the small eye/hair islands and clothing seam edges.
    """
    width, height = image.size
    size = (width-pad*2, height-pad*2)
    if image.mode == "RGBA":
        # Packed metal R and gloss A are independent numbers. Pillow's ordinary
        # RGBA resize premultiplies R by A as if this were translucent artwork.
        inner = Image.merge("RGBA", [band.resize(size, Image.Resampling.LANCZOS) for band in image.split()])
    else:
        inner = image.resize(size, Image.Resampling.LANCZOS)
    # Extend exact texels, including every independent packed channel.
    array = np.asarray(inner)
    padding = [(pad, pad), (pad, pad)] + [(0, 0)] * (array.ndim - 2)
    return Image.fromarray(np.pad(array, padding, mode="edge"))



def equipment_maps(rgb_color, size, slot):
    """Small original gear tiles with distinct woven, hide and coated surfaces."""
    broad = grain(size, 7300+slot, 3.2)
    fine = grain(size, 6300+slot, .35)
    yy, xx = np.mgrid[:size[1], :size[0]]
    u, v = xx/max(1, size[0]-1), yy/max(1, size[1]-1)
    edge = np.maximum(abs(u-.5), abs(v-.5))*2
    paint = np.broadcast_to(np.array(rgb_color), (size[1], size[0], 3)).astype(np.float32).copy()
    paint += broad[:, :, None]*2.4+fine[:, :, None]*.7
    height = fine*.002
    gloss = np.full((size[1], size[0]), 55, dtype=np.float32)
    metallic = np.zeros_like(gloss)
    if slot in (0, 1, 2, 6, 7, 18, 20):
        # Warp/weft are textile structure, not decorative diagonal dirt bands.
        weave = ((xx%3 == 0).astype(float)-(yy%3 == 0).astype(float))
        seam = np.exp(-((u-.105)/.016)**2)+np.exp(-((u-.895)/.016)**2)
        stitch = seam*((yy%5) < 3)
        paint += (weave*.95+stitch*8)[:, :, None]
        height += weave*.007+stitch*.017
        gloss[:] = 35
    elif slot in (3, 8):
        # Boot collars, straps and pouch trim use pebbled hide, not bare steel.
        pores = np.clip(fine-.25, 0, 1.8)
        crease = np.maximum(broad-.6, 0)
        wear = np.maximum(edge-.78, 0)*30
        paint += (wear-pores*2.5-crease*3.5)[:, :, None]
        height += pores*.008-crease*.011
        gloss = 91+pores*8-crease*19+wear*.3
    elif slot in (4, 5, 23):
        abrasion = np.maximum(edge-.72, 0)**1.5*50
        scratch_image = Image.new("L", size)
        draw = ImageDraw.Draw(scratch_image)
        generator = np.random.default_rng(8300+slot)
        for _ in range(21):
            x, y = generator.integers(2, min(size)-2, size=2)
            length = int(generator.integers(2, 10))
            draw.line((int(x), int(y), min(size[0]-1, int(x)+length), max(0, int(y)-2)), fill=128, width=1)
        scratches = pixels(scratch_image)/255
        paint += (abrasion+scratches*14)[:, :, None]
        height -= scratches*.020
        # Armor is painted/coated; metallic only where coating has worn away.
        metallic = np.clip(22+abrasion*8+scratches*130, 0, 205)
        if slot == 23:
            metallic = np.clip(155+abrasion*2, 0, 225)
        gloss = 103+abrasion*.9+scratches*34
    elif slot in (11, 12, 13, 14, 15, 21):
        folds = np.maximum(broad-.45, 0)
        paint += broad[:, :, None]*np.array([6, 4, 2])
        height -= folds*.017
        if slot in (14, 15):
            paint -= folds[:, :, None]*np.array([8, 8, 6])
        gloss = 61+folds*18 if slot != 21 else 124+broad*10
    elif slot == 17:
        # Same dark brown as the native hair cards and the fitted scalp underlay.
        strands = blur(fine, .6)+blur(broad, 1.3)
        paint = np.array([42, 28, 22])*(.78+strands*.055)[:, :, None]
        height = strands*.007
        gloss[:] = 76
    elif slot == 19:
        paint += broad[:, :, None]*np.array([5, 4, 2])
        height = broad*.008+fine*.001
        gloss[:] = 65
    elif slot in (9, 10):
        height = fine*.0015
        gloss[:] = 82
    return rgb(paint), normal_from_height(height, 9), surface(metallic, gloss)

def harness_maps(size, slot):
    """Warp, weft, bound edge, two stitch rows and wear at the fold."""
    y,x = np.mgrid[:size[1],:size[0]]
    u,v = (x+.5)/size[0],(y+.5)/size[1]
    strap = slot == 51
    edge = np.minimum(v,1-v)
    if not strap:
        edge = np.minimum(edge,np.minimum(u,1-u))
    seam = np.exp(-((edge-.075)/.018)**2)
    rolled = np.exp(-((edge-.033)/.023)**2)
    along = x if strap else np.where(abs(u-.5)<abs(v-.5),x,y)
    thread = np.exp(-((edge-.115)/.012)**2)*np.clip(1.35+np.cos(along*.76),0,1)
    fleck = grain(size,slot*3,.5)
    wear = grain(size,slot+987,5.)
    warp = np.sin(x*1.75)*np.sin(y*1.73)+.6*np.cos((x-y)*.51)
    crease = np.cos(14*u+1.6*np.sin(v*4)+.24*wear)
    field = 1+.08*wear+.056*fleck+.04*warp+.11*crease-.45*seam+.22*rolled
    tint = {49:(124,91,58),50:(158,48,31),51:(53,48,43)}[slot]
    color = field[:,:,None]*tint+thread[:,:,None]*[117,105,78]
    relief = .08*rolled-.095*seam+.09*thread+.014*warp+.009*fleck+.18*crease
    return rgb(color), normal_from_height(relief,3.), surface(0,55+wear*5+rolled*30+thread*15)
