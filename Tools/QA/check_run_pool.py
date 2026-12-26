"""Exercise the actual keyed pool with explicit component lifecycle observers."""

import argparse
import json
from pathlib import Path
import subprocess
import tempfile

from check_toxic import block


ROOT = Path(__file__).resolve().parents[2]
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--unity-data", required=True, type=Path)
data = parser.parse_args().unity_data
runtime = data / "NetCoreRuntime"
shared = max((runtime / "shared/Microsoft.NETCore.App").iterdir(),
             key=lambda path: tuple(map(int, path.name.split('.'))))
source = (ROOT / "Assets/Scripts/ZSRWorld.cs").read_text()

with tempfile.TemporaryDirectory() as directory:
    temporary = Path(directory)
    actual = temporary / "Actual.cs"
    actual.write_text("using UnityEngine; using System.Collections.Generic; namespace ZombieSurvivalRun {" +
                      block(source, "sealed class ZSRRunPool<T>") + "}")
    executable = temporary / "Pool.dll"
    executable.with_suffix(".runtimeconfig.json").write_text(json.dumps({"runtimeOptions": {
        "framework": {"name": "Microsoft.NETCore.App", "version": shared.name}}}))
    subprocess.run([runtime / "dotnet", data / "DotNetSdkRoslyn/csc.dll", "-nologo", "-noconfig", "-nostdlib",
                    f"-out:{executable}", *[f"-r:{dll}" for dll in shared.glob("*.dll")],
                    actual, ROOT / "Tools/QA/RunPoolProbe.cs"], check=True)
    subprocess.run([runtime / "dotnet", executable], check=True)
