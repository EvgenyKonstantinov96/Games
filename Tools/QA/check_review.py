"""Execute the briefing flow and sparse animation pose regression outside Unity."""
import argparse
from pathlib import Path
import subprocess
import tempfile
from check_toxic import block

ROOT = Path(__file__).resolve().parents[2]


def extract():
    source = (ROOT / "Assets/Scripts/ZSRBundledCharacter.cs").read_text()
    pose = [
        block(source, "enum Motion"),
        *[line for line in source.splitlines() if "static readonly int[]" in line],
        block(source, "void RestoreSampledPose()"),
        block(source, "void RestoreSupportPose()"),
        *[line for line in source.splitlines() if "static bool IsShooting(" in line or "static bool IsGait(" in line],
        block(source, "void Change("),
        block(source, "void Sample("),
        block(source, "static bool IsStrideBone("),
        block(source, "void ApplySteering()").replace("void ApplySteering()", "void Steer()"),
    ]
    game = (ROOT / "Assets/Scripts/ZSRGame.cs").read_text()
    run_guard = block(game, "void Update()")
    assert run_guard.index("if (State != ZSRState.Playing) return;") < run_guard.index("Elapsed += dt;")
    return ("using UnityEngine; namespace PoseCheck { partial class Actor { " + "\n".join(pose) +
            "} } namespace ZombieSurvivalRun { " +
            block((ROOT/"Assets/Scripts/ZSRWorld.cs").read_text(), "public enum BonusKind") +
            block(game, "public enum ZSRState") + " partial class ZSRGame { " +
            "\n".join(block(game, member) for member in
                      ("public void StartLevel(", "public void AdvanceDialogue()", "internal void SkipReplayDialogue()", "public void GoMenu()",
                       "public void GoArsenal()")) + "} }")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--unity-data", type=Path, required=True)
    editor = parser.parse_args().unity_data.resolve()
    runtime = editor / "NetCoreRuntime"
    shared = max((runtime / "shared/Microsoft.NETCore.App").iterdir())
    with tempfile.TemporaryDirectory() as temp:
        folder = Path(temp)
        exe = folder / "ReviewProbe.dll"
        code = folder / "Extracted.cs"
        code.write_text(extract())
        exe.with_suffix(".runtimeconfig.json").write_text(
            '{"runtimeOptions":{"framework":{"name":"Microsoft.NETCore.App","version":"' + shared.name + '"}}}')
        subprocess.run([runtime / "dotnet", editor / "DotNetSdkRoslyn/csc.dll",
                        "-nologo", "-noconfig", "-nostdlib", "-langversion:10", f"-out:{exe}",
                        *[f"-r:{dll}" for dll in sorted(shared.glob("*.dll"))], code,
                        ROOT / "Tools/QA/ReviewProbe.cs", ROOT / "Assets/Scripts/ZSRExpedition.cs", ROOT / "Assets/Scripts/ZSRStory.cs"], check=True)
        subprocess.run([runtime / "dotnet", exe], check=True)


if __name__ == "__main__":
    main()
