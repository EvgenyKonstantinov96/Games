"""Build the game-ready track meshes, weathered surface atlas and gate signs.

Run from the project with Python, NumPy, Pillow and DejaVuSansCondensed-Bold.
"""
from pathlib import Path
from argparse import ArgumentParser
import uuid

import numpy as np
from PIL import Image, ImageDraw, ImageFont
from character_surface_detail import inset, normalize_normal

ROOT = Path(__file__).resolve().parents[2]
MESHES = ROOT / "Assets/Resources/Meshes"
ART = ROOT / "Assets/Resources/ProductionArt"
SOURCE_MESHES = MESHES
SOURCE_ART = ART
ATLAS_TILE = 128
ATLAS_PAD = 16
ATLAS_COLUMNS = 4
PALETTE = (
    (117, 119, 116), (143, 145, 138), (56, 68, 78), (104, 115, 121),
    (70, 80, 97), (37, 53, 62), (42, 43, 46), (132, 137, 139),
    (112, 67, 47), (153, 98, 44), (143, 49, 48), (60, 71, 81), (106, 116, 119), (90, 83, 74),
    (74, 79, 76), (113,121,125),
)
CONCRETE, BARRIER, BED, SPIKE, BODY, GLASS, RUBBER, RIM, REBAR, CHEVRON, TAILLIGHT, PYLON, GALVANIZED, RUBBLE, LENS, ALLOY = range(16)


