# -*- coding: utf-8 -*-
"""/cutscene 資料層：拍子編輯、試聽、動畫清單與正式產出入口。"""
import copy
import hashlib
import importlib
import json
import math
import os
from pathlib import Path
import re
import sys
import tempfile
import threading
import time
import urllib.parse
import uuid

ROOT = Path(__file__).resolve().parent.parent
AI = Path('D:/BMC/AI').resolve()
OUTPUTS = (AI, (ROOT / 'ArtProject~/Cutscene').resolve())
CACHE = AI / 'Game001Temp/cutscene_editor_audio'
BACKUP = AI / 'Game001Temp/cutscene_editor_backup'
CACHE_LIMIT = 200
LIBRARY = ROOT / 'ArtProject~/Cutscene'
FIELDS = {'ms', 'sfx', 'shot', 'focus', 'role', 'read', 'cut'}
LOCK = threading.RLock()
MODULE_STAMPS = {}


class EditorError(ValueError):
    def __init__(self, message, status=400):
        super().__init__(message)
        self.status = status


def inside(path, roots):
    return any(path == r or r in path.parents for r in roots)


def path_at(value, roots):
    p = Path(value)
    p = (p if p.is_absolute() else ROOT / p).resolve()
    if not inside(p, roots):
        raise EditorError('路徑不在動畫工作區：%s' % p, 403)
    return p


def modules():
    player = str(ROOT / 'ArtProject~/Aseprite/PLAYER')
    if player not in sys.path:
        sys.path.insert(0, player)
    # The server already hot-reloads this entry; keep camera/lint dependencies
    # current as well so the editor reports the same checks as the build process.
    loaded = {}
    with LOCK:
        for name in ('cutscene_camera', 'cutscene_lint', 'cutscene_sfx'):
            module = importlib.import_module(name)
            stamp = os.stat(module.__file__).st_mtime_ns
            if MODULE_STAMPS.get(name) != stamp:
                module = importlib.reload(module)
                MODULE_STAMPS[name] = stamp
            loaded[name] = module
    return loaded['cutscene_lint'], loaded['cutscene_sfx']


def digest(raw):
    return hashlib.sha256(raw).hexdigest()


def document(src):
    if not src:
        src = next((a['src'] for a in catalog()['animations'] if a['available']), None)
    if not src:
        raise EditorError('請選擇動畫或手填原圖資料夾')
    folder = path_at(src, (AI,))
    p = (folder / 'manifest.json').resolve()
    if not inside(p, (folder,)):
        raise EditorError('manifest 連結不可指向工作資料夾外', 403)
    if not p.is_file():
        raise EditorError('找不到原圖 manifest.json', 404)
    raw = p.read_bytes()
    m = json.loads(raw.decode('utf-8-sig'))
    if not isinstance(m, dict) or not isinstance(m.get('frames'), list):
        raise EditorError('manifest 缺少 frames 清單')
    return folder, p, raw, m


def groups(m):
    if m.get('segments'):
        if not isinstance(m['segments'], dict):
            raise EditorError('segments 必須是物件')
        return m['segments']
    return {'@beats': m.get('beats', [])}


def routes(m):
    if m.get('routes'):
        result = {}
        for key, r in m['routes'].items():
            names = r['segments']
            if not isinstance(names, list) or any(n not in groups(m) for n in names):
                raise EditorError('路線 %s 有不存在的段落' % key)
            result[key] = names
        return result
    return {'main': list(groups(m))}


def entries(m, route):
    names = routes(m).get(route)
    if names is None:
        raise EditorError('找不到路線：%s' % route, 404)
    return [(s, i, b) for s in names for i, b in enumerate(groups(m)[s])]


def finite(value, lo, hi, label):
    if isinstance(value, bool) or not isinstance(value, (int, float)) or not math.isfinite(value) or not lo <= value <= hi:
        raise EditorError('%s 必須介於 %s～%s' % (label, lo, hi))
    return value


