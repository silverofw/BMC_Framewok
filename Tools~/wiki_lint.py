# -*- coding: utf-8 -*-
"""wiki 連結與頁面檢查。改 wiki 後、提交前跑到 0 錯（見 wiki_guide〈檢查〉）。
用法：python WebEditor~/wiki_lint.py [wiki 目錄]
檢查：
  1. 頁 id（檔名）不同資料夾不重名
  2. [[id]]、[[id#小節]]、/#id 指到存在的頁（/#@部門 只認 wiki.html DEPTS 的鍵）
  3. [[id]]〈小節〉〈小節〉… 與 [[id#小節]] 的小節，在目標頁有對應的 ## 或 ### 標題
     （wiki.html 沒有小節錨點，小節引用是文字慣例；標題比對去掉頭尾空白，
      另外容許「小節」寫成標題的前綴＝標題開頭到第一個全形括號／空白前一致，以 WARN 報）
  4. wiki 目錄旁的 wiki_site.js 有 TAGS 時：每頁 frontmatter 的 tags 有 1～3 個、都在 TAGS 裡，
     不再用 topic／also；TAGS 的每個 tag 至少有一張分類卡（TOPICS 的 tags）在用。
     沒有 TAGS 的專案照舊：frontmatter 的 topic 在 wiki_guide〈頁的主題〉清單內（依部門）；kind 只能是空／plan／script／note
  5. [[id#小節]] 寫法 wiki.html 不認（連結 regex 只吃 [\\w-]+），一律報錯
一般程式碼區塊（``` 圍起來）與行內 `…` 裡的不算；```db／```links 區塊的手寫格會畫連結，照查。
"""
import io, os, re, sys, glob, datetime
sys.stdout.reconfigure(encoding="utf-8")

def _load_depts():
    """部門清單：BMC_WIKI_DEPTS_JSON 或同目錄 wiki_depts.json；否則用內建預設。"""
    import json
    path = os.environ.get('BMC_WIKI_DEPTS_JSON')
    if not path:
        path = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'wiki_depts.json')
    if os.path.isfile(path):
        data = json.load(open(path, encoding='utf-8'))
        depts = tuple(data.get('depts', ('', 'eng', 'design', 'art')))
        names = data.get('names', {'': '共用', 'eng': '程式', 'design': '企劃', 'art': '美術'})
        hash_depts = set(data.get('hash_depts', ['art', 'design', 'eng', 'release']))
        return depts, names, hash_depts
    return (
        ('', 'eng', 'design', 'art'),
        {'': '共用', 'eng': '程式', 'design': '企劃', 'art': '美術'},
        {'art', 'design', 'eng', 'release'},
    )


# argv：wiki 目錄（可選）；預設 BMC_WIKI 或呼叫端應傳絕對路徑
WIKI = sys.argv[1] if len(sys.argv) > 1 else os.environ.get(
    'BMC_WIKI',
    os.path.join(os.path.dirname(os.path.abspath(__file__)), 'wiki'),
)
DEPTS, DEPT_NAME, HASH_DEPTS = _load_depts()

errors, warns = [], []
LONG_BYTES = 20 * 1024   # 單頁超過這麼大就拆子頁
STALE_DAYS = 60          # verified 超過這麼久就提醒重新核對


def parse(path):
    text = io.open(path, encoding='utf-8').read()
    meta, body = {}, text
    if text.startswith('---'):
        _, head, body = text.split('---', 2)
        for l in head.strip().splitlines():
            k, _, v = l.partition(':')
            meta[k.strip()] = v.strip()
    off = text.count(chr(10)) - body.count(chr(10))
    heads = []
    lines = []
    fence = False
    for i, l in enumerate(body.split(chr(10))):
        if l.lstrip().startswith('```'):
            if fence:
                fence = False
            else:
                fence = 'render' if re.match(r'\s*```(db|links)\b', l) else 'raw'
            lines.append((i + off, ''))
            continue
        if fence == 'raw':
            lines.append((i + off, ''))
            continue
        m = re.match(r'^(#{2,3})\s+(.+?)\s*$', l)
        if m:
            heads.append(m.group(2).strip())
        lines.append((i + off, re.sub(r'`[^`]*`', '', l)))
    return meta, heads, lines, text


