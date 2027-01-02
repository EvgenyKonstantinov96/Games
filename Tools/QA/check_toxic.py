"""Replay combat decisions outside PlayMode with entity and renderer observers."""
import argparse
from pathlib import Path
import shutil
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parents[2]
SCRIPTS = ROOT / "Assets/Scripts"


def block(source, name):
    """Extract the class member whose body follows the given signature."""
    start = source.index(name)
    opening = source.index("{", start)
    depth = 0
    for end in range(opening, len(source)):
        token = source[end]
        depth += int(token == "{") - int(token == "}")
        if depth == 0:
            return source[start:end + 1]
    raise ValueError(f"Unclosed member {name}")


def expression(source, signature):
    start = source.index(signature)
    return source[start:source.index(";", start) + 1]


def extract():
    actor = (SCRIPTS / "ZSRActors.cs").read_text(encoding="utf-8")
    zombie = actor[actor.index("public sealed partial class ZSRZombie"):]
    fx = (SCRIPTS / "ZSRCombatEffects.cs").read_text(encoding="utf-8")
    game = (SCRIPTS / "ZSRGame.cs").read_text(encoding="utf-8")
    world = (SCRIPTS / "ZSRWorld.cs").read_text(encoding="utf-8")
    mutations = (SCRIPTS / "ZSRMutations.cs").read_text(encoding="utf-8")
    fields = (SCRIPTS / "ZSRFieldEvents.cs").read_text(encoding="utf-8")
    clock = block((SCRIPTS / "ZSRRunFrame.cs").read_text(encoding="utf-8"), "internal struct ZSRFrameClock")
    late = block(game, "internal void LateRunFrame()")
    late = "\n".join(line for line in late.splitlines()
                     if "music." not in line and "FrameRunCamera(" not in line)
    game_update = block(game, "void Update()")
    timers = [line.strip() for line in game_update.splitlines()
              if line.strip().startswith(("hitRecovery = Mathf.Max", "noticeTimer = Mathf.Max", "TickAcid(dt)"))]
    weapon_tick = next(line for line in game_update.splitlines() if "TickWeapon(" in line).replace("trackedTarget", "TrackedTarget")
    prefix = "\n".join((game_update.split("foreach (var chunk in road)", 1)[0], *timers, weapon_tick, "}"))
    fx_tick = block(fx, "public void Tick(").split("for (int i = 0; i < traces.Length", 1)[0] + "}"
    return "\n".join((
        "using System; using System.Collections.Generic; using UnityEngine; using UnityEngine.InputSystem;",
        "namespace ZombieSurvivalRun {",
        clock,
        block(actor, "public enum ZombieType"),
        block(actor, "public enum WeaponType"),
        block(game, "public enum ZSRState"),
        block(game, "public enum ItemType"),
        block(game, "public enum ZSRDamageKind"),
        block(game, "internal enum ZSRNoticePriority"),
        block(world, "public enum BonusKind"),
        "static class ZSRVeilGateView {", block((SCRIPTS/"ZSRVeilGateView.cs").read_text(),
            "internal static (int slot, string label, string texture, Color tint, string title) Appearance("), "}",
        "partial class ZSRObstacle : MonoBehaviour {", block(world, "internal bool TraceShot("), "}",
        "public sealed partial class ZSRZombie : MonoBehaviour {",
        mutations[mutations.index("internal Strain strain;"):mutations.index("Transform insignia;")],
        mutations[mutations.index("internal void Chill("):mutations.index("public sealed partial class ZSRGame")].rstrip()[:-1],
        expression(zombie,"public void TakeHit("),
        zombie[zombie.index("public ZombieType Kind"):zombie.index("public void Construct")],
        *[block(zombie, member) for member in (
            "internal void Activate", "void Fall()", "void FaceTravel()", "void Update()", "void TickBossStrike(",
            "internal Vector3 ShotSurface(", "internal void TakeBlast(", "internal void TakeHit(")],
        "}",
        "static class ZSRRoadChunk {", expression(world, "internal const float RailX"), "}",
        "sealed partial class ZSRCombatEffects {",
        block(fx, "sealed class DangerZone"),
        expression(fx, "DangerZone bossWarning"),
        expression(fx, "DangerZone routeZone"), block(fx,"internal void ShowRoute("),
        expression(fx,"internal void HideRoute()"),
        block(fx, "public void WarnBossStrike("),
        expression(fx, "public void ClearBossWarning()"),
        block(fx, "internal bool SpitApproaching("),
        expression(fx, "float particleSpeed ="),
        fx[fx.index("readonly SpitSlot[] spits"):fx.index("int nextTrace")],
        *[block(fx, member) for member in ("public void LaunchSpit(", "static void SetSpitMark(", "public void TickSpits(", "public void SetPaused(")],
        fx_tick, "}",
        "sealed partial class ZSRGame {",
        mutations[mutations.index("readonly System.Collections.Generic.Queue"):].rstrip()[:-1].rstrip()[:-1],
        expression(game, "internal ZSRPace Pace =>"),
        expression(game, "ZSRZombie FindTarget() =>"),
        block(game,"internal static float ExplosionDistance("),
        block(fields,"Strain VariantFor("), block(fields,"ZombieType WaveKind("),
        expression(fields,"bool HuntComplete()"),
        expression(fields,"bool Equipped("), expression(fields,"const float EventDuration"),
        block(fields,"void CompleteFieldFrame("), block(fields,"void HideEvent("),
        block(fields,"void ResolveEvent("),
        block(fields,"bool ModeClear()")+";",
        expression(game, "const int EnemyLimit"),
        expression(game, "const int CrowdGroup"),
        expression(game, "readonly Vector2[] crowdDepth"),
        block(game, "void PrepareCrowdSteering(").replace("float steering =", "CrowdChecks++; float steering ="),
        expression(game, "readonly List<(ZSRZombie actor, Vector3 position, float radius)> crowd"),
        *[expression(game, member) for member in (
            "public bool IsRunning", "public int Level =>", "public float RunSpeed", "public float PavementSpeed", "internal float DepthRatio", "public float FrameStep",
            "public float LevelLength", "public bool BossAlive", "public bool IsBossLevel", "public bool IsShielded", "internal void ToxicBurst(", "internal static string DamageName(",
            "public string CurrentNotice", "public void Notify(", "internal void NotifyThreat(")],
        block(game, "internal bool AcidThreat"),
        block(game, "internal bool TryGetBossStrike("),
        block(game, "internal void LaunchToxicSpit("),
        prefix, late, block(game, "void CompleteRunFrame()"),
        *[block(game, member) for member in ("ZSRZombie CreateInfected(", "Queue<ZSRZombie> InactiveInfected(", "void PrepareWaveSlot(", "void SpawnWave(", "void SpawnEnemy(", "public void RecycleZombie(", "public void TogglePause(", "void TickAcid(", "public void HurtPlayer(", "void PostNotice(",
                                            "ZSRZombie FindTarget(float lateralCenter", "AudioClip NextWeaponReport(", "void TickWeapon(", "void Shoot(", "bool TryShotBlock(", "internal static bool InShotgunSpread(")],
        expression(game, "internal const float RapidFireInterval"),
        expression(game, "const int WeaponReportCount"),
        "}",
        "}",
    ))


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--unity-data", type=Path, required=True, help="Unity Editor/Data directory")
    editor = parser.parse_args().unity_data.resolve()
    runtime = editor / "NetCoreRuntime"
    shared = max((runtime / "shared/Microsoft.NETCore.App").iterdir(), key=lambda p: tuple(map(int, p.name.split("."))))
    dotnet = runtime / "dotnet"
    if not dotnet.exists():
        dotnet = runtime / "dotnet.exe"

    with tempfile.TemporaryDirectory() as folder:
        folder = Path(folder)
        exe = folder / "ToxicSpitProbe.dll"
        extracted = folder / "Extracted.cs"
        extracted.write_text(extract(), encoding="utf-8")
        engine = Path(shutil.copy(editor / "Managed/UnityEngine/UnityEngine.CoreModule.dll", folder))
        shutil.copy(editor / "Managed/UnityEngine/UnityEngine.SharedInternalsModule.dll", folder)
        exe.with_suffix(".runtimeconfig.json").write_text(
            '{"runtimeOptions":{"framework":{"name":"Microsoft.NETCore.App","version":"' + shared.name + '"}}}',
            encoding="utf-8")
        subprocess.run([dotnet, editor / "DotNetSdkRoslyn/csc.dll", "-nologo", "-noconfig", "-nostdlib",
                        "-langversion:10", f"-out:{exe}", f"-r:engine={engine}",
                        *[f"-r:{dll}" for dll in sorted(shared.glob("*.dll"))],
                        *(SCRIPTS / (name + ".cs") for name in ("ZSRFieldCombat", "ZSRExpedition", "ZSRInfectedMotion", "ZSRRunPace", "ZSRDepthMap", "ZSRLevelPlan", "ZSRStory", "ZSRWeaponProfile", "ZSRPickupContact")),
                        extracted, ROOT / "Tools/QA/ToxicSpitProbe.cs"], check=True)
        subprocess.run([dotnet, exe], check=True)


if __name__ == "__main__":
    main()
