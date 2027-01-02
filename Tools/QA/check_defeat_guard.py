"""Execute real UI action callbacks for defeated, playing and paused survivors."""
import argparse
import json
from pathlib import Path
import shutil
import subprocess
import tempfile
from check_toxic import block

ROOT=Path(__file__).resolve().parents[2]
parser=argparse.ArgumentParser()
parser.add_argument('--unity-data',type=Path,required=True)
parser.add_argument('--source',type=Path,default=ROOT/'Assets/Scripts/ZSRGame.cs')
args=parser.parse_args()
data=args.unity_data;runtime=data/'NetCoreRuntime'
shared=max((runtime/'shared/Microsoft.NETCore.App').iterdir(),key=lambda p:tuple(map(int,p.name.split('.'))))
source=args.source.read_text()
expedition=ROOT/'Assets/Scripts/ZSRExpedition.cs'
medical_start=source.index('internal static int MedkitHealth(')
medical_member=source[medical_start:source.index(';',medical_start)+1]
with tempfile.TemporaryDirectory() as temp:
    folder=Path(temp);exe=folder/'Medical.dll'
    core=Path(shutil.copy(data/'Managed/UnityEngine/UnityEngine.CoreModule.dll',folder))
    shutil.copy(data/'Managed/UnityEngine/UnityEngine.SharedInternalsModule.dll',folder)
    extracted=folder/'Extracted.cs'
    clock = (ROOT/'Assets/Scripts/ZSRRunFrame.cs').read_text()
    extracted.write_text('using System; using UnityEngine; namespace ZombieSurvivalRun {'+
        'static class ZSRLevelPlan { public const int Count = 1000; }'+
        block(clock,'internal struct ZSRFrameClock')+
        "static class ZSRVeilGateView { public static (Color tint,string title) Appearance(BonusKind kind) => (default,kind.ToString()); }"+
        block(source,'public enum ItemType')+block(source,'public enum ZSRState')+
        block((ROOT/'Assets/Scripts/ZSRWorld.cs').read_text(),'public enum BonusKind')+ ' partial class MedicalGame {'+
        ''.join(block(source, signature) for signature in ('public void UseMedkit()', 'void HealHero(', 'public void ApplyBonus(', 'public void CollectCoin(', 'void TickBonuses(',
            'public void StartDrone()', 'public void UseDrone()', 'public void ThrowGrenade()', 'public void TogglePause()'))+
        source[source.index('internal const int GateHealAmount'):source.index(';',source.index('internal const int GateHealAmount'))+1]+
        source[source.index('internal float BonusDuration('):source.index('float BaseBonusDuration(')]+
        source[source.index('internal float BonusRemaining('):source.index('};',source.index('internal float BonusRemaining('))+2]+
        medical_member+'}}')
    exe.with_suffix('.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{
        'framework':{'name':'Microsoft.NETCore.App','version':shared.name}}}))
    subprocess.run([runtime/'dotnet',data/'DotNetSdkRoslyn/csc.dll','-nologo','-noconfig',
        '-nostdlib','-langversion:10',f'-out:{exe}',f'-r:{core}',
        *[f'-r:{p}' for p in shared.glob('*.dll')],extracted,expedition,expedition.with_name('ZSRStory.cs'),ROOT/'Tools/QA/DefeatGuardProbe.cs',ROOT/'Assets/Scripts/ZSRAdPolicy.cs'],check=True)
    subprocess.run([runtime/'dotnet',exe],check=True)
