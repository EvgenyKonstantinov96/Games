"""Check shipped inventory artwork/import settings; no Unity rendering claim."""
from hashlib import sha256
from pathlib import Path
import re
import subprocess

from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
BASE = "a8954b2de20ebe856f732f5fb171a7dbfaeec078"
seen = set()
guids = set()
for key in ("pistol", "rifle", "shotgun", "minigun"):
    original = Path("Assets/Resources/Artwork/Weapons") / (key + ".png")
    previous = subprocess.run(["git", "show", BASE + ":" + original.as_posix()],
                              cwd=ROOT, check=True, capture_output=True).stdout
    assert previous == (ROOT / original).read_bytes(), "Accepted PNG changed: " + key
    file = ROOT / "Assets/Resources/UI/Arsenal" / (key + ".png")
    image = Image.open(file)
    assert image.mode == "RGBA" and image.size == (1200, 520), (key, image.mode, image.size)
    alpha = image.getchannel("A")
    bounds = alpha.getbbox()
    assert bounds and bounds[0] > 4 and bounds[1] > 4 and bounds[2] < 1196 and bounds[3] < 516, (key, bounds)
    assert alpha.getextrema() == (0, 255), key
    digest = sha256(file.read_bytes()).hexdigest()
    assert digest not in seen, "Inventory pictures must remain distinct"
    seen.add(digest)
    meta = file.with_suffix(".png.meta").read_text()
    assert "enableMipMap: 0" in meta and "alphaIsTransparency: 1" in meta
    assert "textureCompression: 0" not in meta and "textureCompression: 1" in meta
    assert all("wrap" + axis + ": 1" in meta for axis in ("U", "V", "W"))
    guid = re.search(r"^guid: (\w+)$", meta, re.M)[1]
    assert guid not in guids
    guids.add(guid)
    assert "buildTarget: Android" in meta and "maxTextureSize: 2048" in meta
    print(key, "1200x520 RGBA; full-silhouette bounds", bounds, "SHA256", digest)
assert "folderAsset: yes" in (ROOT / "Assets/Resources/UI/Arsenal.meta").read_text()
print("ARSENAL ASSETS PASS: four distinct unclipped portraits; clamp/no-mip/alpha import; four accepted PNG bytes preserved. Asset checks only.")

# Compare the actual display window to the rendered model, so a new export
# cannot silently crop the muzzle or leave a stale offset on a mobile screen.
operations = (ROOT / "Assets/Scripts/ZSROperations.cs").read_text()
bare = operations.split("if (mask==0 && inspect<0)")[1].split("float fit")[0]
for key in ("pistol", "rifle", "shotgun", "minigun"):
    atlas = Image.open(ROOT / f"Assets/Resources/UI/bench_{key}.png")
    assert atlas.size == (1920, 768), (key, atlas.size)
    alpha = atlas.getchannel("A")
    for cell in range(9):
        x, y = cell % 3 * 640, cell // 3 * 256
        bounds = alpha.crop((x, y, x + 640, y + 256)).getbbox()
        assert bounds and min(bounds[0], bounds[1], 640-bounds[2], 256-bounds[3]) >= 4, (key, cell, bounds)
        if cell == 0:
            label = "_" if key == "minigun" else "WeaponType." + key.capitalize()
            entry = re.search(re.escape(label) + r"\s*=>\s*\(([^)]+)\)", bare)
            left, top, width, height = map(int, re.findall(r"(\d+)f", entry[1]))
            a, b, c, d = bounds
            assert (left, top, width, height) == (a-8, b-8, c-a+16, d-b+16), (key, bounds)
print("BENCH PASS: four centred silhouettes with eight-pixel margins and 32 unclipped module layers.")
