# -*- coding: utf-8 -*-
"""檢查分層換裝那些圖的 .meta，該修的直接修。

export.bat 匯完圖就跑這一支。會匯出新檔案的流程一定要接這個檢查 ——
.meta 是 Unity 產的、不是 Aseprite 產的，匯出流程本身看不到它出了什麼問題。

## 為什麼要管壓縮

Sprite/Skin|Vehicle|Equip 底下的圖會被 AtomSpritePlayer 用 Graphics.CopyTexture
疊成 Texture2DArray。CopyTexture 是逐位元組搬的，來源與目的的格式必須完全一樣，
而陣列是照 0_EMPTY（RGBA32，4 bytes/px）建的。

.meta 的 textureFormat 是 -1（自動），只要 DefaultTexturePlatform 的
textureCompression 不是 0，Unity 就會選 DXT5（1 byte/px），然後丟一串原生堆疊：

    Graphics.CopyTexture called with mismatching data size
    (src (128x128 with format 101 -> 16384 bytes) dst (... format 8 -> 65536 bytes))

訊息裡沒有檔名，看不出是哪一張、更看不出問題在 .meta —— 所以要在這裡擋。
（2026-09-06：HOLD/IDLE_HOLD/JUMP 搬進分層系統時 36 張全中。）

## 為什麼要管子圖名稱

複製既有 .meta 當範本時，裡面的 sprite 子圖名稱會跟著來源走
（HEAD_HOLD_1.png 裡寫著 HEAD_IDLE_1_0）。這些圖是當 Texture2D 載的、
子圖目前沒有人用，但留著遲早會有人照名字去找而找錯檔案。

internalID 不動 —— 那是 asset 內部的區域 id，不同檔案之間本來就可以重複。

## 為什麼要管頭髮原色

頭髮換色是 shader 把 HAIR_ 圖層裡的三個原色（本色／暗部／亮部）換掉，所以兩件事一定要成立：
  * **其他部位不能出現頭髮原色** —— 出現了就會被當成頭髮一起換色（報錯）
  * **頭髮圖只能有原色**（外框 #202020 例外）—— 其他顏色的像素不會跟著換色（警告）
原色改了要連 Sprite Skin Shader Graph、AtomSpritePlayer 一起改。
"""
import io, os, re, struct, sys, collections

sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding='utf-8')

HERE = os.path.dirname(os.path.abspath(__file__))
# 專案根：BMC_PROJECT 或 --root；舊版「腳本在 ArtProject~ 底下」不再適用（框架 Tools~）
def _project_root():
    for i, a in enumerate(sys.argv[1:], 1):
        if a == '--root' and i + 1 < len(sys.argv):
            return os.path.abspath(sys.argv[i + 1])
        if a.startswith('--root='):
            return os.path.abspath(a.split('=', 1)[1])
    env = os.environ.get('BMC_PROJECT')
    if env:
        return os.path.abspath(env)
    raise SystemExit('check_sprite_meta.py 需要 --root <專案根> 或環境變數 BMC_PROJECT')


ROOT = _project_root()
SPRITE = os.path.join(ROOT, 'Assets', 'yoo', 'DefaultPackage', 'Sprite')
# 分層換裝的部位。這幾個資料夾底下的圖一律會被疊成 Texture2DArray。
LAYERED = ['Skin', 'Vehicle', 'Equip']


def goes_into_array(png):
    """這張圖會不會被 Graphics.CopyTexture 疊進 Texture2DArray。

    兩種都算：分層換裝的部位，以及**任何 128x128 的圖** —— 那個尺寸就是
    「4 朝向 x 4 幀」的動作圖(見 AtomSpritePlayer 用 0_EMPTY 決定陣列規格)，
    怪物與角色的 {prefabId}_{動作}.png 全是這個尺寸。
    32x32 的 _NONE 圖示是走 UI 的，壓縮開著是刻意的，不掃。
    """
    top = os.path.relpath(png, SPRITE).split(os.sep)[0]
    if top in LAYERED:
        return True
    with io.open(png, 'rb') as fp:
        head = fp.read(24)
    return head[1:4] == b'PNG' and struct.unpack('>II', head[16:24]) == (128, 128)

DEFAULT_BLOCK = re.compile(
    r'  - serializedVersion: \d+\r?\n    buildTarget: DefaultTexturePlatform.*?'
    r'forceMaximumCompressionQuality_BC6H_BC7: \d+\r?\n', re.S)

fixed, errors, warnings = [], [], []

# 頭髮原色（本色、暗部、亮部）。容差對齊 shader 的 distance < 0.02（0～1），換成 0～255 約 5
HAIR_KEYS = [(0x5B, 0x3F, 0x39), (0x3B, 0x29, 0x27), (0x7B, 0x5A, 0x4F)]
HAIR_ALLOWED_EXTRA = [(0x20, 0x20, 0x20)]
HAIR_TOLERANCE = 0.02 * 255
# 衣服染色鍵（wx-t93，wiki design/dye〈延伸點〉；wx-t563 上下分開）：上衣洋紅、下著黃綠，各本色／暗部／亮部；其他部位都不能用
CLOTH_KEYS = [(0xBF, 0x56, 0xA5), (0x82, 0x37, 0x6F), (0xE5, 0x9A, 0xD3)]
PANTS_KEYS = [(0xA5, 0xBF, 0x56), (0x6F, 0x82, 0x37), (0xD3, 0xE5, 0x9A)]


