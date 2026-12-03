"""Execute real input/gesture methods with explicit pointer and lifecycle observers."""
import argparse,json,shutil,subprocess,tempfile
from pathlib import Path
from check_toxic import block, expression

ROOT=Path(__file__).resolve().parents[2]
parser=argparse.ArgumentParser()
parser.add_argument('--unity-data',type=Path,required=True)
data=parser.parse_args().unity_data.resolve()
rt=data/'NetCoreRuntime'
shared=max((rt/'shared/Microsoft.NETCore.App').iterdir(),key=lambda p:tuple(map(int,p.name.split('.'))))
game=(ROOT/'Assets/Scripts/ZSRGame.cs').read_text()
actor=(ROOT/'Assets/Scripts/ZSRActors.cs').read_text()
with tempfile.TemporaryDirectory() as temp:
    tmp=Path(temp);exe=tmp/'Gestures.dll'
    core=Path(shutil.copy(data/'Managed/UnityEngine/UnityEngine.CoreModule.dll',tmp))
    shutil.copy(data/'Managed/UnityEngine/UnityEngine.SharedInternalsModule.dll',tmp)
    source=tmp/'Actual.cs'
    source.write_text('using UnityEngine; using UnityEngine.InputSystem; namespace ZombieSurvivalRun {'+
        block(game,'public enum ZSRState')+' partial class InputGame {'+
        expression(game,'internal const float RunLaneLimit')+
        block(game,'enum RunPointer')+expression(game,'static RunPointer ActivePointer')+
        ''.join(block(game,s) for s in ('void HandleInput(', 'void CancelGesture()',
            'public void TogglePause()', 'void OnApplicationPause(', 'void OnApplicationFocus('))+
        'partial class Runner {'+block(actor,'internal void Steer(')+'}}}')
    exe.with_suffix('.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'framework':{
        'name':'Microsoft.NETCore.App','version':shared.name}}}))
    subprocess.run([rt/'dotnet',data/'DotNetSdkRoslyn/csc.dll','-nologo','-noconfig','-nostdlib',
        '-langversion:10',f'-out:{exe}',f'-r:engine={core}',*[f'-r:{p}' for p in shared.glob('*.dll')],
        source,ROOT/'Tools/QA/GestureProbe.cs',ROOT/'Assets/Scripts/ZSRRunPace.cs'],check=True)
    subprocess.run([rt/'dotnet',exe],check=True)
