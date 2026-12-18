# -*- coding: utf-8 -*-
"""比對 UI 預覽網頁與遊戲端用到的 bmc-* class（工單 wx-t453 第 2 項）。

預覽（ArtProject~/UIDesign/web/app.js、fixtures.js、index.html）要模擬 C# 在執行期
new 出來的元素；用的 class 必須和遊戲一樣，真的 USS 才套得上。這支把兩邊的 class 抓出來比：

  A 預覽：上述三個檔裡所有字串（含模板字串、'x'+(c?'a':'b') 拼接）中的 bmc-* token
  B 遊戲：C#（Assets/CodePatch、Assets/Code、BMC.UIToolkit 套件兩份來源）字串裡的 bmc-* token
          ＋ Assets/yoo/DefaultPackage/UIT/*.uxml 的 class 屬性
  參考：  Assets/yoo/DefaultPackage/UIT/*.uss 選擇器裡的 .bmc-*
          ArtProject~/UIDesign/snapshots/**/*.json 的 cls（Play 匯出的 UI 樹，預覽有些頁直接畫它）

「只有遊戲有」分層（比對本身逐字、不模糊）：
  - 預覽有碰的 BEM 區塊（第一個 __ 或 -- 之前）內、且快照也沒有 → 算差異（同一元件漏了子元素或修飾）
  - 快照裡有 → 預覽經快照呈現，列參考
  - 預覽完全沒碰的區塊 → 預覽沒模擬那個面板，列參考
  動態前綴（'bmc-x--'+v、$"bmc-x--{v}"）展不開時列「無法靜態判定」；另一邊符合該前綴的 class 列參考不算差異。

用法：
  python ArtProject~/UIDesign/check_classes.py            摘要＋明細
  python ArtProject~/UIDesign/check_classes.py --brief    只印摘要與差異
  python ArtProject~/UIDesign/check_classes.py --json OUT 另存完整結果 JSON（OUT 請放專案外）

結束碼：只有預覽有／只有遊戲有（扣掉白名單與動態前綴可涵蓋者）合計 0 筆 → 0，否則 1。
白名單：同資料夾 check_classes_allow.txt，一行一個 class，可加「# 理由」；不存在視為空。

只讀檔，不寫專案檔、不開伺服器；純標準庫。
"""
import argparse, glob, io, json, os, re, sys

sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding='utf-8', errors='replace')

# 【路徑一律從腳本自己的位置推出來】這支在 ArtProject~/UIDesign/，專案根目錄是上兩層。
def configure(project_root, settings_path):
    global ROOT, WEB, PREVIEW_FILES, UIT_DIR, CS_DIRS, FRAMEWORK_GLOBS, ALLOW_FILE, SNAP_DIR
    ROOT = os.path.abspath(project_root)
    with open(settings_path, encoding='utf-8-sig') as source:
        settings = json.load(source)
    path = lambda value: os.path.abspath(os.path.join(ROOT, value))
    WEB = path(settings['previewDir'])
    PREVIEW_FILES = settings['previewFiles']
    UIT_DIR = path(settings['uitDir'])
    CS_DIRS = [path(value) for value in settings['codeDirs']]
    FRAMEWORK_GLOBS = [path(value) for value in settings.get('frameworkGlobs', [])]
    ALLOW_FILE = path(settings['allowFile'])
    SNAP_DIR = path(settings['snapshotDir'])


TOKEN = re.compile(r'(?<![A-Za-z0-9_-])bmc-[A-Za-z0-9_-]*')


def rel(p):
    try:
        return os.path.relpath(p, ROOT).replace('\\', '/')
    except ValueError:
        return p.replace('\\', '/')


def read(p):
    with open(p, 'rb') as f:
        b = f.read()
    for enc in ('utf-8-sig', 'cp950'):
        try:
            return b.decode(enc)
        except UnicodeDecodeError:
            pass
    return b.decode('utf-8', 'replace')


# ─────────────────────────── 字串常值掃描 ───────────────────────────
# 每個常值回傳 dict(segs=[(text, offset)], holes=[hole_source], start, end)
# segs 與 holes 交錯：segs[0] hole[0] segs[1] hole[1] ... segs[n]

