"""Run shipped foot-plant and stride math on lower-body poses exported from the FBXs."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import tempfile
from check_toxic import block

ROOT = Path(__file__).resolve().parents[2]
parser = argparse.ArgumentParser()
parser.add_argument("--unity-data", type=Path, required=True)
parser.add_argument("--poses", type=Path, required=True)
parser.add_argument("--irregular", action="store_true",
                    help="Exercise the same FBX poses with uneven render frames and two 140 ms stalls")
parser.add_argument("--assets", type=Path, default=ROOT / "Assets/Resources/ProductionArt",
                    help="Validate pose hashes against this staged or packaged FBX directory")
args = parser.parse_args()
models = json.loads(args.poses.read_text())
if {model["name"] for model in models} != {"Max", "Eva"} or len(models) != 2:
    raise ValueError("Expected both survivor FBX pose samples")
for model in models:
    fbx = args.assets / (model["name"] + ".fbx")
    if hashlib.sha256(fbx.read_bytes()).hexdigest() != model["sha256"]:
        raise ValueError(f"{fbx.name} changed; rerun Tools/Art/export_step_samples.py")
editor = args.unity_data.resolve()
rt = editor / "NetCoreRuntime"
shared = max((rt / "shared/Microsoft.NETCore.App").iterdir(), key=lambda p: tuple(map(int, p.name.split("."))))
shim_src = (ROOT / "Tools/QA/UpperRigProbe.cs").read_text()
with tempfile.TemporaryDirectory() as temp:
    tmp = Path(temp)
    exe = tmp / "Steps.dll"
    exe.with_suffix(".runtimeconfig.json").write_text(json.dumps({"runtimeOptions":{"framework":{
        "name":"Microsoft.NETCore.App","version":shared.name}}}))
    core = Path(shutil.copy(editor / "Managed/UnityEngine/UnityEngine.CoreModule.dll", tmp))
    shutil.copy(editor / "Managed/UnityEngine/UnityEngine.SharedInternalsModule.dll", tmp)
    shim = tmp / "Rig.cs"
    shim.write_text(shim_src[:shim_src.index("namespace UnityEngine")] + "namespace UnityEngine {\n" +
                    block(shim_src,"public struct Quaternion") + "\n" + block(shim_src,"public sealed class Transform") + "\n}")
    scripts = ROOT / "Assets/Scripts"
    steering = tmp / "ForwardSteering.cs"
    clock = tmp / "FrameClock.cs"
    clock.write_text("using System; namespace ZombieSurvivalRun {" +
                     block((scripts/"ZSRRunFrame.cs").read_text(), "internal struct ZSRFrameClock") + "}")
    steering.write_text("using UnityEngine; using ZombieSurvivalRun; partial class BodySteering {" +
                        block((scripts/"ZSRProductionArt.cs").read_text(),"public void SetLateralLean(") +
                        "sealed partial class HeadObserver {" +
                        block((scripts/"ZSRBundledCharacter.cs").read_text(),"void ApplySteering(") + "}}")
    subprocess.run([rt/"dotnet",editor/"DotNetSdkRoslyn/csc.dll","-nologo","-noconfig","-nostdlib",
                    "-optimize+","-langversion:10",f"-out:{exe}",f"-r:engine={core}",*[f"-r:{p}" for p in shared.glob("*.dll")],
                    shim, steering, clock, ROOT/"Tools/QA/StepContactProbe.cs", ROOT/"Tools/QA/FootSpacingProbe.cs", scripts/"ZSRFootPlant.cs",scripts/"ZSRRunPace.cs",
                    scripts/"ZSRUpperBodyAim.cs"],check=True)
    subprocess.run([rt/"dotnet",exe,args.poses.resolve(), *(["--irregular"] if args.irregular else [])],check=True)
