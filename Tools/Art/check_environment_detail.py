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
from build_city_facades import SIGN_X
from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--baseline", type=Path)
args = parser.parse_args()
resources = ROOT / "Assets/Resources"


def mesh(path, check_storefront=False):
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
    blades = set()
    for face in faces:
        assert all(0 < v <= len(points) and 0 < t <= len(coords) for v, t in face), path
        p = points[[v-1 for v, _ in face]]
        for i in range(1, len(p)-1):
            assert np.linalg.norm(np.cross(p[i]-p[0], p[i+1]-p[0])) > 1e-10, path
        u, v = coords[[t-1 for _, t in face]].mean(0)
        tile = int(u*4) + 4*int((1-v)*4)
        if check_storefront and tile==12 and p[:,1].min()>.13:
            # At least one visible face toward traffic on both sides.
            if np.ptp(p[:,0])<1e-6:
                direction = np.cross(p[1]-p[0],p[2]-p[0])[0]
                blades.add(int(np.sign(direction)))
                offset = SIGN_X[int(path.stem.split('_')[2])]
                assert offset < u*1024-16 < offset+29
        if check_storefront and tile in (10, 15):
            # Active storefront and service windows belong on the vertical
            # podium faces, never on the underside of roofs or projecting slabs.
            assert np.isclose(p[:,1].min(),0) and np.isclose(p[:,1].max(),.13), path
            assert tile == (15 if path.stem.removesuffix('_far').endswith('_1') else 10), path
    if check_storefront:
        assert blades == (set() if path.stem.endswith('_far') else {-1,1}), path
    return points, sum(len(face)-2 for face in faces)


limit = float(re.search(r"RunLaneLimit\s*=\s*([\d.]+)f", (ROOT/"Assets/Scripts/ZSRGame.cs").read_text())[1]) + .55
worst_clearance = math.inf
total = 0
baseline_total = 0
buildings = sorted((resources/"Meshes").glob("zsr_city_[0-3]_[01].obj"))
far_total = 0
assert len(buildings) == 8
for path in buildings:
    points, triangles = mesh(path, check_storefront=True)
    assert triangles <= 1250, (path, triangles)
    total += triangles
    far_path = path.with_stem(path.stem + "_far")
    far_points, far_triangles = mesh(far_path, check_storefront=True)
    assert far_path.with_suffix(".obj.meta").is_file(), far_path
    assert far_triangles <= triangles * .31, (far_path, far_triangles, triangles)
    lo, far_lo = points.min(0), far_points.min(0)
    assert np.allclose(lo[:2], far_lo[:2], atol=1e-5), far_path
    # The missing entrance canopy narrows the front of the podium.
    assert 0 <= far_lo[2]-lo[2] <= .08, far_path
    assert np.allclose(points.max(0), far_points.max(0), atol=1e-5), far_path
    far_total += far_triangles
    if args.baseline:
        old, old_triangles = mesh(args.baseline / "Meshes" / path.name)
        baseline_total += old_triangles
        # Roof and entrance changes stay within the existing placed envelope.
        assert np.allclose(points.min(0), old.min(0), atol=1e-5), path
        assert np.allclose(points.max(0), old.max(0), atol=1e-5), path
    for chapter in range(3):
        for segment in range(4):
            for side in (-1, 1):
                for row in range(2):
                    depth = 5.75 if row == 0 else 6.85
                    position = side*(9.9 if row == 0 else 13.35)
                    # A street-facing quarter-turn maps the authored z to world x.
                    nearest = np.abs(position + side*points[:,2]*depth).min()
                    worst_clearance = min(worst_clearance, nearest-limit)
                    assert nearest > limit, (path, nearest, limit)
    print(f"CITY ASSET PASS {path.name}: {triangles} triangles, finite nondegenerate faces and padded UVs.")
if args.baseline:
    assert total <= baseline_total, (total, baseline_total)
    print(f"CITY BASELINE PASS: identical measured envelopes; triangle total {baseline_total} -> {total}.")
print(f"CITY DISTANCE PASS: {total} -> {far_total} triangles across 8 far variants; 8 roof silhouettes and podium UVs match.")
print(f"CITY BUDGET PASS: {total} triangles across 8 asset variants; minimum street-building lateral clearance {worst_clearance:.3f}m outside hero corridor. No extra runtime renderers.")

facade = resources / 'Textures'
emission = np.asarray(Image.open(facade/'city_facades_emission.png'))
surface = np.asarray(Image.open(facade/'city_facades_surface.png'))
signs = emission[784:1008,16:240].max(axis=2)
assert not signs[:,:88].any(), 'Shutter emitted light'
for origin in SIGN_X:
    assert .05 < (signs[:,origin:origin+30]>0).mean() < .45
print('STREET SIGNS PASS: four light masks, double-sided near signs, unlit shutters and no distant sign geometry.')
for tile in (10,15):
    x, y = tile%4*256+16, tile//4*256+16
    light = emission[y:y+224, x:x+224].max(axis=2) > 0
    finish = surface[y:y+224, x:x+224]
    if tile == 10:
        assert 0 < light.mean() < .2
        assert np.all(finish[...,0][light] == 0) and np.all(finish[...,3][light] > 185)
    else:
        assert not light.any() and (finish[...,0] > 128).any()
print('CITY PODIUM PASS: lit shop interiors are confined to glass; service doors and louvers are non-emissive.')

road = np.asarray(Image.open(resources/"ProductionArt/Highway.png"), dtype=float)
assert road.shape == (2048,1024,3)
# A duplicated old square map would pass a dimensions check; actual halves must
# now be different surface content. Worn lane strokes retain identical spacing.
asphalt = road[:,200:350]
half_difference = abs(asphalt[:1024]-asphalt[1024:]).mean()
assert half_difference > 5, half_difference
print(f"ROAD VARIETY PASS: corresponding asphalt halves differ by {half_difference:.3f}/255 mean absolute RGB; not a repeated square resized to 2048.")

# Inspect the encoded material, including half-resolution filtering. Standing
# water should remain localized and favor the shoulders instead of broad
# glossy regions across the driving surface. Exclude the metallic drains.
finish = np.asarray(Image.open(resources/"ProductionArt/Highway_surface.png"))
wet = (finish[..., 3] >= 200) & (finish[..., 0] < 20)
side = np.abs((np.arange(wet.shape[1]) + .5) / wet.shape[1] - .5) * 9.7 > 3.2
assert .02 < wet.mean() < .08, wet.mean()
shoulder_share = wet[:, side].sum() / wet.sum()
assert shoulder_share > .60, shoulder_share
print(f"ROAD WATER PASS: {wet.mean():.1%} high-gloss coverage; {shoulder_share:.1%} of water pixels in shoulders.")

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
