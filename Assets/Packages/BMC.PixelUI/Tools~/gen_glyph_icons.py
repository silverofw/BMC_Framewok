"""Transparent symbol and Cubic 11 text atlases with a 16-point display height.

Regenerate PNG, Aseprite, metadata and /ui catalog. Sprite IDs stay stable for names that remain in the same atlas.
"""
import hashlib
import json
import re
import struct
import subprocess
import argparse
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

SYMBOL_GLYPHS = list(zip(("UP", "DOWN", "LEFT", "RIGHT", "C_CROSS", "CIRCLE", "SQUARE", "TRIANGLE"), "↑↓←→✕○□△"))
TEXT_GLYPHS = [(key, key) for key in
               ("ESC", "TAB", "SHIFT", "CTRL", "ALT", "SPACE", "ENTER", "START", "SELECT", "OPTIONS", "SHARE", "CREATE", "EXP")]
for direction, arrow in (("UP", "↑"), ("DOWN", "↓")):
    TEXT_GLYPHS.extend((key + "_" + direction, label + arrow)
                       for key, label in (("ATK", "攻"), ("DEF", "防"), ("SPD", "速"), ("HP", "血"), ("MP", "魔")))
TEXT_GLYPHS += [("III", "Ⅲ")]
TEXT_GLYPHS += [(c, c) for c in "ABCDEFGHIJKLMNOPQRSTUVWXYZ"]
TEXT_GLYPHS += [("NUM" + c, c) for c in "0123456789"]
TEXT_GLYPHS += [(c, c) for c in ("LB", "RB", "LT", "RT", "LS", "RS", "L1", "R1", "L2", "R2", "L3", "R3", "LV", "HP", "MP", "SP", "F1", "F2", "F3", "F4")]
TEXT_GLYPHS += [("PLUS" + str(i), "+" + str(i)) for i in range(10)]
TEXT_GLYPHS += [("MINUS" + str(i), "-" + str(i)) for i in range(10)]
TEXT_GLYPHS += [("SLASH", "/"), ("COLON", ":"), ("DOT", "."), ("PERCENT", "%"), ("II", "Ⅱ"), ("IV", "Ⅳ")]

BASELINE = 12


def cross_cell():
    # Cubic 11 lacks U+2715. Extend the single-pixel diagonals of its multiplication sign.
    image = Image.new("RGBA", (16, 16))
    for row in range(9):
        image.putpixel((3 + row, 4 + row), INK)
        image.putpixel((11 - row, 4 + row), INK)
    return image


