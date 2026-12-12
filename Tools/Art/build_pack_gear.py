"""Bake the two Pack accessories and the waist yoke. Run with Python and NumPy.

Coordinates in mm relative to the Pack or Pelvis bone, X across the back, Y
outwards and Z up. OBJ uses Y up, -Z towards the chase camera. All surfaces
sample the existing character atlas. No new texture or material is required.
"""
from math import cos, sin, tau
from pathlib import Path

import numpy as np
from character_atlas import uv

OUT = Path(__file__).resolve().parents[2] / "Assets/Resources/Meshes"
RED, WEB, GRAPHITE, AMBER, TEAL, HIDE = 1, 3, 4, 5, 7, 8
IVORY, CANVAS, LED, METAL = 16, 19, 22, 23


def unit(x):
    return x / np.linalg.norm(x)


class Gear:
    def __init__(self):
        self.channels = {"v": {}, "vt": {}, "vn": {}}
        self.faces = []

    def index(self, key, values):
        table = self.channels[key]
        return table.setdefault(tuple(round(float(c), 7) for c in values), len(table)+1)

    def face(self, slot, points, normals=None):
        if normals is None:
            a, b, c = np.array(points[:3])
            normals = [unit(np.cross(b-a, c-a))] * len(points)
        corners = []
        for (x,y,z), normal, (s,t) in zip(points, normals, [(0,0), (1,0), (1,1), (0,1)]):
            nx,ny,nz = normal
            corners.append("%d/%d/%d" % (self.index("v", (x*.001, z*.001, -y*.001)),
                self.index("vt", uv(slot, s, t)), self.index("vn", (nx,nz,-ny))))
        self.faces.append([corners[0], corners[1], corners[2]])
        if len(corners) == 4:
            self.faces.append([corners[0], corners[2], corners[3]])

    def panel(self, x, y, z, width, height, slot, bevel=0, depth=0):
        """Camera-facing corners and a slim, sloping stitched lip."""
        w,h = width/2,height/2
        if not bevel:
            self.face(slot, [(x-w,y,z-h), (x-w,y,z+h), (x+w,y,z+h), (x+w,y,z-h)])
            return
        path = [(-w,-h+bevel),(-w,h-bevel),(-w+bevel,h),(w-bevel,h),
                (w,h-bevel),(w,-h+bevel),(w-bevel,-h),(-w+bevel,-h)]
        ring = [np.array((x+u, y, z+v)) for u,v in path]
        outer = [np.array((x+u*1.07, y-depth, z+v*1.07)) for u,v in path]
        for i in range(8):
            self.face(slot, [(x,y,z), ring[i-1], ring[i]])
            if depth:
                self.face(slot, [ring[i], ring[i-1], outer[i-1], outer[i]])

    def cable(self, path, radii, slots, sides=10, closed=False):
        """Sweep a round profile with continuous normals around the circumference."""
        points = np.array(path, dtype=float)
        rings = []
        normals = []
        first = unit(points[1]-points[0])
        u = np.eye(3)[np.argmin(abs(first))]
        for i,(p,r) in enumerate(zip(points, radii)):
            last = len(points)-1
            start = points[i-1] if closed or i else p
            end = points[(i+1)%len(points)] if closed or i!=last else p
            axis = unit(end-start)
            v = unit(np.cross(axis,u))
            u = np.cross(v,axis)
            normals.append([u*cos(tau*j/sides)+v*sin(tau*j/sides) for j in range(sides)])
            rings.append([p+r*n for n in normals[-1]])
        for i,slot in enumerate(slots):
            if slot is None:
                continue
            k = (i+1)%len(points)
            for j in range(sides):
                ids = [(i,j-1),(i,j),(k,j),(k,j-1)]
                vertices = [rings[a][b] for a,b in ids]
                radial = [normals[a][b] for a,b in ids]
                # A steep change of diameter should catch light along the folded edge.
                if abs(radii[i]-radii[k]) > np.linalg.norm(points[k]-points[i])*.5:
                    radial = None
                self.face(slot, vertices, radial)
        if not closed:
            for i in (0,-1):
                for j in range(sides):
                    edge = [rings[i][j-1],rings[i][j]]
                    self.face(slots[i], [points[i], *(edge if i else reversed(edge))])

    def export(self, name):
        lines = [f"o pack_{name}"]
        for key,table in self.channels.items():
            lines.extend(key+" "+" ".join(f"{x:.7f}" for x in values) for values in table)
        lines.extend("f "+" ".join(corners) for corners in self.faces)
        print(name, len(self.channels['v']), 'positions,',len(self.faces),'triangles')
        assert len(self.faces) <= 1700
        (OUT/f"pack_{name}.obj").write_text("\n".join(lines)+"\n")


