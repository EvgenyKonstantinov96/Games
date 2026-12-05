"""Execute the game's combat and placement math against Unity's managed vector API."""
import argparse
import json
from pathlib import Path
import re
import shutil
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parents[2]
SCRIPTS = ROOT / "Assets/Scripts"


def method(source, signature):
    start = source.index(signature)
    i = source.index("{", start)
    depth = 1
    for j in range(i + 1, len(source)):
        if source[j] == "{":
            depth += 1
        elif source[j] == "}":
            depth -= 1
            if depth == 0:
                return source[start:j + 1]
    raise ValueError(f"Unclosed block at {signature}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--unity-data", required=True, type=Path)
    editor = parser.parse_args().unity_data.resolve()
    runtime = editor / "NetCoreRuntime"
    shared = max((runtime / "shared/Microsoft.NETCore.App").iterdir(),
                 key=lambda path: tuple(map(int, path.name.split("."))))
    dotnet = runtime / ("dotnet" if (runtime / "dotnet").exists() else "dotnet.exe")
    game = (SCRIPTS / "ZSRGame.cs").read_text()
    actors = (SCRIPTS / "ZSRActors.cs").read_text()
    enums = [re.search(r"public enum " + name + r"\s*\{[^}]+\}", actors)[0]
             for name in ("ZombieType", "WeaponType")]
    bodies = [method(game, sig) for sig in ("internal static bool InShotgunSpread(",
                                           "internal static float ExplosionDistance(",
                                           "internal static float SpaceTrafficMeters(",
                                           "internal static float SpaceTrafficLayout(",
                                           "internal static float SpaceTraffic(")]
    expr = [next(line for line in game.splitlines() if f" {name}(" in line and "static" in line)
            for name in ("BeyondFive", "GrenadeRadius")]
    assert "InShotgunSpread(" in method(game, "void Shoot(")
    assert "SpaceTrafficLayout(" in method(game, "float AvailableTrafficDepth(")
    assert "ExplosionDistance(" in method(game, "void Detonate(")
    with tempfile.TemporaryDirectory() as output:
        output = Path(output)
        exe = output / "CombatSpaceProbe.dll"
        generated = output / "CurrentGameMethods.cs"
        generated.write_text("using UnityEngine; using System.Collections.Generic; namespace ZombieSurvivalRun {\n"
                             + "\n".join(enums) + "\ninternal static class Spatial {\n"
                             + "\n".join(expr + bodies) + "\n}}")
        exe.with_suffix(".runtimeconfig.json").write_text(json.dumps({
            "runtimeOptions": {"framework": {"name": "Microsoft.NETCore.App", "version": shared.name}}}))
        unity = [Path(shutil.copy(editor / "Managed/UnityEngine" / name, output)) for name in
                 ("UnityEngine.CoreModule.dll", "UnityEngine.SharedInternalsModule.dll")]
        sources = [SCRIPTS / (name + ".cs") for name in
                   ("ZSRLevelPlan", "ZSRRunPace", "ZSRDepthMap", "ZSRWeaponProfile", "ZSRStory")]
        subprocess.run([dotnet, editor/"DotNetSdkRoslyn/csc.dll", "-nologo", "-noconfig", "-nostdlib",
                        "-langversion:10", f"-out:{exe}",
                        *[f"-r:{dll}" for dll in sorted(shared.glob("*.dll"))], *[f"-r:{dll}" for dll in unity],
                        generated, *sources, ROOT/"Tools/QA/CombatSpaceProbe.cs"], check=True)
        subprocess.run([dotnet, exe], check=True)


if __name__ == "__main__":
    main()
