"""Run actual end-of-frame dispatch, flight, explosion and final acid hit with scene observers."""
import argparse
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile

from check_combat_space import ROOT, SCRIPTS, method


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--unity-data", required=True, type=Path)
    parser.add_argument("--camera-source", type=Path, help="Camera source override for a before/after regression")
    parser.add_argument("--trace", action="store_true", help="Print 30 Hz case, frame, root X (m), visible X (m), projected X (px from center)")
    args = parser.parse_args()
    editor = args.unity_data.resolve()
    game = (SCRIPTS / "ZSRGame.cs").read_text()
    camera = args.camera_source.read_text() if args.camera_source else game
    fx = (SCRIPTS / "ZSRCombatEffects.cs").read_text()
    update = method(game, "void Update()")
    late = method(game, "internal void LateRunFrame()")
    assert game.count("LateRunFrame(") == 1, "Game must dispatch from the later component"
    assert "AddComponent<ZSRRunFrame>().Bind(this)" in method(game, "void Awake()")
    world = (SCRIPTS / "ZSRWorld.cs").read_text()
    pose = (SCRIPTS / "ZSRBundledCharacter.cs").read_text()

    def order(source, cls):
        match = re.search(r"(?:\[DefaultExecutionOrder\((-?\d+)\)\]\s*)?(?:public )?sealed class " + cls + r"\b", source)
        if not match:
            raise ValueError(f"Unknown frame callback class {cls}")
        return int(match[1] or "0")

    priorities = {name: order(source, name) for name, source in (
        ("ZSRPickup", world), ("ZSRBonusGate", world), ("ZSRObstacle", world),
        ("ZSRBundledCharacter", pose), ("ZSRCombatEffects", fx))}
    for cls in ("ZSRPickup", "ZSRBonusGate", "ZSRObstacle"):
        assert "void LateUpdate()" in method(world, f"public sealed class {cls} ")
    # The source contains one dispatch as well as the method declaration.
    for call in ("CompleteFieldFrame", "UpdateGrenades", "TickSpits", "CompleteRunFrame"):
        assert not re.search(r"\b" + call + r"\s*\(", update), f"Early dispatch of {call}"
        assert len(re.findall(r"\b" + call + r"\s*\(", late)) == 1, call
    assert late.index("CompleteFieldFrame(") < late.index("CompleteRunFrame(")
    game_methods = [method(game, sig) for sig in ("void CompleteRunFrame()", "internal void LateRunFrame()",
                    "void UpdateGrenades(", "void Detonate(", "internal static float ExplosionDistance(")]
    game_methods.append(method(camera, "void FrameRunCamera("))
    actor = (SCRIPTS / "ZSRActors.cs").read_text()
    if "cameraTrack.Advance(" in camera:
        assert "PresentRunner(inputStep)" in method(actor, "void Update()")
        presentation = method(actor, "void PresentRunner(")
        game_methods.extend(["ZSRRunnerPresentation cameraTrack;",
                             "float CameraX => cameraTrack.X;", "float CameraVelocity => cameraTrack.Velocity;"])
    else:
        # Historically the visible anchor was the gameplay root.
        assert args.camera_source and "runCameraVelocity" in camera
        presentation = "void PresentRunner(float step) {}"
        game_methods.extend(["float runCameraX, runCameraTargetX, runCameraVelocity;",
                             "float CameraX => runCameraX;", "float CameraVelocity => runCameraVelocity;"])
    if "static Vector3 KeepRunCameraAnchor(" in camera:
        game_methods.append(method(camera, "static Vector3 KeepRunCameraAnchor("))
    game_methods.extend(re.findall(r"const float RunCamera\w+\s*=\s*[^;]+;", camera))
    for name in ("BeyondFive", "GrenadeDamage", "GrenadeRadius"):
        game_methods.append(next(line for line in game.splitlines() if f" {name}(" in line and "static" in line))
    effects = [method(fx, sig) for sig in ("struct SpitSlot", "static void SetSpitMark(", "public void TickSpits(")]
    effects.extend(line for line in fx.splitlines() if "const float Spit" in line)
    effects.append(next(line for line in fx.splitlines() if "readonly SpitSlot[] spits" in line))
    runtime = editor / "NetCoreRuntime"
    shared = max((runtime / "shared/Microsoft.NETCore.App").iterdir(), key=lambda p: tuple(map(int,p.name.split("."))))
    dotnet = runtime / ("dotnet" if (runtime / "dotnet").exists() else "dotnet.exe")
    with tempfile.TemporaryDirectory() as output:
        output = Path(output)
        exe = output / "FrameCompletion.dll"
        generated = output / "ActualCallbacks.cs"
        generated.write_text("using UnityEngine; namespace ZombieSurvivalRun { partial class ZSRGame {\n"
                             + "\n".join(game_methods) + "\n} partial class HeroState {" + presentation +
                             "\n} partial class ZSRCombatEffects {\n"
                             + "\n".join(effects) + "\n} static class CallbackOrders {\n" +
                             "\n".join(f"public const int {key} = {value};" for key,value in priorities.items()) + "\n} }")
        exe.with_suffix(".runtimeconfig.json").write_text(json.dumps({
            "runtimeOptions":{"framework":{"name":"Microsoft.NETCore.App","version":shared.name}}}))
        core = Path(shutil.copy(editor/"Managed/UnityEngine/UnityEngine.CoreModule.dll", output))
        shutil.copy(editor/"Managed/UnityEngine/UnityEngine.SharedInternalsModule.dll", output)
        subprocess.run([dotnet,editor/"DotNetSdkRoslyn/csc.dll","-nologo","-noconfig","-nostdlib","-langversion:10",
                        f"-out:{exe}", f"-r:engine={core}", *[f"-r:{dll}" for dll in sorted(shared.glob("*.dll"))],
                        SCRIPTS/"ZSRGrenadeFlight.cs", SCRIPTS/"ZSRRunFrame.cs", SCRIPTS/"ZSRRunPace.cs",
                        generated, ROOT/"Tools/QA/FrameCompletionProbe.cs"], check=True)
        env = dict(os.environ, ZSR_TRACE_STEERING="1" if args.trace else "0")
        subprocess.run([dotnet,exe], check=True, env=env)


if __name__ == "__main__":
    main()