def build_atlas():
    rng = np.random.default_rng(1309)
    y, x = np.mgrid[:ATLAS_TILE, :ATLAS_TILE].astype(float) / (ATLAS_TILE - 1)
    material_atlas = Image.new("RGB", (512, 512))
    emission_atlas = Image.new("RGB", material_atlas.size)
    normal_atlas = Image.new("RGB", (512, 512), (128,128,255))
    surface_atlas = Image.new("RGBA", (512, 512), (0,0,0,40))
    for index, base in enumerate(PALETTE):
        low = np.cos(8 * x + 7 * y) + np.sin(16 * (x - .17 * y)) * .52
        grit = rng.normal(0, 5, x.shape)
        grains = rng.random(x.shape)
        layer = np.broadcast_to(np.array(base, dtype=float), x.shape + (3,)).copy()
        relief = .0018*grit + .008*low
        metal,gloss = ((0,.15),(0,.24),(.36,.27),(.80,.58),(.12,.22),(0,.80),
                       (0,.14),(.76,.54),(.40,.25),(0,.24),(.04,.55),(.30,.34),(.78,.47),(0,.15),(0,.72),(.71,.55))[index]
        metallic=np.full(x.shape,metal);smooth=np.full(x.shape,gloss)
        if index == LENS:
            # Four optical cups sit behind ribbed glass in a sealed gasket.
            # Chapter materials tint only this neutral emission, leaving the
            # metal housing and hazard stripes visible in reflected light.
            edge = np.minimum.reduce((x, 1-x, y, 1-y))
            glass = np.clip((edge-.055)*22, 0, 1)
            u = ((x*4) % 1 - .5)*2
            radius = np.hypot(u, (y-.5)*2.1)
            cup = np.clip(1-radius, 0, 1)
            ribs = .5+.5*np.cos(25*np.pi*y)
            light = glass*(.15+.44*cup+.25*cup**4+.12*ribs)
            emission = np.uint8(np.clip(light[..., None]*[255, 251, 241], 0, 255))
            emission_atlas.paste(inset(Image.fromarray(emission), ATLAS_PAD),
                                 (index%4*ATLAS_TILE, index//4*ATLAS_TILE))
            layer[:] = 32+glass[...,None]*np.array([60,63,63])+cup[...,None]*59
            relief = .008*ribs*glass+.035*glass
            smooth[:] = .24+.54*glass
            grit *= .18
        elif index == ALLOY:
            # A blackened ventilated rotor behind five tapered silver spokes.
            r = np.hypot(x-.5,y-.5)*2
            theta = np.arctan2(y-.5,x-.5)
            spokes = np.cos(5*theta+.47*r) > .53
            lug = (abs(r-.225)<.049) & (np.cos(5*theta)>.68)
            edge = (r>.875) | (r<.344)
            alloy = (spokes | edge) & ~lug
            layer[:] = (29,31,34)
            layer[alloy]=(146,148,142)
            layer[lug]=(52,43,35)
            layer[r<.15]=(92,93,91)
            layer += (13*np.cos(42*r)*~alloy)[...,None]
            smooth[:] = np.where(alloy,.58,.19)
            relief += .064*alloy-.055*lug
        elif index == BARRIER:
            # Big red and off-white diagonals on a central weathered paint band.
            mask = (y > .18) & (y < .70) & (x > .055) & (x < .945)
            red = ((x + y * .65) * 9).astype(int) % 2 != 0
            paint = np.where(red[..., None], (163, 54, 47), (181, 179, 160))
            mask &= (grains > .06) & (low > -.93)
            layer[mask] = paint[mask]
            relief += mask*.018
            smooth[mask] = .30
            # Damp concrete shows broad mineral trails under the old paint.
            # Mask the vertical streaks with two scales of irregular damage.
            trails = np.clip(np.sin(39*x + .25*np.sin(17*y)) +
                             .53*np.sin(101*x + .7*np.cos(5*y)), .22, 1.52) - .22
            runoff = trails * np.clip((.84 - y)*2.1, 0, 1)
            layer -= runoff[...,None] * np.array([14, 17, 18])
            relief += runoff*.018
            smooth += runoff*.075
            # Thin chips peel along the sloping leading edges of both stripes.
            # Feather the rim in the normal map so it catches sideways light.
            edge = np.abs(((x + y*.65)*9) % 1 - .5)
            broken = mask & (edge < .22) & (np.sin(x*42 + y*31)*np.cos(y*68) > .27)
            chipped = broken & (edge < .13)
            layer[broken] += (19, 16, 11)
            layer[chipped] = layer[chipped]*.21 + np.array([86, 87, 81])*.79
            relief -= chipped*.054
            smooth[chipped] = .14
        elif index == CHEVRON:
            mask = (((x - y*.60) * 8).astype(int) % 2 != 0) & (grains > .065)
            layer[:] = (45, 49, 49)
            layer[mask] = (222, 153, 55)
        elif index == BODY:
            rust = np.sin(26*x+5*y)*np.cos(43*y-9*x) + low*.14
            burnt = (rust > .66) | ((y > .88) & (rust > -.25))
            layer[:] = (64,85,106)
            layer[burnt] = (122, 76, 52)
            soot = np.clip(.81-1.55*y+.15*low,0,.7)
            layer *= 1-soot[...,None]
            layer[abs(rust-.69)<.031] += (37,31,21)
            metallic[burnt]=.015;smooth[burnt]=.12
            relief -= burnt*.022
            grit += 9*np.maximum(0, np.cos(2*np.pi*(y-.23))*-.8)
        elif index == GLASS:
            # Shattered safety glass. The impact star sits off centre.
            ridge = .61 - .125*(np.sin(np.floor(x*18)*7.4)>.18)
            layer[:] = (25,36,45)
            layer[y<ridge] = (50,69,87)
            layer += (1-y[...,None])*27
            layer += (np.exp(-abs(y-ridge)*20)*.77)[...,None]*[109,54,23]
            glint = abs(x - y * .65 - .16)
            layer[glint < .055] += 21
            cracks = Image.new("L",(ATLAS_TILE,ATLAS_TILE))
            cutter = ImageDraw.Draw(cracks)
            for ray in range(9):
                t=ray*.698
                pts=[(35+np.cos(t+.093*np.sin(k*3+ray))*k,55+np.sin(t+.093*np.sin(k*3+ray))*k)
                     for k in range(0,24+ray*4,5)]
                cutter.line(pts,fill=139 if ray%2 else 78)
                cutter.line((pts[2],pts[2][0]+9*np.cos(t+.6),pts[2][1]+9*np.sin(t+.6)),fill=86)
            crack = np.asarray(cracks)/255.
            layer += crack[...,None]*141
            relief -= .059*crack
            smooth -= .43*crack
            grit *= .55
        elif index == GALVANIZED:
            # Brushed zinc, darker water streaks and corrosion toward the road.
            drips = np.sin(73*x+.17*np.sin(18*y)) + .68*np.cos(127*x)
            zinc = (np.sin(41*x+33*y)*np.cos(38*y-13*x) > .62) & (grains > .23)
            layer[zinc] += 14
            grit += drips * (3 + 9*(1-y))
            corrosion = (y < .22) & (drips > .74) & (low > -.4)
            layer[corrosion] = (121, 83, 62)
            metallic[corrosion]=.06;smooth[corrosion]=.16
            relief += zinc*.006-corrosion*.018
            # Pressed lap joint and oxidised fasteners at each bay end.
            overlap = np.clip((.062-x)*120,0,1)
            crease = np.exp(-((x-.063)/.011)**2)
            layer += (13*overlap-37*crease)[...,None]
            relief += .078*overlap-.045*crease
            smooth += .13*overlap-.10*crease
            for height in (.24,.76):
                r = np.hypot((x-.030)*9, y-height)
                head = np.clip((.117-r)*20,0,1)
                stain = np.clip((.20-r)*13,0,1)*(1-head)
                layer += (head*46-stain*31)[...,None]
                relief += head*.16-stain*.042
                smooth += head*.14-stain*.12
            # Long, oblique bare scrapes split along the corrugation.
            for u,v in ((.22,.34),(.68,.77)):
                chip = abs(y-v-.32*(x-u)+.009*low)
                nick = (chip<.022) & (abs(x-u)<.136) & (grains>.17)
                layer[nick] += (46,43,35)
                relief[nick] -= .048
                smooth[nick] = .64
        elif index == TAILLIGHT:
            layer += (12*np.sin(y*70))[..., None]
        elif index == RUBBLE:
            fissure = x - (.21 + .52*y + .052*np.sin(19*y) + .019*np.sin(67*y))
            branch = (y > .39) & (abs(x - (.81 - .39*y + .025*np.sin(41*y))) < .009)
            cracks = (abs(fissure) < .014) | branch
            edge = (abs(fissure - .019) < .008) & (grains > .17)
            dust = (np.sin(x*27 + y*16)*np.cos(y*25 - x*20) > .40)
            layer[dust] += (19, 17, 15)
            layer[edge] += (26, 22, 18)
            layer[cracks] *= .51
            relief += edge*.024 - cracks*.054
            grit *= 1.8
        elif index in (SPIKE, RIM):
            grit += 11 * np.sin(x*31)
        elif index in (BED, PYLON, REBAR):
            scratched = (abs(x + y*.16 - .3) < .009) | (abs(x + y*.15 - .65) < .006)
            layer[scratched & (grains > .33)] += 33
            relief -= scratched*.014
        if index in (CONCRETE,BARRIER,RUBBLE):
            # Cast panel pores and chipped paint stay matte, unlike the zinc beam.
            pits=grains<.045
            relief-=pits*.028
            smooth[pits]=.10
        smooth=np.clip(smooth+low*.025+grit*.001, .08,.84)
        layer += (7 * low + grit)[..., None]
        layer[grains < .012] *= .58
        cell = Image.fromarray(np.uint8(np.clip(layer, 0, 255)), "RGB")
        origin=(index % ATLAS_COLUMNS * ATLAS_TILE, index // ATLAS_COLUMNS * ATLAS_TILE)
        material_atlas.paste(inset(cell, ATLAS_PAD), origin)
        dy,dx=np.gradient(relief)
        vectors=np.stack((-dx*5,dy*5,np.ones_like(dx)),axis=-1)
        vectors/=np.linalg.norm(vectors,axis=-1,keepdims=True)
        normal = Image.fromarray(np.uint8(np.clip(vectors*127.5+127.5,0,255)))
        normal_atlas.paste(normalize_normal(inset(normal, ATLAS_PAD)), origin)
        surface=np.zeros((*x.shape,4),dtype=np.uint8)
        surface[:,:,0]=np.uint8(metallic*255);surface[:,:,3]=np.uint8(smooth*255)
        surface_atlas.paste(inset(Image.fromarray(surface), ATLAS_PAD), origin)
    material_atlas.save(ART / "TrackPropAtlas.png", optimize=True)
    emission_atlas.save(ART / "TrackPropAtlas_emission.png", optimize=True)
    normal_atlas.save(ART / "TrackPropAtlas_normal.png", optimize=True)
    surface_atlas.save(ART / "TrackPropAtlas_surface.png", optimize=True)


def build_gate_labels(language=None):
    font_path = "/usr/share/fonts/truetype/dejavu/DejaVuSansCondensed-Bold.ttf"
    cards = (
        ("×2", "#ff9a60"), ("ТЕМП", "#71e7ff"), ("ЩИТ", "#88a8ff"),
        ("HP", "#71faae"), ("МАГНИТ", "#ffd27a"), ("ДРОН", "#d9aaff"),
        ("×3 −15HP","#ff6655"), ("∞","#55ffff"), ("CRIT","#ffb433"), ("FIRE","#ff7733"),
        ("ICE","#44eeff"), ("EXP","#ffc244"), ("VAMP","#f86a88"), ("RICO","#d9aaff"),
        ("GOLD","#ffee55"), ("SLOW","#65eedd"),
    )
    if language:
        # Keep the same UV grid as the Russian sign material, including the
        # permanent abbreviations on the ten special gates.
        names = {
            'en': ('RATE','SHIELD','MAGNET','DRONE'),
            'es': ('RITMO','ESCUDO','IMÁN','DRON'),
            'fr': ('CADENCE','BOUCLIER','AIMANT','DRONE'),
            'pt': ('RITMO','ESCUDO','ÍMÃ','DRONE'),
            'de': ('RATE','SCHILD','MAGNET','DROHNE')
        }
        cards = list(cards)
        for slot, title in zip((1,2,4,5), names[language]):
            cards[slot] = (title, cards[slot][1])
    atlas = Image.new("RGBA", (512, 1024))
    for index, (word, accent) in enumerate(cards):
        card = Image.new("RGBA", (256, 128))
        d = ImageDraw.Draw(card)
        # Cast housings and etched symbols remain distinct even in grayscale.
        outline = [(17,7),(239,7),(250,18),(250,106),(238,119),(18,119),(6,107),(6,19)]
        d.polygon(outline, fill="#405767", outline="#a0aeb0", width=2)
        inset = [(20,12),(236,12),(245,21),(245,103),(235,113),(21,113),(11,103),(11,22)]
        d.polygon(inset, fill="#18232c")
        d.rounded_rectangle((23,37,232,105), radius=8, fill="#0c1824", outline="#344655", width=1)
        d.line((39,26,106,26), fill=accent, width=3)
        d.line((150,26,217,26), fill=accent, width=3)
        for x in (17,239):
            for y in (23,103):
                d.ellipse((x-2,y-2,x+2,y+2), fill="#849599")
        if index == 0 or index >= 6:
            for x in (115,125):
                d.line((x,17,x+9,25,x,33), fill=accent, width=3)
        elif index == 1:
            d.polygon([(128,15),(117,27),(126,27),(123,36),(139,21),(130,21),(135,15)], fill=accent)
        elif index == 2:
            d.polygon([(128,14),(139,19),(137,29),(128,36),(119,29),(117,19)], outline=accent, width=3)
        elif index == 3:
            d.rectangle((124,15,131,35), fill=accent)
            d.rectangle((118,21,137,28), fill=accent)
        elif index == 4:
            d.arc((118,15,138,35), 0, 180, fill=accent, width=4)
            for x in (119,136):
                d.line((x,15,x,26), fill=accent, width=4)
        else:
            d.line((117,20,128,29,139,20), fill=accent, width=3)
            for x in (117,139):
                d.ellipse((x-6,16,x+6,22), outline=accent, width=2)
            d.rounded_rectangle((123,25,133,31), radius=2, fill=accent)
        size = 63
        font = ImageFont.truetype(font_path, size)
        while font.getlength(word) > 194:
            size -= 1
            font = ImageFont.truetype(font_path, size)
        box = d.textbbox((0,0),word,font=font)
        d.text((128-(box[0]+box[2])/2,72-(box[1]+box[3])/2), word, font=font, fill="#f0f5f4")
        atlas.alpha_composite(card, (index % 2 * 256, index // 2 * 128))
    if language:
        path = ROOT/'Assets/Resources/Languages'/f'Gates_{language}.png'
        path.parent.mkdir(parents=True,exist_ok=True)
        atlas.save(path, optimize=True)
        return
    atlas.save(ART / "TrackGateLabels.png", optimize=True)
    for code in ('en', 'es', 'fr', 'pt', 'de'):
        build_gate_labels(code)


class Prop:
    def __init__(self):
        self.points, self.faces = [], []

    def add(self, points, faces, tile, front=None):
        points = np.array(points)
        lo, span = points.min(axis=0), np.maximum(np.ptp(points, axis=0), .0001)
        start = len(self.points)
        self.points.extend(points)
        for f in faces:
            face = points[f]
            normal = np.abs(np.cross(face[1]-face[0], face[2]-face[0]))
            axis = np.argmax(normal)
            slot = front if axis == 2 and front is not None else tile
            # Long, box-projected islands keep the damage continuous across flat surfaces.
            axes = [(2, 1), (0, 2), (0, 1)][axis]
            local = (face-lo) / span
            col, row = slot % ATLAS_COLUMNS, slot // ATLAS_COLUMNS
            span_px = ATLAS_TILE - 2 * ATLAS_PAD
            size_px = ATLAS_TILE * ATLAS_COLUMNS
            uv = [((col * ATLAS_TILE + ATLAS_PAD + u * span_px) / size_px,
                   1 - (row * ATLAS_TILE + ATLAS_PAD + (1 - v) * span_px) / size_px)
                  for u, v in local[:, axes]]
            self.faces.append(([i+start for i in f], uv))

    def existing(self, name, tile, scale=(1., 1., 1.)):
        points, faces = [], []
        for line in (SOURCE_MESHES / f"{name}.obj").read_text().splitlines():
            if line.startswith("v "):
                points.append([float(x) for x in line.split()[1:4]])
            if line.startswith("f "):
                faces.append([int(x.split("/")[0])-1 for x in line.split()[1:]])
        self.add(np.array(points)*np.array(scale), faces, tile)

    def octagon(self, rings, tile, front=None, open_base=False):
        # Each ring is a rectangle with bevels at the corners.
        pts = []
        for y, sx, sz, bevel, cx, cz in rings:
            pts += [(cx+x, y, cz+z) for x,z in (
                (-sx+bevel,-sz), (sx-bevel,-sz), (sx,-sz+bevel), (sx,sz-bevel),
                (sx-bevel,sz), (-sx+bevel,sz), (-sx,sz-bevel), (-sx,-sz+bevel),
            )]
        # Positive Y-up normal on top. Tangents are populated by Unity from UVs.
        n = len(rings)
        faces = [] if open_base else [list(range(8))]
        faces += [[r*8+i, (r+1)*8+i, (r+1)*8+(i+1)%8, r*8+(i+1)%8]
                  for r in range(n-1) for i in range(8)]
        faces += [list(reversed(range((n-1)*8, n*8)))]
        self.add(pts, faces, tile, front)

    def rod(self, a, b, radius, tile):
        a, b = np.array(a), np.array(b)
        length=np.linalg.norm(b-a)
        if length<.000001:raise ValueError("Rod needs distinct endpoints")
        normal = (b-a) / length
        reference=np.array([1.,0.,0.]) if abs(normal[1])>.95 else np.array([0.,1.,0.])
        u = np.cross(normal, reference)
        u /= np.linalg.norm(u)
        v = np.cross(normal, u)
        angles = np.arange(6) * np.pi / 3
        offsets = radius * (np.cos(angles[:, None])*u + np.sin(angles[:, None])*v)
        faces = [[i, (i+1)%6, (i+1)%6+6, i+6] for i in range(6)]
        faces += [list(reversed(range(6))),list(range(6,12))]
        self.add(np.concatenate([a+offsets,b+offsets]), faces, tile)

    def save(self, name):
        points = np.array(self.points)
        weighted = []
        neighbors = [[] for _ in self.points]
        for index, (vertices, _) in enumerate(self.faces):
            polygon = points[vertices]
            cross = np.cross(polygon, np.roll(polygon, -1, axis=0)).sum(axis=0)
            weighted.append(cross)
            for vertex in vertices:
                neighbors[vertex].append(index)
        weighted = np.array(weighted)
        normals = weighted / np.maximum(np.linalg.norm(weighted, axis=1, keepdims=True), .00001)

        with (MESHES / f"{name}.obj").open("w") as fh:
            print(f"# Zombie Survival Run track art\no {name}", file=fh)
            for point in self.points:
                print("v {:.5f} {:.5f} {:.5f}".format(*point), file=fh)
            for _, corners in self.faces:
                for corner in corners:
                    print("vt {:.6f} {:.6f}".format(*corner), file=fh)
            for i, (vertices, _) in enumerate(self.faces):
                for vertex in vertices:
                    adjacent = [j for j in neighbors[vertex] if normals[j] @ normals[i] >= .78]
                    normal = weighted[adjacent].sum(axis=0)
                    length = np.linalg.norm(normal)
                    normal = normal / length if length > .00001 else (0., 1., 0.)
                    print("vn {:.6f} {:.6f} {:.6f}".format(*normal), file=fh)
            offset = 1
            for vertices, corners in self.faces:
                print("f", " ".join(f"{i+1}/{j}/{j}" for i,j in zip(vertices, range(offset, offset+len(corners)))), file=fh)
                offset += len(corners)


def wreck(wagon):
    """Two monocoques sharing one footprint. Front faces -Z, as does WreckFire."""
    car = Prop()
    paint = GALVANIZED if wagon else BODY

    def panel(pts, tile, reverse=False):
        car.add(pts, [list(range(len(pts)))[::-1 if reverse else 1]], tile)

    def casing(x, y, z, w, h, d, tile, bevel=.015):
        if bevel:
            car.octagon([(v,w/2,d/2,bevel,x,z) for v in (y-h/2,y+h/2)], tile)
        else:
            corners=[(x+i*w/2, y+j*h/2, z+k*d/2) for j in (-1,1)
                     for i,k in ((-1,-1),(1,-1),(1,1),(-1,1))]
            car.add(corners, [[0,1,2,3],[7,6,5,4]] +
                    [[i,i+4,(i+1)%4+4,(i+1)%4] for i in range(4)],tile)

    # Roll the shoulders and fold the lower edge around the wheel openings.
    # A broken left headlight, pinched bonnet and an intact right wing.
    rows = []
    for z, half, h, arch in [
        (-1.88,.84,.83,.33),(-1.75,.97,.90,.30),(-1.62,1.01,.92,.44),
        (-1.56,1.04,.94,.65),(-1.424,1.07,.962,.80),(-1.24,1.08,.98,.845),
        (-1.056,1.07,1.00,.80),(-.92,1.05,1.02,.65),(-.86,1.04,1.03,.44),
        (-.74,1.025,1.024,.265),(.73,1.025,1.035,.265),(.85,1.04,1.033,.44),
        (.91,1.05,1.03,.65),(1.046,1.07,1.026,.80),(1.23,1.08,1.02,.845),
        (1.414,1.07,1.015,.80),(1.55,1.04,1.01,.65),(1.61,1.02,1.00,.44),
        (1.73,1.01,.985,.30),(1.88,.92,.945,.34)]:
        dent = max(0,1-abs(z+1.54)*2.65)
        edge = max(.81, arch+.008)
        rows.append([(-half+.026,arch,z),(-half,edge,z),(-half+.048,h-.042,z),
                     (-half+.19,h-.068*dent,z),(.23,h+.022+.073*dent,z),
                     (half-.19,h,z),(half-.048,h-.042,z),(half,edge,z),(half-.026,arch,z)])
    n = len(rows[0])
    faces = [[k,k+n,k+n+1,k+1] for r in range(len(rows)-1) for k in range(r*n,r*n+n-1)]
    car.add(np.array(rows).reshape(-1,3),faces,paint)
    for idx, rear in [(0,False),(-1,True)]:
        strip = rows[idx]
        panel([strip[0],strip[1],strip[-2],strip[-1]],paint,rear)
        for i in range(1,n-2):
            a,b=strip[i:i+2]
            cap = [(a[0],.81,a[2]), a, b, (b[0],.81,b[2])]
            panel(list(dict.fromkeys(cap)),paint,rear)

    # Glazing and pillars share vertices along the sloped cabin. The roof
    # follows the same contour at the glass seam, with no floating overlay.
    rear = 1.69 if wagon else 1.34
    roof_end = 1.46 if wagon else .77
    top = 1.586 if wagon else 1.535
    for s in (-1,1):
        def side(u,v):
            return (s*(.956-.17*v),.947+v*(top-.947),
                    (-.872+.616*v)*(1-u)+(rear+(roof_end-rear)*v)*u)
        spans = (0.,.053,.491,.547,.803,.84,.936,1.) if wagon else (0.,.062,.502,.56,.903,1.)
        for k,(a,b) in enumerate(zip(spans,spans[1:])):
            panel([side(a,.069),side(a,.928),side(b,.928),side(b,.069)],GLASS if k%2 else paint,s<0)
        # Rolled window sills and lower rockers.
        for u,v,material in ((0,.069,RUBBER),(.928,1.,BED)):
            panel([side(0,u),side(0,v),side(1,v),side(1,u)],material,s<0)
        panel([(s*1.011,.26,-.735),(s*1.034,.359,-.735),
               (s*1.034,.359,.733),(s*1.011,.26,.733)],BED,s<0)
        # Door seams follow the waistline, tapering back into the wheel arch.
        for z,foot in ((-.681,-.671),(.19,.19),(.99,.702)):
            a,b=(s*1.009,.35,foot),(s*1.032,.81,z)
            c=(s*.982,.985,z)
            for p,q in ((a,b),(b,c)):
                panel([p,q,(q[0],q[1],q[2]+.017),(p[0],p[1],p[2]+.017)],RUBBER,s<0)
        for z in (.016,.774):
            casing(s*1.012,.874,z,.052,.045,.171,RIM,0)
        # One surviving mirror and one snapped mounting foot.
        casing(s*.971,1.085,-.62,.12,.064,.08,BED,0)
        if (s==1) != wagon:
            casing(s*1.066,1.14,-.645,.193,.111,.123,paint,.033)

    for back,bottom_z,top_z in [(False,-.872,-.256),(True,rear,roof_end)]:
        def pane(u,v):
            return ((.956-.17*v)*u,.947+v*(top-.947),bottom_z+v*(top_z-bottom_z))
        for a,b in [(-1,-.882),(-.882,.882),(.882,1)]:
            panel([pane(a,0),pane(a,1),pane(b,1),pane(b,0)],GLASS if a==-.882 else paint,back)
        if not back:
            for x in (-.58,.15):
                car.rod((x,1.077,pane(0,.13/(top-.947))[2]-.012),
                        (x+.54,1.121,pane(0,.174/(top-.947))[2]-.012),.014,BED)
    roof_height = 1.598 if wagon else 1.66
    car.octagon([(top-.002,.786,(roof_end+.256)*.5,.015,0,(roof_end-.256)*.5),
                 (roof_height,.718,(roof_end+.14)*.5,.077,0,(roof_end-.256)*.5)],paint,open_base=True)
    if wagon:
        for s in (-1,1):
            casing(s*.615,1.627,.603,.072,.066,1.41,BED,0)
        casing(0,1.625,.27,1.26,.064,.111,RIM,0)
        casing(0,1.625,1.065,1.26,.064,.111,RIM,0)
        for s in (-1,1):
            panel([(s*1.046,.681,-.705),(s*1.043,.789,-.705),
                   (s*1.043,.789,.705),(s*1.046,.681,.705)],TAILLIGHT,s<0)

    # Grille, impact bar, recessed intake, paired optics, rear stop lenses.
    car.octagon([(.267,.789,.10,.045,0,-1.82),(.412,.939,.12,.085,0,-1.82),
                 (.541,.925,.113,.082,0,-1.82)],BED)
    casing(0,.697,-1.889,1.04,.296,.057,RUBBER)
    for i in range(4):
        y=.589+i*.068
        panel([(-.48,y,-1.926),(-.48,y+.021,-1.926),(.48,y+.021,-1.926),(.48,y,-1.926)],RIM)
    for s in (-1,1):
        casing(s*.682,.709,-1.877,.398,.224,.092,BED)
        for offset in (-.095,.095):
            casing(s*(.679+offset),.70,-1.923,.156,.132,.029,
                   LENS if s>0 or offset<0 else REBAR,0)
        casing(s*.733,.811,1.89,.357,.167,.09,TAILLIGHT)
    casing(0,.383,1.89,1.88,.203,.175,BED,.07)
    casing(0,.466,-1.924,.474,.134,.029,RIM,0)

    # Contact patches, radiused tyre shoulders, recessed alloy discs. Side
    # rings are wound outward at each axle. No hidden concentric cylinders.
    # Compensate for longitudinal scaling when fitted to the 4.08 m solid.
    for sign in (-1,1):
        for center in (-1.24,1.23):
            steps=14
            def ring(offset,radius):
                return [(sign*offset,max(.005,.4+radius*np.cos(t)),center+.835*radius*np.sin(t))
                        for t in np.arange(steps)*2*np.pi/steps]
            bands=[ring(x,r) for x,r in ((.806,.36),(.836,.395),(1.089,.395),(1.126,.361),
                                          (1.137,.246),(1.164,.23),(1.136,.20))]
            for i,(a,b) in enumerate(zip(bands,bands[1:])):
                car.add(a+b, [[j,(j+1)%steps,(j+1)%steps+steps,j+steps][::sign]
                              for j in range(steps)],RUBBER if i<4 else RIM)
            panel(bands[0],RUBBER,sign>0)
            panel(bands[-1],ALLOY,sign<0)
    car.save("track_wagon" if wagon else "track_wreck")


def prop_assets():
    wreck(False)
    wreck(True)

    barrier = Prop()
    barrier.octagon([(0,1.27,.58,.09,0,0),(.18,1.38,.63,.10,0,0),(.46,1.19,.57,.10,0,0),
                     (1.47,.91,.40,.09,0,0),(1.60,.80,.34,.075,0,0)], CONCRETE, BARRIER)
    for side in (-1,1):
        for x in (-.64,.64):
            # Anchor washers and recessed bolt heads on the sloping painted face.
            barrier.rod((x,1.10,side*.452),(x,1.10,side*.469),.032,RIM)
            barrier.rod((x,.33,side*.581),(x,.33,side*.598),.029,REBAR)
    for x in (-1.01,1.01):
        # Black fork pockets with a steel lintel in the lower concrete shoe.
        for side in (-1,1):
            p=[(x+u,y,side*z) for u,y,z in
               ((-.162,.061,.604),(-.142,.164,.629),(.142,.164,.629),(.162,.061,.604))]
            barrier.add(p,[list(range(4))[::-side]],RUBBER)
            barrier.rod((x-.16,.227,side*.617),(x+.16,.227,side*.617),.012,RIM)
    for x in (-.447,.447):
        barrier.octagon([(1.49,.128,.368,.018,x,0),(1.592,.119,.351,.018,x,0)],BED)
        for side in (-1,1):
            dz=side*.382
            barrier.rod((x,1.51,dz),(x,1.51,side*.404),.036,RIM)
    barrier.save("track_barrier")

    trap = Prop()
    trap.octagon([(.01,1.18,1.06,.10,0,0),(.08,1.325,1.14,.11,0,0),(.23,1.24,1.08,.09,0,0)], BED, CHEVRON)
    for z in (-.75, 0, .75):
        for i, x in enumerate((-1., -.5, 0, .5, 1.)):
            h = (.84, .94, 1.00, .94, .84)[i]
            trap.octagon([(.23,.155,.155,.055,x,z),(.32,.14,.14,.055,x,z),
                          (.62,.082,.079,.030,x,z), (h,.013,.011,.004,x*.98,z-.065)], SPIKE)
    trap.save("track_spikes")

    rubble = Prop()
    rubble.existing("lux_rubble", RUBBLE, (.86, 1., .92))
    for k in range(3):
        start = (-.72+k*.61,.53,-.87)
        low = (-.68+k*.60,.78,-.25)
        end = (-.58+k*.59,1.16,.45)
        rubble.rod(start, low, .032, REBAR)
        rubble.rod(low, end, .028, RIM)
    rubble.save("track_rubble")

    pylon = Prop()
    pylon.octagon([(0,.23,.24,.045,0,0),(.16,.23,.24,.045,0,0),(.29,.15,.165,.032,0,0),
                   (2.35,.15,.165,.032,0,0),(2.47,.19,.199,.035,0,0),(2.57,.145,.157,.033,0,0)], PYLON)
    pylon.octagon([(.47,.175,.055,.026,0,-.137),(.61,.175,.055,.026,0,-.137)], RIM)
    pylon.octagon([(2.25,.165,.048,.023,0,-.142),(2.33,.165,.048,.023,0,-.142)], RIM)
    for x in (-.16,.16):
        for z in (-.16,.16):
            pylon.rod((x,.16,z),(x,.18,z),.026,RIM)
    pylon.save("track_gate_pylon")

    build_guardrail()


def beam_panels(rail, heights, tile):
    # Extrude the real folded section for each 4.18 m manufacturing bay. Shared
    # end contours meet at exactly the same coordinates. Restart the zinc UV at
    # each panel so the 96 texels of metal no longer stretch the full 46 m.
    profile = [(-heights[0][1], heights[0][0])]
    profile += [(half_width, height) for height, half_width in heights]
    profile += [(-half_width, height) for height, half_width in reversed(heights[1:])]
    count = len(profile)
    for bay in range(11):
        start = -23 + 46 * bay / 11
        end = -23 + 46 * (bay + 1) / 11
        vertices = [(x, y, z) for z in (start, end) for x, y in profile]
        faces = [[i, (i + 1) % count, count + (i + 1) % count, count + i] for i in range(count)]
        rail.add(vertices, faces, tile)


def build_guardrail():
    rail = Prop()
    beam_panels(rail, [(.60, .075), (.631, .105), (.687, .081), (.735, .106),
                       (.763, .104), (.790, .075)], GALVANIZED)
    beam_panels(rail, [(.28, .054), (.311, .068), (.366, .068), (.39, .051)], BED)
    for i in range(11):
        z = 46*((i+.5)/11-.5)
        rail.octagon([(.05,.143,.121,.032,0,z),(.13,.143,.121,.032,0,z),
                      (.16,.084,.081,.024,0,z),(.73,.084,.081,.024,0,z),
                      (.80,.073,.072,.019,0,z)], REBAR, open_base=True)
        for side in (-1, 1):
            # Domed bolt heads catch the grazing light. The back is embedded
            # in the zinc sheet, so only the six visible facets are submitted.
            angles = np.arange(6) * np.pi / 3
            head = [(side * .098, .666 + .022 * np.cos(a), z + .022 * np.sin(a)) for a in angles]
            head.append((side * .117, .666, z))
            faces = [[j, (j + 1) % 6, 6] for j in range(6)]
            rail.add(head, [face[::side] for face in faces], RIM)
            # Flared cleat tying the lower rail to the same upright. Its
            # buried base and inside edge do not need duplicate end caps.
            clip = [(side*x,y,z+dz) for dz in (-.11,.11)
                    for x,y in ((.079,.194),(.123,.308))]
            rail.add(clip, [[0,1,3,2][::side]], RIM)
            if i%2:
                # A pair of folded steel splice plates between reflector bays.
                for bottom, top, tile in ((.288,.388,PYLON),(.304,.372,RIM)):
                    x = side*(.086 if tile==PYLON else .090)
                    half = .154 if tile==PYLON else .125
                    plate=[(x,bottom,z-half),(x,bottom,z+half),(x,top,z+half),(x,top,z-half)]
                    rail.add(plate, [list(range(4))[::-side]], tile)
            if i % 2 == 0:
                # A slim six-sided backing and optical panel share the rail mesh.
                tab = [(-.23, .690), (-.20, .655), (.20, .655),
                       (.23, .690), (.20, .727), (-.20, .727)]
                plate = [(side * .105, y, z - .69 + dz) for dz, y in tab]
                rail.add(plate, [list(range(6))[::-side]], CHEVRON)
                lens = [(side*.110, y, z-.69+dz) for dz,y in
                        ((-.16,.669),(.16,.669),(.16,.710),(-.16,.710))]
                rail.add(lens, [list(range(4))[::-side]], LENS)
    rail.save("track_guardrail")


def write_metas():
    names=('track_wreck','track_wagon','track_barrier','track_spikes','track_rubble','track_gate_pylon','track_guardrail')
    targets = [(MESHES/(name+'.obj'), SOURCE_MESHES/"lux_wreck_body.obj.meta") for name in names]
    targets += [(ART/"TrackPropAtlas.png", SOURCE_ART/"Highway.png.meta"),
                (ART/"TrackPropAtlas_emission.png", ROOT/"Assets/Resources/Textures/city_facades_emission.png.meta"),
                (ART/"TrackPropAtlas_normal.png", SOURCE_ART/"Highway_normal.png.meta"),
                (ART/"TrackPropAtlas_surface.png", SOURCE_ART/"Highway_surface.png.meta"),
                (ART/"TrackGateLabels.png", SOURCE_ART/"ParticleSoft.png.meta")]
    for path, template in targets:
        meta = path.with_suffix(path.suffix + ".meta")
        relative='Assets/Resources/'+('Meshes/' if path.suffix=='.obj' else 'ProductionArt/')+path.name
        existing=ROOT/(relative+'.meta')
        if existing.is_file():
            meta.write_text(existing.read_text())
            continue
        guid = uuid.uuid5(uuid.NAMESPACE_URL, relative).hex
        lines = [line.rstrip() for line in template.read_text().splitlines()]
        lines[1] = "guid: " + guid
        content = "\n".join(lines) + "\n"
        if path.name == "TrackPropAtlas_emission.png":
            content = content.replace("maxTextureSize: 1024", "maxTextureSize: 512")
        if path.suffix == ".obj":
            content = content.replace("importAnimation: 1", "importAnimation: 0")
        meta.write_text(content)


if __name__ == "__main__":
    parser=ArgumentParser(description=__doc__)
    parser.add_argument('--output-dir',type=Path,help='Alternate Resources directory for isolated generation')
    args=parser.parse_args()
    if args.output_dir:
        MESHES=args.output_dir/'Meshes';ART=args.output_dir/'ProductionArt'
    MESHES.mkdir(parents=True,exist_ok=True);ART.mkdir(parents=True,exist_ok=True)
    build_atlas()
    build_gate_labels()
    prop_assets()
    write_metas()
