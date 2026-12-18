# -*- coding: utf-8 -*-
"""小動畫（全螢幕逐幀切換）轉像素幀。規格見 wiki art/art_cutscene，步驟見 skill meowsiege-cutscene-animation。

每一幀都是一張完整、不透明的橫式原圖，全部用同一組 build_plate 參數縮成正式解析度（預設 146×82，跟遊戲立繪同密度），
再輸出播放預覽 GIF、manifest.json 與 report.json。不拆層、不在執行期合成。

用法（專案根目錄）：
  python ArtProject~/Aseprite/PLAYER/build_cutscene.py --src <原圖資料夾> --out <輸出資料夾> --name wakeup
      [--size 146x82] [--beats "00:1000,01:650,..."] [--opts '{"colors": 40}'] [--scale 10]
--src 資料夾裡要有 manifest.json（frames[].id／file，可選 hold_of、crop:[x0,y0,x1,y1]、patch；沒有 file 而有 base 的是衍生幀；beats[]：{frame, ms}），或直接放 <任意名>_NN.png。
manifest 最上層可寫 opts（轉換參數，例 {"bg_split": true, "ink_max": 40}）：存在原圖資料夾，誰重跑結果都一樣；--opts 只用來臨時試，會蓋過 manifest。
轉換有快取（D:/BMC/AI/Game001Temp/cutscene_cache，或環境變數 CUTSCENE_CACHE）：原圖內容、參數、工具程式都沒變就直接沿用，
只改毫秒、音效時幾秒就重跑完；--no-cache 關掉。
crop＝這一幀從原圖取景的範圍（16:9、至少成品 8 倍），每幀不同就是鏡頭推拉；成品像素大小不變。
--beats 沒給就用原圖 manifest 的 beats；都沒有就每幀 500 ms（2 FPS）各播一次。
"""
import argparse, glob, hashlib, json, os, re, sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.dirname(HERE))
import build_plate as bp  # noqa: E402
import cutscene_camera as cc  # noqa: E402
from PIL import Image  # noqa: E402

DEFAULT_SIZE = (146, 82)
DEFAULT_OPTS = {'colors': 40, 'bg_colors': 16, 'bg_split': False}   # 全畫面：人物與背景不分開抽色
BIG = {}                  # (原圖, 取景倍率) → 整張轉好的大像素圖；平移幀從這裡切窗
PATCHES = {}              # frames[].patch：成品尺寸的透明 PNG，不透明的格蓋到轉好的幀上（手改像素，重轉不會被洗掉）
SEGMENTS = {}             # 分支：段落名 → beats；ROUTES：路線名 → {segments, outcome, reversal}（見 wiki〈分支與逆轉〉）
ROUTES = {}
PARALLAX = []             # 多層視差捲動：manifest 的 parallax[]，每組自動生成 id_prefix00、01…（見 wiki art_cutscene_tools）
FRAME_META = {}           # 原圖 manifest 的 frames（鏡頭檢查用：file、crop、base）
FXS = {}                  # frames[].fx：成品上直接畫的後製特效（見 draw_fx）
FX_BASE = ''              # 原圖資料夾：light 的 emissive 遮罩相對路徑由此解析
DERIVED = []              # frames[] 沒有 file、有 base：拿 base 幀的成品＋patch 衍生新幀（眨眼、張嘴、抖一下）
MAN_OPTS = {}             # 原圖 manifest 的 opts（轉換參數）
CACHE_DIR = os.environ.get('CUTSCENE_CACHE', 'D:/BMC/AI/Game001Temp/cutscene_cache')
CROPS = {}                # 原圖 manifest 的 frames[].crop：[x0, y0, x1, y1]（原圖像素），取景範圍不同＝鏡頭推拉
CAMERAS = {}              # opt-in native-source camera groups; regular crops retain the 8x rule
STATIC_DIFF_MAX = 0.02    # 標成 hold 的幀（只換天色／小區域）跟基準幀的差異上限（佔全畫面比例）


INK, WHITE, PAPER, YELLOW = (32, 32, 32, 255), (255, 255, 255, 255), (255, 252, 235, 255), (255, 214, 92, 255)
SPARK = {'s': 1, 'm': 2, 'l': 3}


