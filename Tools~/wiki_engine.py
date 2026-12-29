# -*- coding: utf-8 -*-
"""BMC.Tools wiki 頁面引擎。

負責：md 解析、頁索引、page_list／page／block／refcheck 殼層、通用區塊工具。
不負責：Luban／設定表、wgen 產生器、人物／名詞資料庫、部門內容——由遊戲端注入 hooks。

用法（遊戲 WebEditor~/wiki.py）：
    from wiki_engine import WikiEngine, table, checks, cached
    engine = WikiEngine(wiki_dir=..., depts=..., rel=..., generators=..., check_ref=...,
                        wiring={...}, page_extra_warnings=...)
    page_list = engine.page_list
    page = engine.page
    ...
"""
from __future__ import annotations

import glob
import io
import os
import re
from typing import Any, Callable, Dict, Iterable, List, Optional, Sequence, Tuple

# ================================================================ 快取／區塊工具


def cached(store: dict, key: str, paths: Sequence[str], build: Callable[[], Any]) -> Any:
    """paths 任何一個 mtime 變了就重算。store 由呼叫端持有（通常是模組級 _cache）。"""
    stamp = tuple(os.path.getmtime(p) if os.path.exists(p) else 0 for p in paths)
    hit = store.get(key)
    if hit and hit[0] == stamp:
        return hit[1]
    val = build()
    store[key] = (stamp, val)
    return val


def table(title: str, columns, rows, note: str = '') -> dict:
    return {'type': 'table', 'title': title, 'note': note, 'columns': columns, 'rows': rows}


def checks(title: str, items) -> dict:
    return {'type': 'checks', 'title': title, 'items': items}


def parse_md(path: str) -> Tuple[dict, dict]:
    """回 (frontmatter meta, {章節名: 內文})。章節以 ## 標題切開。"""
    text = io.open(path, encoding='utf-8').read()
    meta, body = {}, text
    if text.startswith('---'):
        _, head, body = text.split('---', 2)
        for line in head.strip().splitlines():
            k, _, v = line.partition(':')
            meta[k.strip()] = v.strip()
    sections, cur = {}, None
    for line in body.splitlines():
        m = re.match(r'^##\s+(.+)$', line)
        if m:
            cur = m.group(1).strip()
            sections[cur] = []
        elif cur:
            sections[cur].append(line)
    return meta, {k: '\n'.join(v).strip() for k, v in sections.items()}


def meta_list(meta: dict, key: str) -> List[str]:
    return [x.strip() for x in meta.get(key, '').split(',') if x.strip()]


# 預設引用 regex（遊戲可覆寫／擴充）
REF_RE = re.compile(r'`(atom|formula|const|loc|vt|npc):([^`]+)`')
PDB_REF_RE = re.compile(
    r'`(person|clan|castle|term|kami|slot|koku|ring|story|job|signal|tier|sound):([\w\-]+)`'
)


