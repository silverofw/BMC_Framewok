"""深色模式產生器（wiki plan_ui_metrics〈深色模式〉）。

在專案根目錄執行：python ArtProject~/Aseprite/UI/gen_dark_theme.py
        加 --swatch <png>：另輸出換色對照色票（檢查用）。

做法：把遊戲介面樣式表裡「跟顏色有關的宣告」逐條複製一份，選擇器加上 .bmc-theme--dark，
顏色照 dark() 換算。產物寫在各檔尾端的 DarkTheme 標記之間（整段重寫，勿手改）：

- UIT_Game、UIT_Dotown、UIT_Refresh 三檔的深色規則都寫在 UIT_Refresh.uss 尾端（56 張 uxml 都照
  Game → Dotown → Refresh 載入，最後載入才蓋得過）。
- UIT_Party、UIT_Quantity 的深色規則寫在各自檔尾（它們排在 Refresh 之後載入）。

權重：每條深色規則比原規則多一個 class，所以永遠蓋過原規則；深色規則之間照原本的先後排，
原本誰蓋誰，深色版也一樣。用 var(--x) 的宣告也照抄（顏色由變數宣告那條換算），才不會被別條深色規則蓋掉。

手寫的優先：選擇器裡已經有 .bmc-theme--dark 的規則不再換算；它寫過的屬性，同一個對象的深色規則也不再產
（產生的區塊在檔尾，權重相同時會蓋過手寫的，所以要讓開）。

不換的：半透明（alpha < 1）的顏色——遮罩、陰影在深色模式照樣是暗的；舊配色（classic、wood、stone、arcane）
與外框設定預覽的規則；FrameSet 區塊。
深色外框：同一支會把 gen_frame_set.lua 的配色逐色換算寫成 frame_palettes_dark.lua，
再跑 gen_frame_set.lua 產 *_dark 框圖、gen_frame_uss.py 產對應規則。
"""
import argparse
import json
import math
import os
import re
import sys

BEGIN = "/* ==== DarkTheme 深色模式：gen_dark_theme.py 產生，勿手改 ==== */"
END = "/* ==== DarkTheme 結束 ==== */"
FRAMESET = ("/* ==== FrameSet", "/* ==== FrameSet 結束 ==== */")
THEME = ".bmc-theme--dark"
SKIP_SEL = re.compile(r"bmc-skin--(classic|wood|stone|arcane)|bmc-preview--|bmc-pshape--|bmc-pw--|bmc-ptheme--|bmc-skin-preview")
THEME_CLASS = re.compile(re.escape(THEME) + r"(?![\w-])")
SIDES = ("top", "right", "bottom", "left")
SKIN = re.compile(r"\.bmc-skin--dotown(?![\w-])")
NAMED = {"white": "#ffffff", "black": "#000000", "red": "#ff0000", "yellow": "#ffff00",
         "gray": "#808080", "grey": "#808080"}
COLOR_LIT = re.compile(r"#[0-9a-fA-F]{3,8}\b|rgba?\([^)]*\)|(?<![\w-])(?:white|black|red|yellow|gray|grey)(?![\w-])")

# ---------------------------------------------------------------- 換色
# 在 CIELAB 裡把明度反轉並壓到 12～90：底色（亮）變深、墨色字與線（暗）變亮、中間色（強調紅、藍）大致不動。
# 用 Lab 明度而不是 HLS：亮黃在 HLS 是中間值，會留著原色、上面的字卻翻成亮色。
# 變深的顏色降彩度並往藍靛偏（方案 C「越暗越換色相不加黑」），避免淺米底翻成濃咖啡。
HUE_DARK = math.radians(285)   # Lab 色相角：藍
TEXT_BOOST = 0.7               # 變亮的顏色（字、線）明度再加 (明度−50)×這個值


def _lin(c):
    c /= 255
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def _gam(c):
    c = 12.92 * c if c <= 0.0031308 else 1.055 * c ** (1 / 2.4) - 0.055
    return max(0, min(255, round(c * 255)))


def _f(t):
    return t ** (1 / 3) if t > 216 / 24389 else (24389 / 27 * t + 16) / 116