# 1. 索引
idx = {}
for d in DEPTS:
    for p in sorted(glob.glob(os.path.join(WIKI, d, '*.md'))):
        pid = os.path.splitext(os.path.basename(p))[0]
        if pid in idx:
            errors.append('DUP_ID %s：%s 與 %s' % (pid, idx[pid][1], d))
            continue
        idx[pid] = (p, d)

pages = {pid: parse(p) for pid, (p, d) in idx.items()}

# 4. tag 清單（wiki_site.js 的 TAGS，一行一個 tag: [同義詞]）
def load_tags():
    site = os.path.join(os.path.dirname(os.path.abspath(WIKI)), 'wiki_site.js')
    if not os.path.isfile(site):
        return None, set()
    js = io.open(site, encoding='utf-8').read()
    m = re.search(r'^  TAGS: *\{(.*?)^  \}', js, re.M | re.S)
    if not m:
        return None, set()
    listed = re.findall(r"^\s*'?([^\s':\[/]+)'?: *\[", m.group(1), re.M)
    used = set()
    for lst in re.findall(r'\btags: *\[([^\]]*)\]', js):
        used.update(re.findall(r"'([^']+)'", lst))
    return listed, used


MAX_TAGS = 3
site_tags, card_tags = load_tags()
if site_tags is not None:
    for t in site_tags:
        if t not in card_tags:
            errors.append('TAG wiki_site.js：%s 沒有分類卡在用，有這個 tag 的頁會找不到入口' % t)
    for t in sorted(card_tags - set(site_tags)):
        errors.append('TAG wiki_site.js：分類卡用了 TAGS 沒有的 %s' % t)

# 主題清單（沒有 TAGS 的專案）
topics = {}
release_topics = set()
guide = pages.get('wiki_guide')
if guide and site_tags is None:
    t = guide[3]
    m = re.search(r'主題清單——(.+?)。要加新主題', t)
    if not m:
        errors.append('GUIDE wiki_guide 找不到「主題清單——…。要加新主題」')
    else:
        for part in m.group(1).split('；'):
            name, _, lst = part.partition('：')
            topics[name.strip()] = [x.strip() for x in lst.split('、') if x.strip()]
    rm = re.search(r'發行資料區的分組名（(.+?)）', t)
    release_topics = set(x.strip() for x in rm.group(1).split('、')) if rm else set()
name2dept = {'企劃': 'design', '美術': 'art', '程式': 'eng', '共用': ''}
allowed = {}
for k, v in topics.items():
    allowed.setdefault(name2dept.get(k, k), set()).update(v)
shared = allowed.get('', set())
all_topics = set().union(*allowed.values()) if allowed else set()


def heading_ok(target, sec):
    heads = pages[target][1]
    if sec in heads:
        return 'ok'
    for h in heads:
        base = re.split(r'[（(：:]', h)[0].strip()
        if base == sec or h.startswith(sec):
            return 'prefix:' + h
    return None


LINK = re.compile(r'\[\[([A-Za-z0-9_\-]+)(?:#([^\]]+))?\]\]((?:\s*的?\s*〈[^〉]+〉)*)')
HASH = re.compile(r'(?<![A-Za-z0-9])/#(@?[A-Za-z0-9_\-]+)')
SEC = re.compile(r'〈([^〉]+)〉')