class WikiEngine:
    """頁面引擎。generators／check_ref／wiring 由遊戲填入。"""

    def __init__(
        self,
        *,
        wiki_dir: str,
        depts: Sequence[str] = ('eng', 'design', 'art'),
        rel: Callable[[str], str],
        generators: Callable[[], dict],
        check_ref: Callable[[str, str], Tuple[bool, str]],
        wiring: Optional[Dict[str, Callable[[dict], Any]]] = None,
        page_extra_warnings: Optional[Callable[[str], Iterable[str]]] = None,
        ref_patterns: Optional[Sequence[re.Pattern]] = None,
    ):
        self.wiki_dir = wiki_dir
        self.depts = tuple(depts)
        self.rel = rel
        self.generators = generators
        self.check_ref = check_ref
        self.wiring = wiring or {}
        self.page_extra_warnings = page_extra_warnings
        self.ref_patterns = list(ref_patterns) if ref_patterns is not None else [REF_RE, PDB_REF_RE]

    # ------------------------------------------------------------ 索引

    def index(self) -> Dict[str, Tuple[str, str]]:
        """頁 id -> (md 路徑, 部門)。根目錄部門是 ''；同 id 兩次直接報錯。"""
        idx = {}
        for dept in ('',) + self.depts:
            for path in sorted(glob.glob(os.path.join(self.wiki_dir, dept, '*.md'))):
                pid = os.path.splitext(os.path.basename(path))[0]
                if pid in idx:
                    raise ValueError(
                        'wiki 頁 id 重複：%s（%s 與 %s）'
                        % (pid, self.rel(idx[pid][0]), self.rel(path))
                    )
                idx[pid] = (path, dept)
        return idx

    def page_list(self) -> List[dict]:
        out = []
        for pid, (path, dept) in self.index().items():
            meta, _ = parse_md(path)
            out.append({
                'id': pid,
                'title': meta.get('title', ''),
                'summary': meta.get('summary', ''),
                'kind': meta.get('kind', ''),
                'topic': meta.get('topic', ''),
                'order': meta.get('order', ''),
                'dept': dept,
                'also': meta_list(meta, 'also'),
                'tags': meta_list(meta, 'tags'),
                'wired': any(meta.get(k) for k in ('consts', 'valuetypes', 'symbols', 'gen')),
            })
        return sorted(out, key=lambda r: r['id'])

    def _load(self, pid: str) -> Tuple[str, dict, dict]:
        if not re.fullmatch(r'[\w\-]+', pid):
            raise KeyError(pid)
        path = self.index().get(pid, (None,))[0]
        if not path:
            raise KeyError(pid)
        meta, sections = parse_md(path)
        return path, meta, sections

    # ------------------------------------------------------------ API

    def page(self, pid: str) -> dict:
        """開頁只讀 md，不碰設定表與程式。產生／接線是按鈕，點了才走 block()。"""
        path, meta, sections = self._load(pid)
        generated = [
            {'key': 'gen:' + k, 'title': t, 'open': bool(getattr(fn, 'auto_open', False))}
            for k, t, fn in self.generators().get(meta.get('gen', ''), [])
        ]
        wiring = []
        for key, title in (('consts', '常數'), ('valuetypes', 'ValueType'), ('symbols', '誰在用')):
            if meta_list(meta, key) and key in self.wiring:
                wiring.append({'key': key, 'title': title})

        system = meta.get('kind', '') not in ('plan', 'script', 'note') and (generated or wiring)
        warns = [
            '「%s」還沒寫' % w
            for w in ('規則', '延伸點', '待決定')
            if system and not sections.get(w)
        ]
        return {
            'id': pid,
            'title': meta.get('title', pid),
            'summary': meta.get('summary', ''),
            'kind': meta.get('kind', ''),
            'autolink': meta.get('autolink', ''),
            'source': self.rel(path),
            'dept': self.index()[pid][1],
            'also': meta_list(meta, 'also'),
            'tags': meta_list(meta, 'tags'),
            'generated': generated,
            'wiring': wiring,
            'sections': sections,
            'warnings': warns,
        }

    def block(self, pid: str, key: str) -> Any:
        """算一塊：gen:<名字> 或 wiring 註冊的 consts／valuetypes／symbols。"""
        _, meta, _ = self._load(pid)
        if key.startswith('gen:'):
            for k, _, fn in self.generators().get(meta.get('gen', ''), []):
                if 'gen:' + k == key:
                    return fn()
            raise KeyError(key)
        handler = self.wiring.get(key)
        if handler:
            return handler(meta)
        raise KeyError(key)

    def refcheck(self, pid: str) -> dict:
        """檢查手寫說明裡的 `種類:值` 指向還在不在。"""
        _, _, sections = self._load(pid)
        refs, warns = {}, []
        for body in sections.values():
            for pat in self.ref_patterns:
                for m in pat.finditer(body):
                    k = '%s:%s' % (m.group(1), m.group(2))
                    if k in refs:
                        continue
                    ok, label = self.check_ref(m.group(1), m.group(2))
                    refs[k] = {'ok': ok, 'label': label}
                    if not ok:
                        warns.append('手寫說明指到 `%s`，但資料裡已經沒有它了' % k)
        if self.page_extra_warnings:
            try:
                warns += list(self.page_extra_warnings(pid))
            except Exception as e:  # noqa: BLE001 — 額外檢查失敗不擋主檢查
                warns.append('額外頁面檢查跑不了：%s' % e)
        return {'refs': refs, 'warnings': warns}
