"""手把按鍵 16x16 icon 圖集 KEYS.png。畫面上所有「按哪一顆鍵」的提示都用這一套（KeyHint）。

產出：
  ArtProject~/Aseprite/UI/KEYS.png            原檔旁邊那份
  ArtProject~/Aseprite/UI/KEYS_preview.png    放大預覽
  ArtProject~/Aseprite/UI/gen_key_icons.lua   Aseprite 版（同一份格子）
  Assets/yoo/DefaultPackage/Sprite/UI/KEYS.png
  Assets/yoo/DefaultPackage/Sprite/UI/KEYS.png.meta   切片名 = 下面 ORDER 的名字

【格子是程式畫的，不是手打的】19 顆鍵的差別只有「底座形狀 x 上面的字／箭頭」，
手打 19 份 16x16 的字串圖等於把同一個圓畫 19 次；改一個圓角就要改 19 處。
這裡先把底座（圓鈕／肩鍵／扳機／搖桿）與字型（3x5、5x7）拆開，再組合成每一格，
最後仍然把組好的格子以字串形式寫進 lua，Aseprite 那條路線拿到的是一模一樣的像素。

切片順序（ORDER）就是圖集上從左到右的順序，Unity 的 .meta 也照這個產。
新的一律接在後面，既有的不要重排 —— 切片是靠名字找的（UiIconAtlas），但 meta 裡的
internalID 是名字的雜湊，順序變了 rect 會跟著變，已經 import 過的專案要重新 import。
"""
import hashlib
import re
import struct
import argparse
import json
from pathlib import Path

from PIL import Image

S = 16
ATLAS = "KEYS"

# 跟 gen_menu_icons.py 同一套描邊／白／灰，再加四顆面鈕的顏色。
# 3x5 字型：肩鍵／扳機／搖桿上的小字。
FONT3 = {
    "A": [".#.", "#.#", "###", "#.#", "#.#"],
    "B": ["##.", "#.#", "##.", "#.#", "##."],
    "L": ["#..", "#..", "#..", "#..", "###"],
    "R": ["##.", "#.#", "##.", "#.#", "#.#"],
    "S": [".##", "#..", ".#.", "..#", "##."],
    "T": ["###", ".#.", ".#.", ".#.", ".#."],
    "X": ["#.#", "#.#", ".#.", "#.#", "#.#"],
    "Y": ["#.#", "#.#", ".#.", ".#.", ".#."],
    # PS 的 L1／R2／L3 那一排
    "1": [".#.", "##.", ".#.", ".#.", "###"],
    "2": ["##.", "..#", ".#.", "#..", "###"],
    "3": ["##.", "..#", ".#.", "..#", "##."],
}

# 7x7 符號：PS 四顆面鈕（✕○□△）。跟 FONT5 的大字一樣擺在 (4..10, 4..10)，中心 (7, 7)。
# 線一律 1 px；△ 的斜邊每 2 列走 1 欄、尖端收成 1 px（art_style 斜線規則）。
SYM7 = {
    "CROSS": ["#.....#", ".#...#.", "..#.#..", "...#...", "..#.#..", ".#...#.", "#.....#"],
    "CIRCLE": ["..###..", ".#...#.", "#.....#", "#.....#", "#.....#", ".#...#.", "..###.."],
    "SQUARE": [".......", ".#####.", ".#...#.", ".#...#.", ".#...#.", ".#####.", "......."],
    "TRIANGLE": ["...#...", "..#.#..", "..#.#..", ".#...#.", ".#...#.", "#.....#", "#######"],
}

# 5x7 字型：四顆面鈕的大字。
FONT5 = {
    "A": [".###.", "#...#", "#...#", "#####", "#...#", "#...#", "#...#"],
    "B": ["####.", "#...#", "#...#", "####.", "#...#", "#...#", "####."],
    "X": ["#...#", "#...#", ".#.#.", "..#..", ".#.#.", "#...#", "#...#"],
    "Y": ["#...#", "#...#", ".#.#.", "..#..", "..#..", "..#..", "..#.."],
}


