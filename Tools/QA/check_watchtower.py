"""Check the shipped lookout mesh in road space. No Unity rendering or lighting claim."""
import argparse
import json
from pathlib import Path
import re
import shutil
import subprocess
import tempfile

import numpy as np

from check_combat_space import SCRIPTS, method


def build(data, city):
    runtime = data / "NetCoreRuntime"
    shared = max((runtime / "shared/Microsoft.NETCore.App").iterdir(),
                 key=lambda p: tuple(map(int, p.name.split("."))))
    dotnet = runtime / ("dotnet" if (runtime / "dotnet").exists() else "dotnet.exe")
    # Use the real Unity Vector classes and substitute only the Mesh storage API.
    source = """
using System.Collections.Generic;
using UnityEngine;
class Mesh
{
    public string name;
    List<Vector3> points;
    List<Vector2> uv;
    List<int> indices;
    void SetVertices(List<Vector3> p) => points = p;
    void SetUVs(int channel, List<Vector2> p) => uv = p;
    void SetTriangles(List<int> i, int sub) => indices = i;
    void RecalculateNormals() {}
    void RecalculateTangents() {}
    void UploadMeshData(bool release) {}
    static void Main()
    {
        var m = BuildWatchtower();
        var rows = new List<float[]>();
        for (int i=0; i<m.points.Count; i++) {
            var v = m.points[i];
            var t = m.uv[i];
            rows.Add(new[] { v.x, v.y, v.z, t.x, t.y });
        }
        var origins = new List<float[]>();
        foreach (int segment in new[] {1,3}) {
            var p = TowerOrigin(segment);
            origins.Add(new[] {p.x,p.y,p.z});
        }
        System.Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new {rows, m.indices, origins}));
    }
""" + method(city, "static Vector3 TowerOrigin(") + method(city, "static Mesh BuildWatchtower(") + "}"
    with tempfile.TemporaryDirectory() as tmp:
        folder = Path(tmp)
        src = folder / "Tower.cs"
        src.write_text(source)
        exe = src.with_suffix(".dll")
        src.with_suffix(".runtimeconfig.json").write_text(json.dumps({
            "runtimeOptions": {"framework": {"name": "Microsoft.NETCore.App", "version": shared.name}}}))
        dlls = [data / "Managed/UnityEngine" / name for name in
                ("UnityEngine.CoreModule.dll", "UnityEngine.SharedInternalsModule.dll")]
        for dll in dlls:
            shutil.copy(dll, folder)
        subprocess.run([dotnet, data / "DotNetSdkRoslyn/csc.dll", "-nologo", "-noconfig", "-nostdlib",
                        f"-out:{exe}", *[f"-r:{dll}" for dll in shared.glob("*.dll")],
                        *[f"-r:{dll}" for dll in dlls], src], check=True)
        return json.loads(subprocess.check_output([dotnet, exe]))


def project(game, v, width, height):
    def setting(name):
        return float(re.search(rf"const float RunCamera{name} = ([-.0-9]+)f;", game)[1])
    eye = np.array([0, setting("Height"), setting("Depth")])
    fwd = np.array([0, setting("LookHeight"), setting("LookDepth")]) - eye
    fwd /= np.linalg.norm(fwd)
    delta = v - eye
    focal = height / (2*np.tan(np.radians(setting("Fov")/2)) *
                      max(1., setting("ReferenceAspect")*height/width))
    pixels = np.stack((delta[:, 0], delta @ np.cross(fwd, [1, 0, 0])), axis=1)
    return pixels*focal/(delta @ fwd)[:, None] + [width/2, height/2]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--unity-data", type=Path, required=True)
    parser.add_argument("--export", type=Path, help="Optional exported C# vertices, UVs and faces")
    args = parser.parse_args()
    city = (SCRIPTS / "ZSRCityArchitecture.cs").read_text()
    game = (SCRIPTS / "ZSRGame.cs").read_text()
    world = (SCRIPTS / "ZSRWorld.cs").read_text()
    assert "PlaceWatchtower(transform, chapter, index)" in world
    placement = method(city, "public static void PlaceWatchtower(")
    assert "segment != 1 && segment != 3" in placement
    assert "Collider" not in placement and placement.count("AddComponent<MeshRenderer>") == 1
    result = build(args.unity_data.resolve(), city)
    data = np.array(result["rows"])
    assert np.isfinite(data).all()
    v, uv = data[:, :3], data[:, 3:]
    indices = np.array(result["indices"]).reshape(-1, 3)
    assert len(indices) <= 720 and indices.min() == 0 and indices.max() == len(v)-1
    a, b, c = v[indices].transpose(1, 0, 2)
    normals = np.cross(b-a, c-a)
    assert np.all(np.linalg.norm(normals, axis=1) > .001)
    centers = v.reshape(-1, 24, 3).mean(axis=1).repeat(12, axis=0)
    assert ((a-centers)*normals).sum(axis=1).min() > 0, "Inward face"
    assert (np.abs((uv*4) % 1 - .5) < .375).all(), "Atlas gutter"
    tile = (uv[:, 0]*4).astype(int) + 4*(3-(uv[:, 1]*4).astype(int))
    assert (np.ptp(tile[indices], axis=1) == 0).all()
    lenses = v[tile == 14].reshape(-1, 4, 3)
    assert len(lenses) == 3
    print(f"LOOKOUT PASS: {len(indices)} triangles, one shared mesh and atlas, two road placements.")
    for bank, origin in enumerate(np.array(result["origins"])):
        tower = v + origin
        # Extreme facade offsets (including district jitter) in both neighboring rows.
        side = np.sign(origin[0])
        assert np.abs(tower[:, 0]).min() > 5.3, "Bridge rail intrusion"
        assert tower[:, 2].min() > -12.5 + 2.45*side + 1.5 + 7.4/2
        assert tower[:, 2].max() < 12.6 + 2.45*side - 1.5 - 9/2
        assert tower[:, 2].max() < 7 - 2.1 and tower[:, 2].min() > -10 + 2.1
        for w, h in [(390, 844), (1080, 2400)]:
            # Measure at 36 m from the runner. Check that the mast projects
            # away from the center and that the front lens spans enough pixels.
            delta = np.array([origin[0], 0, 36])
            px = project(game, v+delta, w, h)
            assert (px > 0).all() and (px < (w, h)).all()
            assert (np.abs(px[:, 0]-w/2) > w*.24).all()
            lens = project(game, lenses[0]+delta, w, h)
            span = np.ptp(px, axis=0)
            assert span[1] > h*.18 and np.ptp(lens[:, 0]) > w*.045
            print(f"Bank {bank+1}, {w}x{h}, run center at 36 m: "
                  f"tower {span[0]:.1f} x {span[1]:.1f} px, front lens {np.ptp(lens[:, 0]):.1f} px.")
    if args.export:
        args.export.write_text(json.dumps(result))


if __name__ == "__main__":
    main()