class Lit:
    __slots__ = ('segs', 'holes', 'start', 'end')

    def __init__(self, start):
        self.segs, self.holes, self.start, self.end = [], [], start, start


def scan_js(src, base=0):
    """JS：處理 // /* */ 註解、' " ` 字串、${} 巢狀、粗略的正規式常值。回傳 (lits, 去註解碼)。"""
    lits, i, n = [], 0, len(src)
    prev_sig = ''  # 前一個非空白字元，用來判斷 / 是除號還是正規式

    def read_template(i):
        lit = Lit(base + i)
        i += 1
        buf, seg_start = [], i
        while i < n:
            c = src[i]
            if c == '\\':
                buf.append(src[i:i + 2]); i += 2; continue
            if c == '`':
                lit.segs.append((''.join(buf), base + seg_start)); lit.end = base + i + 1
                return lit, i + 1
            if c == '$' and i + 1 < n and src[i + 1] == '{':
                lit.segs.append((''.join(buf), base + seg_start)); buf = []
                j, depth = i + 2, 1
                k = j
                while k < n and depth:
                    ch = src[k]
                    if ch in '\'"':
                        k = skip_quote(src, k, ch); continue
                    if ch == '`':
                        _, k = read_template_at(k); continue
                    if ch == '{': depth += 1
                    elif ch == '}': depth -= 1
                    k += 1
                hole = src[j:k - 1]
                lit.holes.append(hole)
                # 洞裡的字串也要掃（例如 ${sel?' bmc-x':''}）
                sub, _ = scan_js(hole, base + j)
                lits.extend(sub)
                i = k; seg_start = i; continue
            buf.append(c); i += 1
        lit.segs.append((''.join(buf), base + seg_start)); lit.end = base + n
        return lit, n

    def read_template_at(k):
        return read_template(k)

    out = []
    while i < n:
        c = src[i]
        if c == '/' and i + 1 < n and src[i + 1] == '/':
            j = src.find('\n', i); j = n if j < 0 else j
            out.append(' ' * (j - i)); i = j; continue
        if c == '/' and i + 1 < n and src[i + 1] == '*':
            j = src.find('*/', i + 2); j = n if j < 0 else j + 2
            out.append(re.sub(r'[^\n]', ' ', src[i:j])); i = j; continue
        if c == '/' and (prev_sig == '' or prev_sig in '(,=:[!&|?{};+-*%<>~^'):
            j = i + 1; in_cls = False
            while j < n and src[j] != '\n':
                if src[j] == '\\': j += 2; continue
                if src[j] == '[': in_cls = True
                elif src[j] == ']': in_cls = False
                elif src[j] == '/' and not in_cls: break
                j += 1
            out.append(src[i:j + 1]); i = j + 1; prev_sig = '/'; continue
        if c in '\'"':
            j = skip_quote(src, i, c)
            lit = Lit(base + i); lit.segs.append((unescape(src[i + 1:j - 1]), base + i + 1)); lit.end = base + j
            lits.append(lit); out.append(src[i:j]); i = j; prev_sig = c; continue
        if c == '`':
            lit, j = read_template(i)
            lits.append(lit); out.append(src[i:j]); i = j; prev_sig = '`'; continue
        if not c.isspace():
            prev_sig = c
        out.append(c); i += 1
    return lits, ''.join(out)


def skip_quote(src, i, q):
    j, n = i + 1, len(src)
    while j < n:
        if src[j] == '\\': j += 2; continue
        if src[j] == q: return j + 1
        if src[j] == '\n': return j  # 未閉合，保守收尾
        j += 1
    return n


def unescape(s):
    return re.sub(r'\\(.)', r'\1', s)


