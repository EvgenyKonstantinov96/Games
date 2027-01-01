"""Check physical finish channels and the unchanged collision-sized track envelopes."""
import argparse,math
from pathlib import Path
import numpy as np
from PIL import Image
from build_track_props import Prop, ALLOY, GLASS, TAILLIGHT
from build_track_props import CHEVRON, CONCRETE, GALVANIZED, LENS, RUBBLE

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
for name in ('track_barrier','track_gate_pylon','track_guardrail','track_spikes','track_rubble','track_wreck','track_wagon'):
    def read(path):
        rows=path.read_text().splitlines()
        points=np.array([list(map(float,r.split()[1:])) for r in rows if r.startswith('v ')])
        tris=sum(len(r.split())-3 for r in rows if r.startswith('f '))
        assert np.isfinite(points).all()
        return points,tris
    points,tris=read(meshes/(name+'.obj'))
    assert tris<(1500 if name=='track_guardrail' else 1800),(name,tris)
    if args.baseline:
        baseline_name='track_wreck' if name=='track_wagon' else name
        old,_=read(args.baseline/'Meshes'/(baseline_name+'.obj'))
        assert np.max(abs(points.min(axis=0)-old.min(axis=0)))<.0001,(name,'minimum changed')
        assert np.max(abs(points.max(axis=0)-old.max(axis=0)))<.0001,(name,'maximum changed')
    print(f'TRACK ENVELOPE PASS {name}: {len(points)} vertices / {tris} triangles, finite geometry and baseline envelope.')

# Inspect the shipped mesh itself: every galvanized bay spans one post pitch
# and the reflective panels sit on the visible side of the corrugation.
def textured_faces(name):
    vertices, uv = [], []
    for row in (meshes/(name+'.obj')).read_text().splitlines():
        key, *values = row.split()
        if key == 'v':
            vertices.append(tuple(map(float, values)))
        elif key == 'vt':
            uv.append(tuple(map(float, values)))
        elif key == 'f':
            corners = [tuple(map(int, corner.split('/'))) for corner in values]
            points = np.array([vertices[v-1] for v, _, _ in corners])
            u, v = np.mean([uv[t-1] for _, t, _ in corners], axis=0)
            yield int(u*4) + 4*int((1-v)*4), points

for name in ('track_wreck','track_wagon'):
    panels = list(textured_faces(name))
    wheels = [face for tile, face in panels if tile==ALLOY]
    assert len(wheels)==4 and all(len(w)==14 for w in wheels)
    for wheel in wheels:
        normal = np.cross(wheel[1]-wheel[0],wheel[2]-wheel[0])
        assert normal[0]*wheel[0,0]>0
        # The vehicle scales separately along all axes inside its gameplay solid.
        aspect = (np.ptp(wheel[:,2])*4.08/3.9175)/(np.ptp(wheel[:,1])*1.44/1.655)
        assert .95 < aspect < 1.05, (name,aspect)
    assert sum(tile==GLASS for tile,_ in panels)==(8 if name=='track_wagon' else 6)
    assert all(face[:,2].min()>-1.0 for tile,face in panels if tile==TAILLIGHT)
    assert all(face[:,2].max()<-1.8 for tile,face in panels if tile==LENS)
    assert any(tile==LENS for tile,_ in panels)
    print(f'CAR PASS {name}: four outward wheels, round after fitting, inset panes, front optics and no red headlights.')

bays, section, plaques, lenses = set(), {}, [], []
for tile, points in textured_faces('track_guardrail'):
    if tile == GALVANIZED:
        bays.add((points[:,2].min(), points[:,2].max()))
        for x, y, _ in points:
            section[y] = max(section.get(y, 0), abs(x))
    elif tile == CHEVRON:
        plaques.append(points)
    elif tile == LENS:
        lenses.append(points)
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

assert len(lenses) == len(plaques)
for plaque, lens in zip(plaques, lenses):
    assert np.sign(plaque[0,0]) == np.sign(lens[0,0])
    assert np.min(np.abs(lens[:,0])) - abs(plaque[0,0]) > .004
    assert np.all(lens[:,1:].min(0) > plaque[:,1:].min(0)) and np.all(lens[:,1:].max(0) < plaque[:,1:].max(0))
    assert np.cross(lens[1]-lens[0],lens[2]-lens[0])[0] * lens[0,0] > 0
lamp = list(textured_faces('track_streetlamp'))
cover, = [points for tile, points in lamp if tile == LENS]
assert np.cross(cover[1]-cover[0],cover[2]-cover[0])[1] < 0, 'Lamp glass faces upward'
head_floor = min(points[:,1].min() for tile,points in lamp if tile != LENS and points[:,0].max() < -.82)
assert head_floor - cover[:,1].max() > .003, 'Lens is hidden inside the lamp'

emission = np.asarray(Image.open(art/'TrackPropAtlas_emission.png').convert('RGB'))
assert emission.shape == albedo.shape
for tile in range(16):
    row, col = divmod(tile, 4)
    assert emission[row*128:(row+1)*128,col*128:(col+1)*128].any() == (tile == LENS)
bright = inner_cell(emission,LENS)[...,0] > 150
assert .02 < bright.mean() < .5
assert np.all(inner_cell(finish,LENS)[bright,0] == 0) and np.all(inner_cell(finish,LENS)[bright,3] > .65)
print(f'STREET OPTICS PASS: 12 outward rail lenses and one down-facing cover {1000*(head_floor-cover[:,1].max()):.1f} mm below its housing; light confined to glass on the shared atlas.')
