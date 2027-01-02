"""Blender BVH validation for poses exported via ZSR_WORKSHOP_JSON."""
import json
from pathlib import Path
import sys
from mathutils.bvhtree import BVHTree

MESHES = Path(__file__).resolve().parents[2]/'Assets/Resources/Meshes'


def read(name,anchor,scale):
    pts,faces=[],[]
    for line in (MESHES/(name+'.obj')).read_text().splitlines():
        if line.startswith("v "):
            pts.append([float(x)*k+y for x,k,y in zip(line.split()[1:],scale,anchor)])
        if line.startswith("f "):
            faces.append([int(k.split('/')[0])-1 for k in line.split()[1:]])
    return BVHTree.FromPolygons(pts,faces),pts


guns=json.loads(Path(sys.argv[-1]).read_text())
assert len(guns)==4
for data in guns:
    name=data['weapon']
    size={'rifle':.51,'minigun':.60,'pistol':.37,'shotgun':.55}[name]
    bases=[read("lux_weapon_"+name+suffix,[0,.065,0],[size]*3)[0] for suffix in ('','_steel')]
    assert len(data['pieces'])==8
    for i,piece in enumerate(data['pieces']):
        obj,pts=read("mod_"+str(i),piece["anchor"],piece["scale"])
        assert any(obj.overlap(b) for b in bases),(name,i,'floats clear of receiver')
        if name=='minigun' and i not in (2,3,4):
            assert obj.overlap(bases[0]),(name,i,'mounted only to rotating assembly')
    for mask in (12,20,24,28):
        z=data['pieces'][4]['anchor'][2]
        stack=[]
        for i in [4,3,2]:
            if mask&(1<<i):
                part=data['pieces'][i]
                obj,pts=read("mod_"+str(i),[*part['anchor'][:2],z],part['scale'])
                if stack:
                    assert stack[-1].overlap(obj),(name,mask,i,'open joint')
                stack.append(obj)
                z=max(v[2] for v in pts)
        if mask==28:
            assert abs(z+.025-data['maxLength'])<1e-5
    print('FIT PASS',name,'8 individual fittings, 4 compound stacks, clearance on full kit')