def draw_fx(im, fx):
    """後製特效，畫在成品像素上（1 px、整數座標、只用固定色）。規格見 wiki art_cutscene〈後製特效〉。
    flash：整張換成紙白底＋原本的墨線（衝擊閃白，只放 1 拍 40 ms）。
    letterbox／shine／silhouette／fade／shift：寬銀幕黑邊、標誌斜光、剪影、淡入淡出、整張錯開（下頓、震動）（見 wiki art_cutscene_tools）。
    light：環境色＋點光源逐像素乘色（見 cutscene_light；不做調色盤吸附）。
    sparkle：{x, y, size: s/m/l}，四角星，白芯黃臂；l 加斜角四點。"""
    import cutscene_light as cl
    im = im.convert('RGBA'); W_, H_ = im.size; px = im.load()
    for e in fx:
        kind = e['type'] if isinstance(e, dict) else e
        if kind == 'light':
            # 環境色＋點光源：亮度量化成階、乘回原色；emissive 遮罩內不乘環境色
            em = None
            mask = e.get('emissive')
            if mask:
                mpath = mask if os.path.isabs(mask) else os.path.join(FX_BASE or '.', mask)
                if os.path.isfile(mpath):
                    em = cl.load_emissive_mask(mpath, (W_, H_))
                    if em is None:
                        print('WARN light emissive 尺寸不符，略過：', mpath)
                else:
                    print('WARN light emissive 找不到：', mpath)
            im = cl.apply_point_lights(
                im,
                ambient=e.get('ambient', cl.DEFAULT_AMBIENT),
                lights=e.get('lights') or [],
                steps=int(e.get('steps', cl.DEFAULT_STEPS)),
                pow_=float(e.get('pow', cl.DEFAULT_POW)),
                yscale=float(e.get('yscale', cl.DEFAULT_YSCALE)),
                emissive=em,
            )
            px = im.load()
        elif kind == 'flash':
            for y in range(H_):
                for x in range(W_):
                    r, g, b, _ = px[x, y]
                    px[x, y] = INK if abs(r - 32) + abs(g - 32) + abs(b - 32) < 30 else PAPER
        elif kind == 'sparkle':
            cx, cy, r = e['x'], e['y'], SPARK[e.get('size', 'm')]
            pts = [(cx + d * s, cy) for s in (1, -1) for d in range(1, r + 1)] + [(cx, cy + d * s) for s in (1, -1) for d in range(1, r + 1)]
            if r >= 3:
                pts += [(cx + 1, cy + 1), (cx - 1, cy - 1), (cx + 1, cy - 1), (cx - 1, cy + 1)]
            for (x, y) in pts + [(cx, cy)]:
                if 0 <= x < W_ and 0 <= y < H_:
                    px[x, y] = WHITE if max(abs(x - cx), abs(y - cy)) <= (1 if r >= 2 else 0) else YELLOW
        elif kind == 'focus':
            # 集中線：從畫面外緣往焦點畫 1 px 白線，焦點周圍留 clear 半徑；角度用 seed 固定，每拍換 seed 就換一組
            import math, random
            cx, cy, clear = e['x'], e['y'], e.get('clear', 20)
            rnd = random.Random(e.get('seed', 1)); n = min(12, e.get('lines', 10))
            for k in range(n):
                ang = (k + rnd.uniform(-0.3, 0.3)) * 2 * math.pi / n
                L = rnd.uniform(10, 30)                        # 從畫面邊緣往內畫 L 格
                far = max(W_, H_) * 2
                for s in range(int(far)):
                    x = cx + math.cos(ang) * (far - s); y = cy + math.sin(ang) * (far - s)
                    d = math.hypot(x - cx, y - cy)
                    xi, yi = int(round(x)), int(round(y))
                    if 0 <= xi < W_ and 0 <= yi < H_ and d >= clear and (min(xi, W_ - 1 - xi, yi, H_ - 1 - yi) < L):
                        px[xi, yi] = WHITE
        elif kind == 'dots':
            # 粒子（水花、塵土）：[[x, y], ...]，size 1 或 2 px（預設 2）；e['color'] 'light'＝淺藍白、'dark'＝最後一拍的暗色
            col = {'light': (232, 244, 255, 255), 'dark': (120, 170, 200, 255)}[e.get('color', 'light')]
            sz = e.get('size', 2)                           # 1 或 2 px 的方塊粒子
            for x, y in e['pts']:
                for dx in range(sz):
                    for dy in range(sz):
                        if 0 <= x + dx < W_ and 0 <= y + dy < H_:
                            px[x + dx, y + dy] = col
        elif kind == 'letterbox':
            # 上下黑邊（寬銀幕）：h＝每邊幾 px
            hh = e.get('h', 10)
            for y in list(range(hh)) + list(range(H_ - hh, H_)):
                for x in range(W_):
                    px[x, y] = (0, 0, 0, 255)
        elif kind == 'shine':
            # 斜光：在 rect [x0,y0,x1,y1] 內，沿「x＋y」方向的一條斜帶塗白；pos 0～1 是斜帶走到哪
            # 只塗 rect 裡「不是墨線、也不是 rect 左上角那個底色」的格（標誌本體），寬 width px
            x0, y0, x1, y1 = e['rect']; wdt = e.get('width', 3)
            bg = px[x0, y0][:3]
            span = (x1 - x0) + (y1 - y0) + wdt
            c = x0 + y0 - wdt + e['pos'] * span
            for y in range(y0, y1):
                for x in range(x0, x1):
                    q = px[x, y]
                    if c <= x + y < c + wdt and q[3] == 255 and q[:3] != bg and q[:3] != INK[:3]:
                        px[x, y] = WHITE
        elif kind == 'silhouette':
            # 剪影：除了 bg 色（預設這一幀左上角）以外的格都換成 color（預設墨黑）
            bg = tuple(e.get('bg', px[0, 0][:3])); col = tuple(e.get('color', INK[:3])) + (255,)
            for y in range(H_):
                for x in range(W_):
                    if px[x, y][:3] != bg:
                        px[x, y] = col
        elif kind == 'shift':
            # 下頓／震動：整張錯開 dx、dy px（整數，建議 1～2），露出的邊補最外一排；鏡頭檢查跟 base 同一鏡
            im = shift_image(im, int(e.get('dx', 0)), int(e.get('dy', 0))); px = im.load()
        elif kind == 'fade':
            # 淡入淡出：整張往 to（black／white）靠 amount（0～1），分階用，例如 0.25、0.5、0.75
            tgt = (0, 0, 0) if e.get('to', 'black') == 'black' else (255, 255, 255); k = e['amount']
            for y in range(H_):
                for x in range(W_):
                    r, g, b, a_ = px[x, y]
                    px[x, y] = (round(r + (tgt[0] - r) * k), round(g + (tgt[1] - g) * k), round(b + (tgt[2] - b) * k), a_)
    return im