def scan_cs(src):
    """C#：// /* */ 註解、'c' 字元、"..." @"..." $"..." $@"..." 字串，$ 的 {} 洞。"""
    lits, i, n = [], 0, len(src)
    while i < n:
        c = src[i]
        if c == '/' and i + 1 < n and src[i + 1] == '/':
            j = src.find('\n', i); i = n if j < 0 else j; continue
        if c == '/' and i + 1 < n and src[i + 1] == '*':
            j = src.find('*/', i + 2); i = n if j < 0 else j + 2; continue
        if c == '\'':
            j = i + 1
            while j < n and src[j] != '\'' and src[j] != '\n':
                j += 2 if src[j] == '\\' else 1
            i = j + 1; continue
        m = re.match(r'(\$@|@\$|\$|@)?"', src[i:i + 3])
        if m and (m.group(1) or c == '"'):
            pre = m.group(1) or ''
            verb, interp = '@' in pre, '$' in pre
            lit = Lit(i)
            j = i + len(pre) + 1
            buf, seg_start = [], j
            while j < n:
                ch = src[j]
                if not verb and ch == '\\':
                    buf.append(src[j + 1] if j + 1 < n else ''); j += 2; continue
                if ch == '"':
                    if verb and j + 1 < n and src[j + 1] == '"':
                        buf.append('"'); j += 2; continue
                    break
                if not verb and ch == '\n':
                    break
                if interp and ch == '{':
                    if j + 1 < n and src[j + 1] == '{':
                        buf.append('{'); j += 2; continue
                    lit.segs.append((''.join(buf), seg_start)); buf = []
                    k, depth = j + 1, 1
                    while k < n and depth:
                        if src[k] == '"':
                            k = skip_quote(src, k, '"'); continue
                        if src[k] == '{': depth += 1
                        elif src[k] == '}': depth -= 1
                        k += 1
                    hole = src[j + 1:k - 1]
                    lit.holes.append(hole)
                    sub = scan_cs(hole)
                    for s in sub:  # 洞裡的字串位置換算回原檔
                        s.segs = [(t, o + j + 1) for t, o in s.segs]
                        s.start += j + 1; s.end += j + 1
                    lits.extend(sub)
                    j = k; seg_start = j; continue
                if interp and ch == '}' and j + 1 < n and src[j + 1] == '}':
                    buf.append('}'); j += 2; continue
                buf.append(ch); j += 1
            lit.segs.append((''.join(buf), seg_start)); lit.end = j + 1
            lits.append(lit); i = j + 1; continue
        i += 1
    return lits


# ─────────────────────────── 拼接展開 ───────────────────────────

def split_ternary(expr):
    """expr 是 cond ? A : B（最外層），A、B 各為單一字串常值 → 回傳 [A, B] 的內容；否則 None。"""
    e = expr.strip()
    while e.startswith('(') and e.endswith(')') and balanced(e[1:-1]):
        e = e[1:-1].strip()
    depth, q, colon = 0, None, None
    k = 0
    while k < len(e):
        ch = e[k]
        if ch in '\'"`':
            k = skip_quote(e, k, ch); continue
        if ch in '([{': depth += 1
        elif ch in ')]}': depth -= 1
        elif ch == '?' and depth == 0 and q is None and e[k + 1:k + 2] not in ('?', '.'):
            q = k
        elif ch == ':' and depth == 0 and q is not None:
            colon = k; break
        k += 1
    if q is None or colon is None:
        return None
    outs = []
    for part in (e[q + 1:colon], e[colon + 1:]):
        p = part.strip()
        mm = re.fullmatch(r"'([^'\\]*)'|\"([^\"\\]*)\"|`([^`$\\]*)`", p)
        if mm:
            outs.append(next(g for g in mm.groups() if g is not None))
            continue
        # ' bmc-x--'+size：以空白開頭的字串再接別的 → 對前面的 token 而言等於空白（後面的另由該常值自己掃）
        lead = re.match(r"""(['"`])(\s[^'"`]*)\1\s*\+""", p)
        if lead:
            outs.append(lead.group(2))
            continue
        nested = split_ternary(p)
        if nested is None:
            return None
        outs.extend(nested)
    return outs


def balanced(s):
    d = 0
    for ch in s:
        if ch == '(': d += 1
        elif ch == ')':
            d -= 1
            if d < 0: return False
    return d == 0