def _fi(t):
    return t ** 3 if t ** 3 > 216 / 24389 else (116 * t - 16) / (24389 / 27)


WP = (0.95047, 1.0, 1.08883)


def to_lab(r, g, b):
    r, g, b = _lin(r), _lin(g), _lin(b)
    x = (0.4124 * r + 0.3576 * g + 0.1805 * b) / WP[0]
    y = (0.2126 * r + 0.7152 * g + 0.0722 * b) / WP[1]
    z = (0.0193 * r + 0.1192 * g + 0.9505 * b) / WP[2]
    fx, fy, fz = _f(x), _f(y), _f(z)
    return 116 * fy - 16, 500 * (fx - fy), 200 * (fy - fz)


def from_lab(L, a, b):
    fy = (L + 16) / 116
    x, y, z = _fi(fy + a / 500) * WP[0], _fi(fy) * WP[1], _fi(fy - b / 200) * WP[2]
    r = 3.2406 * x - 1.5372 * y - 0.4986 * z
    g = -0.9689 * x + 1.8758 * y + 0.0415 * z
    bb = 0.0557 * x - 0.2040 * y + 1.0570 * z
    return _gam(max(0, r)), _gam(max(0, g)), _gam(max(0, bb))


def dark(r, g, b):
    L, a, bb = to_lab(r, g, b)
    L2 = 12 + 0.78 * (100 - L)
    C = math.hypot(a, bb)
    h = math.atan2(bb, a)
    if L2 < 50:
        t = 1 - L2 / 50                                  # 越暗 t 越大
        C = C * (0.7 - 0.5 * t) + 10 * t                 # 降彩度，留一點藍
        # 一律往色相角增加的方向轉（暖色經綠青到藍，不經過紅紫）；離目標只差一點的才往回轉
        dh = (HUE_DARK - h) % (2 * math.pi)
        if dh > 1.5 * math.pi:
            dh -= 2 * math.pi
        h = h + dh * min(1, 1.4 * t)
    else:
        # 變亮的多半是字與線：再往上推，跟深底拉開對比
        L2 = min(94, L2 + (L2 - 50) * TEXT_BOOST)
        C = C * 0.9
    return from_lab(L2, C * math.cos(h), C * math.sin(h))


def map_color(tok):
    tok = NAMED.get(tok.lower(), tok)
    if tok.startswith("#"):
        hx = tok[1:]
        if len(hx) in (3, 4):
            hx = "".join(c * 2 for c in hx)
        r, g, b = int(hx[0:2], 16), int(hx[2:4], 16), int(hx[4:6], 16)
        if len(hx) == 8 and int(hx[6:8], 16) < 255:
            return tok
        return "#%02x%02x%02x" % dark(r, g, b)
    nums = [x.strip() for x in tok[tok.index("(") + 1:-1].split(",")]
    if len(nums) == 4 and float(nums[3]) < 1:
        return tok
    r, g, b = (int(float(x)) for x in nums[:3])
    return "#%02x%02x%02x" % dark(r, g, b)


def is_color_decl(prop, val):
    if "color" in prop or prop == "text-shadow":
        return True
    return prop.startswith("--") and bool(COLOR_LIT.search(val))


# ---------------------------------------------------------------- 樣式表
def strip_comments(text):
    return re.sub(r"/\*.*?\*/", "", text, flags=re.S)


def without_generated(text):
    for a, b in ((BEGIN, END), FRAMESET):
        if a in text:
            i = text.index(a)
            j = text.index(b, i) + len(b)
            text = text[:i] + text[j:]
    return text


def is_handwritten(one):
    return bool(THEME_CLASS.search(one))


def target_key(one):
    """選擇器去掉深色 class、同一節的 class 不管先後，用來比對是不是同一個對象。"""
    one = re.sub(r"\s*>\s*", " > ", THEME_CLASS.sub("", one)).split()
    return " ".join("".join(sorted(re.findall(r"[.#:]?[^.#:]+", part))) for part in one)


def style_rules(text):
    for m in re.finditer(r"([^{}]+)\{([^{}]*)\}", strip_comments(without_generated(text))):
        decls = [tuple(x.strip() for x in d.split(":", 1)) for d in m.group(2).split(";") if ":" in d]
        yield [one.strip() for one in " ".join(m.group(1).split()).split(",") if one.strip()], decls