for pid, (meta, heads, lines, text) in sorted(pages.items()):
    dept = idx[pid][1]
    where = '%s/%s' % (dept or '.', pid)
    # frontmatter
    kind = meta.get('kind', '')
    if kind not in ('', 'plan', 'script', 'note'):
        errors.append('KIND %s：kind=%s' % (where, kind))
    topic = meta.get('topic', '')
    if site_tags is not None:
        tags = [x.strip() for x in meta.get('tags', '').split(',') if x.strip()]
        if not tags:
            errors.append('TAG %s：沒有 tags（清單在 wiki_site.js 的 TAGS）' % where)
        elif len(tags) > MAX_TAGS or len(set(tags)) < len(tags):
            errors.append('TAG %s：tags 最多 %d 個、不能重複：%s' % (where, MAX_TAGS, ', '.join(tags)))
        for t in tags:
            if t not in site_tags:
                errors.append('TAG %s：%s 不在 wiki_site.js 的 TAGS' % (where, t))
        for k in ('topic', 'also'):
            if k in meta:
                errors.append('TAG %s：%s: 已改用 tags:，拿掉這一行' % (where, k))
    elif pid != 'wiki_guide':
        if not topic:
            errors.append('TOPIC %s：沒有 topic' % where)
        elif topic not in allowed.get(dept, set()) | shared | (release_topics if 'release' in meta.get('also', '') else set()):
            if topic in all_topics:
                warns.append('TOPIC %s：topic=%s 在別部門清單' % (where, topic))
            else:
                errors.append('TOPIC %s：topic=%s 不在 wiki_guide 主題清單' % (where, topic))
    # 長度與核對日（wiki_guide〈頁太長就拆〉〈負責與核對〉）
    size = len(text.encode('utf-8'))
    if size > LONG_BYTES:
        warns.append('LONG %s：%d KB，超過 %d KB 要拆子頁' % (where, size // 1024, LONG_BYTES // 1024))
    ver = meta.get('verified', '')
    if ver:
        try:
            age = (datetime.date.today() - datetime.date.fromisoformat(ver)).days
            if age > STALE_DAYS:
                warns.append('STALE %s：verified=%s 已 %d 天沒對過程式與設定表' % (where, ver, age))
        except ValueError:
            errors.append('VERIFIED %s：verified=%s 不是 YYYY-MM-DD' % (where, ver))
    # links
    for ln, l in lines:
        for m in LINK.finditer(l):
            tid, hsec, tail = m.group(1), m.group(2), m.group(3)
            loc = '%s:%d' % (where, ln + 1)
            if tid not in pages:
                errors.append('DEAD_PAGE %s → [[%s]]' % (loc, tid))
                continue
            secs = []
            if hsec:
                errors.append('HASH_SYNTAX %s → [[%s#%s]]（wiki.html 不認，改 [[%s]]〈%s〉）' % (loc, tid, hsec, tid, hsec))
                secs.append(hsec)
            secs += SEC.findall(tail or '')
            for s in secs:
                r = heading_ok(tid, s.strip())
                if r is None:
                    errors.append('DEAD_SECTION %s → [[%s]]〈%s〉' % (loc, tid, s))
                elif r != 'ok':
                    warns.append('LOOSE_SECTION %s → [[%s]]〈%s〉≈ %s' % (loc, tid, s, r[7:]))
        for m in HASH.finditer(l):
            tid = m.group(1)
            loc = '%s:%d' % (where, ln + 1)
            if tid.startswith('@'):
                if tid[1:] not in HASH_DEPTS:
                    errors.append('DEAD_DEPT %s → /#%s' % (loc, tid))
            elif tid not in pages:
                errors.append('DEAD_PAGE %s → /#%s' % (loc, tid))

print('pages=%d %s' % (len(pages), 'tags=%d' % len(site_tags) if site_tags is not None else 'topics=%s' % {k: len(v) for k, v in allowed.items()}))
for e in errors:
    print('ERR ', e)
for w in warns:
    print('WARN', w)
print('errors=%d warns=%d' % (len(errors), len(warns)))
sys.exit(1 if errors else 0)