def next_operand(code, pos):
    """code[pos:] 若以 + 開頭，回傳 + 後面的運算元原文（字串常值、括號群組或識別字/成員鏈）。"""
    m = re.match(r'\s*\+\s*', code[pos:])
    if not m:
        return None
    k = pos + m.end()
    if k >= len(code):
        return None
    ch = code[k]
    if ch in '\'"`':
        return ('lit', k)
    if ch == '(':
        d, j = 0, k
        while j < len(code):
            c = code[j]
            if c in '\'"`':
                j = skip_quote(code, j, c); continue
            if c == '(': d += 1
            elif c == ')':
                d -= 1
                if d == 0: break
            j += 1
        tail = re.match(r'\s*[A-Za-z_][\w.]*', code[j + 1:])  # 轉型 (int)own
        return ('expr', code[k:j + 1] + (tail.group(0) if tail and re.fullmatch(r'\(\s*\w+\s*\)', code[k:j + 1]) else ''))
    mm = re.match(r'[$@]?[A-Za-z_][\w.]*(\s*\[[^\]]*\]|\s*\([^)]*\))?', code[k:])
    return ('expr', mm.group(0) if mm else code[k:k + 30])


class Collector:
    def __init__(self):
        self.classes = {}   # cls -> [loc]
        self.dynamic = []   # (prefix, loc, expr)

    def add(self, cls, loc):
        self.classes.setdefault(cls, []).append(loc)

    def dyn(self, prefix, loc, expr):
        self.dynamic.append((prefix, loc, expr.strip()[:80]))


def line_of(src, off, cache={}):
    key = id(src)
    if key not in cache:
        cache.clear()
        cache[key] = [m.start() for m in re.finditer('\n', src)]
    import bisect
    return bisect.bisect_right(cache[key], off) + 1


def harvest(lits, src, code_for_plus, path, col, lit_at=None):
    """從字串常值抓 token；碰到片段結尾且後面接 ${} 或 + 的 token 嘗試展開。"""
    for lit in lits:
        nseg = len(lit.segs)
        for si, (text, off) in enumerate(lit.segs):
            for m in TOKEN.finditer(text):
                tok = m.group(0)
                loc = f'{rel(path)}:{line_of(src, off + m.start())}'
                at_end = m.end() == len(text)
                if si > 0 and m.start() == 0:
                    pass  # 前面是 ${...} 洞：token 本身仍記錄（罕見）
                if at_end and si < nseg - 1:
                    # 後面接模板洞
                    hole = lit.holes[si]
                    alts = split_ternary(hole)
                    nxt = lit.segs[si + 1][0]
                    tail = re.match(r'[A-Za-z0-9_-]*', nxt).group(0)
                    if alts is not None:
                        for a in alts:
                            emit_join(col, tok, a + tail, loc, hole)
                    else:
                        col.dyn(tok, loc, '${' + hole + '}')
                    continue
                if at_end and si == nseg - 1:
                    op = next_operand(code_for_plus, lit.end)
                    if op is not None:
                        kind, val = op
                        if kind == 'lit':
                            other = lit_at.get(val) if lit_at else None
                            if other is not None:
                                emit_join(col, tok, other.segs[0][0], loc, 'literal')
                                continue
                            col.dyn(tok, loc, code_for_plus[val:val + 40]); continue
                        alts = split_ternary(val)
                        if alts is not None:
                            for a in alts:
                                emit_join(col, tok, a, loc, val)
                            continue
                        # (' bmc-x--'+size) 這類：括號裡第一個是以空白開頭的字串 → token 本身已完整
                        lead = re.match(r"""[\s(]*['"`](\s?)""", val)
                        if lead and lead.group(1):
                            col.add(tok, loc); continue
                        col.dyn(tok, loc, '+ ' + val); continue
                if tok.endswith('-') or tok.endswith('_'):
                    col.dyn(tok, loc, '(字串結尾為前綴，用法在別處)'); continue
                col.add(tok, loc)


