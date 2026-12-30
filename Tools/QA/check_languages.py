"""Check catalogs and approximate line fitting in check_interface.py exports.

Run with Python, Pillow and fontTools. Actual UGUI font metrics still need a device.
"""
import argparse
from functools import lru_cache
import json
from pathlib import Path
import re

from fontTools.ttLib import TTFont
from PIL import Image, ImageFont

ASSETS = Path(__file__).resolve().parents[2] / "Assets"
RES = ASSETS / "Resources"
CATALOGS = RES / "Languages"
CODES = ("en", "es", "pt", "fr", "de")


def source_strings():
    for path in (ASSETS / "Scripts").glob("ZSR*.cs"):
        if path.name == "ZSRLocale.cs":
            continue
        for match in re.finditer(r'"((?:[^"\\\n]|\\.)*)"', path.read_text(encoding="utf-8")):
            key = match[1].replace(r'\n', '\n').strip().replace('\n', r'\n').replace(r'\"', '"')
            if re.search("[А-Яа-яЁё]", key):
                yield key


def catalogs():
    russian = set(source_strings())
    fonts = [TTFont(p).getBestCmap() for p in (RES / "UI").glob("ZSR*Font.ttf")]
    assert len(fonts) == 2
    reference = None
    for code in CODES:
        keys = set()
        chars = set()
        for row in (CATALOGS / (code + ".txt")).read_text(encoding="utf-8").splitlines():
            group, key, translation = row.split("\t")
            assert group in ("ui", "story") and key and key not in keys, (code, key)
            assert translation.strip() and not re.search("[А-Яа-яЁё]", translation), (code, key)
            keys.add(key)
            chars.update(translation)
        assert not russian - keys, (code, russian - keys)
        assert reference is None or keys == reference, code
        reference = keys
        # The medal star appears on the menu's regular text labels only.
        missing = {c for c in chars if not c.isspace() and c != "★"
                   and any(ord(c) not in font for font in fonts)}
        assert not missing, (code, missing)
        assert 0x2605 in TTFont(RES / "UI/ZSRMenuFont.ttf").getBestCmap()
        with Image.open(CATALOGS / f"Gates_{code}.png") as image:
            assert image.size == (512, 1024) and image.mode == "RGBA"
            image.verify()
    print(f"CATALOG PASS: {len(russian)} Russian literals, {len(reference)} keys per catalog, "
          "5 aligned catalogs, glyph coverage and 5 gate atlases.")


@lru_cache(maxsize=64)
def font(path, size):
    return ImageFont.truetype(str(RES / ((path or "UI/ZSRMenuFont") + ".ttf")), round(4 * size))


@lru_cache(maxsize=32000)
def length(path, size, word):
    return font(path, size).getlength(word) / 4


def fits(item, text):
    # Approximate the lower bound of Text.resizeTextForBestFit at 4x precision.
    size = item["size"]
    if size > 10:
        size = max(9, int(size * .7))
    path = item.get("font")
    lines = 0
    for paragraph in text.split("\n"):
        lines += 1
        width = 0
        for word in paragraph.split():
            advance = length(path, size, word)
            if advance > item["w"] + .5:
                return False
            if width and width + advance > item["w"] + .5:
                lines += 1
                width = 0
            width += advance + length(path, size, " ")
    return lines * size * 1.18 <= item["h"] + size * .44


def check_layout(folder, code):
    prefix = "locale-" + code
    mapping = json.loads((folder / (prefix + ".map")).read_text(encoding="utf-8"))
    assert (folder / (prefix + "-gates.json")).exists()
    checked = 0
    for file in sorted(folder.glob("*.json")):
        localized = file.stem.startswith("locale-")
        if localized and not (file.stem == prefix or file.stem.startswith(prefix + "-")):
            continue
        if file.stem == "research":
            continue  # Localized gate card sizes are exported separately above.
        page = json.loads(file.read_text(encoding="utf-8"))
        if not isinstance(page, dict):
            continue
        for item in page.get("items", []):
            if item["kind"] != "text" or not item["text"]:
                continue
            text = item["text"] if localized else mapping[item["text"]]
            if not localized and text == item["text"]:
                continue
            assert fits(item, text), (code, file.name, text)
            checked += 1
    assert checked > 0
    print(f"FIT PASS: {code} | {checked} fields at estimated minimum size")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--layout", type=Path, help="Directory exported by check_interface.py --output")
    args = parser.parse_args()
    catalogs()
    if args.layout:
        for language in CODES:
            check_layout(args.layout, language)