def sound_id(sid, src):
    if not isinstance(sid, str) or not sid or len(sid) > 1024:
        raise EditorError('音效 id 不正確')
    _, sfx = modules()
    if sid.startswith('synth:'):
        parts = sid[6:].split(':')
        if parts[0] not in sfx.SYNTH:
            raise EditorError('不存在的合成音效：' + parts[0])
        if parts[0] == 'seq':
            if len(parts) < 3:
                raise EditorError('seq 需要 BPM 與旋律，例如 synth:seq:150:C5/8 E5/8')
            try:
                finite(float(parts[1]), 30, 400, 'BPM')
                for staff in parts[2:]:
                    notes = staff.split()
                    if len(notes) > 64:
                        raise EditorError('單軌旋律最多64個音')
                    for note in notes:
                        pitch, denominator = note.split('/')
                        if not re.fullmatch(r'(?:[A-G][#b]?\d(?:\+[A-G][#b]?\d)*|[rR-])', pitch):   # 休止 r（R、- 同義）；和弦用 +，與 cutscene_sfx.seq 一致
                            raise EditorError('不正確的音名：' + pitch)
                        finite(float(denominator), 1, 64, '音符分母')
            except (ValueError, IndexError) as exc:
                raise EditorError('seq 旋律格式不正確：' + str(exc)) from exc
        else:
            for part in parts[1:]:
                try:
                    finite(float(part), 0.01, 20000, '合成參數')
                except ValueError:
                    if not re.fullmatch(r'[A-G][#b]?\d(?:\+[A-G][#b]?\d)*', part):
                        raise EditorError('合成參數不正確：' + part)
            # 最後一個數字若為長度，限制單聲長度；頻率參數仍可大於10。
            duration_index = {'note': 2, 'tri': 2, 'chord': 2, 'slide': 3, 'plop': 1, 'splash': 1, 'reel': 1, 'whoosh': 1}.get(parts[0])
            if duration_index is not None and len(parts) > duration_index:
                finite(float(parts[duration_index]), 0.01, 10, '合成音長度')
        return None
    if sid.startswith('file:'):
        rel = Path(sid[5:])
        p = (rel if rel.is_absolute() else src / rel).resolve()
        if not inside(p, (AI,)) or p.suffix.lower() != '.wav':
            raise EditorError('file: 只讀動畫工作區的 WAV', 403)
        return p
    if not re.fullmatch(r'[A-Za-z0-9_ .-]+', sid) or '..' in sid:
        raise EditorError('專案音效 id 不正確')
    return Path(sfx.SFX_DIR) / (sid + '.wav')


def validate_field(key, value, src):
    lint, _ = modules()
    if key == 'ms':
        finite(value, 1, 30000, '拍長')
        if int(value) != value:
            raise EditorError('拍長須為整數毫秒')
    elif key == 'sfx':
        if not isinstance(value, list) or len(value) > 16:
            raise EditorError('每拍 sfx 須為清單，最多16筆')
        for s in value:
            if not isinstance(s, dict) or set(s) - {'id', 'offset_ms', 'gain', 'track'}:
                raise EditorError('音效只可編輯 id、offset_ms、gain、track')
            if 'track' in s and s['track'] not in ('sfx', 'music'):
                raise EditorError('音軌分類只能是 sfx 或 music')
            sound_id(s.get('id'), src)
            finite(s.get('offset_ms', 0), -10000, 60000, '音效位移')
            finite(s.get('gain', 1), 0, 4, '音效增益')
    elif key == 'shot' and value not in lint.SHOTS:
        raise EditorError('景別不正確')
    elif key == 'role' and value not in lint.ROLES:
        raise EditorError('故事位置不正確')
    elif key == 'focus':
        if not isinstance(value, list) or len(value) != 2:
            raise EditorError('focus 須為 [x,y]')
        finite(value[0], 0, 145, '焦點x')
        finite(value[1], 0, 81, '焦點y')
    elif key == 'cut' and not isinstance(value, bool):
        raise EditorError('cut 須為布林值')
    elif key == 'read' and (not isinstance(value, str) or len(value) > 4000):
        raise EditorError('read 須為4000字內文字')


def edited(data):
    src, p, raw, original = document(data.get('src'))
    if data.get('revision') != digest(raw):
        raise EditorError('manifest 已由其他人修改，請重新載入後再編輯。未覆寫檔案。', 409)
    edits = data.get('edits', [])
    if not isinstance(edits, list) or len(edits) > 2000:
        raise EditorError('edits 清單不正確')
    m = copy.deepcopy(original)
    gs = groups(m)
    for e in edits:
        if not isinstance(e, dict) or set(e) - (FIELDS | {'segment', 'index'}):
            raise EditorError('只可改拍長、音效與分鏡欄位')
        name, i = e.get('segment'), e.get('index')
        if name not in gs or isinstance(i, bool) or not isinstance(i, int) or not 0 <= i < len(gs[name]):
            raise EditorError('拍子位置不存在')
        for k, v in e.items():
            if k in FIELDS:
                validate_field(k, v, src)
                gs[name][i][k] = copy.deepcopy(v)
    for rn in routes(m):
        bs = entries(m, rn)
        if not bs or len(bs) > 2000 or sum(finite(b.get('ms'), 1, 30000, '拍長') for _, _, b in bs) > 180000:
            raise EditorError('路線不得空白，且長度須在180秒內')
    return src, p, raw, m


