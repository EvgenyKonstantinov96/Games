"""Check tracer, shield, medkit and blast methods with shipped FBX hand poses and scene stand-ins."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import tempfile

from check_toxic import block

ROOT = Path(__file__).resolve().parents[2]


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--unity-data", type=Path, required=True)
    parser.add_argument("--fbx-samples", type=Path, required=True, help="Run export_grip_samples.py on the shipped FBXs first")
    parser.add_argument("--source", type=Path, default=ROOT / "Assets/Scripts/ZSRCombatEffects.cs",
                        help="Optional pre-fix source for regression measurement")
    args = parser.parse_args()
    data = args.unity_data.resolve()
    dataset = json.loads(args.fbx_samples.read_text())
    assert {m["name"] for m in dataset["models"]} == {"Max", "Eva"}
    for model in dataset["models"]:
        fbx = ROOT / "Assets/Resources/ProductionArt" / (model["name"] + ".fbx")
        assert model["sha256"] == hashlib.sha256(fbx.read_bytes()).hexdigest(), "Re-export the current FBX poses"

    vertices = [tuple(map(float, line.split()[1:])) for line in
                (ROOT / "Assets/Resources/Meshes/combat_medkit.obj").read_text().splitlines() if line.startswith("v ")]
    top = max(y for x, y, z in vertices)
    # Isolate the handle crossbar from its narrower supports using the OBJ geometry.
    handle_outline = {(x, z) for x, y, z in vertices if y == top}
    handle_side = [y for x, y, z in vertices if (x, z) in handle_outline and y >= top - .025]
    assert len(set(handle_side)) == 2
    handle_height = (max(handle_side) + min(handle_side)) / 2

    source = args.source.read_text()
    fixed = "void PoseMedkit(" in source
    members = ["public void Heal(", "public void Streak(", "static void UpdateTrace(", "public void Explode(",
               "public void UpdateShield(", "public void ShieldImpact(", "public void BonusPickup(",
               "public void Tick(", "public void SetPaused(", "public void Clear(", "static Vector3[] BuildCircle()"]
    if fixed:
        members += ["void BindMedkit()", "void PoseMedkit()", "void ReleaseMedkit()", "void LateUpdate()"]
        assert "[DefaultExecutionOrder(40)]" in source
    quaternion = block((ROOT / "Tools/QA/UpperRigProbe.cs").read_text(), "public struct Quaternion")
    quaternion = quaternion[:-1] + "public static Quaternion Euler(float x,float y,float z) => " + (
        "AngleAxis(y,Vector3.up)*AngleAxis(x,Vector3.right)*AngleAxis(z,Vector3.forward); }")
    fields = source[source.index("const int TraceCount"):source.index("void Awake()")]
    if "DangerZone routeZone;" in source:
        # Include the real cleanup path just as Clear calls it, even though
        # rendering the route itself belongs to the field contact probe.
        fields += "DangerZone routeZone;\n" + next(
            line for line in source.splitlines() if "internal void HideRoute()" in line) + "\n"
    code = ("using UnityEngine; using System.Collections.Generic; using System; using N=System.Numerics; " +
            "namespace UnityEngine {" + quaternion + "} namespace ZombieSurvivalRun { partial class ProbeEffects {" +
            fields + "\n".join(block(source, member) for member in members) + "}}")
    runtime = data / "NetCoreRuntime"
    shared = max((runtime / "shared/Microsoft.NETCore.App").iterdir(), key=lambda p: tuple(map(int,p.name.split("."))))
    with tempfile.TemporaryDirectory() as folder:
        folder = Path(folder)
        core = Path(shutil.copy(data / "Managed/UnityEngine/UnityEngine.CoreModule.dll", folder))
        shutil.copy(data / "Managed/UnityEngine/UnityEngine.SharedInternalsModule.dll", folder)
        extracted = folder / "Extracted.cs"
        extracted.write_text(code)
        exe = folder / "Fx.dll"
        exe.with_suffix(".runtimeconfig.json").write_text(json.dumps(
            {"runtimeOptions": {"framework": {"name": "Microsoft.NETCore.App", "version": shared.name}}}))
        subprocess.run([runtime / "dotnet", data / "DotNetSdkRoslyn/csc.dll", "-nologo", "-noconfig",
                        "-nostdlib", "-langversion:10", "-nowarn:0649,0169,0414", f"-out:{exe}", f"-r:engine={core}",
                        *(["-define:FINAL_POSE"] if fixed else []),
                        *[f"-r:{p}" for p in shared.glob("*.dll")], ROOT / "Tools/QA/CarriedFxProbe.cs", extracted], check=True)
        subprocess.run([runtime / "dotnet", exe, args.fbx_samples.resolve(), str(handle_height)], check=True)


if __name__ == "__main__":
    main()
