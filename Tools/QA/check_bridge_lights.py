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
    public List<Color> colors;
    public List<int> indices;
    public void SetVertices(List<Vector3> v) => points = v;
    public void SetUVs(int channel, List<Vector4> v) { if (channel != 0) throw new System.Exception(); uv = v; }
    public void SetColors(List<Color> v) => colors = v;
    public void SetTriangles(List<int> v, int sub) { if (sub != 0) throw new System.Exception(); indices = v; }
    static void Main() {
        Mesh m = BuildBridgeLights(LENGTH, RAIL, WIDTH);
        var rows = new List<float[]>();
        for (int i = 0; i < m.points.Count; i++) {
            var p = m.points[i]; var u = m.uv[i]; var c = m.colors[i];
            rows.Add(new float[] {p.x,p.y,p.z,u.x,u.y,u.z,u.w,c.r,c.g,c.b,c.a});
        }
        System.Console.WriteLine(JsonSerializer.Serialize(new {rows, indices=m.indices}));
    }
"""
    for key, name in (("LENGTH", "Length"), ("RAIL", "RailX"), ("WIDTH", "DeckWidth")):
        source = source.replace(key, setting(world, name) + "f")
    source += "\n".join(re.findall(r"const float \w+ = [\d.]+f;", track[:track.index("static Mesh movingDeck")]))
    source += "\n" + method(track, "static Mesh BuildBridgeLights(") + "\n}"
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
    rows = np.array(result['rows'])
    positions = rows[:, :3]
    triangles = positions[np.reshape(result['indices'], (-1, 3))]
    a, b, c = triangles.transpose((1, 0, 2))
    assert np.isfinite(rows).all() and np.all(np.linalg.norm(np.cross(b-a, c-a), axis=1) > .0001)
    assert len(triangles) <= 320 and np.abs(positions[:, 2]).max() <= length * .5
    wet = rows[rows[:, 4] >= 0]
    assert np.allclose(wet[:, 5], .5 + wet[:, 0]/width, atol=1e-6)
    assert np.allclose(wet[:, 6], (wet[:, 2] + length*.5)/repeat, atol=1e-6)
    assert np.all((np.abs(wet[:, 0]) > 1) & (np.abs(wet[:, 0]) < width*.5))
    def edge(z):
        return sorted(map(tuple, wet[wet[:, 2] == z][:, [0, 3, 4, 10]].round(5)))
    assert edge(-length*.5) and edge(-length*.5) == edge(length*.5)
    lights = rows[(rows[:, 4] < 0) & (rows[:, 1] > .1)]
    assert np.abs(lights[:, 0]).min() > width/2
    cores = lights[lights[:, 8] > .85].reshape(-1, 4, 11).mean(axis=1)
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
