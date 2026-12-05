"""Exercise actual directional impact methods with particle observers; not native rendering."""
import argparse,json,shutil,subprocess,tempfile
from pathlib import Path
from check_toxic import block

ROOT=Path(__file__).resolve().parents[2]
parser=argparse.ArgumentParser(description=__doc__)
parser.add_argument('--unity-data',required=True,type=Path)
args=parser.parse_args();data=args.unity_data.resolve();rt=data/'NetCoreRuntime'
shared=max((rt/'shared/Microsoft.NETCore.App').iterdir(),key=lambda p:tuple(map(int,p.name.split('.'))))
source=(ROOT/'Assets/Scripts/ZSRCombatEffects.cs').read_text()
actual=('using UnityEngine; namespace ZombieSurvivalRun {partial class ImpactEffects {'+
    ''.join(block(source,s) for s in ('internal static Vector3 ImpactVelocity(', 'public void Hit(', 'void Burst('))+'}}')
with tempfile.TemporaryDirectory() as folder:
    folder=Path(folder);exe=folder/'Impacts.dll';cs=folder/'Actual.cs';cs.write_text(actual)
    core=Path(shutil.copy(data/'Managed/UnityEngine/UnityEngine.CoreModule.dll',folder))
    shutil.copy(data/'Managed/UnityEngine/UnityEngine.SharedInternalsModule.dll',folder)
    exe.with_suffix('.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'framework':{
        'name':'Microsoft.NETCore.App','version':shared.name}}}))
    subprocess.run([rt/'dotnet',data/'DotNetSdkRoslyn/csc.dll','-nologo','-noconfig','-nostdlib',
        '-langversion:10',f'-out:{exe}',f'-r:engine={core}',*[f'-r:{p}' for p in shared.glob('*.dll')],
        cs,ROOT/'Tools/QA/ImpactProbe.cs'],check=True)
    subprocess.run([rt/'dotnet',exe],check=True)
