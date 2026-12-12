"""Check URP Lit build references against the project's Unity installation.

Requires PyYAML. The Resources materials make runtime shader_feature combinations
visible to Unity's build pipeline without warming all Lit variants on mobile.
"""
import argparse
import json
from pathlib import Path
import re

import yaml


ROOT = Path(__file__).resolve().parents[2]
RESOURCES = ROOT / "Assets/Resources"
URP = "com.unity.render-pipelines.universal"
NORMAL, FINISH, GLOW = "_NORMALMAP", "_METALLICSPECGLOSSMAP", "_EMISSION"

# These are actual feature sets requested by the runtime. Multiple materials
# can share one entry irrespective of their albedo, tint or emission strength.
REQUIRED = {
    "plain surfaces": set(),
    "lamps and gate fittings": {GLOW},
    "fabric and concrete": {NORMAL},
    "salvage tokens": {NORMAL, GLOW},
    "highway, props and equipment": {NORMAL, FINISH},
    "characters, windows and street fixtures": {NORMAL, FINISH, GLOW},
}


def guid(asset):
    assert asset.is_file(), asset
    return yaml.safe_load(Path(str(asset) + ".meta").read_text())["guid"]


def check(data):
    package = data / "Resources/PackageManager/BuiltInPackages" / URP
    installed = json.loads((package / "package.json").read_text())["version"]
    assert installed == json.loads((ROOT / "Packages/manifest.json").read_text())["dependencies"][URP]
    shader = package / "Shaders/Lit.shader"
    features = set(re.findall(r"#pragma shader_feature_local(?:_fragment)? (\w+)", shader.read_text()))
    assert {NORMAL, FINISH, GLOW} <= features
    editor_script = package / "Editor/AssetVersion.cs"
    reference = (package / "Runtime/Materials/Lit.mat").read_text()
    version = int(re.search(r"^  version: (\d+)", reference, re.M)[1])
    textures = {guid(p): p for p in RESOURCES.rglob("*.png")}
    coverage = RESOURCES / "ProductionArt/LitCoverage"
    seen_guids = set()
    covered = set()
    for path in sorted(coverage.glob("*.mat")):
        meta = yaml.safe_load(path.with_suffix(".mat.meta").read_text())
        assert meta["guid"] not in seen_guids, path
        seen_guids.add(meta["guid"])
        source = path.read_text()
        main_id = meta["NativeFormatImporter"]["mainObjectFileID"]
        assert f"--- !u!21 &{main_id}\nMaterial:" in source, path
        documents = re.sub(r"^--- !u!\d+ &-?\d+$", "---", source, flags=re.M)
        objects = {k: v for obj in yaml.safe_load_all(documents) for k, v in obj.items()}
        metadata = objects["MonoBehaviour"]
        assert metadata["m_Script"]["guid"] == guid(editor_script) and metadata["version"] == version, path
        mat = objects["Material"]
        assert mat["m_Shader"] == dict(fileID=4800000, guid=guid(shader), type=3), path
        assert mat["m_EnableInstancingVariants"] and not mat["m_InvalidKeywords"], path
        expected = set()
        settings = mat["m_SavedProperties"]
        for entry in settings["m_TexEnvs"]:
            slot, env = next(iter(entry.items()))
            tex = env["m_Texture"]
            if not tex["fileID"]:
                continue
            assert tex["fileID"] == 2800000 and tex["type"] == 3
            texture = textures[tex["guid"]]
            flags = yaml.safe_load(Path(str(texture) + ".meta").read_text())["TextureImporter"]
            if slot == "_BumpMap":
                assert flags["textureType"] == 1, texture
                expected.add(NORMAL)
            if slot == "_MetallicGlossMap":
                assert not flags["mipmaps"]["sRGBTexture"], texture
                expected.add(FINISH)
        color = next(entry["_EmissionColor"] for entry in settings["m_Colors"] if "_EmissionColor" in entry)
        if mat["m_LightmapFlags"] & 3 and any(color[c] > 0 for c in "rgb"):
            expected.add(GLOW)
        assert set(mat["m_ValidKeywords"]) == expected, path
        covered.add(frozenset(expected))
    missing = [label for label, keywords in REQUIRED.items() if frozenset(keywords) not in covered]
    assert not missing, f"Missing URP Lit material references for {missing}"
    print(f"URP {installed} Lit: {len(REQUIRED)} runtime feature sets referenced in Resources. "
          "Package and serialized assets checked. Player variant selection requires a build.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--unity-data", required=True, type=Path)
    check(parser.parse_args().unity_data)