class Cell:
    def __init__(self):
        self.px = [["." for _ in range(S)] for _ in range(S)]

    def put(self, x, y, ch):
        if 0 <= x < S and 0 <= y < S:
            self.px[y][x] = ch

    def get(self, x, y):
        return self.px[y][x] if 0 <= x < S and 0 <= y < S else "."

    def rows(self):
        return ["".join(r) for r in self.px]

    # ---- 底座 ----

    def disc(self, cx, cy, r, fill, shade=None, outline="o"):
        """圓：描邊一圈、內部填色，下緣內側一圈壓暗當厚度。cx/cy 是圓心（可以是 .5）。"""
        inside = [[(x - cx) ** 2 + (y - cy) ** 2 <= r * r for x in range(S)] for y in range(S)]
        for y in range(S):
            for x in range(S):
                if not inside[y][x]:
                    continue
                edge = any(
                    not (0 <= nx < S and 0 <= ny < S and inside[ny][nx])
                    for nx, ny in ((x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1))
                )
                if edge:
                    self.put(x, y, outline)
                else:
                    self.put(x, y, fill)
        if shade:
            # 描邊內側、圓心以下的那一圈 = 陰影
            for y in range(S):
                for x in range(S):
                    if self.get(x, y) != fill or y <= cy:
                        continue
                    below = self.get(x, y + 1)
                    if below == outline or below == ".":
                        self.put(x, y, shade)

    def rrect(self, x0, y0, x1, y1, fill, shade=None, outline="o", radius=2):
        """圓角矩形（含 x1/y1）。"""
        def inside(x, y):
            if not (x0 <= x <= x1 and y0 <= y <= y1):
                return False
            # 四個角落用 1/4 圓修掉：落在角落方格裡的點才看離角心的距離
            cx = x0 + radius if x < x0 + radius else (x1 - radius if x > x1 - radius else None)
            cy = y0 + radius if y < y0 + radius else (y1 - radius if y > y1 - radius else None)
            if cx is None or cy is None:
                return True
            return (x - cx) ** 2 + (y - cy) ** 2 <= (radius + 0.5) ** 2
        for y in range(S):
            for x in range(S):
                if not inside(x, y):
                    continue
                edge = any(not inside(nx, ny) for nx, ny in ((x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1)))
                self.put(x, y, outline if edge else fill)
        if shade:
            for y in range(S):
                for x in range(S):
                    if self.get(x, y) == fill and self.get(x, y + 1) == outline:
                        self.put(x, y, shade)

    # ---- 字與箭頭 ----

    def glyph(self, font, ch, x, y, color):
        for dy, row in enumerate(font[ch]):
            for dx, c in enumerate(row):
                if c == "#":
                    self.put(x + dx, y + dy, color)

    def text3(self, s, cx, cy, color):
        """3x5 字串置中在 (cx, cy)（cx/cy 是中心像素）。"""
        w = len(s) * 4 - 1
        x = cx - w // 2
        for ch in s:
            self.glyph(FONT3, ch, x, cy - 2, color)
            x += 4

    def arrow(self, direction, x, y, color):
        """三角形箭頭，x/y 是尖端。up/down 3 寬 2 高，left/right 2 寬 3 高。"""
        if direction == "up":
            self.put(x, y, color); self.put(x - 1, y + 1, color); self.put(x, y + 1, color); self.put(x + 1, y + 1, color)
        elif direction == "down":
            self.put(x, y, color); self.put(x - 1, y - 1, color); self.put(x, y - 1, color); self.put(x + 1, y - 1, color)
        elif direction == "left":
            self.put(x, y, color); self.put(x + 1, y - 1, color); self.put(x + 1, y, color); self.put(x + 1, y + 1, color)
        elif direction == "right":
            self.put(x, y, color); self.put(x - 1, y - 1, color); self.put(x - 1, y, color); self.put(x - 1, y + 1, color)


# ==========================================
# 每一顆鍵
# ==========================================

def face(letter, fill, shade, ink):
    c = Cell()
    c.disc(7.5, 7.5, 7.5, fill, shade)
    c.glyph(FONT5, letter, 5, 4, ink)
    return c


