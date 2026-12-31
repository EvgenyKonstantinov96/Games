"""Replay the actual contact/light batch on managed Unity vectors. No graphics device."""
import argparse
import json
from pathlib import Path
import re
import shutil
import subprocess
import tempfile

from check_combat_space import ROOT, SCRIPTS, method


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--unity-data", type=Path, required=True)
    data = parser.parse_args().unity_data.resolve()
    runtime = data / "NetCoreRuntime"
    shared = max((runtime/"shared/Microsoft.NETCore.App").iterdir(),
                 key=lambda p: tuple(map(int, p.name.split("."))))
    dotnet = runtime / ("dotnet" if (runtime/"dotnet").exists() else "dotnet.exe")
    road = (SCRIPTS/"ZSRRoadLight.cs").read_text()
    world = (SCRIPTS/"ZSRWorld.cs").read_text()
    track = (SCRIPTS/"ZSRTrackArt.cs").read_text()
    game = (SCRIPTS/"ZSRGame.cs").read_text()
    assert "game.FrameStep <= 0f" in method(road, "void LateUpdate()")
    assert "roadLight?.ResetRun();" in method(game, "void ClearRun()")
    assert "Steps.Advance(dt, dt * PavementSpeed)" in game and "chunk.Tick(dt * PavementSpeed)" in game
    # Substitute only the native mesh upload, never the vertex calculations.
    source = "\n".join([
        "using UnityEngine; using System.Collections.Generic; namespace ZombieSurvivalRun {",
        "sealed partial class ZSRRoadChunk {",
        *re.findall(r"internal const float (?:Length|RailX) = [\d.]+f;", world), "}",
        "static partial class ZSRTrackArt {", method(track, "internal static float SillOffset("), "}",
        method((SCRIPTS/"ZSRBreach.cs").read_text(), "internal sealed class ZSRFracture"),
        method((SCRIPTS/"ZSRBreach.cs").read_text(), "internal sealed class ZSRBreach"),
        method(road, "internal sealed class ZSRRoadBatch"), "}"])
    with tempfile.TemporaryDirectory() as temp:
        out = Path(temp)
        cs = out/"Batch.cs"
        cs.write_text(source)
        dll = out/"Probe.dll"
        dll.with_suffix(".runtimeconfig.json").write_text(json.dumps({
            "runtimeOptions": {"framework": {"name": "Microsoft.NETCore.App", "version": shared.name}}}))
        libs = [shutil.copy(data / "Managed/UnityEngine" / name, out) for name in
                ("UnityEngine.CoreModule.dll", "UnityEngine.SharedInternalsModule.dll")]
        subprocess.run([dotnet, data/"DotNetSdkRoslyn/csc.dll", "-nologo", "-noconfig", "-nostdlib",
                        f"-out:{dll}", *[f"-r:{d}" for d in shared.glob("*.dll")],
                        *[f"-r:{d}" for d in libs], cs, SCRIPTS/"ZSRPickupContact.cs", SCRIPTS/"ZSRPursuit.cs",
                        ROOT/"Tools/QA/RoadLightProbe.cs"], check=True)
        subprocess.run([dotnet, dll], check=True)


if __name__ == "__main__":
    main()
