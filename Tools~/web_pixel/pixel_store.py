# -*- coding: utf-8 -*-
"""像素編輯器（/pixel）的資料與檔案層（工單 wx-t404）。

【定位】比照 /scene（scene.py + scene_bridge.py），以純 JSON（.px.json）作為像素原檔，
取代每次都要呼叫 Aseprite.exe -b 跑 Lua 的跨進程做法。Unity 端只吃匯出的 .png，不依賴原檔格式。

【目錄與白名單】
  - 原檔：ArtProject~/Pixel/<name>.px.json（檔名只收英數、底線、減號，1～64 字）
  - 備份：ArtProject~/Pixel/_backup/<name>.<timestamp>.px.json（保留 30 份）
  - 匯出：只能寫入 Assets/yoo/DefaultPackage/Sprite/ 或 ArtProject~/ 底下的 .png；絕不寫 .meta
"""
import base64
import io
import json
import os
import re
import struct

NAME_RE = re.compile(r'^[A-Za-z0-9_\-]{1,64}$')


def configure(project_root, settings):
    global ROOT, PIXEL_DIR, SPRITE_DIR, ART_DIR, PRESETS, PALETTES
    ROOT = os.path.realpath(project_root)
    PIXEL_DIR = os.path.join(ROOT, settings['documentDir'])
    SPRITE_DIR = os.path.join(ROOT, settings['spriteDir'])
    ART_DIR = os.path.join(ROOT, settings['artDir'])
    PRESETS = settings['presets']
    PALETTES = settings['palettes']


def check_name(name):
    return isinstance(name, str) and NAME_RE.match(name) is not None


def doc_path(name):
    if not check_name(name):
        raise ValueError('原檔名稱只能用英數、底線、減號（1～64 字）：%r' % name)
    return os.path.join(PIXEL_DIR, name + '.px.json')


def list_docs():
    if not os.path.isdir(PIXEL_DIR):
        return []
    out = []
    for fn in sorted(os.listdir(PIXEL_DIR)):
        if not fn.endswith('.px.json'):
            continue
        name = fn[:-8]
        p = os.path.join(PIXEL_DIR, fn)
        try:
            d = json.load(io.open(p, encoding='utf-8'))
            out.append({
                'name': name,
                'preset': d.get('preset', 'custom'),
                'width': d.get('width', 0),
                'height': d.get('height', 0),
                'layers': len(d.get('layers') or []),
                'frames': len(d.get('frames') or []),
                'export_target': (d.get('export') or {}).get('target', ''),
            })
        except Exception as e:  # noqa: BLE001
            out.append({'name': name, 'error': str(e)})
    return out


def load_doc(name):
    p = doc_path(name)
    if not os.path.exists(p):
        raise FileNotFoundError(p)
    return json.load(io.open(p, encoding='utf-8'))


def save_doc(name, doc):
    os.makedirs(PIXEL_DIR, exist_ok=True)
    p = doc_path(name)
    if not isinstance(doc, dict):
        raise ValueError('doc 必須是 JSON 物件')
    w = int(doc.get('width') or 0)
    h = int(doc.get('height') or 0)
    if not (1 <= w <= 512 and 1 <= h <= 512):
        raise ValueError('畫布尺寸須在 1～512 之間：%dx%d' % (w, h))
    text = json.dumps(doc, ensure_ascii=False, indent=2) + '\n'
    io.open(p, 'w', encoding='utf-8', newline='\n').write(text)
    return p


def _norm_rel(rel_path):
    if not isinstance(rel_path, str) or not rel_path.strip():
        raise ValueError('路徑不能為空')
    clean = rel_path.replace('\\', '/').strip().lstrip('/')
    if '..' in clean.split('/'):
        raise ValueError('路徑不能包含 ..')
    return clean


