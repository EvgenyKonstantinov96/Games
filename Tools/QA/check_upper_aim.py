"""Execute the production shoulder aiming controller with Unity managed vector math."""
import argparse,hashlib,json,re,subprocess,tempfile,shutil
from pathlib import Path
from check_toxic import block
ROOT=Path(__file__).resolve().parents[2]
parser=argparse.ArgumentParser();parser.add_argument('--unity-data',type=Path,required=True)
parser.add_argument('--fbx-samples',type=Path,help='Optional export_grip_samples.py output, from shipped Max/Eva FBXs')
args=parser.parse_args();data=args.unity_data
if args.fbx_samples:
    dataset=json.loads(args.fbx_samples.read_text())
    assert {model['name'] for model in dataset['models']}=={'Max','Eva'},'Expected both shipped survivor rigs'
    for model in dataset['models']:
        fbx=ROOT/'Assets/Resources/ProductionArt'/f"{model['name']}.fbx"
        assert model['sha256']==hashlib.sha256(fbx.read_bytes()).hexdigest(),f'{fbx.name} changed; rerun export_grip_samples.py'
runtime=data/'NetCoreRuntime'
shared=max((runtime/'shared/Microsoft.NETCore.App').iterdir(),key=lambda p:tuple(map(int,p.name.split('.'))))
with tempfile.TemporaryDirectory() as folder:
    folder=Path(folder);exe=folder/'UpperAimProbe.dll'
    core=Path(shutil.copy(data/'Managed/UnityEngine/UnityEngine.CoreModule.dll',folder))
    shutil.copy(data/'Managed/UnityEngine/UnityEngine.SharedInternalsModule.dll',folder)
    exe.with_suffix('.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'framework':{'name':'Microsoft.NETCore.App','version':shared.name}}}))
    subprocess.run([runtime/'dotnet',data/'DotNetSdkRoslyn/csc.dll','-nologo','-noconfig','-nostdlib','-langversion:10',
        f'-out:{exe}',f'-r:{core}',*[f'-r:{p}' for p in shared.glob('*.dll')],
        ROOT/'Assets/Scripts/ZSRUpperBodyAim.cs',ROOT/'Tools/QA/UpperAimProbe.cs'],check=True)
    subprocess.run([runtime/'dotnet',exe],check=True)
    code=folder/'Extracted.cs'
    source=(ROOT/'Assets/Scripts/ZSRBundledCharacter.cs').read_text()
    # Execute the actual calibration prefix without constructing renderer meshes.
    mount=block(source,'void AttachWeapon(')
    weapon_kick=mount[mount.index('            kick = weapon switch'):mount.index('            var gun =')]
    mount=mount[:mount.index('            kick = weapon switch')]+'}'
    code.write_text('using System.Collections.Generic; using UnityEngine; namespace ZombieSurvivalRun {'+
        block((ROOT/'Assets/Scripts/ZSRActors.cs').read_text(),'public enum ZombieType')+
        ' partial class AimRig {'+block(source, 'void ApplyInfectedPose(')+
        block(source,'enum Motion')+block(source,'void RestoreSampledPose()')+block(source,'void ApplyUpperBodyAim(float dt)')+block(source,'void ApplyAim()')+block(source,'void ApplySteering()')+block(source,'void PoseForRelease()')+block(source,'void ShortenHold(')+block(source,'static void RelaxCollar(')+block(source,'Quaternion TurnToward(')+block(source,'public void TrackAim(')+
        block(source,'void RestoreSupportPose()')+block(source,'void ApplySupportGrip(float dt)')+
        ''.join(block(source,signature) for signature in ('public void Fire(', 'public void Reload(',
            'public void UseItem(', 'public void Die()', 'void Change(', 'void HideFlash()'))+
        'void DecayRecoil(float dt) {'+next(line.strip() for line in source.splitlines()
            if line.strip().startswith('recoil = Mathf.MoveTowards(recoil'))+'}'+
        'void ConfigureWeapon(WeaponType weapon) {'+weapon_kick+'}'+
        mount+block(source,'static Dictionary<string, Transform> IndexBones(')+
        next(line.strip() for line in source.splitlines() if line.strip().startswith('const float FlashDuration'))+
        next(line.strip() for line in source.splitlines() if line.strip().startswith('Motion Shooting =>'))+
        next(line.strip() for line in source.splitlines() if line.strip().startswith('static bool IsGait(Motion value)'))+
        '}}')
    # Derive the muzzle from the same shipped mesh extents and mount scale as the game.
    muzzle_rows=[]
    weapon_scales=block(source,'void AttachWeapon(').split('float weaponScale = weapon switch')[1].split('};')[0]
    for weapon in ('Pistol','Rifle','Shotgun','Minigun'):
        scale=float(re.search(r'WeaponType\.'+weapon+r' => ([.\d]+)f',weapon_scales)[1]); key=weapon.lower()
        parts=[]
        for suffix in ('','_steel'):
            mesh=ROOT/'Assets/Resources/Meshes'/f'lux_weapon_{key}{suffix}.obj'
            vertices=[tuple(map(float,line.split()[1:])) for line in mesh.read_text().splitlines() if line.startswith('v ')]
            parts.append((max(v[2] for v in vertices),(min(v[0] for v in vertices)+max(v[0] for v in vertices))*.5))
        z,x=max(parts)
        muzzle_rows.append(f'WeaponType.{weapon} => new Vector3({x*scale:.8f}f,{.065+.04*scale:.8f}f,{z*scale+.025:.8f}f)')
    with code.open('a') as stream:
        stream.write('namespace ZombieSurvivalRun {partial class AimRig {static Vector3 MuzzleOffset(WeaponType weapon) => weapon switch {'+
                     ','.join(muzzle_rows)+',_=>throw new System.ArgumentException()};}}')
    rig=folder/'UpperRigProbe.dll';shutil.copy(exe.with_suffix('.runtimeconfig.json'),rig.with_suffix('.runtimeconfig.json'))
    subprocess.run([runtime/'dotnet',data/'DotNetSdkRoslyn/csc.dll','-nologo','-noconfig','-nostdlib','-langversion:10',
        f'-out:{rig}',f'-r:engine={core}',*[f'-r:{p}' for p in shared.glob('*.dll')],code,
        ROOT/'Assets/Scripts/ZSRUpperBodyAim.cs',ROOT/'Assets/Scripts/ZSRInfectedMotion.cs',ROOT/'Assets/Scripts/ZSRWorkshop.cs',ROOT/'Tools/QA/UpperRigProbe.cs'],check=True)
    subprocess.run([runtime/'dotnet',rig,*([args.fbx_samples.resolve()] if args.fbx_samples else [])],check=True)