def bumper(label):
    c = Cell()
    c.rrect(0, 4, 15, 12, "g", "d", radius=2)
    c.text3(label, 8, 8, "o")
    return c


def trigger(label):
    c = Cell()
    c.rrect(2, 0, 13, 14, "g", "d", radius=3)
    c.text3(label, 8, 8, "o")
    return c


def stick_press(label):
    """按下搖桿：搖桿頂視圖 + 字，底下兩道短線表示往下壓。"""
    # 【縮一圈】(2026-09-22) 原本 r 6.5 的圓頂到第 0 列、底下的短線貼到第 15 列，
    # 放大之後看起來像撐出格子外。圓縮到 r 5.5、整體留一圈邊，短線也往內收。
    c = Cell()
    c.disc(7.5, 6.5, 5.5, "g", "d")
    c.text3(label, 8, 6, "o")
    for x in (5, 6, 9, 10):
        c.put(x, 14, "o")
    return c


def stick(label, arrows):
    """搖桿方向：深灰小圓蘑菇頭＋亮白字，外面指定方向的箭頭（避免黑字貼邊形成 2×2 描邊或孤立陰影）。"""
    c = Cell()
    c.disc(7.5, 7.5, 4.5, "s")
    if label:
        c.text3(label, 8, 7, "w")
    # 箭頭是白的、貼在透明底上，_outline_arrow 會補一圈描邊，淺色介面上才看得到
    if "up" in arrows:
        _outline_arrow(c, "up", 7, 0)
    if "down" in arrows:
        c.arrow("down", 7, 15, "w"); _outline_arrow(c, "down", 7, 15)
    if "left" in arrows:
        c.arrow("left", 0, 7, "w"); _outline_arrow(c, "left", 0, 7)
    if "right" in arrows:
        c.arrow("right", 15, 7, "w"); _outline_arrow(c, "right", 15, 7)
    return c


def _outline_arrow(c, direction, x, y):
    """箭頭（白）貼在透明底上會跟淺色介面糊在一起，四周補一圈描邊。"""
    pts = []
    if direction == "up":
        pts = [(x, y), (x - 1, y + 1), (x, y + 1), (x + 1, y + 1)]
    elif direction == "down":
        pts = [(x, y), (x - 1, y - 1), (x, y - 1), (x + 1, y - 1)]
    elif direction == "left":
        pts = [(x, y), (x + 1, y - 1), (x + 1, y), (x + 1, y + 1)]
    elif direction == "right":
        pts = [(x, y), (x - 1, y - 1), (x - 1, y), (x - 1, y + 1)]
    for px, py in pts:
        c.put(px, py, "w")
    ring = set()
    for px, py in pts:
        for nx, ny in ((px - 1, py), (px + 1, py), (px, py - 1), (px, py + 1)):
            if (nx, ny) not in pts and c.get(nx, ny) == ".":
                ring.add((nx, ny))
    for px, py in ring:
        c.put(px, py, "o")


def dpad():
    c = Cell()
    # 十字：兩條 5 寬的臂
    for y in range(S):
        for x in range(S):
            in_v = 5 <= x <= 10 and 0 <= y <= 15
            in_h = 0 <= x <= 15 and 5 <= y <= 10
            if in_v or in_h:
                c.put(x, y, "g")
    # 描邊
    for y in range(S):
        for x in range(S):
            if c.get(x, y) != "g":
                continue
            if any(c.get(nx, ny) == "." for nx, ny in ((x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1))) \
               or x in (0, 15) or y in (0, 15):
                c.put(x, y, "o")
    # 中央的四個方向 1px 箭頭（單層折角，避免描邊色疊成 2×2）
    for x, y in ((7, 2), (8, 2), (6, 3), (9, 3)):
        c.put(x, y, "o")
    for x, y in ((6, 12), (9, 12), (7, 13), (8, 13)):
        c.put(x, y, "o")
    for x, y in ((2, 7), (2, 8), (3, 6), (3, 9)):
        c.put(x, y, "o")
    for x, y in ((13, 7), (13, 8), (12, 6), (12, 9)):
        c.put(x, y, "o")
    return c


