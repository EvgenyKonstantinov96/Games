"""Replay gate and token lifecycles with the shipped methods and scene observers."""
import argparse
import json
import re
import shutil
import subprocess
import tempfile
from pathlib import Path

from check_toxic import ROOT, SCRIPTS, block


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--unity-data", required=True, type=Path)
    editor = parser.parse_args().unity_data.resolve()
    runtime = editor / "NetCoreRuntime"
    shared = max((runtime / "shared/Microsoft.NETCore.App").iterdir(),
                 key=lambda path: tuple(map(int, path.name.split("."))))
    dotnet = runtime / ("dotnet" if (runtime / "dotnet").exists() else "dotnet.exe")
    world = (SCRIPTS / "ZSRWorld.cs").read_text()
    gate = (SCRIPTS / "ZSRVeilGateView.cs").read_text()
    game = (SCRIPTS / "ZSRGame.cs").read_text()
    pickups = "\n".join(
        block(world, f"public sealed class {name} :").replace("void LateUpdate()", "internal void LateUpdate()")
        for name in ("ZSRPickup", "ZSRBonusGate"))
    view = "\n".join(block(gate, signature) for signature in
                     ("internal void RefreshLanguage(", "internal void Resolve(", "internal void ResetPassage(", "internal void Tick(",
                      "internal static (Vector3[] vertices, Vector2[] texcoords, int[] triangles) PanelData("))
    camera = "\n".join(re.findall(r"const float RunCamera(?:Depth|Fov|ReferenceAspect)\s*=\s*[^;]+;", game))
    with tempfile.TemporaryDirectory() as output:
        output = Path(output)
        assembly = output / "PickupVisibility.dll"
        generated = output / "ActualPickupMethods.cs"
        generated.write_text("using UnityEngine; namespace ZombieSurvivalRun {\n"
                             + pickups + "\npartial class ZSRVeilGateView {\n" + view
                             + "\n} partial class PickupVisibilityProbe {\n" + camera + "\n} }")
        assembly.with_suffix(".runtimeconfig.json").write_text(json.dumps({
            "runtimeOptions": {"framework": {"name": "Microsoft.NETCore.App", "version": shared.name}}}))
        core = Path(shutil.copy(editor / "Managed/UnityEngine/UnityEngine.CoreModule.dll", output))
        shutil.copy(editor / "Managed/UnityEngine/UnityEngine.SharedInternalsModule.dll", output)
        subprocess.run([dotnet, editor / "DotNetSdkRoslyn/csc.dll", "-nologo", "-noconfig", "-nostdlib", "-langversion:10",
                        f"-out:{assembly}", f"-r:engine={core}", *[f"-r:{dll}" for dll in sorted(shared.glob("*.dll"))],
                        generated, SCRIPTS / "ZSRPickupContact.cs", ROOT / "Tools/QA/PickupVisibilityProbe.cs"], check=True)
        subprocess.run([dotnet, assembly], check=True)


if __name__ == "__main__":
    main()