def parallax_frames(m):
    """parallax[] 自動生成的幀：id → 鏡頭檢查用的 meta（跟 build_cutscene.py 一樣：同一組＝同一個鏡頭，cam 位置當取景左上角）。"""
    w, h = (m.get('size') or [146, 82])[:2]
    out = {}
    for pz in m.get('parallax', []) or []:
        if not isinstance(pz, dict) or 'id_prefix' not in pz:
            continue
        n = int(pz.get('steps', 1))
        keys = pz.get('cam_keys')
        if not keys:                                   # 同 build_cutscene.cam_at：cam＋cam_y 或 cam_keys 多段
            c0, c1 = (pz.get('cam') or [0, 0])[:2]
            y0, y1 = (pz.get('cam_y') or [0, 0])[:2]
            keys = [[0, c0, y0], [max(1, n - 1), c1, y1]]
        keys = sorted(keys)
        for i in range(n):
            x, y = keys[-1][1], keys[-1][2]
            if i <= keys[0][0]:
                x, y = keys[0][1], keys[0][2]
            else:
                for (s0, x0, y0_), (s1, x1, y1_) in zip(keys, keys[1:]):
                    if s0 <= i <= s1:
                        t = (i - s0) / max(1, s1 - s0)
                        if pz.get('ease', True):
                            t = t * t * (3 - 2 * t)
                        x, y = x0 + (x1 - x0) * t, y0_ + (y1_ - y0_) * t
                        break
            cx, cy = int(round(x)), int(round(y))
            out['%s%02d' % (pz['id_prefix'], i)] = {'file': 'parallax:' + pz['id_prefix'], 'crop': [cx, cy, cx + w, cy + h]}
    return out


def frame_meta(m):
    meta = parallax_frames(m)
    meta.update({str(f['id']): f for f in m['frames']})
    return meta


def _produced(m, out):
    if not out:
        raise EditorError('請指定像素幀資料夾')
    folder = path_at(out, OUTPUTS)
    produced = folder / 'manifest.json'
    try:
        pm = json.loads(produced.read_text('utf-8-sig')) if produced.is_file() else {}
    except (ValueError, OSError):
        pm = {}
    if not isinstance(pm, dict):
        pm = {}
    mapped = {str(f['id']): f.get('file', '') for f in pm.get('frames', [])}
    return folder, pm, mapped


def _frame_file(m, folder, mapped, fid):
    filename = mapped.get(fid, '%s_%s.png' % (m.get('name', 'cutscene'), fid))
    p = (folder / filename).resolve()
    if not inside(p, (folder,)) or p.suffix.lower() != '.png':
        raise EditorError('成品幀路徑不正確', 403)
    return p


def frame_paths(m, out):
    folder, pm, mapped = _produced(m, out)
    result = {}
    for fid in list(parallax_frames(m)) + [str(f['id']) for f in m['frames']]:
        result[fid] = _frame_file(m, folder, mapped, fid)
    return result, pm.get('size', [146, 82])


def frame_path(m, out, fid):
    """單一幀的成品路徑：/api/cutscene/frame 每張圖一個請求，只解析被要的那張（整份 frame_paths 每次要 resolve 數百個路徑，載入一支片要十幾秒）。"""
    folder, _, mapped = _produced(m, out)
    fid = str(fid or '')
    if fid not in {str(f['id']) for f in m['frames']} and fid not in parallax_frames(m):
        return None
    return _frame_file(m, folder, mapped, fid)