POSE_CACHE = {}


def cam_at(pz, i):
    """視差組第 i 格的鏡頭位置 (x, y)。三種寫法（見 wiki art_cutscene_tools〈縱深鏡頭〉）：
    cam: [x0, x1]（只左右）；再加 cam_y: [y0, y1]（上下）；或 cam_keys: [[格, x, y], ...] 多段路徑。
    ease（預設 true）在每一段緩入緩出。"""
    n = int(pz.get('steps', 1))
    keys = pz.get('cam_keys')
    if not keys:
        c0, c1 = (pz.get('cam') or [0, 0])[:2]
        y0, y1 = (pz.get('cam_y') or [0, 0])[:2]
        keys = [[0, c0, y0], [max(1, n - 1), c1, y1]]
    keys = sorted(keys)
    if i <= keys[0][0]:
        return float(keys[0][1]), float(keys[0][2])
    for (s0, x0, y0), (s1, x1, y1) in zip(keys, keys[1:]):
        if s0 <= i <= s1:
            t = (i - s0) / max(1, s1 - s0)
            if pz.get('ease', True):
                t = t * t * (3 - 2 * t)
            return x0 + (x1 - x0) * t, y0 + (y1 - y0) * t
    return float(keys[-1][1]), float(keys[-1][2])


def layer_offset(L, i):
    """角色層第 i 格的位移 (dx, dy)：keys＝[[格, dx, dy], ...]，格與格之間線性內插，四捨五入成整數 px；
    layer 寫 ease: true 時每段緩入緩出。沒有 keys 就是 (0, 0)。"""
    keys = sorted(L.get('keys') or [[0, 0, 0]])
    if i <= keys[0][0]:
        return int(keys[0][1]), int(keys[0][2])
    for (s0, x0, y0), (s1, x1, y1) in zip(keys, keys[1:]):
        if s0 <= i <= s1:
            t = (i - s0) / max(1, s1 - s0)
            if L.get('ease'):
                t = t * t * (3 - 2 * t)
            return int(round(x0 + (x1 - x0) * t)), int(round(y0 + (y1 - y0) * t))
    return int(keys[-1][1]), int(keys[-1][2])


def layer_pose(src, L, i, default):
    """角色層第 i 格用哪張圖：poses＝[{from: 格, src: PNG}, ...]，取 from ≤ i 的最後一張；沒有就用 layer 的 src。"""
    pick = None
    for p in sorted(L.get('poses') or [], key=lambda p: p['from']):
        if p['from'] <= i:
            pick = p['src']
    if pick is None:
        return default
    path = os.path.join(src, pick)
    if path not in POSE_CACHE:
        POSE_CACHE[path] = Image.open(path).convert('RGBA')
    return POSE_CACHE[path]


