"""Sample actual apartment poses without native Animator tracks or GPU calls."""
import argparse
import json
from pathlib import Path
import shutil
import subprocess
import tempfile
from check_toxic import block

parser = argparse.ArgumentParser()
parser.add_argument('--unity-data', type=Path, required=True)
editor = parser.parse_args().unity_data
rt = editor / 'NetCoreRuntime'
shared = max((rt/'shared/Microsoft.NETCore.App').iterdir(), key=lambda p: tuple(map(int,p.name.split('.'))))
qa = Path(__file__).resolve().parent
scripts = qa.parents[1] / 'Assets/Scripts'
rig = (qa/'UpperRigProbe.cs').read_text()
rot = block(rig, 'public struct Quaternion').replace('public N.Quaternion V;', '''
    public N.Quaternion V;
    public static Quaternion Euler(float x,float y,float z)=>AngleAxis(y,Vector3.up);''')
transform = block(rig, 'public sealed class Transform').replace('public Vector3 up=>', '''
    public Vector3 right=>rotation*Vector3.right;
    public Vector3 TransformVector(Vector3 v)=>rotation*v;
    public Vector3 up=>''')
resident = block((scripts/'ZSRApartment.cs').read_text(), 'sealed class Resident')
reach = block((scripts/'ZSRUpperBodyAim.cs').read_text(), 'internal static class ZSRArmReach')
with tempfile.TemporaryDirectory() as out:
    temp = Path(out)
    exe = temp/'Residents.dll'
    exe.with_suffix('.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'framework':{
        'name':'Microsoft.NETCore.App','version':shared.name}}}))
    core = shutil.copy(editor/'Managed/UnityEngine/UnityEngine.CoreModule.dll',temp)
    shutil.copy(editor/'Managed/UnityEngine/UnityEngine.SharedInternalsModule.dll',temp)
    src = temp/'Extracted.cs'
    src.write_text(rig[:rig.index('namespace UnityEngine')] + 'namespace UnityEngine {\n' + rot + transform +
                   '} namespace ZombieSurvivalRun {\nusing Vector4=engine::UnityEngine.Vector4;\n' + reach + resident + '}')
    subprocess.run([rt/'dotnet',editor/'DotNetSdkRoslyn/csc.dll','-nologo','-noconfig','-nostdlib',
                    '-langversion:10',f'-out:{exe}',f'-r:engine={core}',*[f'-r:{p}' for p in shared.glob('*.dll')],
                    src,qa/'ResidentProbe.cs',scripts/'ZSRApartmentPlan.cs'],check=True)
    subprocess.run([rt/'dotnet',exe],check=True)
