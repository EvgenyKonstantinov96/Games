"""Replay the C# bridge-light builder using Unity vectors and an in-memory Mesh observer."""
import argparse
import json
from pathlib import Path
import re
import shutil
import subprocess
import tempfile

import numpy as np
from PIL import Image

from check_combat_space import ROOT, SCRIPTS, method


def setting(source, name):
    return re.search(rf"const float {name} = ([.0-9]+)f;", source)[1]


def build(data, track, world):
    runtime = data / "NetCoreRuntime"
    shared = max((runtime/"shared/Microsoft.NETCore.App").iterdir(),
                 key=lambda path: tuple(map(int, path.name.split("."))))
    dotnet = runtime / ("dotnet" if (runtime / "dotnet").exists() else "dotnet.exe")
    # Only the native Mesh calls are substituted. Keep the game constants and
    # original index/UV/color arrays so vertices can be checked in road space.
    source = """
using System.Collections.Generic;
using System.Text.Json;
using UnityEngine;
class Mesh {
    public string name;
    public List<Vector3> points;
    public List<Vector4> uv;
    public List<Vector2> atlas;
    public List<Color> colors;
    public List<int> indices;
    public void SetVertices(List<Vector3> v) => points = v;
    public void SetUVs(int channel, List<Vector4> v) { if (channel != 0) throw new System.Exception(); uv = v; }
    public void SetUVs(int channel, List<Vector2> v) { if (channel != 0) throw new System.Exception(); atlas = v; }
    public void SetColors(List<Color> v) => colors = v;
    public void SetTriangles(List<int> v, int sub) { if (sub != 0) throw new System.Exception(); indices = v; }
    public void RecalculateNormals() {}
    public void RecalculateTangents() {}
    public void UploadMeshData(bool release) {}
    static void Main() {
        Mesh m = BuildBridgeLights(LENGTH, RAIL, WIDTH);
        var rows = new List<float[]>();
        for (int i = 0; i < m.points.Count; i++) {
            var p = m.points[i]; var u = m.uv[i]; var c = m.colors[i];
            rows.Add(new float[] {p.x,p.y,p.z,u.x,u.y,u.z,u.w,c.r,c.g,c.b,c.a});
        }
        var banks = new List<object>();
        for (int variant = 0; variant < 2; variant++) {
            var bank = BuildBridgeRepairs(LENGTH, RAIL, variant);
            var verts = new List<float[]>();
            for (int i = 0; i < bank.points.Count; i++) {
                var p = bank.points[i]; var u = bank.atlas[i];
                verts.Add(new float[]{p.x,p.y,p.z,u.x,u.y});
            }
            banks.Add(new { verts, bank.indices });
        }
        System.Console.WriteLine(JsonSerializer.Serialize(new {rows, indices=m.indices, banks}));
    }
"""
    for key, name in (("LENGTH", "Length"), ("RAIL", "RailX"), ("WIDTH", "DeckWidth")):
        source = source.replace(key, setting(world, name) + "f")
    source += "\n".join(re.findall(r"const float \w+ = [\d.]+f;", track[:track.index("static Mesh movingDeck")]))
    source += "\n" + method(track, "internal static float SillOffset(")
    source += "\n" + method(track, "static Mesh BuildBridgeLights(")
    source += "\n" + method(track, "static Mesh BuildBridgeRepairs(") + "\n}"
    with tempfile.TemporaryDirectory() as tmp:
        out = Path(tmp)
        cs = out / "Lights.cs"
        cs.write_text(source)
        dll = cs.with_suffix(".dll")
        cs.with_suffix(".runtimeconfig.json").write_text(json.dumps({
            "runtimeOptions": {"framework": {"name": "Microsoft.NETCore.App", "version": shared.name}}}))
        libs = [shutil.copy(data / "Managed/UnityEngine" / name, out) for name in
                ("UnityEngine.CoreModule.dll", "UnityEngine.SharedInternalsModule.dll")]
        subprocess.run([dotnet, data/"DotNetSdkRoslyn/csc.dll", "-nologo", "-noconfig", "-nostdlib",
                        f"-out:{dll}", *[f"-r:{d}" for d in shared.glob("*.dll")],
                        *[f"-r:{d}" for d in libs], cs], check=True)
        return json.loads(subprocess.check_output([dotnet, dll]))