def shift_image(im, dx, dy):
    """整張錯開 (dx, dy) px（下頓、震動）；露出的邊用最外一排像素補，不留黑邊。"""
    W_, H_ = im.size
    src = im.copy(); out = Image.new('RGBA', (W_, H_))
    out.paste(src, (dx, dy))
    px, sp = out.load(), src.load()
    for y in range(H_):
        for x in range(W_):
            sx, sy = min(max(x - dx, 0), W_ - 1), min(max(y - dy, 0), H_ - 1)
            if not (0 <= x - dx < W_ and 0 <= y - dy < H_):
                px[x, y] = sp[sx, sy]
    return out


def sha(path):
    with open(path, 'rb') as f:
        return hashlib.sha256(f.read()).hexdigest()


def load_frames(src):
    man = os.path.join(src, 'manifest.json')
    if os.path.exists(man):
        m = json.load(open(man, encoding='utf-8'))
        CROPS.update({f['id']: tuple(f['crop']) for f in m['frames'] if f.get('crop')})
        PATCHES.update({f['id']: os.path.join(src, f['patch']) for f in m['frames'] if f.get('patch')})
        DERIVED.extend((f['id'], f['base']) for f in m['frames'] if f.get('base') and not f.get('file'))
        FXS.update({f['id']: f['fx'] for f in m['frames'] if f.get('fx')})
        FRAME_META.update({f['id']: f for f in m['frames']})
        CAMERAS.update(m.get('cameras', {}))
        MAN_OPTS.update(m.get('opts', {}))
        if m.get('segments'):
            SEGMENTS.update(m['segments']); ROUTES.update(m.get('routes', {}))
        for pz in m.get('parallax', []):
            pz = dict(pz); pz['_src'] = src; PARALLAX.append(pz)
        return [(f['id'], os.path.join(src, f['file']), f.get('hold_of')) for f in m['frames'] if f.get('file')], m.get('beats')
    files = sorted(glob.glob(os.path.join(src, '*_[0-9][0-9].png')))
    return [(re.search(r'_(\d\d)\.png$', p).group(1), p, None) for p in files], None


def enable_cache(stats):
    """把 build_plate.preview 包一層快取：key＝輸入圖內容＋成品尺寸＋參數＋build_plate.py 本身。"""
    import shutil
    tool = sha(bp.__file__)                                  # 只認真正做轉換的 build_plate.py；改本檔的組裝、預覽不影響轉換結果
    orig = bp.preview
    os.makedirs(CACHE_DIR, exist_ok=True)

    def cached(src, out=None, opts=None):
        if out is None:
            return orig(src, out, opts)
        key = hashlib.sha256(json.dumps({'src': sha(src), 'size': [bp.PW, bp.PH], 'opts': opts, 'tool': tool},
                                        sort_keys=True).encode()).hexdigest()
        cp = os.path.join(CACHE_DIR, key + '.png')
        if os.path.exists(cp):
            shutil.copyfile(cp, out); stats['hit'] += 1
        else:
            orig(src, out, opts); shutil.copyfile(out, cp); stats['miss'] += 1
        return out
    bp.preview = cached


def parse_beats(text):
    out = []
    for part in text.split(','):
        fid, ms = part.split(':')
        out.append({'frame': fid.strip(), 'ms': int(ms)})
    return out


def diff_ratio(a, b):
    pa, pb = a.convert('RGB').tobytes(), b.convert('RGB').tobytes()
    n = len(pa) // 3
    return sum(1 for i in range(n) if pa[i * 3:i * 3 + 3] != pb[i * 3:i * 3 + 3]) / n


