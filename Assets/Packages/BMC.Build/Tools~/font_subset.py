# -*- coding: utf-8 -*-
"""從完整字型切出子集並改名（BMC.Build 字型子集工具的 Python 端）。

字集由 Unity 端（BMC/Build/字型/匯出字集）收好，寫成 charset_<代號>.txt；這支腳本只讀那個檔，不自己收字。

用法（需要 Python 3 + fonttools）：
  python font_subset.py --source <完整字型> --charset <charset_X.txt> --out <輸出字型>
                        --family <新家族名> [--postscript <PostScript 名>] [--unique-suffix <nameID 3 後綴>]

改名：很多字型的授權（例如 SIL OFL）有保留字型名稱，修改版（含子集）不能沿用原名。
nameID 1/4/16 換成 --family，6 換成 --postscript，3 換成 PostScript 名＋--unique-suffix；
CFF 的 fontNames、FullName、FamilyName 一併改。版權（nameID 0）與授權文字（13/14）原樣保留。

同樣的輸入重跑，輸出會一模一樣（不更新 head.modified）。
結果以一行 JSON 印在最後：{"ok": true, "chars": ..., "source_bytes": ..., "subset_bytes": ...}
"""
import argparse
import json
import os
import sys


def rename(font, family, ps, unique_suffix):
    tbl = font['name']
    for rec in list(tbl.names):
        if rec.nameID in (1, 16):
            rec.string = family
        elif rec.nameID == 4:
            rec.string = family
        elif rec.nameID == 6:
            rec.string = ps
        elif rec.nameID == 3:
            rec.string = ps + unique_suffix
    if 'CFF ' in font:
        cff = font['CFF '].cff
        cff.fontNames = [ps]
        top = cff.topDictIndex[0]
        for k in ('FullName', 'FamilyName'):
            if hasattr(top, k):
                setattr(top, k, family)


def read_charset(path):
    with open(path, 'r', encoding='utf-8', newline='') as f:
        text = f.read()
    if text.startswith('\ufeff'):
        text = text[1:]
    return set(text)


def build(source, charset, out, family, ps, unique_suffix):
    from fontTools.ttLib import TTFont
    from fontTools import subset

    cs = read_charset(charset)
    f = TTFont(source, recalcTimestamp=False)  # 不改 head.modified，同樣輸入重跑結果一模一樣
    opts = subset.Options()
    opts.layout_features = ['*']  # 保留直排、標點擠壓等 OpenType 功能
    opts.name_IDs = ['*']
    opts.name_languages = ['*']
    opts.notdef_outline = True
    opts.glyph_names = False
    sub = subset.Subsetter(opts)
    sub.populate(unicodes=[ord(c) for c in cs])
    sub.subset(f)
    rename(f, family, ps, unique_suffix)

    out_dir = os.path.dirname(os.path.abspath(out))
    os.makedirs(out_dir, exist_ok=True)
    tmp = out + '.tmp'
    f.save(tmp)
    os.replace(tmp, out)
    return {'ok': True, 'chars': len(cs), 'source_bytes': os.path.getsize(source),
            'subset_bytes': os.path.getsize(out)}


def main():
    try:
        sys.stdout.reconfigure(encoding='utf-8')
    except AttributeError:
        pass
    ap = argparse.ArgumentParser(description='從完整字型切出子集並改名')
    ap.add_argument('--source', required=True, help='完整字型')
    ap.add_argument('--charset', required=True, help='charset_<代號>.txt（UTF-8，一個字一個碼位，不換行）')
    ap.add_argument('--out', required=True, help='輸出的子集字型')
    ap.add_argument('--family', required=True, help='子集字型的家族名（nameID 1/4/16）')
    ap.add_argument('--postscript', help='PostScript 名（nameID 6）；不給時用家族名去掉空白再加 -Regular')
    ap.add_argument('--unique-suffix', default=' (subset)', help='nameID 3＝PostScript 名＋這段字樣')
    a = ap.parse_args()

    if not a.family.strip():
        sys.exit('--family 不能是空白')
    ps = a.postscript or (a.family.replace(' ', '') + '-Regular')
    for p, what in ((a.source, '完整字型'), (a.charset, '字集檔')):
        if not os.path.isfile(p):
            sys.exit(f'找不到{what}：{p}')
    if os.path.abspath(a.source) == os.path.abspath(a.out):
        sys.exit('--out 不能跟 --source 是同一個檔')

    res = build(a.source, a.charset, a.out, a.family, ps, a.unique_suffix)
    print(json.dumps(res, ensure_ascii=False))


if __name__ == '__main__':
    main()