def text_cell(label):
    # Draw into a bit mask at native size to preserve the bitmap baseline and avoid AA.
    mask = Image.new("1", (128, 16))
    ImageDraw.Draw(mask).text((8, BASELINE), label, font=FONT, fill=1, anchor="ls")
    bounds = mask.getbbox()
    assert bounds is not None and 0 < bounds[1] <= bounds[3] < 16, label
    left, _, right, _ = bounds
    width = max(16, ((right - left + 9) // 8) * 8)
    cropped = mask.crop((left, 0, right, 16))
    image = Image.new("RGBA", (width, 16))
    image.paste(INK, ((width - cropped.width) // 2, 0), cropped)
    return image


def identities(atlas, name):
    sid = hashlib.md5((atlas + "/" + name).encode()).hexdigest()
    iid = struct.unpack("<i", hashlib.md5((atlas + "#" + name).encode()).digest()[:4])[0]
    return sid, iid


def sprite_entry(atlas, entry):
    import gen_key_icons as keys
    name = entry["name"]
    text = keys.sprite_entry(0, name)
    sid, iid = identities(atlas, name)
    for field, old in (("x", 0), ("y", 0), ("width", 16), ("height", 16)):
        text = text.replace(f"        {field}: {old}\n", f"        {field}: {entry[field]}\n", 1)
    text = re.sub(r"      spriteID: \w+", "      spriteID: " + sid, text)
    return re.sub(r"      internalID: -?\d+", "      internalID: " + str(iid), text)


def write_slices(atlas, size, entries):
    path = SPRITES / (atlas + ".png.meta")
    raw = path.read_bytes() if path.exists() else (SPRITES / "KEYS.png.meta").read_bytes()
    nl = "\r\n" if b"\r\n" in raw else "\n"
    text = raw.decode("utf-8-sig").replace("\r\n", "\n")
    if not path.exists():
        guid = hashlib.md5(("BMC.UI." + atlas + ".png").encode()).hexdigest()
        text = re.sub(r"^guid: \w+", "guid: " + guid, text, count=1, flags=re.M)
        text = re.sub(r"^    spriteID: \w+", "    spriteID: " + identities(atlas, "sheet")[0], text, count=1, flags=re.M)
    text = re.sub(r"  spritePixelsToUnits: \d+(?:\.\d+)?", "  spritePixelsToUnits: " + str(size * 2), text, count=1)
    begin = text.index("    sprites:\n")
    end = begin + re.search(r"^    outline:", text[begin:], re.M).start()
    ids = [identities(atlas, entry["name"])[1] for entry in entries]
    assert len(ids) == len(set(ids)) and 0 not in ids
    text = text[:begin] + "    sprites:\n" + "".join(sprite_entry(atlas, entry) for entry in entries) + text[end:]
    table = "".join(f"      {entry['name']}: {iid}\n" for entry, iid in zip(entries, ids))
    text = re.sub(r"    nameFileIdTable:\n(?:      [^\n]+\n)*", "    nameFileIdTable:\n" + table, text, count=1)
    path.write_bytes((b"\xef\xbb\xbf" if raw.startswith(b"\xef\xbb\xbf") else b"") + text.replace("\n", nl).encode("utf-8"))


def main():
    parser = argparse.ArgumentParser(description="Generate the GLYPH16 atlas and catalog.")
    parser.add_argument("--source-dir", type=Path, required=True)
    parser.add_argument("--sprites-dir", type=Path, required=True)
    parser.add_argument("--catalog", type=Path, required=True)
    parser.add_argument("--aseprite", type=Path, required=True)
    parser.add_argument("--font", type=Path, required=True)
    parser.add_argument("--font-name", default="Cubic 11")
    parser.add_argument("--catalog-sprite-prefix", required=True)
    parser.add_argument("--ink", default="312c42")
    args = parser.parse_args()
    global FONT, INK, SPRITES
    FONT = ImageFont.truetype(str(args.font), 12)
    INK = tuple(bytes.fromhex(args.ink.lstrip("#"))) + (255,)
    SPRITES = args.sprites_dir
    args.source_dir.mkdir(parents=True, exist_ok=True)
    catalog = {"display": 16, "font": args.font_name, "fontSize": 12, "ink": "#" + args.ink.lstrip("#"),
               "aliases": {"Ⅰ": "I", "Ⅱ": "II", "Ⅲ": "III", "Ⅳ": "IV", "Ⅴ": "V", "%": "PERCENT"}, "atlases": []}
    size = 16
    order = TEXT_GLYPHS + SYMBOL_GLYPHS
    atlas = "GLYPH16"
    cells = [cross_cell() if name == "C_CROSS" else text_cell(label) for name, label in order]
    assert all(cell.size == (16, 16) for cell in cells[-len(SYMBOL_GLYPHS):])
    entries = []
    x = y = sheet_width = 0
    for (name, label), image in zip(order, cells):
        if x + image.width > 1024:
            x = 0
            y += size
        entries.append(dict(name=name, label=label, x=x, y=y, width=image.width, height=image.height))
        x += image.width
        sheet_width = max(sheet_width, x)
    sheet = Image.new("RGBA", (sheet_width, y + size))
    for entry, image in zip(entries, cells):
        sheet.paste(image, (entry["x"], entry["y"]))
    source = args.source_dir / (atlas + ".png")
    sheet.save(source)
    subprocess.run([str(args.aseprite), "-b", "--oneframe", str(source), "--save-as", str(source.with_suffix(".aseprite")), "--save-as", str(source)], check=True, capture_output=True)
    (SPRITES / source.name).write_bytes(source.read_bytes())
    meta_entries = [dict(entry, y=sheet.height - entry["y"] - size) for entry in entries]
    write_slices(atlas, size, meta_entries)
    catalog["atlases"].append(dict(name=atlas, size=size, width=sheet.width, height=sheet.height, ppu=size * 2,
                                  path=args.catalog_sprite_prefix.rstrip("/") + "/" + source.name, entries=entries))
    print(atlas, len(entries), "slices", sheet.size)
    args.catalog.write_text(json.dumps(catalog, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
