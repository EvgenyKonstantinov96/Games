"""Small rescue helicopter. X lateral, Y up, nose along -Z. One shared atlas."""
from uuid import NAMESPACE_URL, uuid5
import numpy as np
from build_track_props import Prop, MESHES, BED, GLASS, RIM, PYLON, RUBBER, REBAR, GALVANIZED, CHEVRON, LENS

def write(part,name,limit):
    count=sum(len(face)-2 for face,uv in part.faces)
    assert count < limit
    for face,uv in part.faces:
        a,b,c=(np.array(part.points[k]) for k in face[:3])
        assert np.linalg.norm(np.cross(b-a,c-a))>1.e-7
    part.save(name)
    meta=MESHES/(name+".obj.meta")
    lines=(MESHES/"track_maintenance.obj.meta").read_text().splitlines()
    lines[1]="guid: "+uuid5(NAMESPACE_URL,"ZSR/air/"+name).hex
    meta.write_text("\n".join(line.rstrip() for line in lines)+"\n")
    print(name,count,"triangles")

def build():
    body=Prop()
    # Longitudinal loft with a flattened floor and a faceted canopy. Each
    # windscreen sector shares its rim with the next cabin panel.
    section=[(0,-1),(.67,-.94),(.96,-.54),(1,.07),(.90,.73),(.54,.96),
             (0,1),(-.54,.96),(-.90,.73),(-1,.07),(-.96,-.54),(-.67,-.94)]
    rings=[(-1.78,-.26,.24,.14),(-1.59,-.18,.54,.32),(-1.29,-.09,.72,.54),
           (-.82,.01,.815,.68),(-.41,.03,.85,.69),(.46,.045,.84,.667),
           (.98,.086,.767,.57),(1.60,.14,.40,.34),(1.86,.22,.21,.205),
           (3.45,.53,.105,.115),(3.86,.62,.086,.103)]
    def at(j,i):
        z,y,w,h=rings[j]
        dx,dy=section[i%12]
        return (w*dx,y+h*dy,z)
    for j in range(len(rings)-1):
        for i in range(12):
            glass=(1<=j<=2 and 3<=i<=8) or (3<=j<=5 and i in (3,8))
            tile=GLASS if glass else (RUBBER if i in (0,11) else
                   GALVANIZED if i in (2,9) and j<8 else BED if j<7 else PYLON)
            verts=[at(j,i),at(j,i+1),at(j+1,i+1),at(j+1,i)]
            body.add(verts,[[0,1,2],[0,2,3]],tile)
    for j in (0,len(rings)-1):
        body.add([at(j,i) for i in range(12)],[list(range(12))[::1 if j else -1]],BED)
    for i in (3,6,9):
        for j in (1,2):
            body.rod(at(j,i),at(j+1,i),.026,RIM)
    for s in (-1,1):
        for j in (3,4,5,6):
            body.rod(at(j,3*s),at(j,4*s),.026,PYLON)
        for j in (3,4,5):
            body.rod(at(j,3*s),at(j+1,3*s),.023,BED)
        # Recessed engine pods and exhaust stacks.
        body.rod((s*.31,.59,-.18),(s*.31,.65,1.05),.19,PYLON)
        body.rod((s*.31,.65,.98),(s*.31,.69,1.27),.122,RIM)
        body.rod((s*.31,.69,1.26),(s*.31,.693,1.29),.099,RUBBER)
        for z in (-.64,.72):
            body.rod((s*.31,-.42,z),(s*.69,-.79,z+.06),.042,RIM)
        body.rod((s*.69,-.79,-1.16),(s*.69,-.79,1.1),.064,BED)
        body.rod((s*.69,-.79,-1.16),(s*.69,-.62,-1.43),.064,BED)
        body.rod((s*.837,-.045,.17),(s*.837,-.045,.36),.022,RIM)
        body.rod((s*.48,-.17,-1.62),(s*.48,-.17,-1.69),.078,LENS)
    body.rod((0,.54,0),(0,1.01,0),.092,RIM)
    body.rod((0,.4,2.4),(0,.445,2.64),.166,CHEVRON)
    body.rod((0,.5,3.8),(0,1.59,4.14),.125,BED)
    body.rod((-.66,.55,3.53),(.66,.55,3.53),.08,PYLON)
    body.rod((-.18,.79,3.84),(.19,.79,3.84),.065,RIM)
    body.rod((.17,.43,3.65),(.17,1.15,4.03),.05,RUBBER)
    body.rod((.17,.6,4.20),(.17,.98,3.48),.05,RUBBER)
    body.rod((0,-.35,-1.72),(0,-.35,-1.81),.104,LENS)
    rotor=Prop()
    rotor.rod((0,-.055,0),(0,.10,0),.185,GALVANIZED)
    for i in range(4):
        angle=i*np.pi/2
        def blade(x,z,y):
            return (x*np.cos(angle)-z*np.sin(angle),y,x*np.sin(angle)+z*np.cos(angle))
        rotor.rod((0,0,0),blade(.51,0,0),.051,RIM)
        for tip,base,finish in ((False,.45,3.21),(True,3.21,3.5)):
            pts=[blade(x,z,y) for y in (-.022,.022) for x,z in
                 [(base,-.11),(finish,-.11),(finish,.11),(base,.11)]]
            rotor.add(pts,[[0,1,2,3],[7,6,5,4],[0,4,5,1],[1,5,6,2],[2,6,7,3],[3,7,4,0]],
                      CHEVRON if tip else RUBBER)
    write(body,"track_rescue_aircraft",1550)
    write(rotor,"track_rescue_rotor",240)

if __name__=="__main__":
    build()