def start():
    """≡ 三條線（Xbox 的 Menu 鍵）。"""
    c = Cell()
    c.disc(7.5, 7.5, 7.5, "g", "d")
    for y in (5, 8, 11):
        for x in range(5, 11):
            c.put(x, y, "o")
    return c


def select():
    """兩個疊在一起的小方框（Xbox 的 View 鍵）。"""
    c = Cell()
    c.disc(7.5, 7.5, 7.5, "g", "d")
    for x in range(4, 10):
        c.put(x, 4, "o"); c.put(x, 9, "o")
    for y in range(4, 10):
        c.put(4, y, "o"); c.put(9, y, "o")
    # 第二個方框 7..11，只畫露在第一個框外面的那一段
    for x in range(7, 12):
        for y in range(7, 12):
            on_edge = x in (7, 11) or y in (7, 11)
            if on_edge and not (4 <= x <= 9 and 4 <= y <= 9):
                c.put(x, y, "o")
    return c


# ---- PlayStation（wx-t487）：底座沿用上面幾種，只換字與符號 ----

def ps_face(sym, fill, shade):
    """PS 面鈕：跟 Xbox 面鈕同一個圓，字換成 ✕○□△（白）。顏色照 PS 的習慣：✕ 藍、○ 紅、□ 粉、△ 綠。"""
    c = Cell()
    c.disc(7.5, 7.5, 7.5, fill, shade)
    c.glyph(SYM7, sym, 4, 4, "w")
    return c


def ps_stick_press(label):
    """L3／R3：兩個字放不進 stick_press 那個 r 5.5 的小圓（會貼到描邊），改用 r 6.5 置中、不畫底下的短線。
    圓仍比面鈕（r 7.5）小一圈，上下各留 1 列。"""
    c = Cell()
    c.disc(7.5, 7.5, 6.5, "g", "d")
    c.text3(label, 8, 7, "o")
    return c


def ps_pill(mark):
    """OPTIONS／SHARE／CREATE：PS 手把上那兩顆是細長的小鈕，畫成直的膠囊（跟 Xbox 的圓形 START／SELECT 分得開）。"""
    c = Cell()
    c.rrect(3, 1, 11, 14, "g", "d", radius=3)   # 9 寬：內部 4..10，中線 x 7 正好置中
    if mark == "options":        # ≡
        for y in (4, 7, 10):
            for x in range(5, 10):
                c.put(x, y, "o")
    elif mark == "share":        # ↑（DUALSHOCK 4 的 SHARE）
        c.arrow("up", 7, 4, "o")
        for y in range(6, 12):
            c.put(7, y, "o")
    elif mark == "create":       # 三道光（DualSense 的 CREATE）
        for y in range(4, 11):
            c.put(7, y, "o")
        # 兩側斜線每 2 列走 1 欄，最後一階斜接到中線（不並排，免得描邊色疊成 2x2）
        for x, y in ((5, 4), (5, 5), (6, 6), (9, 4), (9, 5), (8, 6)):
            c.put(x, y, "o")
    return c