def longhands(prop):
    return [f"border-{side}-color" for side in SIDES] if prop == "border-color" else [prop]


def handwritten(texts):
    """手寫的深色規則：對象 → 寫過的屬性。"""
    found = {}
    for text in texts:
        for selectors, decls in style_rules(text):
            for one in filter(is_handwritten, selectors):
                found.setdefault(target_key(one), set()).update(p for prop, _ in decls for p in longhands(prop))
    return found


def yield_to(owned, prop, value):
    """手寫沒寫到的部分。border-color 只被寫走幾邊時，剩下的邊各自產。"""
    left = [p for p in longhands(prop) if p not in owned]
    if len(left) == len(longhands(prop)):
        return [(prop, value)]
    return [(p, value) for p in left]


def dark_selector(sel):
    out = []
    for one in sel.split(","):
        one = one.strip()
        if not one or SKIP_SEL.search(one) or is_handwritten(one):
            continue
        first = re.split(r"\s+|>", one, maxsplit=1)[0]
        if SKIN.search(first):
            one = SKIN.sub(".bmc-skin--dotown" + THEME, one, count=1)
        else:
            one = THEME + " " + one
        out.append(one)
    return ", ".join(out)


def dark_rules(text, owned=None):
    """owned＝handwritten() 的結果；不給就只看這一份自己的手寫規則。"""
    owned = handwritten([text]) if owned is None else owned
    rules = []
    for selectors, source in style_rules(text):
        # 逗號並列的選擇器，手寫規則管到的各自拆開，其餘照舊寫在同一條
        groups = {}
        for one in selectors:
            sel = dark_selector(one)
            if sel:
                groups.setdefault(frozenset(owned.get(target_key(one), ())), []).append(sel)
        if not groups:
            continue
        sel = ", ".join(s for group in groups.values() for s in group)
        decls = []
        for prop, val in source:
            if not is_color_decl(prop, val):
                continue
            mapped = COLOR_LIT.sub(lambda c: map_color(c.group(0)), val)
            if prop == "border-bottom-color" and val.startswith("#") and (".bmc-msg-orthogonal" in sel or ".bmc-orthogonal-ui" in sel):
                # Raised edges stay just below the already-mapped face, rather than inverting to bright lines.
                face = re.search(r"#[0-9a-fA-F]{6}", dict(source).get("background-color", ""))
                if face:
                    hex_face = map_color(face.group(0)).lstrip("#")
                    rgb = tuple(int(hex_face[i:i + 2], 16) for i in (0, 2, 4))
                    lightness, a, b = to_lab(*rgb)
                    if ".bmc-orthogonal-ui" in sel:
                        edge_depth = 12 if lightness > 40 else 9
                    else:
                        edge_depth = 8 if lightness > 40 else 4
                    mapped = "#%02x%02x%02x" % from_lab(max(0, lightness - edge_depth), a, b)
            if prop == "--orthogonal-depth-line":
                mapped = "#0b1420"  # Raised and recessed neutral faces use the same edge.
            decls.append((prop, mapped))
        for taken, group in groups.items():
            kept = [f"{p}: {v};" for prop, val in decls for p, v in yield_to(taken, prop, val)]
            if kept:
                rules.append(f"{', '.join(group)} {{ {' '.join(kept)} }}")
    return rules


def read(path):
    raw = open(path, "rb").read()
    bom = raw.startswith(b"\xef\xbb\xbf")
    text = raw.decode("utf-8-sig")
    return text, bom, ("\r\n" if "\r\n" in text else "\n")


def write_block(path, lines):
    text, bom, nl = read(path)
    gen = nl.join([BEGIN] + lines + [END])
    if BEGIN in text:
        a = text.index(BEGIN)
        b = text.index(END) + len(END)
        text = text[:a] + gen + text[b:]
    else:
        if not text.endswith(nl):
            text += nl
        text += nl + gen + nl
    open(path, "wb").write((b"\xef\xbb\xbf" if bom else b"") + text.encode("utf-8"))