def check_banks(banks, track, world, length, rail):
    place = method(track, "internal static void PlaceBridgeRepairs(")
    road = method(world, "public sealed class ZSRRoadChunk")
    assert place.count("PlaceSurface(") == 1 and "Collider" not in place
    assert road.count("PlaceBridgeRepairs(") == 1 and "BuildSurfaceDetails" not in road
    assert "cast concrete curb" not in road and "bridgeRepairs[variant] == null" in place
    # Original shoulder consists of four pairs of imported stones/blocks plus two cubes.
    old = 24
    for name in ("lux_rubble", "barrier_shell"):
        obj = ROOT / "Assets/Resources/Meshes" / (name + ".obj")
        old += 4 * sum(len(line.split()) - 3 for line in obj.read_text().splitlines() if line.startswith("f "))
    seams = []
    assert len(banks) == 2
    for bank in banks:
        rows = np.asarray(bank['verts'])
        v = rows[:, :3]
        uv = rows[:, 3:]
        tri = np.asarray(bank['indices']).reshape(-1, 3)
        assert len(tri) <= old // 2 and tri.min() == 0 and tri.max() == len(v)-1
        assert np.isfinite(rows).all() and ((uv >= 0) & (uv <= 1)).all()
        assert (np.abs((uv * 4) % 1 - .5) < .375).all(), "Atlas edge bleed"
        tile = (uv[:, 0]*4).astype(int) + 4*(3-(uv[:, 1]*4).astype(int))
        assert (np.ptp(tile[tri], axis=1) == 0).all(), "Mixed material face"
        assert np.abs(v[:, 0]).min() > rail-.143, "Protrusion beyond the existing bridge posts"
        assert v[:, 1].min() == 0 and np.abs(v[:, 2]).max() <= length/2
        concrete = v[v[:, 1] > .125]
        # Damaged blocks clear both lamp columns, all three chapter gantries,
        # the observation platform and the closest possible street facade.
        assert np.abs(concrete[:, 0]).min() > rail+.143 and np.abs(concrete[:, 0]).max() < 6.2
        assert np.abs(concrete[:, 2]).min() > 14.5
        for z in (-length/2, length/2):
            seam = sorted(map(tuple, v[v[:, 2] == z, :2]))
            assert seam and (not seams or seam == seams[0]), "Discontinuous curb"
            seams.append(seam)
        a, b, c = v[tri].transpose((1, 0, 2))
        normal = np.cross(b-a, c-a)
        assert np.linalg.norm(normal, axis=1).min() > .001
        # Front and inward panels should face the player on both banks.
        lens = tile[tri[:, 0]] == 14
        assert lens.sum() == 8 and (tile[tri[:, 0]] == 9).sum() == 4
        assert (normal[lens, 2] + normal[lens, 0]*np.sign(a[lens, 0]) < 0).all()
    assert banks[0]['verts'] != banks[1]['verts']
    print(f'BRIDGE REPAIRS PASS: two cached layouts, aligned seams and inward lenses. '
          f'Per 46 m module {old} -> {len(tri)} triangles, 10 -> 1 shoulder renderer. Managed geometry only.')