ORDER = [
    ("A", lambda: face("A", "a", "A", "w")),
    ("B", lambda: face("B", "b", "B", "w")),
    ("X", lambda: face("X", "x", "X", "w")),
    ("Y", lambda: face("Y", "y", "Y", "o")),
    ("LB", lambda: bumper("LB")),
    ("RB", lambda: bumper("RB")),
    ("LT", lambda: trigger("LT")),
    ("RT", lambda: trigger("RT")),
    ("LS", lambda: stick_press("L")),
    ("RS", lambda: stick_press("R")),
    ("START", start),
    ("SELECT", select),
    ("DPAD", dpad),
    ("STICK_L", lambda: stick("L", ("up", "down", "left", "right"))),
    ("STICK_R", lambda: stick("R", ())),
    ("STICK_R_LR", lambda: stick("R", ("left", "right"))),
    ("STICK_R_UD", lambda: stick("R", ("up", "down"))),
    ("STICK_R_UP", lambda: stick("R", ("up",))),
    ("STICK_R_DOWN", lambda: stick("R", ("down",))),
    ("STICK_R_LEFT", lambda: stick("R", ("left",))),
    ("STICK_R_RIGHT", lambda: stick("R", ("right",))),
    # PlayStation（wx-t487）。搖桿方向、十字鍵兩邊共用上面那幾格；KeyGlyph.Of 依目前手把挑
    ("PS_CROSS", lambda: ps_face("CROSS", "x", "X")),
    ("PS_CIRCLE", lambda: ps_face("CIRCLE", "b", "B")),
    ("PS_SQUARE", lambda: ps_face("SQUARE", "p", "P")),
    ("PS_TRIANGLE", lambda: ps_face("TRIANGLE", "a", "A")),
    ("PS_L1", lambda: bumper("L1")),
    ("PS_R1", lambda: bumper("R1")),
    ("PS_L2", lambda: trigger("L2")),
    ("PS_R2", lambda: trigger("R2")),
    ("PS_L3", lambda: ps_stick_press("L3")),
    ("PS_R3", lambda: ps_stick_press("R3")),
    ("PS_OPTIONS", lambda: ps_pill("options")),
    ("PS_SHARE", lambda: ps_pill("share")),
    ("PS_CREATE", lambda: ps_pill("create")),
]


def build():
    icons = []
    for name, fn in ORDER:
        rows = fn().rows()
        assert len(rows) == S and all(len(r) == S for r in rows), name
        icons.append((name, rows))
    return icons


def render_sheet(icons):
    img = Image.new("RGBA", (S * len(icons), S), (0, 0, 0, 0))
    px = img.load()
    for k, (_, rows) in enumerate(icons):
        ox = k * S
        for y, row in enumerate(rows):
            for x, ch in enumerate(row):
                col = PAL[ch]
                if col is not None:
                    px[ox + x, y] = col
    return img


def render_preview(sheet, icons, scale=8):
    gap = 4
    cell = S * scale
    w = len(icons) * (cell + gap) - gap
    prev = Image.new("RGBA", (w, cell), (40, 44, 52, 255))
    for k in range(len(icons)):
        tile = sheet.crop((k * S, 0, (k + 1) * S, S))
        big = tile.resize((cell, cell), Image.NEAREST)
        prev.paste(big, (k * (cell + gap), 0), big)
    return prev


def write_lua(icons):
    lines = [
        "-- 由 gen_key_icons.py 產出，不要手改格子。",
        "--   python ArtProject~/Aseprite/UI/gen_key_icons.py",
        "-- 若要用 Aseprite：Aseprite.exe -b --script gen_key_icons.lua",
        "local outDir = " + json.dumps(ROOT.resolve().as_posix() + "/", ensure_ascii=False),
        "local projDir = " + json.dumps(PROJ.resolve().as_posix() + "/", ensure_ascii=False),
        "local S = 16",
        "",
        "local PAL = {",
    ]
    for ch, col in PAL.items():
        if col is None:
            lines.append("  ['.'] = nil,")
        else:
            lines.append("  ['%s'] = 0x%02X%02X%02X," % (ch, col[0], col[1], col[2]))
    lines.append("}")
    lines.append("")
    lines.append("local icons = {")
    for name, rows in icons:
        lines.append('{ "%s", {' % name)
        for r in rows:
            lines.append('"%s",' % r)
        lines.append("}},")
    lines.append("}")
    lines.append("""
local spr = Sprite(S * #icons, S, ColorMode.RGB)
local img = spr.cels[1].image

for k, it in ipairs(icons) do
  local ox = (k - 1) * S
  local rows = it[2]
  for y = 1, S do
    local r = rows[y]
    for x = 1, S do
      local ch = r:sub(x, x)
      local hex = PAL[ch]
      if hex ~= nil then
        local rr = math.floor(hex / 65536) % 256
        local gg = math.floor(hex / 256) % 256
        local bb = hex % 256
        img:drawPixel(ox + x - 1, y - 1, app.pixelColor.rgba(rr, gg, bb, 255))
      end
    end
  end
end

spr:saveAs(outDir .. "KEYS.aseprite")
spr:saveCopyAs(outDir .. "KEYS.png")
spr:saveCopyAs(projDir .. "KEYS.png")
spr:close()
print("atlas " .. (S * #icons) .. "x" .. S)
""")
    (ROOT / "gen_key_icons.lua").write_text("\n".join(lines), encoding="utf-8")


