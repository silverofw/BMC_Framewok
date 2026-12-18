# -*- coding: utf-8 -*-
"""BMC.Tools wiki 產生區塊檢查引擎（wx-t743）。

用遊戲端 wiki 模組的 page()／refcheck()／block() 跑全部頁（與伺服器同一份邏輯，不開伺服器）。
另外靜態檢查 ```db 區塊：資料名存在、cfg: 表存在、欄位名在資料裡找得到。

遊戲端負責：把 WebEditor~ 放進 path、import wiki、提供 data_keys(kind)->set|None。
直接執行本檔時需設 BMC_WIKI_WE（WebEditor~ 絕對路徑）。
"""
from __future__ import annotations

import io
import os
import re
import sys
import traceback
from typing import Callable, Optional, Set


def run(wiki, we: str, data_keys: Callable[[str], Optional[Set[str]]], argv=None) -> int:
    """跑完全部頁。回 exit code（有 ERR 為 1）。"""
    argv = list(sys.argv if argv is None else argv)
    if hasattr(sys.stdout, 'reconfigure'):
        sys.stdout.reconfigure(encoding='utf-8')

    errs, warns = [], []
    pages = [p['id'] for p in wiki.page_list()]
    for number, pid in enumerate(pages, 1):
        if '--progress' in argv:
            print('[%d/%d] %s' % (number, len(pages), pid), file=sys.stderr, flush=True)
        try:
            p = wiki.page(pid)
            for w in p.get('warnings', []):
                warns.append('%s PAGEWARN %s' % (pid, w))
            for g in p.get('generated', []) + p.get('wiring', []):
                key = g.get('key') if isinstance(g, dict) else None
                if key:
                    try:
                        b = wiki.block(pid, key)
                        if isinstance(b, dict) and b.get('error'):
                            errs.append('%s BLOCK %s：%s' % (pid, key, b['error']))
                    except Exception as e:  # noqa: BLE001
                        errs.append('%s BLOCK %s 例外：%s' % (pid, key, e))
            r = wiki.refcheck(pid)
            for w in r['warnings']:
                (errs if '已經沒有' in w else warns).append('%s REF %s' % (pid, w))
        except Exception:  # noqa: BLE001
            errs.append('%s PAGE 例外：%s' % (pid, traceback.format_exc(limit=2)))

    cfg_cache = {}
    for pid in pages:
        path = wiki._index()[pid][0]
        text = io.open(path, encoding='utf-8').read()
        for m in re.finditer(r'^```db\s+(\S+)([^\n]*)\n(.*?)^```', text, re.S | re.M):
            src, opts, body = m.group(1), m.group(2), m.group(3)
            if src.startswith('cfg:'):
                name = src[4:]
                if name not in cfg_cache:
                    try:
                        cfg_cache[name] = wiki.cfg_rows(name)
                    except Exception as e:  # noqa: BLE001
                        cfg_cache[name] = e
                rows = cfg_cache[name]
                if isinstance(rows, Exception):
                    errs.append('%s DB cfg:%s 讀不到：%s' % (pid, name, rows))
                    continue
                keys = set()
                for r in rows[:2000]:
                    keys.update(r.keys())
                keys |= {'#', 'loc', 'icon'}
            else:
                keys = data_keys(src)
                if keys is None:
                    errs.append('%s DB 未知資料 %s' % (pid, src))
                    continue
            keys = set(keys) | set(re.findall(r'join:(\w+)=', opts))
            for tok in opts.split():
                f = tok
                if f.startswith(('sort:', 'each:')):
                    f = f.split(':', 1)[1].lstrip('-')
                elif f.startswith('join:'):
                    continue
                else:
                    mm = re.match(r'([\w.]+)\s*(?:!=|>=|<=|\^=|=)', f)
                    if not mm:
                        continue
                    f = mm.group(1)
                base = re.split(r'[>.*+]', f, 1)[0]
                if base and base not in keys:
                    errs.append('%s DB %s 篩選／排序欄位 %s 不在資料欄' % (pid, src, tok))
            for line in body.split('\n'):
                line = line.strip()
                if not line or line.startswith(('|', '@', '=', '#')) and not line.startswith('# |'):
                    if not line.startswith('# |'):
                        continue
                if '|' not in line:
                    continue
                _head, _, field = line.partition('|')
                field = field.strip()
                if not field or '{' in field or field.startswith('_') or keys is None:
                    continue
                base = re.split(r'[>:@~*+.]', field, 1)[0].strip()
                if base and base not in keys and not base.startswith('_') and base != 'it':
                    errs.append('%s DB %s 欄位 %s（%s）不在表欄 %s…' % (pid, src, field, base, sorted(keys)[:8]))

    print('pages=%d' % len(pages))
    for e in errs:
        print('ERR ', e)
    for w in warns:
        print('WARN', w)
    print('errors=%d warns=%d' % (len(errs), len(warns)))
    return 1 if errs else 0


def _cli():
    we = os.environ.get('BMC_WIKI_WE')
    if not we:
        print('BMC_WIKI_WE 未設（應為遊戲 WebEditor~）', file=sys.stderr)
        return 2
    we = os.path.abspath(we)
    sys.path.insert(0, we)
    os.chdir(we)
    import wiki  # noqa: E402
    # 無遊戲 data_keys 時，只認 cfg:（人物庫檢查留給遊戲 wrapper）
    return run(wiki, we, data_keys=lambda _k: None)


if __name__ == '__main__':
    raise SystemExit(_cli())