def swatch(out):
    from PIL import Image, ImageDraw
    seen = {}
    for srcs, _ in TARGETS:
        for s in srcs:
            for c in COLOR_LIT.findall(strip_comments(without_generated(read(UIT + s)[0]))):
                seen[c.lower()] = seen.get(c.lower(), 0) + 1
    cols = [c for c, _ in sorted(seen.items(), key=lambda x: -x[1]) if map_color(c) != c][:60]
    im = Image.new("RGB", (10 * 64, ((len(cols) + 9) // 10) * 40), "white")
    d = ImageDraw.Draw(im)
    for i, c in enumerate(cols):
        x, y = (i % 10) * 64, (i // 10) * 40
        d.rectangle((x, y, x + 31, y + 39), fill=NAMED.get(c, c) if not c.startswith("rgb") else map_rgb(c))
        d.rectangle((x + 32, y, x + 63, y + 39), fill=map_color(c))
    im.save(out)


def map_rgb(tok):
    nums = [int(float(x)) for x in tok[tok.index("(") + 1:-1].split(",")[:3]]
    return tuple(nums)


SHADOW_DARK = 0x05080A


def write_frame_palettes(source, target):
    """把 gen_frame_set.lua 的亮色配色逐色換算，寫成 frame_palettes_dark.lua（gen_frame_set.lua 用 dofile 讀）。"""
    src = open(source, encoding="utf-8").read()
    out = ["-- gen_dark_theme.py 產生，勿手改：gen_frame_set.lua 亮色配色逐色換算的深色版", "return {"]
    for m in re.finditer(r'\{ id="(\w+)",([^}]*)\}', src):
        cols = dict(re.findall(r"(\w+)=0x([0-9A-Fa-f]{6})", m.group(2)))
        # 明暗反轉後凸面的亮、暗會對調，所以亮面取原「暗」的換算、暗面取原「亮」的換算；
        # 影子不翻成亮色（深色模式的影子一樣要比底暗），固定用 SHADOW_DARK。
        src_of = {"line": "line", "fill": "fill", "light": "dark", "dark": "light", "corner": "corner"}
        parts = [f'id="{m.group(1)}"']
        for k in ("line", "fill", "light", "dark", "shadow", "corner"):
            if k == "shadow":
                parts.append(f"shadow=0x{SHADOW_DARK:06X}")
                continue
            hx = cols[src_of[k]]
            r, g, b = dark(int(hx[0:2], 16), int(hx[2:4], 16), int(hx[4:6], 16))
            parts.append(f"{k}=0x%02X%02X%02X" % (r, g, b))
        out.append("  { " + ", ".join(parts) + " },")
    out.append("}")
    open(target, "w", encoding="utf-8", newline="\n").write("\n".join(out) + "\n")
    print(f"{target}: {len(out) - 3} 款")


def write_msg_theme(path):
    rules = [r for r in dark_rules(read(path)[0]) if ".bmc-msg-orthogonal" in r]
    write_block(path, ["/* MsgPanel orthogonal prototype only. */"] + rules)


def main():
    parser = argparse.ArgumentParser(description="Generate dark variants of USS styles and frame palettes.")
    parser.add_argument("--config")
    parser.add_argument("--swatch")
    parser.add_argument("--msg-only")
    args = parser.parse_args()
    if args.swatch:
        swatch(args.swatch)
        return
    if args.msg_only:
        write_msg_theme(args.msg_only)
        return
    if not args.config:
        parser.error("--config is required")
    with open(args.config, encoding="utf-8") as source:
        config = json.load(source)
    for target in config.get("styles", []):
        lines = []
        owned = handwritten(read(source)[0] for source in target["sources"])
        for source in target["sources"]:
            rules = dark_rules(read(source)[0], owned)
            lines.append(f"/* 來源 {os.path.basename(source)}：{len(rules)} 條 */")
            lines.extend(rules)
        lines.extend(target.get("extraRules", []))
        write_block(target["output"], lines)
    if config.get("lightPalettes"):
        write_frame_palettes(config["lightPalettes"], config["darkPalettes"])
    if config.get("messageStyle"):
        write_msg_theme(config["messageStyle"])


if __name__ == "__main__":
    main()
