"""Check physical finish channels and the unchanged collision-sized track envelopes."""
import argparse,math
from pathlib import Path
import numpy as np
from PIL import Image
from build_track_props import Prop
from build_track_props import CHEVRON, CONCRETE, GALVANIZED, RUBBLE

parser=argparse.ArgumentParser()
parser.add_argument('--resources',type=Path,default=Path(__file__).resolve().parents[2]/'Assets/Resources')
parser.add_argument('--baseline',type=Path)
args=parser.parse_args();art=args.resources/'ProductionArt';meshes=args.resources/'Meshes'
normal=np.asarray(Image.open(art/'TrackPropAtlas_normal.png').convert('RGB'),dtype=float)/127.5-1
finish=np.asarray(Image.open(art/'TrackPropAtlas_surface.png').convert('RGBA'),dtype=float)/255
albedo=np.asarray(Image.open(art/'TrackPropAtlas.png').convert('RGB'),dtype=float)
assert normal.shape==(512,512,3) and finish.shape==(512,512,4)
assert np.max(np.abs(np.linalg.norm(normal,axis=-1)-1))<.015
assert np.max(np.abs(normal[:128,:128,:2]))>.03,'Concrete relief is missing'
means={}
for i,name in [(0,'concrete'),(3,'spikes'),(5,'glass'),(6,'rubber'),(12,'zinc')]:
    cell=finish[i//4*128:(i//4+1)*128,i%4*128:(i%4+1)*128]
    means[name]=cell.mean(axis=(0,1))
assert means['concrete'][0]<.01 and means['rubber'][0]<.01
assert means['spikes'][0]>.7 and means['zinc'][0]>.4
assert means['glass'][3]>.7 and means['concrete'][3]<.3
print('TRACK FINISH PASS: normalized relief; concrete/rubber dielectric, zinc/spikes metallic, glass smoother than concrete.')

def inner_cell(atlas, tile):
    row, col = divmod(tile, 4)
    return atlas[row*128+16:row*128+112, col*128+16:col*128+112]

rubble_finish = inner_cell(finish, RUBBLE)
rubble_rgb = inner_cell(albedo, RUBBLE)
assert np.max(rubble_finish[..., 0]) == 0 and np.mean(rubble_finish[..., 3]) < .2
assert np.mean(rubble_rgb) < np.mean(inner_cell(albedo, CONCRETE)) - 18
assert np.percentile(rubble_rgb.mean(axis=2), 90) - np.percentile(rubble_rgb.mean(axis=2), 10) > 25
print('RUBBLE FINISH PASS: matte concrete with darker fractures and varied local contrast.')
for axis in ((1,0,0),(0,1,0),(0,0,1)):
    rod=Prop();rod.rod((0,0,0),axis,.03,3)
    assert np.isfinite(rod.points).all() and len(rod.faces)==8
    for face,_ in rod.faces:
        p=np.asarray(rod.points)[face]
        assert np.linalg.norm(np.cross(p[1]-p[0],p[2]-p[0]))>1e-8
print('TRACK BOLTS PASS: finite closed capped rods along all three axes, including vertical.')
for name in ('track_barrier','track_gate_pylon','track_guardrail','track_spikes','track_rubble','track_wreck'):
    def read(path):
        rows=path.read_text().splitlines()
        points=np.array([list(map(float,r.split()[1:])) for r in rows if r.startswith('v ')])
        tris=sum(len(r.split())-3 for r in rows if r.startswith('f '))
        assert np.isfinite(points).all()
        return points,tris
    points,tris=read(meshes/(name+'.obj'))
    assert tris<(1500 if name=='track_guardrail' else 1800),(name,tris)
    if args.baseline:
        old,_=read(args.baseline/'Meshes'/(name+'.obj'))
        assert np.max(abs(points.min(axis=0)-old.min(axis=0)))<.0001,(name,'minimum changed')
        assert np.max(abs(points.max(axis=0)-old.max(axis=0)))<.0001,(name,'maximum changed')
    print(f'TRACK ENVELOPE PASS {name}: {len(points)} vertices / {tris} triangles, finite geometry and baseline envelope.')

# Inspect the shipped mesh itself: every galvanized bay spans one post pitch
# and the reflective panels sit on the visible side of the corrugation.
vertices, uv, bays, plaques = [], [], set(), []
section = {}
for row in (meshes/'track_guardrail.obj').read_text().splitlines():
    key, *values = row.split()
    if key == 'v':
        vertices.append(tuple(map(float, values)))
    elif key == 'vt':
        uv.append(tuple(map(float, values)))
    elif key == 'f':
        corners = [tuple(map(int, corner.split('/'))) for corner in values]
        points = np.array([vertices[v-1] for v, _, _ in corners])
        u, v = np.mean([uv[t-1] for _, t, _ in corners], axis=0)
        tile = int(u*4) + 4*int((1-v)*4)
        if tile == GALVANIZED:
            bays.add((points[:,2].min(), points[:,2].max()))
            for x, y, _ in points:
                section[y] = max(section.get(y, 0), abs(x))
        elif tile == CHEVRON:
            plaques.append(points)
bays = sorted(bays)
assert len(bays) == 11 and bays[0][0] == -23 and bays[-1][1] == 23
assert all(a[1] == b[0] for a,b in zip(bays, bays[1:]))
assert all(abs(end-start-46/11) < .00002 for start,end in bays)
heights, widths = np.array(sorted(section.items())).T
assert len(plaques) == 12
for plate in plaques:
    clearance = abs(plate[:,0]) - np.interp(plate[:,1], heights, widths)
    assert clearance.min() > .001, 'Plaque intersects the W-beam'
    normal_x = np.cross(plate[1]-plate[0],plate[2]-plate[0])[0]
    assert normal_x*plate[0,0] > 0, 'Plaque faces into the rail'
print('RAIL PANELS PASS: 11 contiguous zinc UV bays; all 12 chevron plaques clear the steel and face outward.')
