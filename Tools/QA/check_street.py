"""Replay street creation, scrolling, and retry with transform observers."""
import argparse
import json
from pathlib import Path
import shutil
import subprocess
import tempfile

from check_combat_space import ROOT, SCRIPTS, method


parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--unity-data", required=True, type=Path)
editor = parser.parse_args().unity_data
runtime = editor / "NetCoreRuntime"
dotnet = runtime / ("dotnet" if (runtime / "dotnet").exists() else "dotnet.exe")
shared = max((runtime / "shared/Microsoft.NETCore.App").iterdir(),
             key=lambda p: tuple(map(int, p.name.split("."))))
game = (SCRIPTS / "ZSRGame.cs").read_text()
actors = (SCRIPTS / "ZSRActors.cs").read_text()
world = (SCRIPTS / "ZSRWorld.cs").read_text()
city = (SCRIPTS / "ZSRParallaxCity.cs").read_text()
assert "TextureOffset" not in city, "Forward movement scrolls the sky"

with tempfile.TemporaryDirectory() as output:
    folder = Path(output)
    exe = folder / "Street.dll"
    actual = folder / "Street.cs"
    actual.write_text("\n".join([
        "using System.Collections.Generic; using UnityEngine; namespace ZombieSurvivalRun {",
        method(actors, "public enum ZombieType"), method(actors, "public enum WeaponType"),
        method(world, "public sealed class ZSRRoadChunk"),
        "partial class ZSRGame {",
        game[game.index("ZSRParallaxCity parallaxCity;"):game.index("public void StartLevel(")],
        "}}",
    ]))
    exe.with_suffix(".runtimeconfig.json").write_text(json.dumps({
        "runtimeOptions": {"framework": {"name": "Microsoft.NETCore.App", "version": shared.name}}}))
    unity = [Path(shutil.copy(editor / "Managed/UnityEngine" / name, folder)) for name in
             ("UnityEngine.CoreModule.dll", "UnityEngine.SharedInternalsModule.dll")]
    sources = [SCRIPTS / (name + ".cs") for name in
               ("ZSRParallaxCity", "ZSRLevelPlan", "ZSRCampaignStyle", "ZSRStory", "ZSRWeaponProfile")]
    subprocess.run([dotnet, editor / "DotNetSdkRoslyn/csc.dll", "-nologo", "-noconfig", "-nostdlib",
                    f"-out:{exe}", *[f"-r:{dll}" for dll in sorted(shared.glob("*.dll"))],
                    *[f"-r:{dll}" for dll in unity], actual, *sources, ROOT / "Tools/QA/StreetProbe.cs"], check=True)
    subprocess.run([dotnet, exe], check=True)