def main():
    sys.stdout.reconfigure(encoding='utf-8')
    ap = argparse.ArgumentParser()
    ap.add_argument('--src', required=True)
    ap.add_argument('--out', required=True)
    ap.add_argument('--name', required=True)
    ap.add_argument('--size', default='%dx%d' % DEFAULT_SIZE)
    ap.add_argument('--beats')
    ap.add_argument('--opts')
    ap.add_argument('--scale', type=int, default=10)
    ap.add_argument('--master', help='主幀 id（預設第一張）；背景鎖定拿它當基準')
    ap.add_argument('--no-lock', dest='lock', action='store_false', help='關掉背景鎖定')
    ap.add_argument('--lock-tol', type=int, default=24, help='原圖跟主幀差多少（0～255）以內算沒變')
    ap.add_argument('--no-cache', dest='cache', action='store_false', help='不用轉換快取')
    ap.add_argument('--gif-scale', type=int, default=3, help='預覽 GIF 的放大倍率（mp4 用 --scale）')
    ap.add_argument('--mp4', action='store_true', help='另輸出有聲預覽 mp4（預設不出：使用者 12/08，審片看 /cutscene 時間軸）')
    a = ap.parse_args()

    w, h = (int(v) for v in a.size.lower().split('x'))
    frames, src_beats = load_frames(a.src)
    opts = dict(DEFAULT_OPTS, **MAN_OPTS, **(json.loads(a.opts) if a.opts else {}))
    cache_stats = {'hit': 0, 'miss': 0}
    if a.cache:
        enable_cache(cache_stats)
    if not frames and not PARALLAX:
        sys.exit('找不到原圖：%s' % a.src)
    if SEGMENTS:
        beats = [b for seg in SEGMENTS.values() for b in seg]       # 檢查用：全部段落的拍子
    else:
        beats = parse_beats(a.beats) if a.beats else (src_beats or [{'frame': fid, 'ms': 500} for fid, _, _ in frames])
    os.makedirs(a.out, exist_ok=True)

    report = {'size': [w, h], 'opts': opts, 'frames': {}, 'errors': []}
    sizes = set()
    bp.PW, bp.PH = w, h
    outs = {}
    for fid, path, hold in frames:
        src_im = Image.open(path)
        sizes.add(src_im.size)
        if src_im.mode not in ('RGB',) and 'A' in src_im.getbands() and src_im.getchannel('A').getextrema()[0] < 255:
            report['errors'].append('%s 原圖有透明，原圖要整張不透明' % fid)
        out = os.path.join(a.out, '%s_%s.png' % (a.name, fid))
        crop = CROPS.get(fid)
        camera = FRAME_META.get(fid, {}).get('camera')
        if camera:
            try:
                if camera not in CAMERAS:
                    raise ValueError('unknown camera group: %s' % camera)
                scale = cc.validate_camera(crop, src_im.size, (w, h), CAMERAS[camera])
                camera_opts = dict(opts, **CAMERAS[camera].get('opts', {}))
                cc.render(src_im, path, crop, (w, h), scale, bp, camera_opts, BIG, a.out).save(out)
            except (TypeError, ValueError) as exc:
                report['errors'].append('%s camera: %s' % (fid, exc))
                continue
        elif crop:                                           # 一般取景仍保留成品 8 倍的門檻
            cw, ch = crop[2] - crop[0], crop[3] - crop[1]
            if cw < w * 8 or ch < h * 8:
                report['errors'].append('%s 取景 %d×%d 小於成品 8 倍（%d×%d），原圖要畫大一點' % (fid, cw, ch, w * 8, h * 8))
            if abs(cw / ch - w / h) > 0.02:
                report['errors'].append('%s 取景比例 %.3f 跟成品 %.3f 不同' % (fid, cw / ch, w / h))
            s = cw / w
            sw0, sh0 = src_im.size
            if s == int(s) and crop[0] % s == 0 and crop[1] % s == 0:
                # 平移、震動：同一張原圖、同取景大小的幀，先整張轉成一張大像素圖再切窗，
                # 每一步只是整數像素位移，線條與顏色完全一致（每幀各自重縮會閃）
                s = int(s); key = (path, s)
                if key not in BIG:
                    bw, bh = sw0 // s, sh0 // s
                    tmp = os.path.join(a.out, '_big_%d.png' % len(BIG))
                    src_im.convert('RGB').crop((0, 0, bw * s, bh * s)).save(tmp)
                    bp.PW, bp.PH = bw, bh
                    big_out = tmp + '.out.png'
                    bp.preview(tmp, big_out, opts)
                    bp.PW, bp.PH = w, h
                    BIG[key] = Image.open(big_out).convert('RGBA')
                    os.remove(tmp); os.remove(big_out)
                x0, y0 = crop[0] // s, crop[1] // s
                BIG[key].crop((x0, y0, x0 + w, y0 + h)).save(out)
            else:
                tmp = os.path.join(a.out, '_crop_%s.png' % fid)
                src_im.convert('RGB').crop(crop).save(tmp)
                bp.preview(tmp, out, opts)
                os.remove(tmp)
        else:
            bp.preview(path, out, opts)
        im = Image.open(out).convert('RGBA')
        if im.getchannel('A').getextrema()[0] < 255:          # 全畫面一律不透明
            im = Image.alpha_composite(Image.new('RGBA', im.size, (0, 0, 0, 255)), im)
            im.save(out)
        outs[fid] = im
        report['frames'][fid] = {'file': os.path.basename(out), 'source': os.path.basename(path), 'source_sha256': sha(path),
                                 'colors': len(im.convert('RGB').getcolors(w * h + 1)), 'hold_of': hold}
        if camera:
            report['frames'][fid].update(camera=camera, crop=list(crop), source_scale=scale)
    if any(fid not in outs for fid, _, _ in frames):
        with open(os.path.join(a.out, 'report.json'), 'w', encoding='utf-8') as f:
            json.dump(report, f, ensure_ascii=False, indent=1)
        for error in report['errors']:
            print('ERR', error)
        sys.exit(1)
    # 背景鎖定：原圖裡跟主幀幾乎一樣的格，直接用主幀的成品像素；其餘的色也吸到主幀色票，
    # 不然每張各自抽色，背景會整片換色、播起來會閃（AI 重生原圖的小漂移也一起吸掉）
    if a.lock and len(frames) > 1 and len(sizes) == 1:
        import numpy as np
        master = a.master or frames[0][0]
        mpath = dict((fid, p) for fid, p, _ in frames)[master]
        def _src(p, fid):
            im_ = Image.open(p).convert('RGB')
            return np.asarray(im_.crop(CROPS[fid]) if CROPS.get(fid) else im_, dtype=np.int16)
        msrc = _src(mpath, master)
        mout = np.asarray(outs[master].convert('RGB'))
        mpal = np.unique(mout.reshape(-1, 3), axis=0).astype(np.int32)
        sh_, sw_ = msrc.shape[:2]
        ys = (np.arange(h + 1) * sh_ // h); xs = (np.arange(w + 1) * sw_ // w)
        report['lock'] = {'master': master, 'tol': a.lock_tol}
        for fid, path, _ in frames:
            if fid == master or CROPS.get(fid) != CROPS.get(master):   # 取景不同的幀不互相沿用
                continue
            src = _src(path, fid)
            changed = (np.abs(src - msrc).max(2) > a.lock_tol)
            cell = np.add.reduceat(np.add.reduceat(changed, ys[:-1], 0), xs[:-1], 1) / \
                   np.outer(np.diff(ys), np.diff(xs))
            keep = cell < 0.15                                  # 這格原圖幾乎沒變 → 用主幀
            o = np.asarray(outs[fid].convert('RGB')).copy()
            ink = np.array([0x20, 0x20, 0x20])
            keep &= ~((mout == ink).all(2) & ~(o == ink).all(2))   # 主幀的細線（釣線、鬍鬚）只要本幀沒有就不沿用，免得留殘點
            o[keep] = mout[keep]
            flat = o.reshape(-1, 3).astype(np.int32)
            d = ((flat[:, None, :] - mpal[None, :, :]) ** 2).sum(2)
            near = d.argmin(1); close = d.min(1) <= 24 * 24 * 3
            flat[close] = mpal[near[close]]
            o = flat.reshape(o.shape).astype(np.uint8)
            im = Image.fromarray(o).convert('RGBA')
            if opts.get('cleanup', True):
                im, _ = bp.cleanup_islands(im)        # 鎖定後主幀殘留的細線碎點再清一次
            im.save(os.path.join(a.out, '%s_%s.png' % (a.name, fid)))
            outs[fid] = im
            report['frames'][fid]['locked_cells'] = round(float(keep.mean()), 4)
            report['frames'][fid]['colors'] = len(im.convert('RGB').getcolors(w * h + 1))
        stack = np.stack([np.asarray(outs[fid].convert('RGB')) for fid, _, _ in frames])
        report['lock']['identical_all_frames'] = round(float((stack == stack[0]).all(3).all(0).mean()), 4)
    if len(sizes) > 1:
        report['errors'].append('原圖尺寸不一致：%s' % sorted(sizes))
    sw, sh = next(iter(sizes)) if sizes else (w * 8, h * 8)     # 只有視差層、沒有原圖時跳過原圖檢查
    if not CROPS and (sw < w * 8 or sh < h * 8):
        report['errors'].append('原圖 %d×%d 小於成品 8 倍（%d×%d）' % (sw, sh, w * 8, h * 8))
    if not CROPS and abs(sw / sh - w / h) > 0.02:
        report['errors'].append('原圖比例 %.3f 跟成品 %.3f 不同，會被裁切' % (sw / sh, w / h))

    def apply_patch(im, fid):
        pp = PATCHES.get(fid)
        if not pp:
            return im
        pt = Image.open(pp).convert('RGBA')
        if pt.size != (w, h):
            report['errors'].append('%s 的 patch 尺寸 %s 不是成品 %d×%d' % (fid, pt.size, w, h))
            return im
        base = im.convert('RGBA'); px, pq = base.load(), pt.load(); n = 0
        for y in range(h):
            for x in range(w):
                if pq[x, y][3] == 255:
                    px[x, y] = pq[x, y]; n += 1
        report['frames'][fid]['patched_px'] = n
        return base
    for fid, _, _ in frames:                                   # 手改像素：最後蓋上去
        if fid in PATCHES:
            outs[fid] = apply_patch(outs[fid], fid)
            outs[fid].save(os.path.join(a.out, '%s_%s.png' % (a.name, fid)))
    for pz in PARALLAX:                                        # 多層視差：各層照自己的速度位移，整數 px，遠到近疊
        layers = [(L, Image.open(os.path.join(pz['_src'], L['src'])).convert('RGBA'), L.get('speed', 1.0), L.get('y', 0)) for L in pz['layers']]
        n = pz['steps']
        for i in range(n):
            cam, camy = cam_at(pz, i)                          # 鏡頭位置；每層照自己的景深係數 speed（上下用 speed_y，預設同 speed）位移
            fr = Image.new('RGBA', (w, h), (0, 0, 0, 255))
            for L, img_, spd, ly in layers:
                ox = int(L.get('x', 0)) - int(round(cam * spd)); oy = ly - int(round(camy * L.get('speed_y', spd)))   # speed 可負：轉鏡時比轉軸遠的層反向移動
                if L.get('keys') or L.get('poses'):          # 角色層：自己走位、換姿勢，不受寬度限制（見 wiki art_cutscene_tools〈角色層〉）
                    dx, dy = layer_offset(L, i)
                    fr.alpha_composite(layer_pose(pz['_src'], L, i, img_), (ox + dx, oy + dy))
                    continue
                if ox <= 0 and img_.width + ox >= w:
                    fr.alpha_composite(img_, (ox, oy))
                else:
                    report['errors'].append('視差層蓋不滿畫面：%s 的 %s 第 %d 格左緣在 %d、寬 %d（用層的 x 往左預留、加寬圖層）' % (pz['id_prefix'], L['src'], i, ox, img_.width))
            fid = '%s%02d' % (pz['id_prefix'], i)
            outs[fid] = fr; fr.save(os.path.join(a.out, '%s_%s.png' % (a.name, fid)))
            report['frames'][fid] = {'file': '%s_%s.png' % (a.name, fid), 'parallax': pz['id_prefix'], 'cam': round(cam, 2), 'cam_y': round(camy, 2), 'hold_of': None}
            cx, cy = int(round(cam)), int(round(camy))
            FRAME_META[fid] = {'file': 'parallax:' + pz['id_prefix'], 'crop': [cx, cy, cx + w, cy + h]}
            frames.append((fid, None, None))
    for fid, base in DERIVED:                                  # 衍生幀：base 幀＋patch
        if base not in outs:
            report['errors'].append('%s 的 base %s 不存在' % (fid, base)); continue
        report['frames'][fid] = {'file': '%s_%s.png' % (a.name, fid), 'base': base, 'hold_of': None}
        outs[fid] = apply_patch(outs[base].copy(), fid)
        outs[fid].save(os.path.join(a.out, '%s_%s.png' % (a.name, fid)))
        frames.append((fid, None, None))
    global FX_BASE
    FX_BASE = a.src                                            # light emissive 相對原圖資料夾
    for fid, fx in FXS.items():                                # 後製特效最後畫
        if fid in outs:
            outs[fid] = draw_fx(outs[fid], fx)
            outs[fid].save(os.path.join(a.out, '%s_%s.png' % (a.name, fid)))
            report['frames'][fid]['fx'] = fx
    ids = [fid for fid, _, _ in frames]
    for prev, cur in zip(ids, ids[1:]):
        report['frames'][cur]['diff_vs_prev'] = round(diff_ratio(outs[prev], outs[cur]), 4)
    for fid, _, hold in frames:
        if hold:
            r = diff_ratio(outs[hold], outs[fid])
            report['frames'][fid]['diff_vs_hold'] = round(r, 4)
            if r > STATIC_DIFF_MAX:
                report['errors'].append('%s 標成跟 %s 同一張（hold_of），但差了 %.1f%% 的格' % (fid, hold, r * 100))
    for b in beats:
        if b['frame'] not in outs:
            report['errors'].append('beats 裡的幀 %s 不存在' % b['frame'])

    def camera_lint(rb):
        # 鏡頭檢查（wiki art_cutscene_shots）：分支動畫一定跑；單一路線有填 shot 才跑
        import cutscene_lint
        errs, wns = cutscene_lint.lint(rb, FRAME_META)
        report['errors'].extend(errs); report['camera_warnings'] = wns
        for x in wns:
            print('WARN', x)

    def preview(bts, tag):
        gs = min(a.scale, a.gif_scale)                       # GIF 只給快速看，放大倍率小一點（大圖量化很慢）；正式審片看 /cutscene 時間軸
        seq = [outs[b['frame']].convert('RGB').resize((w * gs, h * gs), Image.NEAREST) for b in bts if b['frame'] in outs]
        gif = os.path.join(a.out, '%s%s_preview.gif' % (a.name, tag))
        seq[0].save(gif, save_all=True, append_images=seq[1:], duration=[b['ms'] for b in bts if b['frame'] in outs], loop=0)
        if not any(b.get('sfx') for b in bts):
            return gif
        import cutscene_sfx
        wav = os.path.join(a.out, '%s%s_sfx.wav' % (a.name, tag))
        _, probs = cutscene_sfx.mix(bts, wav, base=a.src)
        report.setdefault('sfx_warnings', []).extend(probs)
        for p_ in probs:
            print('WARN', p_)
        if not a.mp4:                                        # 預設不出 mp4（使用者 12/08）
            return gif
        try:
            import subprocess, tempfile, imageio_ffmpeg
            d_ = tempfile.mkdtemp(prefix='cutscene_')
            lines, written = [], {}
            for k, b in enumerate([b for b in bts if b['frame'] in outs]):
                fp = written.get(b['frame'])                   # 同一幀只寫一次，重複的拍子指向同一張
                if fp is None:
                    fp = written[b['frame']] = os.path.join(d_, '%03d.png' % len(written))
                    outs[b['frame']].convert('RGB').resize((w * a.scale, h * a.scale), Image.NEAREST).save(fp, compress_level=1)
                lines.append("file '%s'\nduration %.3f" % (fp.replace(os.sep, '/'), b['ms'] / 1000))
            lines.append("file '%s'" % fp.replace(os.sep, '/'))
            open(os.path.join(d_, 'list.txt'), 'w').write('\n'.join(lines))
            mp4 = os.path.join(a.out, '%s%s_preview.mp4' % (a.name, tag))
            pw, ph = (w * a.scale + 1) // 2 * 2, (h * a.scale + 1) // 2 * 2
            subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(), '-y', '-loglevel', 'error', '-f', 'concat', '-safe', '0',
                            '-i', os.path.join(d_, 'list.txt'), '-i', wav, '-vf', 'pad=%d:%d,format=yuv420p' % (pw, ph),
                            '-r', '60', '-c:v', 'libx264', '-crf', '16', '-c:a', 'aac', '-b:a', '160k', mp4], check=True)
            print('有聲預覽', mp4)
        except ImportError:
            print('WARN 沒有 imageio-ffmpeg，只輸出音軌', wav)
        return gif

    if SEGMENTS:
        # 分支：每條路線各出一份預覽；檢查開頭一致、成功失敗各至少兩種、逆轉一定是成功
        firsts = {r['segments'][0] for r in ROUTES.values()}
        if len(firsts) != 1:
            report['errors'].append('每條路線的第一段要一樣（共同開頭），現在是 %s' % sorted(firsts))
        for oc in ('success', 'fail'):
            n = sum(1 for r in ROUTES.values() if r.get('outcome') == oc and not r.get('reversal'))
            if n < 2:
                report['errors'].append('%s 的呈現方式只有 %d 種，至少要 2 種' % (oc, n))
        if not any(r.get('reversal') for r in ROUTES.values()):
            report['errors'].append('沒有逆轉路線（看起來失敗、最後翻成成功）')
        for rn, r in ROUTES.items():
            if r.get('reversal') and r.get('outcome') != 'success':
                report['errors'].append('逆轉路線 %s 的 outcome 要是 success' % rn)
            for sg in r['segments']:
                if sg not in SEGMENTS:
                    report['errors'].append('路線 %s 用到不存在的段落 %s' % (rn, sg))
        route_beats = {rn: [b for sg in r['segments'] if sg in SEGMENTS for b in SEGMENTS[sg]] for rn, r in ROUTES.items()}
        camera_lint(route_beats)
        for rn, bts in route_beats.items():
            preview(bts, '_' + rn)
        gif = '（各路線各一份）'
    else:
        if any(b.get('shot') for b in beats):
            camera_lint({'main': beats})
        gif = preview(beats, '')

    manifest = {'name': a.name, 'src': os.path.abspath(a.src).replace(os.sep, '/'), 'size': [w, h], 'frames': [{'id': fid, 'file': report['frames'][fid]['file']} for fid in ids]}
    if SEGMENTS:
        manifest['segments'] = SEGMENTS; manifest['routes'] = ROUTES
        manifest['total_ms'] = {rn: sum(b['ms'] for b in bts) for rn, bts in route_beats.items()}
    else:
        manifest['beats'] = beats; manifest['total_ms'] = sum(b['ms'] for b in beats)
    json.dump(manifest, open(os.path.join(a.out, 'manifest.json'), 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
    json.dump(report, open(os.path.join(a.out, 'report.json'), 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
    print('輸出', a.out, '預覽', gif, '總長', manifest['total_ms'], 'ms')
    if a.cache:
        print('轉換快取：沿用 %d、新轉 %d' % (cache_stats['hit'], cache_stats['miss']))
    for e in report['errors']:
        print('ERR', e)
    sys.exit(1 if report['errors'] else 0)


if __name__ == '__main__':
    main()
