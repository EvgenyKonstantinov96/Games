"""Execute actual interface layout and callbacks with explicit managed UI stand-ins."""
import argparse
import json
import os
from pathlib import Path
import subprocess
import tempfile
from check_toxic import block

ROOT=Path(__file__).resolve().parents[2]
parser=argparse.ArgumentParser()
parser.add_argument('--unity-data',type=Path,required=True)
parser.add_argument('--output',type=Path,help='Optional output directory for layout JSON previews')
parser.add_argument('--ads',action='store_true',help='Exercise Android ad paths with simulated SDK callbacks')
parser.add_argument('--play-demo',action='store_true',help='Test signature-independent closed track selection with --ads')
args=parser.parse_args()
if args.play_demo and not args.ads:
    parser.error('--play-demo requires --ads')
data=args.unity_data.resolve()
runtime=data/'NetCoreRuntime'
shared=max((runtime/'shared/Microsoft.NETCore.App').iterdir(),key=lambda p:tuple(map(int,p.name.split('.'))))
with tempfile.TemporaryDirectory() as folder:
    folder=Path(folder)
    output=args.output.resolve() if args.output else folder
    output.mkdir(parents=True,exist_ok=True)
    assembly=folder/'InterfaceProbe.dll'
    assembly.with_suffix('.runtimeconfig.json').write_text(json.dumps({
        'runtimeOptions':{'framework':{'name':'Microsoft.NETCore.App','version':shared.name}}}))
    sources=['ZSRAdvertising','ZSRAdScreens','ZSRAdPolicy','ZSRTutorial','ZSRLocale','ZSRApartmentPlan','ZSRRadio','ZSROperations','ZSRFieldGuide','ZSRExpedition','ZSRInterface','ZSRCampaignStyle','ZSRStory', 'ZSRChronicle','ZSRLevelPlan','ZSRWeaponProfile','ZSRWorkshop']
    base=(ROOT/'Assets/Scripts/ZSRBase.cs').read_text()
    pace_source=(ROOT/'Assets/Scripts/ZSRRunPace.cs').read_text()
    pace_compile=folder/'Pace.cs'
    pace_compile.write_text('using System; using UnityEngine; namespace ZombieSurvivalRun { partial class ZSRGame {' +
        block(base,'internal void Setting(') + block(base,'internal void SaveLessons(') +
        block(base,'internal int ModuleQuote(') + block(base,'internal void FitModule(') +
        block(base,'internal void LoadTrail(') + block(base,'internal string Goal =>') + ';}' +
        block((ROOT/'Assets/Scripts/ZSRWorld.cs').read_text(), 'public enum BonusKind') + 'static class ZSRVeilGateView {' +
        block((ROOT/'Assets/Scripts/ZSRVeilGateView.cs').read_text(),'internal static (int slot, string label, string texture, Color tint, string title) Appearance(') + '}' +
        block(pace_source,'internal enum ZSRPace') + block(pace_source,'internal sealed class ZSRRunPace') +
        block((ROOT/'Assets/Scripts/ZSRInfectedMotion.cs').read_text(),'internal readonly struct ZSRBossStrike') + ' }')
    subprocess.run([runtime/'dotnet',data/'DotNetSdkRoslyn/csc.dll','-nologo','-noconfig','-nostdlib',
        '-define:UNITY_EDITOR'+(',ZSR_AD_TEST' if args.ads else '')+(',ZSR_PLAY_DEMO' if args.play_demo else ''),'-langversion:10.0',f'-out:{assembly}',
        *[f'-r:{p}' for p in shared.glob('*.dll')],
        pace_compile,ROOT/'Tools/QA/AdProbe.cs',ROOT/'Tools/QA/InterfaceProbeShims.cs',ROOT/'Tools/QA/InterfaceProbe.cs',
        *[ROOT/'Assets/Scripts'/(name+'.cs') for name in sources]],check=True)
    env=dict(os.environ,ZSR_QA_OUTPUT=str(output),ZSR_QA_RESOURCES=str(ROOT/'Assets/Resources'))
    subprocess.run([runtime/'dotnet',assembly],env=env,check=True)
