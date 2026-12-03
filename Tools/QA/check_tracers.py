"""Exercise the actual optical tracer methods with CPU renderer observers."""
import argparse
import json
from pathlib import Path
import shutil
import subprocess
import tempfile

from check_toxic import block

ROOT=Path(__file__).resolve().parents[2]


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--unity-data",required=True,type=Path)
    args=parser.parse_args()
    data=args.unity_data.resolve()
    source=(ROOT/"Assets/Scripts/ZSRCombatEffects.cs").read_text()
    constants=[line.strip() for line in source.splitlines() if line.strip().startswith(("const int TraceCount", "const float TraceSeconds", "const float TraceLength"))]
    code="using UnityEngine; namespace ZombieSurvivalRun { partial class ProbeEffects {\n"+"\n".join(constants)+"\n"+"\n".join(
        block(source,signature) for signature in ("struct TraceSlot", "public void Streak(", "static void UpdateTrace("))+"}}"
    runtime=data/"NetCoreRuntime"
    shared=max((runtime/"shared/Microsoft.NETCore.App").iterdir(),key=lambda p:tuple(map(int,p.name.split("."))))
    with tempfile.TemporaryDirectory() as folder:
        folder=Path(folder)
        engine=Path(shutil.copy(data/"Managed/UnityEngine/UnityEngine.CoreModule.dll",folder))
        shutil.copy(data/"Managed/UnityEngine/UnityEngine.SharedInternalsModule.dll",folder)
        extracted=folder/"Extracted.cs";extracted.write_text(code)
        executable=folder/"TracerProbe.dll"
        executable.with_suffix(".runtimeconfig.json").write_text(json.dumps({"runtimeOptions":{"framework":{"name":"Microsoft.NETCore.App","version":shared.name}}}))
        subprocess.run([runtime/"dotnet",data/"DotNetSdkRoslyn/csc.dll","-nologo","-noconfig","-nostdlib","-langversion:10",
                        f"-out:{executable}",f"-r:engine={engine}",*[f"-r:{p}" for p in shared.glob("*.dll")],
                        extracted,ROOT/"Tools/QA/TracerProbe.cs"],check=True)
        subprocess.run([runtime/"dotnet",executable],check=True)


if __name__=="__main__":
    main()