# ==========================================
# Unity .meta：拿 ICON.png.meta 當範本，換 guid 與切片
# ==========================================

def sprite_id(name):
    return hashlib.md5(("KEYS/" + name).encode()).hexdigest()


def internal_id(name):
    raw = hashlib.md5(("KEYS#" + name).encode()).digest()[:4]
    return struct.unpack("<i", raw)[0]


def sprite_entry(k, name):
    return (
        "    - serializedVersion: 2\n"
        "      name: %s\n"
        "      rect:\n"
        "        serializedVersion: 2\n"
        "        x: %d\n"
        "        y: 0\n"
        "        width: 16\n"
        "        height: 16\n"
        "      alignment: 0\n"
        "      pivot: {x: 0.5, y: 0.5}\n"
        "      border: {x: 0, y: 0, z: 0, w: 0}\n"
        "      customData: \n"
        "      outline: []\n"
        "      physicsShape: []\n"
        "      tessellationDetail: 0\n"
        "      bones: []\n"
        "      spriteID: %s\n"
        "      internalID: %d\n"
        "      vertices: []\n"
        "      indices: \n"
        "      edges: []\n"
        "      weights: []\n" % (name, k * S, sprite_id(name), internal_id(name))
    )


def ensure_slices(icons):
    """meta 已經在：缺的切片補在最後（照 ORDER 的格位，id 由名字算，跟 write_meta 同一套），
    nameFileIdTable 也接在最後。既有的切片與其他設定一個字都不動（wx-t487；跟 gen_inter_icons.py 同一個做法）。
    已經有的切片格位跟 ORDER 對不上就停下來 —— 那代表有人重排了 ORDER，重排會讓已匯入的 rect 全錯。"""
    meta_path = PROJ / (ATLAS + ".png.meta")
    t = meta_path.read_text(encoding="utf-8")
    nl = "\r\n" if "\r\n" in t else "\n"
    t = t.replace("\r\n", "\n")
    pos_by_name = {name: (k * S, 0, S, S) for k, (name, _) in enumerate(icons)}

    def repl_rect(m):
        name = m.group(1)
        if name not in pos_by_name:
            return m.group(0)
        rx, ry, rw, rh = pos_by_name[name]
        return (
            "      name: %s\n"
            "      rect:\n"
            "        serializedVersion: 2\n"
            "        x: %d\n"
            "        y: %d\n"
            "        width: %d\n"
            "        height: %d\n" % (name, rx, ry, rw, rh)
        )

    t = re.sub(
        r"      name: (\S+)\n"
        r"      rect:\n"
        r"        serializedVersion: 2\n"
        r"        x: -?\d+\n"
        r"        y: -?\d+\n"
        r"        width: \d+\n"
        r"        height: \d+\n",
        repl_rect,
        t,
    )
    have = dict(zip(re.findall(r"^      name: (\S+)$", t, re.M),
                    (int(v) for v in re.findall(r"^        x: (-?\d+)$", t, re.M))))
    used = set(int(v) for v in re.findall(r"^      internalID: (-?\d+)$", t, re.M))
    added = []
    for k, (name, _) in enumerate(icons):
        if name in have:
            assert have[name] == k * S, "%s 在 meta 是 x=%d、ORDER 是 x=%d：不要重排 ORDER" % (name, have[name], k * S)
            continue
        iid = internal_id(name)
        assert iid not in used and iid != 0, "internalID 撞了：" + name
        used.add(iid)
        last = list(re.finditer(r"^    - serializedVersion: 2\n      name: \S+\n(?:      .*\n|        .*\n)*?      weights: \[\]\n", t, re.M))[-1]
        t = t[:last.end()] + sprite_entry(k, name) + t[last.end():]
        t = re.sub(r"(    nameFileIdTable:\n(?:      \S+: -?\d+\n)*)", lambda m: m.group(1) + "      %s: %d\n" % (name, iid), t, count=1)
        added.append(name)
    meta_path.write_bytes(t.replace("\n", nl).encode("utf-8"))
    return added