def emit_join(col, tok, follow, loc, expr):
    m = re.match(r'[A-Za-z0-9_-]*', follow)
    full = tok + m.group(0)
    if full.endswith('-') or full.endswith('_') or full == 'bmc-':
        col.dyn(full, loc, expr)
    else:
        col.add(full, loc)
    # follow 後面若還有獨立的 bmc- token（' bmc-x'），已由 follow 本身的常值掃到


# ─────────────────────────── 各來源 ───────────────────────────

def collect_preview():
    col = Collector()
    for name in PREVIEW_FILES:
        p = os.path.join(WEB, name)
        if not os.path.exists(p):
            continue
        src = read(p)
        if name.endswith('.html'):
            # HTML：class 屬性與 <script> 內字串
            for m in re.finditer(r'class\s*=\s*"([^"]*)"|class\s*=\s*\'([^\']*)\'', src):
                val = m.group(1) if m.group(1) is not None else m.group(2)
                for t in TOKEN.finditer(val):
                    col.add(t.group(0), f'{rel(p)}:{line_of(src, m.start())}')
            for m in re.finditer(r'<script[^>]*>(.*?)</script>', src, re.S):
                lits, code = scan_js(m.group(1), m.start(1))
                full = src[:m.start(1)] + code
                harvest(lits, src, full, p, col, {l.start: l for l in lits})
            continue
        lits, code = scan_js(src)
        harvest(lits, src, code, p, col, {l.start: l for l in lits})
    return col


def framework_roots():
    roots = []
    for g in FRAMEWORK_GLOBS:
        roots.extend(d for d in glob.glob(g) if os.path.isdir(d))
    return roots


def collect_cs():
    col = Collector()
    files = []
    for d in CS_DIRS + framework_roots():
        files.extend(glob.glob(os.path.join(d, '**', '*.cs'), recursive=True))
    seen = set()
    for p in files:
        if os.sep + 'Samples~' + os.sep in p:
            continue
        rp = os.path.normcase(os.path.abspath(p))
        if rp in seen:
            continue
        seen.add(rp)
        src = read(p)
        if 'bmc-' not in src:
            continue
        lits = scan_cs(src)
        harvest(lits, src, src, p, col, {l.start: l for l in lits})
    return col, len(seen)


def collect_uxml():
    col = Collector()
    paths = glob.glob(os.path.join(UIT_DIR, '*.uxml'))
    for r in framework_roots():
        paths += [p for p in glob.glob(os.path.join(r, '**', '*.uxml'), recursive=True) if 'Samples~' not in p]
    for p in paths:
        src = read(p)
        for m in re.finditer(r'\bclass\s*=\s*"([^"]*)"', src):
            for t in TOKEN.finditer(m.group(1)):
                col.add(t.group(0), f'{rel(p)}:{line_of(src, m.start())}')
    return col


def collect_uss():
    col = Collector()
    paths = glob.glob(os.path.join(UIT_DIR, '*.uss'))
    for p in paths:
        src = read(p)
        no_comment = re.sub(r'/\*.*?\*/', lambda m: re.sub(r'[^\n]', ' ', m.group(0)), src, flags=re.S)
        # 只看選擇器（{ 之前），不看宣告區塊
        for m in re.finditer(r'([^{}]+)\{[^{}]*\}', no_comment):
            sel = m.group(1)
            for t in re.finditer(r'\.(bmc-[A-Za-z0-9_-]+)', sel):
                col.add(t.group(1), f'{rel(p)}:{line_of(src, m.start(1) + t.start())}')
    return col


def block(c):
    m = re.match(r'(.+?)(__|--)', c)
    return m.group(1) if m else c.rstrip('-_')


def collect_snapshots():
    col = Collector()
    for p in glob.glob(os.path.join(SNAP_DIR, '**', '*.json'), recursive=True):
        src = read(p)
        for m in re.finditer(r'"cls"\s*:\s*"([^"]*)"', src):
            for t in TOKEN.finditer(m.group(1)):
                col.add(t.group(0), f'{rel(p)}')
    return col


def load_allow():
    allow = {}
    if not os.path.exists(ALLOW_FILE):
        return allow
    for raw in read(ALLOW_FILE).splitlines():
        line = raw.strip()
        if not line or line.startswith('#'):
            continue
        cls, _, why = line.partition('#')
        cls = cls.strip()
        if cls:
            allow[cls] = why.strip()
    return allow


