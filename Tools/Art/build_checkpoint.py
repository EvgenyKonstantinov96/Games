"""Bake the abandoned floodlight rig into a single, atlas-mapped mesh."""
from uuid import NAMESPACE_URL, uuid5
import numpy as np
from build_track_props import (Prop, MESHES, BED, RUBBER, LENS, REBAR, RIM, CONCRETE,
                               CHEVRON, GALVANIZED, PYLON, GLASS)

def build():
    p = Prop()
    def casing(x,y,z,w,h,d,tile,face=None):
        bevel = min(w,d)*.13
        p.octagon([(yy,w/2,d/2,bevel,x,z) for yy in (y-h/2,y+h/2)],tile,face)

    # Hinged lighting towers on the aprons, not in the obstacle lanes.
    for side in (-1,1):
        x = side*6.02
        top = 7.98 if side<0 else 8.54
        p.octagon([(0,.5,.56,.08,x,0),(.23,.5,.56,.08,x,0),
                   (.92,.31,.39,.07,x,0)],CONCRETE,CHEVRON)
        p.octagon([(.9,.19,.19,.04,x,0),(top,.093,.093,.025,x,0)],BED)
        for y in (1.1,2.4,top-1.6,top-.09):
            casing(x,y,0,.46,.115,.46,GALVANIZED)
        casing(x,1.79,-.245,.61,.86,.27,PYLON)
        casing(x,1.96,-.389,.48,.21,.03,REBAR,CHEVRON)
        # Angle braces and suspended weather hood over the two lamps.
        p.rod((x,top-1.5,0),(x-side*.78,top-.72,0),.052,REBAR)
        casing(x-side*.47,top-.74,0,1.4,.15,.22,GALVANIZED)
        casing(x-side*.57,top-.19,-.25,1.42,.09,.83,BED)
        for shift in (.25,.89):
            cx=x-side*shift
            casing(cx,top-.47,-.25,.60,.47,.44,RUBBER)
            casing(cx,top-.47,-.49,.516,.39,.086,RIM,LENS)
        # Insulated service lines on the lighting towers.
        for y in (top,top-.53):
            casing(x,y,0,.24,.14,.26,GLASS)
        if side==1:
            p.rod((x,top,0),(x,top+1.47,0),.026,BED)
            for dy in (.7,1.15):
                p.rod((x-.51,top+dy,0),(x+.51,top+dy,0),.031,GALVANIZED)
            casing(x,top+1.49,0,.16,.22,.16,LENS)
        else:
            casing(x-side*.16,3.54,0,.66,1.46,.17,BED,CHEVRON)
            casing(x-side*.16,4.32,0,.77,.1,.38,GALVANIZED)
    def feed(t,drop,sag):
        return (-6.02+12.04*t,7.98+.56*t-drop-4*sag*t*(1-t),.13)
    for drop,sag,r in ((0,.84,.042),(.53,1.33,.034)):
        for k in range(12):
            p.rod(feed(k/12,drop,sag),feed((k+1)/12,drop,sag),r,RUBBER)
    for t in (1/6,2/3,5/6):
        p.rod(feed(t,0,.84),feed(t,.53,1.33),.018,REBAR)
    # A severed feeder dangles on the bank, well away from the lane.
    for a,b in zip([(5.55,7.8,.13),(5.38,6.12,.16)],[(5.38,6.12,.16),(5.49,5.08,.22)]):
        p.rod(a,b,.033,RUBBER)
    pts=np.asarray(p.points)
    assert np.all((abs(pts[:,0])>5.23) | (pts[:,1]>6.15))
    assert np.max(abs(pts[:,2]))<.75 and np.max(abs(pts[:,0]))<6.64
    count=sum(len(f)-2 for f,_ in p.faces)
    assert count < 2050
    name="track_checkpoint"
    p.save(name)
    meta=MESHES/(name+".obj.meta")
    lines=(MESHES/"track_maintenance.obj.meta").read_text().splitlines()
    lines[1]="guid: "+uuid5(NAMESPACE_URL,"ZSR/street/"+name).hex
    meta.write_text("\n".join(line.rstrip() for line in lines)+"\n")
    print(name,count,"triangles",pts.min(0),pts.max(0))

if __name__=="__main__":
    build()