def payload(src, out):
    library = catalog()['animations']
    if not src and not out:
        default = next((a for a in library if a['available']), None)
        if default:
            src, out = default['src'], default['out']
    if src and not out:
        normalized = str(path_at(src, (AI,)))
        out = next((a['out'] for a in library if a['src'] == normalized), None)
    folder, _, raw, m = document(src)
    paths, size = frame_paths(m, out)
    _, sfx = modules()
    ids = set(p.stem for p in Path(sfx.SFX_DIR).glob('*.wav'))
    ids.update('synth:' + n for n in sfx.SYNTH)
    for name in ('seq', 'chord', 'slide', 'tri'):
        ids.discard('synth:' + name)
    ids.update(['synth:seq:150:C5/8 E5/8 G5/4:C3/4', 'synth:chord:C5+E5+G5:0.5', 'synth:slide:G4:C4:0.6', 'synth:tri:C3:0.3'])
    ids.update('file:' + str(p.relative_to(folder)).replace('\\', '/') for p in folder.rglob('*.wav'))
    for bs in groups(m).values():
        ids.update(s['id'] for b in bs for s in b.get('sfx', []))
    q = {'src': str(folder), 'out': str(path_at(out, OUTPUTS))}
    return {'manifest': m, 'revision': digest(raw), **q, 'size': size,
            'routes': routes(m), 'sfx_ids': sorted(ids), 'product': product_status(m, out),
            'frames': {fid: {'exists': p.is_file(), 'fx': next((f.get('fx', []) for f in m['frames'] if str(f['id']) == fid), []),
                             'url': '/api/cutscene/frame?' + urllib.parse.urlencode(dict(q, id=fid)) + '&v=' + str(p.stat().st_mtime_ns if p.is_file() else 0)} for fid, p in paths.items()}}


def product_status(m, out):
    p = path_at(out, OUTPUTS) / 'manifest.json'
    if not p.is_file():
        return {'stale': True, 'reason': 'missing', 'message': '尚無成品，請正式產出'}
    try:
        produced = json.loads(p.read_text('utf-8-sig'))
        if not isinstance(produced, dict):
            raise ValueError('manifest must be an object')
    except (ValueError, OSError):
        return {'stale': True, 'reason': 'invalid', 'message': '成品清單無法讀取'}
    changed = any(m.get(k) != produced.get(k) for k in ('beats', 'segments', 'routes'))
    return {'stale': changed, 'reason': 'timing' if changed else 'current',
            'message': '成品未更新，Unity 仍會播舊版' if changed else '成品與已儲存時間表一致'}


def catalog():
    result = []
    for p in sorted(LIBRARY.glob('*/manifest.json')):
        try:
            m = json.loads(p.read_text('utf-8-sig'))
            if not isinstance(m, dict):
                raise EditorError('成品 manifest 必須是物件')
            src = str(path_at(m['src'], (AI,))) if m.get('src') else ''
            available = bool(src and (Path(src) / 'manifest.json').is_file())
            result.append({'name': m.get('name', p.parent.name), 'out': str(p.parent.resolve()), 'src': src,
                           'available': available, 'message': '' if available else '來源未登錄或不存在，請手填'})
        except (ValueError, OSError) as e:
            result.append({'name': p.parent.name, 'out': str(p.parent.resolve()), 'src': '', 'available': False, 'message': str(e)})
    return {'animations': result}


def event_track(event):
    if event.get('track') in ('music', 'sfx'):
        return event['track']
    return 'music' if re.match(r'^synth:(seq|chord|slide|tri)(:|$)', event['id']) else 'sfx'


def audio_enabled(data, track):
    options = data.get('tracks') or {}
    solo = any(options.get(t, {}).get('solo') for t in ('sfx', 'music'))
    return not options.get(track, {}).get('mute') and (not solo or bool(options.get(track, {}).get('solo')))


def prune_audio(protect=()):
    """只刪已確認快取根內的雜湊檔，不遞迴刪資料夾。"""
    root = CACHE.resolve()
    if not inside(root, ((AI / 'Game001Temp').resolve(),)):
        raise EditorError('音軌快取清理路徑不正確', 403)
    waves = sorted((p for p in root.glob('*.wav') if re.fullmatch(r'[a-f0-9]{64}', p.stem)),
                   key=lambda p: p.stat().st_mtime_ns, reverse=True)
    keep = {p.stem for p in waves[:CACHE_LIMIT]} | set(protect)
    removed = 0
    for p in waves:
        if p.stem in keep:
            continue
        for f in (p, p.with_suffix('.json')):
            if f.exists() and f.resolve().parent == root:
                f.unlink()
        removed += 1
    return removed


