"""Static checks for shipped field equipment. Execute with Python and NumPy."""
from pathlib import Path
import numpy as np

root = Path(__file__).resolve().parents[2] / "Assets/Resources/Meshes"


def check(name, budget):
    xyz, uv, faces = [], [], []
    for line in (root / f"combat_{name}.obj").read_text().splitlines():
        fields = line.split()
        if not fields:
            continue
        if fields[0] in ("v", "vt"):
            (xyz if fields[0] == "v" else uv).append(list(map(float, fields[1:])))
        elif fields[0] == "f":
            corners = [tuple(int(v)-1 for v in c.split("/")[:2]) for c in fields[1:]]
            faces.extend((corners[0], corners[i-1], corners[i]) for i in range(2,len(corners)))
    assert 0 < len(faces) <= budget, name
    xyz, uv, faces = np.array(xyz), np.array(uv), np.array(faces)
    assert np.isfinite(xyz).all() and (faces >= 0).all()
    assert ((uv > 0) & (uv < 1)).all()
    a,b,c = xyz[faces[:,:,0]].transpose(1,0,2)
    assert (np.linalg.norm(np.cross(b-a,c-a),axis=1)>1e-10).all(), name
    a,b,c = uv[faces[:,:,1]].transpose(1,0,2)
    assert (abs(np.linalg.det(np.stack([b-a,c-a],axis=1)))>1e-10).all(), name
    print(name, len(faces), "triangles, finite positions and nondegenerate UVs")
    return xyz


if __name__ == "__main__":
    drone = check("drone", 1800)
    rotor = check("rotor", 120)
    kit = check("medkit", 800)
    grenade = check("grenade", 1650)
    # Rotor heights and centres from ZSRSupportDrone.Construct, metres.
    radius = np.hypot(rotor[:,0],rotor[:,2]).max()
    assert radius < .38
    swept = np.hypot(abs(drone[:,0])-.45,abs(drone[:,2])-.38)
    assert drone[(swept <= radius) & (swept > .07),1].max() < .108 + rotor[:,1].min()
    assert kit[:,1].max() == .157
    assert grenade[:,1].max() <= .14 and grenade[:,1].min() >= -.10
    print("KIT PASS: rotor clearance outside hubs, grip height and grenade bounds")