def near(c, keys):
    return any(sum((a - b) ** 2 for a, b in zip(c, k)) ** 0.5 < HAIR_TOLERANCE for k in keys)


def check_hair_colors():
    try:
        from PIL import Image
    except ImportError:
        warnings.append('沒有 PIL，略過頭髮原色與衣服染色鍵檢查（pip install pillow）')
        return
    for top in LAYERED:
        base = os.path.join(SPRITE, top)
        for root, _, files in os.walk(base):
            for f in files:
                if not f.endswith('.png'):
                    continue
                p = os.path.join(root, f)
                rel = os.path.relpath(p, ROOT)
                img = Image.open(p).convert('RGBA')
                pixels = img.get_flattened_data() if hasattr(img, 'get_flattened_data') else img.getdata()
                colors = set(px[:3] for px in pixels if px[3] > 0)
                if f.startswith('HAIR_'):
                    stray = [c for c in colors if not near(c, HAIR_KEYS) and c not in HAIR_ALLOWED_EXTRA]
                    if stray:
                        warnings.append('%s 有 %d 種非原色的顏色，那些像素不會跟著換色：%s' % (
                            rel, len(stray), ' '.join('#%02X%02X%02X' % c for c in sorted(stray)[:4])))
                else:
                    hit = [c for c in colors if near(c, HAIR_KEYS)]
                    if hit:
                        errors.append('%s 用到頭髮原色，會被當成頭髮一起換色：%s' % (
                            rel, ' '.join('#%02X%02X%02X' % c for c in hit)))
                for prefixes, keys, what in ((('CLOTH_',), CLOTH_KEYS, '上衣'), (('PANTS_',), PANTS_KEYS, '下著')):
                    if f.startswith(prefixes):
                        continue
                    hit = [c for c in colors if near(c, keys)]
                    if hit:
                        errors.append('%s 用到%s染色鍵，會被當成%s一起染：%s' % (
                            rel, what, what, ' '.join('#%02X%02X%02X' % c for c in hit)))


for root, _, files in os.walk(SPRITE):
    for f in sorted(files):
        if not f.endswith('.png'):
            continue
        png = os.path.join(root, f)
        if not goes_into_array(png):
            continue
        meta = png + '.meta'
        rel = os.path.relpath(png, SPRITE)
        if not os.path.exists(meta):
            # 這個沒辦法自動補：要挑哪一份當範本是有意義的決定
            errors.append('%s 沒有 .meta —— 從同資料夾既有的複製一份再換 guid' % rel)
            continue

        raw = io.open(meta, 'rb').read()
        t = raw.decode('utf-8')
        stem = f[:-4]
        what = []

        def unpack(m):
            blk = m.group(0)
            if re.search(r'textureCompression: [^0]', blk):
                what.append('關掉壓縮')
                return re.sub(r'textureCompression: \d+', 'textureCompression: 0', blk)
            return blk

        t = DEFAULT_BLOCK.sub(unpack, t, count=1)

        wrong = [n for n in re.findall(r'(?:name|second): ([A-Za-z_]+_\d+_\d+)\b', t)
                 if not n.startswith(stem + '_')]
        if wrong:
            t = re.sub(r'((?:name|second): )[A-Za-z_]+_\d+_(\d+)\b',
                       lambda m: m.group(1) + stem + '_' + m.group(2), t)
            what.append('子圖名 %d 處' % len(wrong))

        if what:
            # 【原封不動地寫回】meta 是 CRLF，用文字模式開會被平台換行改掉
            io.open(meta, 'wb').write(t.encode('utf-8'))
            fixed.append((rel, '、'.join(what)))

# guid 撞號要掃全專案，不能只掃這幾個資料夾 —— 撞到的另一頭往往在別處
guids = collections.defaultdict(list)
for root, _, files in os.walk(os.path.join(ROOT, 'Assets')):
    for f in files:
        if not f.endswith('.meta'):
            continue
        p = os.path.join(root, f)
        try:
            head = io.open(p, encoding='utf-8', errors='ignore').read(200)
        except OSError:
            continue
        m = re.search(r'guid: ([0-9a-f]{32})', head)
        if m:
            guids[m.group(1)].append(os.path.relpath(p, ROOT))
for g, ps in guids.items():
    if len(ps) > 1:
        errors.append('guid %s 撞號：%s' % (g, '、'.join(ps)))

check_hair_colors()

for rel, what in fixed:
    print('  修正 %-46s %s' % (rel, what))
for w in warnings:
    print('  ?? ' + w)
for e in errors:
    print('  !! ' + e)
if not fixed and not errors:
    print('  meta 檢查通過' + ('（有警告，見上）' if warnings else ''))
sys.exit(1 if errors else 0)
