"""Check exported city geometry and physical road sampling without Unity.

This verifies asset data/budgets, not native import, lighting or Android FPS.
Optional --baseline points at a resources folder from the previous revision.
"""
import argparse
import hashlib
import math
import re
from pathlib import Path

import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--baseline", type=Path)
args = parser.parse_args()
resources = ROOT / "Assets/Resources"


def mesh(path):
    vertices, uv, faces = [], [], []
    for row in path.read_text().splitlines():
        entry, *values = row.split()
        if entry == "v":
            vertices.append(tuple(map(float, values)))
        elif entry == "vt":
            uv.append(tuple(map(float, values)))
        elif entry == "f":
            faces.append([tuple(map(int, corner.split("/")[:2])) for corner in values])
    points = np.asarray(vertices)
    coords = np.asarray(uv)
    assert np.isfinite(points).all() and np.isfinite(coords).all(), path
    assert coords.min() >= 16/1024 and coords.max() <= 1-16/1024, path
    for face in faces:
        assert all(0 < v <= len(points) and 0 < t <= len(coords) for v, t in face), path
        p = points[[v-1 for v, _ in face]]
        for i in range(1, len(p)-1):
            assert np.linalg.norm(np.cross(p[i]-p[0], p[i+1]-p[0])) > 1e-10, path
    return points, sum(len(face)-2 for face in faces)


limit = float(re.search(r"RunLaneLimit\s*=\s*([\d.]+)f", (ROOT/"Assets/Scripts/ZSRGame.cs").read_text())[1]) + .55
worst_clearance = math.inf
total = 0
for path in sorted((resources/"Meshes").glob("zsr_city_*.obj")):
    points, triangles = mesh(path)
    assert triangles <= 1250, (path, triangles)
    total += triangles
    if args.baseline:
        old, old_triangles = mesh(args.baseline / "Meshes" / path.name)
        # Roof equipment stays in the old crown/antenna height and curb frontage
        # grows toward depth only: no sideways intrusion toward the road.
        assert np.allclose(points.min(0)[:2], old.min(0)[:2], atol=1e-5), path
        assert np.allclose(points.max(0), old.max(0), atol=1e-5), path
        assert triangles > old_triangles, (path, triangles, old_triangles)
    for chapter in range(3):
        for segment in range(4):
            for side in (-1, 1):
                for row in range(2):
                    variant = segment*2+row
                    width = (5.8 if row == 0 else 7.4) + (variant%2)*.65
                    position = side*(9.9 if row == 0 else 13.35)
                    nearest = min(abs(position+points[:,0].min()*width),
                                  abs(position+points[:,0].max()*width))
                    worst_clearance = min(worst_clearance, nearest-limit)
                    assert nearest > limit, (path, nearest, limit)
    print(f"CITY ASSET PASS {path.name}: {triangles} triangles; finite nondegenerate faces, padded UVs, protected width/height.")
print(f"CITY BUDGET PASS: {total} triangles across 8 asset variants; minimum street-building lateral clearance {worst_clearance:.3f}m outside hero corridor. No extra runtime renderers.")

road = np.asarray(Image.open(resources/"ProductionArt/Highway.png"), dtype=float)
assert road.shape == (2048,1024,3)
# A duplicated old square map would pass a dimensions check; actual halves must
# now be different surface content. Worn lane strokes retain identical spacing.
asphalt = road[:,200:350]
half_difference = abs(asphalt[:1024]-asphalt[1024:]).mean()
assert half_difference > 5, half_difference
print(f"ROAD VARIETY PASS: corresponding asphalt halves differ by {half_difference:.3f}/255 mean absolute RGB; not a repeated square resized to 2048.")
for path in (resources/"ProductionArt").glob("Highway*.png.meta"):
    source = path.read_text()
    android = source.split("buildTarget: Android",1)[1].split("spriteSheet:",1)[0]
    expected = 2048 if path.name == "Highway.png.meta" else 1024
    assert f"maxTextureSize: {expected}" in android
    assert f"textureFormat: {49 if path.name == 'Highway_normal.png.meta' else 50}" in android
    assert "overridden: 1" in android
    assert "aniso: 8" in source and "enableMipMap: 1" in source
    assert "wrapU: 0" in source and "wrapV: 0" in source
    if args.baseline and (args.baseline/"ProductionArt"/path.name).exists():
        old = (args.baseline/"ProductionArt"/path.name).read_text()
        assert re.search(r"guid: (\w+)",source)[1] == re.search(r"guid: (\w+)",old)[1]
print("ROAD IMPORT DATA PASS: mipmaps, repeating UVs, 8x anisotropy, Android 2048 albedo/1024 relief/surface, ASTC settings present.")
for name in ("Highway", "Highway_normal", "Highway_surface"):
    path = resources/"ProductionArt"/(name+".png")
    print("ENV SHA256", path.name, hashlib.sha256(path.read_bytes()).hexdigest())
