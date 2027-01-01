"""Project sky landmarks and portrait frustum onto the painted city plane, before occlusion."""
from math import atan, cos, radians, sin, tan
from pathlib import Path
import re

scripts = Path(__file__).resolve().parents[2] / "Assets/Scripts"
game = (scripts / "ZSRGame.cs").read_text()
art = (scripts / "ZSRVisuals.cs").read_text()
shader = (scripts.parent / "Resources/ProductionArt/ZSRPanorama.shader").read_text()


def setting(name):
    return float(re.search(r"const float RunCamera" + name + r" = ([.0-9-]+)f;", game)[1])


def numbers(values):
    return [float(v.strip().rstrip("f")) for v in values.split(",")]


frames = re.findall(r"new Vector4\(([^)]+)\)", art.split('HasProperty("_SkyFraming")')[1].split(";")[0])
assert len(frames) == 2
plane, size = re.findall(r"new Vector3\(([^)]+)\)", art.split("GameObject CityPanorama(")[1].split(";")[0])
px, py, pz = numbers(plane)
width, height, _ = numbers(size)
depth = pz - setting("Depth")
pitch = atan((setting("Height") - setting("LookHeight")) / (setting("LookDepth") - setting("Depth")))
# A fixed world-space sky must not counter-zoom as FOV changes on a dash.
stable = 'UNITY_MATRIX_P._m11 / UNITY_MATRIX_P._m00' in shader
if stable:
    slope = float(re.search(r'\(([0-9.]+) \* max\(aspect, .45\) \+ 16.0\)', shader)[1])
    assert slope > 208 * tan(radians(setting("Fov") + setting("SurgeFov")) / 2)
else:
    assert "208.0 / abs(UNITY_MATRIX_P._m00) + 16.0" in shader
worst = 0
margin = 1
cases = 0
# Texture-space centre of the right-hand smoke and the rescue helicopter.
for frame, (u, v) in zip(frames, [(.661, .156), (.77, .64)]):
    span, ratio, cu, cv = numbers(frame)
    for aspect in [.39, 390/844, .5, .5625, .75]:
        spans = []
        for change in [(0.31 - 1) * setting("PaceFov"), 0, setting("SurgeFov")]:
            sy = tan(radians(setting("Fov") + change) / 2)
            sy *= max(1., setting("ReferenceAspect") / aspect)
            sx = sy * aspect
            extent = slope*max(aspect, setting("ReferenceAspect")) if stable else 208*sx
            painted = max(span, (extent + 16) / min(cu, 1 - cu))
            spans.append(painted)
            for lane in [-4.3, 0, 4.3]:
                eye = lane * setting("Follow")
                yaw = atan((lane * setting("Lead") - eye) / (setting("LookDepth") - setting("Depth")))
                for x in [-sx, sx]:
                    for y in [-sy, sy]:
                        z = cos(pitch) + y * sin(pitch)
                        t = depth / (z * cos(yaw) - x * sin(yaw))
                        wx = eye + t * (x * cos(yaw) + z * sin(yaw))
                        wy = setting("Height") + t * (y * cos(pitch) - sin(pitch))
                        assert abs(wx - px) < width / 2 and abs(wy - py) < height / 2
                        uv = cu + wx / painted
                        margin = min(margin, uv, 1 - uv)
                        assert .003 < uv < .997
                dx = (u - cu) * painted - eye
                dy = (v - cv) * painted / ratio - setting("Height")
                dz = depth * cos(yaw) + dx * sin(yaw)
                forward = dz * cos(pitch) - dy * sin(pitch)
                horizontal = (dx * cos(yaw) - depth * sin(yaw)) / (sx * forward)
                vertical = (dy * cos(pitch) + dz * sin(pitch)) / (sy * forward)
                assert abs(horizontal) < 1 and 0 < vertical < .8, (aspect, lane, horizontal, vertical)
                cases += 1
        worst = max(worst, (max(spans)-min(spans)) * abs(u-cu))
print(f"SKY: peak lateral landmark shift from pace alone {worst:.4f} m, minimum horizontal UV margin {margin:.3%}.")
assert worst < .0001, "Sky slides against buildings when changing pace"
print(f"PANORAMA: {cases} projection cases, all corners on quad, smoke and aircraft inside portrait frame before buildings.")
