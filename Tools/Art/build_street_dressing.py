"""Joined roadside meshes with real bevels and the existing track material."""
from uuid import uuid5,NAMESPACE_URL
from build_track_props import Prop,MESHES,PYLON,RIM,REBAR,CONCRETE,GALVANIZED,RUBBER,LENS


def save(mesh,name):
    mesh.save(name)
    meta=MESHES/(name+".obj.meta")
    if not meta.exists():
        text=(MESHES/"track_gate_pylon.obj.meta").read_text().splitlines()
        text[1]="guid: "+uuid5(NAMESPACE_URL,"ZSR/street/"+name).hex
        meta.write_text("\n".join(line.rstrip() for line in text)+"\n")


cases=Prop()
for x,z,raise_y,span in ((-.36,0,0,.41),(.45,.19,0,.34),(-.29,.04,.71,.32)):
    cases.octagon([(raise_y+.02,span,.34,.045,x,z),(raise_y+.08,span+.015,.35,.05,x,z),
                   (raise_y+.63,span,.34,.05,x,z),(raise_y+.71,span-.018,.32,.045,x,z)],PYLON)
    cases.octagon([(raise_y+.60,span+.026,.353,.04,x,z),
                   (raise_y+.66,span+.026,.353,.04,x,z)],RIM)
    for side in (-1,1):
        cases.octagon([(raise_y+.49,.043,.020,.009,x+side*span*.62,z-.347),
                       (raise_y+.62,.043,.020,.009,x+side*span*.62,z-.347)],REBAR)
for i in range(3):
    x=-.84+i*.63
    cases.octagon([(.01,.28,.24,.055,x,-.83-i*.12),
                   (.11+i*.03,.23,.19,.04,x+.07,-.79-i*.12)],CONCRETE)
save(cases,"track_maintenance")

lamp=Prop()
# Bolted base, tapered service column and two-piece swept bracket.
lamp.octagon([(0,.15,.15,.026,0,0),(.10,.15,.15,.026,0,0),
              (.14,.118,.118,.03,0,0),(.62,.118,.118,.03,0,0),
              (.72,.067,.067,.018,0,0),(5.44,.042,.042,.014,0,0)],GALVANIZED)
lamp.octagon([(.22,.074,.009,.006,0,-.120),(.52,.074,.009,.006,0,-.120)],PYLON)
lamp.rod((0,5.38,0),(-.47,5.85,0),.05,GALVANIZED)
lamp.rod((-.47,5.85,0),(-1.04,6.01,0),.048,GALVANIZED)
lamp.rod((0,5.12,0),(-.58,5.88,0),.023,REBAR)
# A black gasket below the cast head frames the down-facing optical glass.
lamp.octagon([(5.925,.19,.139,.031,-1.09,0),(5.950,.218,.155,.035,-1.09,0),
              (6.046,.24,.17,.034,-1.09,0),(6.103,.17,.115,.030,-1.09,0)],PYLON)
lamp.octagon([(5.912,.174,.122,.024,-1.09,0),(5.926,.18,.126,.024,-1.09,0)],RUBBER)
cover = [(-.141,-.102),(.141,-.102),(.155,-.088),(.155,.088),
         (.141,.102),(-.141,.102),(-.155,.088),(-.155,-.088)]
lamp.add([(-1.09+x,5.908,z) for x,z in cover], [list(range(8))], LENS)
for x in (-1.19,-1.12,-1.05,-.98):
    lamp.octagon([(6.099,.015,.095,.008,x,0),(6.12,.012,.084,.006,x,0)],RIM)
save(lamp,"track_streetlamp")