def check_footprints(track, rows, indices):
    # Each wet polygon should shrink in world space and keep the same mapping,
    # including across the section joint. Test pixels of the actual ripple.
    wet = rows[indices]
    assert not np.any(np.ptp((wet[:, :, 4] < 0).astype(int), axis=1))
    wet = wet[wet[:, 0, 4] >= 0]

    def area(points):
        a, b, c = points.transpose(1, 0, 2)
        return np.abs((b-a)[:, 0]*(c-a)[:, 1] - (b-a)[:, 1]*(c-a)[:, 0])*.5

    world = area(wet[:, :, [0, 2]])
    uv = area(wet[:, :, 3:5])
    rail = 4*float(setting(track, "RailReflectionWidth"))*float(setting(track, "RailReflectionLength"))
    lamp = 4*float(setting(track, "LampReflectionWidth"))*float(setting(track, "LampReflectionLength"))
    close = 4*.46*.89
    baseline = 12*(rail+close)+2*lamp
    assert (uv > 0).all() and world.sum()/baseline < .82
    assert np.all(np.isclose((world/uv)[:, None], [rail, lamp, close], rtol=.001).any(axis=1))
    ripple = np.asarray(Image.open(ROOT/'Assets/Resources/ProductionArt/RoadReflection.png'))[::-1]/255.
    lamp_faces = np.isclose(world/uv, lamp, rtol=.001)
    assert lamp_faces.sum() == 8 and np.all(wet[:, :, 7] == lamp_faces[:, None])
    weight = ripple[:, :, 3]*(.28+.72*ripple[:, :, 0])
    y, x = np.indices(weight.shape)
    u, v = (x+.5)/weight.shape[1], (y+.5)/weight.shape[0]
    count = np.zeros_like(x)
    # Half-open V intervals avoid double counting at the section joint.
    for quad in wet.reshape(-1, 2, 3, 11):
        near, far, right = quad[0, :, 3:5]
        assert near[1] < far[1] and right[1] == near[1] and np.isclose(near[0]+right[0], 1)
        top = [1-far[0], far[1]]
        assert np.allclose(quad[1, :, 3:5], [near, top, far])
        left = near[0]+(v-near[1])/(far[1]-near[1]) * (top[0]-near[0])
        count += (v >= near[1]) & (v < far[1]) & (u >= left) & (u <= 1-left)
    assert count.max() == 26 and np.all((count == 0) | (count == 26))
    loss = weight[count == 0].sum()/weight.sum()
    assert loss < .0001 and weight[count == 0].max() < 2/255
    print(f'RIPPLE PASS: {baseline:.2f} -> {world.sum():.2f} m² summed planar coverage, '
          f'{loss:.4%} lost source mask weight, 26 unscaled patterns. No GPU timing.')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--unity-data", type=Path, required=True)
    parser.add_argument("--export", type=Path, help="Optional raw C# mesh for offline inspection")
    args = parser.parse_args()
    track = (SCRIPTS/"ZSRTrackArt.cs").read_text()
    world = (SCRIPTS/"ZSRWorld.cs").read_text()
    result = build(args.unity_data.resolve(), track, world)
    length, width, rail = [float(setting(world, key)) for key in ("Length", "DeckWidth", "RailX")]
    repeat = float(setting(track, "SurfaceRepeatLength"))
    check_banks(result["banks"], track, world, length, rail)
    rows = np.array(result['rows'])
    positions = rows[:, :3]
    indices = np.reshape(result['indices'], (-1, 3))
    check_footprints(track, rows, indices)
    triangles = positions[indices]
    a, b, c = triangles.transpose((1, 0, 2))
    assert np.isfinite(rows).all() and np.all(np.linalg.norm(np.cross(b-a, c-a), axis=1) > .0001)
    assert len(triangles) <= 300 and np.abs(positions[:, 2]).max() <= length * .5
    wet = rows[rows[:, 4] >= 0]
    assert np.allclose(wet[:, 5], .5 + wet[:, 0]/width, atol=1e-6)
    assert np.allclose(wet[:, 6], (wet[:, 2] + length*.5)/repeat, atol=1e-6)
    assert np.all((np.abs(wet[:, 0]) > 1) & (np.abs(wet[:, 0]) < width*.5))
    def edge(z):
        return sorted(map(tuple, wet[wet[:, 2] == z][:, [0, 3, 4, 7, 10]].round(5)))
    assert edge(-length*.5) and edge(-length*.5) == edge(length*.5)
    # Compare identical world-space spill points on either side of a wrap.
    # The same light fades when viewed across the road instead of straight on.
    for x in (-3.87, 0., 3.87):
        for z in (1., 15., 58.):
            def attenuation(points):
                side = (points[:, 0] - x)**2
                t = np.clip((side/(side + (points[:, 1] - 2.79)**2 + (z + 6.48)**2) - .012)/.268, 0, 1)
                return np.sort(1 - .46*t*t*(3 - 2*t))
            a = attenuation(wet[wet[:, 2] == -length*.5])
            b = attenuation(wet[wet[:, 2] == length*.5])
            assert np.allclose(a, b) and a.min() >= .54 and a.max() <= 1
    print("OPTICS PASS: 2 service and 24 rail spill sources, equal attenuation at 9 wrap/camera settings.")
    lights = rows[(rows[:, 4] < 0) & (rows[:, 1] > .1)]
    assert np.abs(lights[:, 0]).min() > width/2
    lenses = lights[lights[:, 4] < -1.5].reshape(-1, 4, 11)
    assert len(lenses) == 24 and np.all(lenses[:, :, 8] > .85)
    assert np.allclose(lenses[:, :, 3:5], [[0, -3], [1, -3], [1, -2], [0, -2]])
    cores = lenses[np.ptp(lenses[:, :, 2], axis=1) > .5].mean(axis=1)
    assert len(cores) == 12
    for side in (-1, 1):
        centers = cores[cores[:, 0]*side > 0, 2]
        assert np.allclose(centers, length*((np.arange(0, 11, 2)+.5)/11-.5)-.69)
    studs = rows[(rows[:, 4] < 0) & (rows[:, 1] < .1)].reshape(-1, 8, 11)
    assert len(studs) == 24 and np.max(studs[:, :, 1]) < .006
    texture = np.array(Image.open(ROOT/'Assets/Resources/ProductionArt/Highway.png'))
    for x, _, z in studs.mean(axis=1)[:, :3]:
        row = int((1 - ((z + length*.5) / repeat) % 1) * len(texture))
        col = int((x/width + .5) * texture.shape[1])
        assert texture[row-5:row+5, col-3:col+3].mean() < 110, 'Stud on a painted dash'
    print(f'BRIDGE LIGHTS PASS: {len(triangles)} triangles, one batch, {len(cores)} sill lights, '
          f'{len(studs)} studs between dashes, continuous wet spill UVs. Managed geometry only.')
    if args.export:
        args.export.write_text(json.dumps(result))


if __name__ == "__main__":
    main()