def _resolve_read_png(rel_path):
    clean = _norm_rel(rel_path)
    if not clean.lower().endswith('.png'):
        raise ValueError('只允許讀取 .png 檔案')
    allowed = (os.path.relpath(SPRITE_DIR, ROOT).replace(os.sep, '/') + '/',
               os.path.relpath(ART_DIR, ROOT).replace(os.sep, '/') + '/')
    if not any(clean.startswith(prefix) for prefix in allowed):
        raise ValueError('只允許從設定的素材目錄匯入 PNG')
    full = os.path.realpath(os.path.join(ROOT, clean))
    if not any(os.path.commonpath((full, os.path.realpath(path))) == os.path.realpath(path)
               for path in (SPRITE_DIR, ART_DIR)):
        raise ValueError('不合法的檔案路徑')
    return clean, full


def _resolve_write_png(rel_path):
    clean = _norm_rel(rel_path)
    if not clean.lower().endswith('.png'):
        raise ValueError('只允許匯出為 .png 檔案')
    allowed = (os.path.relpath(SPRITE_DIR, ROOT).replace(os.sep, '/') + '/',
               os.path.relpath(ART_DIR, ROOT).replace(os.sep, '/') + '/')
    if not any(clean.startswith(prefix) for prefix in allowed):
        raise ValueError('匯出路徑只允許在設定的素材目錄底下')
    full = os.path.realpath(os.path.join(ROOT, clean))
    if not any(os.path.commonpath((full, os.path.realpath(path))) == os.path.realpath(path)
               for path in (SPRITE_DIR, ART_DIR)):
        raise ValueError('不合法的匯出路徑')
    return clean, full


def _png_size(raw):
    if len(raw) >= 24 and raw[:8] == b'\x89PNG\r\n\x1a\n':
        w, h = struct.unpack('>II', raw[16:24])
        return int(w), int(h)
    raise ValueError('不是有效的 PNG 資料')


def list_sprites(query='', limit=120):
    q = (query or '').strip().lower()
    out = []
    if not os.path.isdir(SPRITE_DIR):
        return out
    for dirpath, _dirs, files in os.walk(SPRITE_DIR):
        for fn in sorted(files):
            if not fn.lower().endswith('.png'):
                continue
            full = os.path.join(dirpath, fn)
            rel = os.path.relpath(full, ROOT).replace('\\', '/')
            if q and q not in rel.lower():
                continue
            out.append({
                'path': rel,
                'name': fn,
                'has_meta': os.path.exists(full + '.meta'),
            })
            if len(out) >= max(1, min(int(limit), 500)):
                return out
    return out


def import_png(rel_path):
    clean, full = _resolve_read_png(rel_path)
    if not os.path.isfile(full):
        raise FileNotFoundError(clean)
    raw = io.open(full, 'rb').read()
    w, h = _png_size(raw)
    b64 = 'data:image/png;base64,' + base64.b64encode(raw).decode('ascii')
    return {
        'path': clean,
        'width': w,
        'height': h,
        'data_url': b64,
        'has_meta': os.path.exists(full + '.meta'),
    }


def _decode_data_url(data_url):
    if not isinstance(data_url, str):
        raise ValueError('png 資料必須是字串')
    if ',' in data_url and data_url.startswith('data:image/png;base64,'):
        data_url = data_url.split(',', 1)[1]
    raw = base64.b64decode(data_url)
    _png_size(raw)
    return raw


def export_png(rel_path, png_data_url, generate_on=False, on_png_data_url=None):
    clean, full = _resolve_write_png(rel_path)
    raw = _decode_data_url(png_data_url)
    w, h = _png_size(raw)
    os.makedirs(os.path.dirname(full), exist_ok=True)
    io.open(full, 'wb').write(raw)
    verified = io.open(full, 'rb').read() == raw
    res = {
        'path': clean,
        'width': w,
        'height': h,
        'bytes': len(raw),
        'verified': verified,
        'meta_exists': os.path.exists(full + '.meta'),
    }
    if generate_on and on_png_data_url:
        stem, ext = os.path.splitext(clean)
        on_rel = stem + '_ON' + ext
        on_clean, on_full = _resolve_write_png(on_rel)
        on_raw = _decode_data_url(on_png_data_url)
        os.makedirs(os.path.dirname(on_full), exist_ok=True)
        io.open(on_full, 'wb').write(on_raw)
        res['on_path'] = on_clean
        res['on_verified'] = io.open(on_full, 'rb').read() == on_raw
        res['on_meta_exists'] = os.path.exists(on_full + '.meta')
    return res