def lint_data(data):
    _, _, _, m = edited(data)
    lint, _ = modules()
    rb = {r: [b for _, _, b in entries(m, r)] for r in routes(m)}
    errors, warnings = lint.lint(rb, frame_meta(m))
    issues = []
    for severity, texts in [('error', errors), ('warning', warnings)]:
        for text in texts:
            route = next((r for r in rb if text.startswith('路線 %s：' % r)), next(iter(rb)))
            match = re.search(r'第\s+(\d+)', text)
            index = min(int(match.group(1)), len(rb[route]) - 1) if match else 0
            if not match and '收尾' in text:
                index = len(rb[route]) - 1
            elif not match and '反應' in text:
                index = next((i for i, b in enumerate(rb[route]) if b.get('role') == 'reaction'), 0)
            issues.append({'severity': severity, 'text': text, 'route': route, 'index': index})
    return {'errors': errors, 'warnings': warnings, 'issues': issues}


def mixed(data):
    src, _, _, m = edited(data)
    route = data.get('route') or next(iter(routes(m)))
    bs = [copy.deepcopy(b) for _, _, b in entries(m, route)]
    for b in bs:
        b['sfx'] = [s for s in b.get('sfx', []) if audio_enabled(data, event_track(s))]
    _, sfx = modules()
    sources = []
    for b in bs:
        for s in b.get('sfx', []):
            sound = sound_id(s['id'], src)
            if sound and sound.is_file():
                sources.append((str(sound), digest(sound.read_bytes())))
    key = digest(json.dumps([bs, str(src), sources, digest(Path(sfx.__file__).read_bytes())], sort_keys=True).encode())
    CACHE.mkdir(parents=True, exist_ok=True)
    target, meta = CACHE / (key + '.wav'), CACHE / (key + '.json')
    with LOCK:
        cached = target.exists() and meta.exists()
        if not cached:
            total, problems = sfx.mix(bs, str(target), base=str(src))
            meta.write_text(json.dumps({'duration_ms': total, 'warnings': problems}, ensure_ascii=False), encoding='utf-8')
        info = json.loads(meta.read_text('utf-8'))
        os.utime(target, None)
        os.utime(meta, None)
        prune_audio((key,))
    return {**info, 'url': '/api/cutscene/audio?key=' + key, 'cached': cached, 'route': route}


def save(data):
    with LOCK:
        _, p, raw, m = edited(data)
        if m == json.loads(raw.decode('utf-8-sig')):
            return {'ok': True, 'revision': digest(raw), 'backup': None, 'changed': False}
        BACKUP.mkdir(parents=True, exist_ok=True)
        backup = BACKUP / ('manifest_%s_%s_%s.json' % (time.strftime('%Y%m%d_%H%M%S'), digest(raw)[:10], uuid.uuid4().hex[:8]))
        backup.write_bytes(raw)
        bom = b'\xef\xbb\xbf' if raw.startswith(b'\xef\xbb\xbf') else b''
        text = raw.decode('utf-8-sig')
        match = re.search(r'\n( +)"', text)
        indent = len(match.group(1)) if match else 2
        new = json.dumps(m, ensure_ascii=False, indent=indent) + ('\n' if text.endswith('\n') else '')
        if '\r\n' in text:
            new = new.replace('\n', '\r\n')
        output = bom + new.encode('utf-8')
        fd, temp = tempfile.mkstemp(prefix='.cutscene_', suffix='.tmp', dir=p.parent)
        try:
            with os.fdopen(fd, 'wb') as f:
                f.write(output)
                f.flush()
                os.fsync(f.fileno())
            # 避免混音／驗證期間外部編輯已更新原檔。
            if p.read_bytes() != raw:
                raise EditorError('manifest 已變動，未覆寫。請重新載入。', 409)
            os.replace(temp, p)
        finally:
            if os.path.exists(temp):
                os.remove(temp)
    result = {'ok': True, 'revision': digest(output), 'backup': str(backup), 'changed': True}
    if data.get('out'):
        result['product'] = product_status(m, data['out'])
    return result


def media(kind, q):
    if kind == 'audio':
        key = q.get('key', '')
        if not re.fullmatch(r'[a-f0-9]{64}', key):
            raise EditorError('音軌key不正確')
        p = CACHE / (key + '.wav')
        mime = 'audio/wav'
    else:
        _, _, _, m = document(q.get('src'))
        p = frame_path(m, q.get('out'), q.get('id'))
        mime = 'image/png'
    if not p or not p.is_file():
        raise EditorError('未轉換或檔案不存在', 404)
    return p.read_bytes(), mime