# ─────────────────────────── 主程式 ───────────────────────────

def main():
    ap = argparse.ArgumentParser(description='比對 UI 預覽與遊戲端的 bmc-* class')
    ap.add_argument('--brief', action='store_true', help='只印摘要與差異，不印動態與死樣式明細')
    ap.add_argument('--json', metavar='OUT', help='另存完整結果 JSON')
    ap.add_argument('--limit', type=int, default=0, help='每節最多列幾筆（0＝全部）')
    ap.add_argument('--project-root', required=True)
    ap.add_argument('--config', required=True)
    args = ap.parse_args()
    configure(args.project_root, args.config)

    pv = collect_preview()
    cs, ncs = collect_cs()
    ux = collect_uxml()
    us = collect_uss()
    sn = collect_snapshots()
    allow = load_allow()

    A = set(pv.classes)
    B_cs, B_ux, USS, SNAP = set(cs.classes), set(ux.classes), set(us.classes), set(sn.classes)
    B = B_cs | B_ux
    game_prefixes = sorted({p for p, _, _ in cs.dynamic})
    prev_prefixes = sorted({p for p, _, _ in pv.dynamic})

    def covered(c, prefixes):
        return [p for p in prefixes if c.startswith(p) and len(c) > len(p)]

    # 遊戲有、預覽沒有的 class 大多是「預覽根本沒模擬那個面板」。以 BEM 區塊（第一個 __ 或 -- 之前）
    # 分兩層：預覽碰過的區塊 → 算差異（同一元件漏了子元素或修飾）；沒碰過 → 只列參考，不影響結束碼。
    prev_blocks = {block(c) for c in A} | {block(p) for p in prev_prefixes}
    only_prev, only_prev_dyn, only_game, only_game_dyn, only_game_out, only_game_snap = [], [], [], [], [], []
    for c in sorted(A - B):
        if c in allow:
            continue
        (only_prev_dyn if covered(c, game_prefixes) else only_prev).append(c)
    for c in sorted(B - A):
        if c in allow:
            continue
        if covered(c, prev_prefixes):
            only_game_dyn.append(c)
        elif c in SNAP:
            only_game_snap.append(c)  # 預覽經快照畫出來，不是 app.js 自己建的
        elif block(c) in prev_blocks:
            only_game.append(c)
        else:
            only_game_out.append(c)
    allowed_hit = sorted(c for c in allow if c in (A ^ B))  # 命中：本來會列為差異
    allowed_stale = sorted(c for c in allow if c not in (A ^ B))
    dead = sorted(c for c in USS - A - B if not covered(c, game_prefixes))
    dead_dyn = sorted(c for c in USS - A - B if covered(c, game_prefixes))

    def head(xs):
        return xs if not args.limit else xs[:args.limit]

    def where(c):
        s = []
        if c in pv.classes: s.append('預覽 ' + pv.classes[c][0])
        if c in cs.classes: s.append('C# ' + cs.classes[c][0])
        if c in ux.classes: s.append('UXML ' + ux.classes[c][0])
        s.append('USS有' if c in USS else 'USS無')
        if c in SNAP: s.append('快照有')
        return '；'.join(s)

    print('== bmc-* class 比對：UI 預覽 vs 遊戲 ==')
    print(f'根目錄 {ROOT}')
    print(f'框架來源：' + ('、'.join(rel(r) for r in framework_roots()) or '（找不到）'))
    print(f'預覽 class {len(A)}｜遊戲 class {len(B)}（C# {len(B_cs)}，掃 {ncs} 檔；UXML {len(B_ux)}）｜USS 選擇器 class {len(USS)}')
    print(f'白名單 {len(allow)} 筆（{rel(ALLOW_FILE)}）')
    print()
    print(f'[差異] 只有預覽有：{len(only_prev)}')
    print(f'[差異] 只有遊戲有（預覽有碰的 BEM 區塊內）：{len(only_game)}')
    print(f'[參考] 只有遊戲有（預覽沒模擬的區塊，不算差異）：{len(only_game_out)}')
    print(f'[參考] 只有遊戲有、但快照裡有（預覽經快照呈現，不算差異）：{len(only_game_snap)}')
    print(f'[參考] 預覽有、遊戲由動態前綴可能產生：{len(only_prev_dyn)}')
    print(f'[參考] 遊戲有、預覽由動態前綴可能產生：{len(only_game_dyn)}')
    print(f'[無法靜態判定] 預覽 {len(pv.dynamic)} 處（{len(prev_prefixes)} 種前綴）｜C# {len(cs.dynamic)} 處（{len(game_prefixes)} 種前綴）')
    print(f'[死樣式參考] USS 有規則、兩邊都沒用到：{len(dead)}（另 {len(dead_dyn)} 個可能由 C# 動態前綴產生）')
    if allowed_stale:
        print(f'[白名單] 已無差異、可移除：{len(allowed_stale)}')

    def section(title, xs, fn):
        print(); print(f'── {title}（{len(xs)}）')
        for x in head(xs):
            print('  ' + fn(x))

    section('只有預覽有', only_prev, lambda c: f'{c}　← {where(c)}')
    section('只有遊戲有（預覽有碰的區塊內）', only_game, lambda c: f'{c}　← {where(c)}')
    if not args.brief:
        section('預覽有、C# 動態前綴可能產生（不算差異）', only_prev_dyn,
                lambda c: f'{c}　← 前綴 {"、".join(covered(c, game_prefixes))}；{where(c)}')
        section('遊戲有、預覽動態前綴可能產生（不算差異）', only_game_dyn,
                lambda c: f'{c}　← 前綴 {"、".join(covered(c, prev_prefixes))}；{where(c)}')

        def dyn_fn(item, pool):
            p, loc, expr = item
            cands = sorted(c for c in pool if c.startswith(p) and c != p)
            cs_ = '、'.join(cands[:8]) + ('…' if len(cands) > 8 else '')
            return f'{p}*　{loc}　{expr}' + (f'　→ 已知候選：{cs_}' if cands else '')
        section('只有遊戲有、快照裡有（不算差異）', only_game_snap, lambda c: f'{c}　← {where(c)}')
        section('只有遊戲有（預覽沒模擬的區塊，不算差異）', only_game_out, lambda c: f'{c}　← {where(c)}')
        stale = sorted(c for c in SNAP - B if not covered(c, game_prefixes))
        section('快照裡有、遊戲現在已不產生（快照可能過期；參考）', stale, lambda c: f'{c}　← {sn.classes[c][0]}')
        section('無法靜態判定：預覽', pv.dynamic, lambda it: dyn_fn(it, B | USS))
        section('無法靜態判定：C#', cs.dynamic, lambda it: dyn_fn(it, A | USS))
        section('死樣式參考（USS 有、兩邊都沒用；不算錯）', dead, lambda c: f'{c}　← {us.classes[c][0]}')
        if allow:
            section('白名單（命中中）', allowed_hit, lambda c: f'{c}　# {allow[c]}')
            section('白名單（已無差異，可移除）', allowed_stale, lambda c: c)

    if args.json:
        data = dict(only_preview=only_prev, only_game=only_game, only_game_unsimulated=only_game_out, only_game_in_snapshot=only_game_snap,
                    preview_covered_by_game_prefix=only_prev_dyn, game_covered_by_preview_prefix=only_game_dyn,
                    preview_dynamic=pv.dynamic, cs_dynamic=cs.dynamic, dead_uss=dead,
                    preview=pv.classes, cs=cs.classes, uxml=ux.classes, uss=us.classes, allow=allow)
        with open(args.json, 'w', encoding='utf-8') as f:
            json.dump(data, f, ensure_ascii=False, indent=1)

    diff = len(only_prev) + len(only_game)
    print()
    print('結果：' + ('0 差異' if diff == 0 else f'{diff} 筆差異'))
    return 1 if diff else 0


if __name__ == '__main__':
    sys.exit(main())
