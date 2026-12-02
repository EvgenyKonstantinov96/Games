"""Export actual campaign speed/cadence using Unity managed math, without a scene."""
import argparse
import json
from pathlib import Path
import shutil
import subprocess
import tempfile
from check_toxic import block

ROOT = Path(__file__).resolve().parents[2]
parser = argparse.ArgumentParser()
parser.add_argument('--unity-data', type=Path, required=True)
parser.add_argument('--out', type=Path, required=True)
args = parser.parse_args()
data = args.unity_data.resolve()
runtime = data / 'NetCoreRuntime'
shared = max((runtime / 'shared/Microsoft.NETCore.App').iterdir(),
             key=lambda p: tuple(map(int, p.name.split('.'))))
with tempfile.TemporaryDirectory() as temp:
    folder = Path(temp)
    exe = folder / 'Cadence.dll'
    source = folder / 'Cadence.cs'
    core = Path(shutil.copy(data / 'Managed/UnityEngine/UnityEngine.CoreModule.dll', folder))
    shutil.copy(data / 'Managed/UnityEngine/UnityEngine.SharedInternalsModule.dll', folder)
    actors = (ROOT / 'Assets/Scripts/ZSRActors.cs').read_text()
    actor_enums = block(actors, 'public enum WeaponType') + block(actors, 'public enum ZombieType')
    source.write_text('''using System; using System.Globalization; using ZombieSurvivalRun;
namespace ZombieSurvivalRun { ''' + actor_enums + ''' }
class CadenceProbe {
    static void Main() {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        foreach (int level in new[]{1,15,1000}) {
            var plan = new ZSRLevelPlan(level);
            foreach (var mode in new[]{ZSRPace.Run,ZSRPace.Surge,ZSRPace.Walk}) {
                float scale = mode==ZSRPace.Surge ? ZSRRunPace.SurgeScale : mode==ZSRPace.Walk ? ZSRRunPace.WalkScale : 1;
                float road = ZSRHeroGait.SurfaceSpeed(plan.Speed)*scale;
                for (int hero=0; hero<2; hero++) {
                    float cadence = ZSRHeroGait.Cadence(hero,plan.Speed,scale,0,mode==ZSRPace.Walk);
                    float blend = ZSRHeroGait.WalkBlend(road,0f,mode==ZSRPace.Walk);
                    float cycles = ZSRHeroGait.PhaseAdvance(hero,road,0f,blend,1f);
                    float stance = UnityEngine.Mathf.Lerp(ZSRHeroGait.RunStance(hero),.65f,blend);
                    Console.WriteLine($"{level},{(hero==0?"Max":"Eva")},{mode},{road:R},{cadence:R},{blend:R},{cycles:R},{stance:R}");
                }
                foreach(var kind in Enum.GetValues<ZombieType>()) {
                    float chase = ZSRDepthMap.CoursePursuit(kind,plan.EnemySpeedScale);
                    var map = ZSRDepthMap.Infected(plan.Speed,kind,chase,plan.EnemySpeedScale,0,0);
                    float pursuit = map.Travel(kind==ZombieType.Boss ? 2.5f : plan.Speed*scale+chase)-road;
                    float cadence = ZSRHeroGait.InfectedCadence(kind,pursuit,0f);
                    Console.WriteLine($"{level},{kind},{mode},{pursuit:R},{cadence:R}");
                    if(kind==ZombieType.Boss) Console.WriteLine($"{level},{kind},{mode}Hold,{-road:R},{ZSRHeroGait.InfectedCadence(kind,-road,0f):R}");
                }
            }
        }
    }
}''')
    exe.with_suffix('.runtimeconfig.json').write_text(json.dumps({
        'runtimeOptions': {'framework': {'name': 'Microsoft.NETCore.App', 'version': shared.name}}}))
    scripts = ROOT / 'Assets/Scripts'
    subprocess.run([runtime / 'dotnet', data / 'DotNetSdkRoslyn/csc.dll', '-nologo', '-noconfig',
                    '-nostdlib', '-langversion:10', f'-out:{exe}', f'-r:{core}',
                    *[f'-r:{p}' for p in shared.glob('*.dll')], source,
                    *[scripts / name for name in ('ZSRRunPace.cs', 'ZSRDepthMap.cs', 'ZSRLevelPlan.cs',
                                                  'ZSRStory.cs', 'ZSRWeaponProfile.cs')]], check=True)
    rows = subprocess.check_output([runtime / 'dotnet', exe], text=True).splitlines()
    results = []
    for row in rows:
        level, model, mode, road, cadence, *gait = row.split(',')
        sample = dict(level=int(level), model=model, mode=mode, road_speed=float(road),
                      runtime_cadence=float(cadence), reference='pavement' if gait else 'signed pursuit relative to pavement')
        if gait:
            blend, cycles, stance = map(float, gait)
            sample.update(walk_blend=blend, cycles_per_second=cycles, runtime_stance_share=stance)
        results.append(sample)
    args.out.parent.mkdir(parents=True, exist_ok=True)
    args.out.write_text(json.dumps(results, indent=2) + '\n')
    print(f'EXPORTED {len(results)} actual hero/class cadence rows; steady paces, zero lateral travel; includes both boss approach and hold.')