def write_meta(icons):
    """第一次產（meta 還不存在）才用 ICON.png.meta 當範本整份寫；之後一律走 ensure_slices 只補新切片。"""
    meta_path = PROJ / (ATLAS + ".png.meta")
    if meta_path.exists():
        guid = re.search(r"^guid: (\w+)", meta_path.read_text(encoding="utf-8"), re.M).group(1)
        added = ensure_slices(icons)
        if added:
            print("  KEYS.png.meta 補切片：" + " ".join(added))
        return guid

    template = (PROJ / "ICON.png.meta").read_text(encoding="utf-8")
    guid = hashlib.md5(("BMC.UI.KEYS.png").encode()).hexdigest()
    entries = [sprite_entry(k, name) for k, (name, _) in enumerate(icons)]
    table = "".join("      %s: %d\n" % (n, internal_id(n)) for n, _ in sorted(icons))

    out = re.sub(r"^guid: \w+", "guid: " + guid, template, count=1, flags=re.M)
    out = re.sub(r"    sprites:\n(?:    - serializedVersion: 2\n(?:      .*\n)+)+",
                 "    sprites:\n" + "".join(entries), out, count=1)
    out = re.sub(r"    nameFileIdTable:\n(?:      .*\n)+", "    nameFileIdTable:\n" + table, out, count=1)
    meta_path.write_text(out, encoding="utf-8", newline="\n")
    return guid


def run_aseprite():
    """跑剛寫好的 lua：.aseprite 原檔跟著更新，兩份 KEYS.png 也換成 Aseprite 存的位元組
    （PIL 存的像素一樣、壓縮不同；從 lua 出才能逐位元組重現既有的圖集）。沒裝 Aseprite 就留 PIL 那份。"""
    if ASEPRITE is None:
        print("  沒有 Aseprite，KEYS.aseprite 沒更新（PNG 是 PIL 存的）")
        return
    import subprocess
    r = subprocess.run([str(ASEPRITE), "-b", "--script", str(ROOT / "gen_key_icons.lua")], capture_output=True, text=True)
    if r.returncode != 0:
        raise RuntimeError("aseprite failed:\n%s%s" % (r.stdout, r.stderr))


def main():
    parser = argparse.ArgumentParser(description="Generate the KEYS gamepad atlas.")
    parser.add_argument("--source-dir", type=Path, required=True)
    parser.add_argument("--sprites-dir", type=Path, required=True)
    parser.add_argument("--palette", type=Path, required=True)
    parser.add_argument("--aseprite", type=Path)
    args = parser.parse_args()
    global ROOT, PROJ, PAL, ASEPRITE
    ROOT, PROJ, ASEPRITE = args.source_dir, args.sprites_dir, args.aseprite
    palette = json.loads(args.palette.read_text(encoding="utf-8"))
    PAL = {key: tuple(rgba) if rgba is not None else None for key, rgba in palette.items()}
    ROOT.mkdir(parents=True, exist_ok=True)
    icons = build()
    sheet = render_sheet(icons)
    sheet.save(ROOT / (ATLAS + ".png"))
    PROJ.mkdir(parents=True, exist_ok=True)
    sheet.save(PROJ / (ATLAS + ".png"))
    render_preview(sheet, icons).save(ROOT / (ATLAS + "_preview.png"))
    write_lua(icons)
    run_aseprite()
    guid = write_meta(icons)
    print("atlas %dx%d n=%d guid=%s" % (sheet.size[0], sheet.size[1], len(icons), guid))
    print(" ".join(n for n, _ in icons))


if __name__ == "__main__":
    main()
