"""Execute real input/gesture methods with explicit pointer and lifecycle observers."""
import argparse,json,shutil,subprocess,tempfile
from pathlib import Path
from check_toxic import block, expression

ROOT=Path(__file__).resolve().parents[2]
parser=argparse.ArgumentParser()
parser.add_argument('--unity-data',type=Path,required=True)
parser.add_argument('--editor',action='store_true',help='Exercise the UNITY_EDITOR focus branch')
parser.add_argument('--pace-source',type=Path,default=ROOT/'Assets/Scripts/ZSRRunPace.cs',help='Optional compatible pace source for regression replay')
parser.add_argument('--actor-source',type=Path,default=ROOT/'Assets/Scripts/ZSRActors.cs',help='Optional compatible actor source for regression replay')
args=parser.parse_args()
data=args.unity_data.resolve()
rt=data/'NetCoreRuntime'
shared=max((rt/'shared/Microsoft.NETCore.App').iterdir(),key=lambda p:tuple(map(int,p.name.split('.'))))
game=(ROOT/'Assets/Scripts/ZSRGame.cs').read_text()
clock=block((ROOT/'Assets/Scripts/ZSRRunFrame.cs').read_text(), 'internal struct ZSRFrameClock')
actor=args.actor_source.read_text()
with tempfile.TemporaryDirectory() as temp:
    tmp=Path(temp);exe=tmp/'Gestures.dll'
    core=Path(shutil.copy(data/'Managed/UnityEngine/UnityEngine.CoreModule.dll',tmp))
    shutil.copy(data/'Managed/UnityEngine/UnityEngine.SharedInternalsModule.dll',tmp)
    source=tmp/'Actual.cs'
    source.write_text('using System; using UnityEngine; using UnityEngine.InputSystem; namespace ZombieSurvivalRun {'+
        clock+block(game,'public enum ZSRState')+' partial class InputGame {'+
        expression(game,'internal const float RunLaneLimit')+
        block(game,'enum RunPointer')+expression(game,'static RunPointer ActivePointer')+
        ''.join(block(game,s) for s in ('void HandleInput(', 'void RequestPace(', 'void CancelGesture()',
            'public void TogglePause()', 'void OnApplicationPause(', 'void OnApplicationFocus('))+
        'partial class Runner {'+block(actor,'internal void Steer(')+
        (block(actor,'void PresentRunner(') if 'void PresentRunner(' in actor else '')+
        'public void Advance(float dt,InputGame g) { bool running=g.IsRunning; '+
        expression(actor,'float inputStep =')+
        block(actor,'if (running && inputStep > 0f)').replace('ZSRGame.RunLaneLimit','RunLaneLimit')+'}'+
        'internal bool ShortStride(InputGame g) { bool running=g.IsRunning; '+
        next(line.strip() for line in actor.splitlines() if line.strip().startswith('bool walking = running'))+
        'return walking; }'+'}}}')
    exe.with_suffix('.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'framework':{
        'name':'Microsoft.NETCore.App','version':shared.name}}}))
    subprocess.run([rt/'dotnet',data/'DotNetSdkRoslyn/csc.dll','-nologo','-noconfig','-nostdlib',
        '-langversion:10',f'-out:{exe}',f'-r:engine={core}',*[f'-r:{p}' for p in shared.glob('*.dll')],
        *(['-define:UNITY_EDITOR'] if args.editor else []),
        source,ROOT/'Tools/QA/GestureProbe.cs',ROOT/'Assets/Scripts/ZSRAdPolicy.cs',args.pace_source],check=True)
    subprocess.run([rt/'dotnet',exe],check=True)
