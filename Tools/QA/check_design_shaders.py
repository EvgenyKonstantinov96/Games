"""Compile the forward shader stages with Unity 6.3 package headers, outside Unity.

Requires DXC and the bundled URP. This does not import ShaderLab, build a
Player, or test variant stripping, scene lighting or pixel output on a GPU.
"""
import argparse
from pathlib import Path
import re
import subprocess
import tempfile

root = Path(__file__).resolve().parents[2]
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--unity-data", type=Path, required=True)
parser.add_argument("--dxc", default="dxc")
args = parser.parse_args()
packages = args.unity_data.resolve() / "Resources/PackageManager/BuiltInPackages"
urp = packages / "com.unity.render-pipelines.universal"
lit = (urp / "Shaders/Lit.shader").read_text()
passes = 0
warnings = 0
local_warnings = set()

with tempfile.TemporaryDirectory() as tmp:
    folder = Path(tmp)
    (folder / "Packages").symlink_to(packages, target_is_directory=True)
    for name in ("ZSRApartment", "ZSRCharacter", "ZSRWetRoad", "ZSRCityGlass", "ZSRRoadLight", "ZSRBridgeLight", "ZSRBonusGate", "ZSRPanorama", "ZSRCombatFX", "ZSRDangerZone", "ZSRRupture"):
        shader = (root / "Assets/Resources/ProductionArt" / (name + ".shader")).read_text()
        for dependency in re.findall(r'UsePass "Universal Render Pipeline/Lit/(\w+)"', shader):
            assert f'Name "{dependency}"' in lit, dependency
        body, = re.findall(r"HLSLPROGRAM(.*?)ENDHLSL", shader, re.S)
        src = folder / (name + ".hlsl")
        src.write_text(body.replace("#include_with_pragmas", "#include"))
        variants = [()]
        if name in ("ZSRCharacter", "ZSRWetRoad", "ZSRCityGlass"):
            variants += [("_ADDITIONAL_LIGHTS_VERTEX", "_MAIN_LIGHT_SHADOWS", "_SHADOWS_SOFT"),
                         ("_ADDITIONAL_LIGHTS", "_MAIN_LIGHT_SHADOWS_CASCADE", "_SHADOWS_SOFT_LOW")]
        if name == "ZSRCityGlass":
            variants += [("LOD_FADE_CROSSFADE",)]
        for backend in ("VULKAN", "D3D11"):
            for variant in variants:
                defines = ["SHADER_TARGET=30", "UNITY_COMPILER_DXC", "SHADER_API_" + backend, *variant]
                if backend == "VULKAN":
                    defines += ["SHADER_API_MOBILE", "UNITY_COLORSPACE_GAMMA"]
                for stage, prefix in (("vertex", "vs"), ("fragment", "ps")):
                    entry = re.search("#pragma " + stage + r" (\w+)", body)[1]
                    out = folder / "stage.bin"
                    out.unlink(missing_ok=True)
                    cmd = [args.dxc, "-HV", "2018", "-T", prefix + "_6_0", "-E", entry, "-I", folder,
                           *["-D" + key for key in defines], "-Fo", out, src]
                    if backend == "VULKAN":
                        cmd.insert(1, "-spirv")
                    result = subprocess.run(cmd, capture_output=True, text=True)
                    if result.returncode:
                        raise RuntimeError(f"{name} {entry} {backend} {variant}\n{result.stderr}")
                    assert out.read_bytes()[:4] == (b"\x03\x02#\x07" if backend == "VULKAN" else b"DXBC")
                    warnings += result.stderr.count("warning:")
                    for line in result.stderr.splitlines():
                        if "warning:" in line and src.name in line:
                            local_warnings.add(line[line.index(src.name):])
                    passes += 1
                print(name, backend, variant or "base", "vertex + fragment OK", flush=True)
for message in sorted(local_warnings):
    print(message)
print(f"DXC PASS: {passes} stages, {warnings} compiler warnings including package headers, "
      f"{len(local_warnings)} distinct diagnostics in game code. No native Unity import.")