def max_gear():
    gear = Gear()
    # A waxed canvas roll is trapped under the last two webbing loops.
    # Pinched bands and darker folded endcaps give a separate silhouette.
    profile = [(-161,30,HIDE),(-158,39,CANVAS),(-149,43,HIDE),(-144,43,CANVAS),
               (-102,42,WEB),(-98,40,WEB),(-77,40,CANVAS),(-71,42,CANVAS),(0,43,CANVAS),
               (71,42,CANVAS),(77,40,WEB),(98,40,WEB),(102,42,CANVAS),(144,43,HIDE),
               (149,43,CANVAS),(158,39,HIDE),(161,30,HIDE)]
    gear.cable([(x,101,-165+3*cos(.03*x)) for x,r,m in profile],
               [r for x,r,m in profile],[m for x,r,m in profile[:-1]],12)
    for x in (-88,88):
        gear.panel(x,114,-103,21,86,WEB)
        gear.panel(x,118,-92,29,28,METAL,4,4)
        gear.panel(x,119,-92,20,17,WEB)
        gear.panel(x,120,-92,22,5,CANVAS)
    # Blue enamel flask sitting in the right gusset. The sleeve meets the
    # existing side pocket, keeping its bottom half behind the webbing.
    def upright(x, y, sections):
        gear.cable([(x,y,z) for z,r,m in sections], [r for z,r,m in sections],
                   [m for z,r,m in sections[:-1]],10)
    upright(169,41,[(20,29,WEB),(36,33,WEB),(50,33,TEAL),(54,31,TEAL),
                   (112,31,METAL),(115,31,TEAL),(130,22,WEB),(148,23,AMBER),
                   (151,23,WEB),(159,22,GRAPHITE),(162,20,WEB)])
    # Field radio wraps around the antenna already modelled on Max's pack.
    gear.panel(-159,62,79,55,90,WEB,7,40)
    gear.panel(-159,65,95,44,21,GRAPHITE,3,3)
    gear.panel(-167,66,95,17,6,LED)
    for z in (65,73,81):
        gear.panel(-159,65,z,37,3,METAL)
    # High-visibility rescue chevrons sewn to the central MOLLE loops.
    gear.panel(0,111,9,101,84,HIDE,10,12)
    gear.panel(0,113,9,94,77,WEB,8,2)
    for z,slot in ((-16,AMBER),(10,IVORY)):
        for side in (-1,1):
            pts = [(0,114,z+18),(0,114,z+34),(side*36,114,z+16),(side*36,114,z)]
            gear.face(slot,pts if side==1 else pts[::-1])
    return gear


def eva_gear():
    gear = Gear()
    # A flat, legible marker covers the existing 126 x 70 mm pouch. No
    # second bag, belt case or dangling element near the hip.
    gear.panel(0,135,-68,106,64,RED,8,19)
    gear.panel(0,136,-68,20,53,IVORY)
    for x in (-18.25,18.25):
        gear.panel(x,136,-68,16.5,20,IVORY)
    for x in (-42,42):
        gear.panel(x,136,-68,5,34,HIDE)
    # Two loops of rescue cord wind around the left side pocket.
    for x,y,r in ((-133,75,3.5),(-144,80,4),(-155,74,3.5)):
        path = [(x+25*cos(a)+9*sin(a),y+3*cos(a),-18+83*sin(a))
                for a in (tau*i/16 for i in range(16))]
        gear.cable(path,[r]*16,[AMBER]*16,5,True)
    for z in (14,-45):
        gear.panel(-143,88,z,51,15,HIDE,3,25)
        gear.panel(-143,89,z,24,8,WEB)
    # Bent D-shackle, locking gate and keeper tape on the other pocket.
    gear.panel(132,76,38,19,49,HIDE,3,23)
    clip = [(111,85,31),(140,85,37),(149,85,31),(159,85,-27),
            (154,85,-42),(144,85,-47),(131,85,-45),(122,85,-33),(104,85,20)]
    gear.cable(clip,[5]*9,[METAL,METAL,AMBER,METAL,METAL,METAL,METAL,METAL,METAL],6,True)
    gear.cable([(150,85,18),(155,85,-10)],[7,7],[CANVAS],8)
    # Reflective runners on the two straps flank the hair, clear of the zip.
    for x in (-76,76):
        gear.panel(x,113,66,18,45,HIDE,3,11)
        gear.panel(x,114,64,15,23,CANVAS)
        gear.panel(x,114,81,15,5,AMBER)
    return gear


def eva_waist():
    # Rear stretch yoke. The trousers are driven by two different thighs,
    # leaving a visible seam of skin under the rigid belt on long steps.
    gear = Gear()
    # Heights above Pelvis and rear depths at each sampled cross section.
    levels = [(79,(87,94,94,86,63,36,15)), (64,(107,113,113,106,86,59,28)),
              (58,(112,118,118,112,93,68,38)), (22,(121,126,125,119,103,77,47)),
              (17,(123,128,127,121,105,80,50)), (4,(124,129,128,122,107,83,54)),
              (-2,(114,121,120,112,97,68,41))]
    def edge(i,j):
        z,depths=levels[i]
        x=(0,36,64,95,121,142,153)[abs(j)]
        return (x if j>=0 else -x,depths[abs(j)],z)
    for i,slot in enumerate((WEB,GRAPHITE,WEB,HIDE,WEB,WEB)):
        for j in range(-6,6):
            gear.face(slot, [edge(i+1,j),edge(i,j),edge(i,j+1),edge(i+1,j+1)])
    for x in (-57,57):
        gear.panel(x,132,43,21,53,GRAPHITE,3,26)
        gear.panel(x,133,44,13,34,WEB)
        gear.panel(x,134,45,17,6,METAL)
    gear.panel(0,124,42,50,26,HIDE,4,18)
    gear.panel(0,125,42,33,8,WEB)
    return gear


if __name__=="__main__":
    max_gear().export('max')
    eva_gear().export('eva')
    eva_waist().export('waist')
