# -*- coding: utf-8 -*-
"""照 Unity RuleTile 的比對規則在 python 裡挑圖（拼預覽用，不寫任何 Unity 資產）。

Canonical: BMC.InfiniteMap/Tools~/ruletile_sim.py。
讀 {package}/Tile/{id}/Tile_{id}_0.asset 的 m_TilingRules；貼圖 fileID 照 Sprite/Tile/Tile_{id}.png.meta。
用法：
  import ruletile_sim as R
  R.set_package_root('D:/MyGame/Assets/yoo/DefaultPackage/')
  rules, default = R.load(1770); name, angle = R.pick(rules, default, cells, (x, y))
"""
import os
import re

PKG = os.environ.get('BMC_TILE_PACKAGE', '')
if PKG and not PKG.endswith(('/', '\\')):
    PKG += '/'


def set_package_root(path):
    global PKG
    PKG = path if path.endswith(('/', '\\')) else path + '/'


def _root():
    if not PKG:
        raise RuntimeError('先呼叫 set_package_root()，或設定環境變數 BMC_TILE_PACKAGE 指到遊戲的 YooAsset 套件根目錄')
    return PKG


def _names(aid):
    meta = open(_root() + 'Sprite/Tile/Tile_%d.png.meta' % aid, encoding='utf-8').read()
    out = {}
    for m in re.finditer(r'- first:\s*\n\s*213: (-?\d+)\s*\n\s*second: (\S+)', meta):
        out[m.group(1)] = m.group(2)
    if not out:                                            # 新版 meta：nameFileIdTable
        for m in re.finditer(r'\n\s+(\S+): (-?\d+)', meta.split('nameFileIdTable:')[1].split('mipmapLimitGroupName')[0]):
            out[m.group(2)] = m.group(1)
    return out


def load(aid):
    text = open(_root() + 'Tile/%d/Tile_%d_0.asset' % (aid, aid), encoding='utf-8').read()
    names = _names(aid)
    default = names.get(re.search(r'm_DefaultSprite: \{fileID: (-?\d+)', text).group(1))
    rules = []
    for block in text.split('  - m_Id: ')[1:]:
        fid = re.search(r'm_Sprites:\s*\n\s*- \{fileID: (-?\d+)', block).group(1)
        hexs = re.search(r'm_Neighbors: ([0-9a-f]*)', block).group(1)
        nbs = [int.from_bytes(bytes.fromhex(hexs[i:i + 8]), 'little') for i in range(0, len(hexs), 8)]
        pos = [(int(a), int(b)) for a, b in re.findall(r'- \{x: (-?\d+), y: (-?\d+), z: 0\}', block.split('m_NeighborPositions:')[1].split('m_RuleTransform')[0])]
        tr = int(re.search(r'm_RuleTransform: (\d+)', block).group(1))
        rules.append({'sprite': names.get(fid, fid), 'nbs': nbs, 'pos': pos, 'tr': tr})
    return rules, default


def _rot(p, angle):
    x, y = p
    return {0: (x, y), 90: (y, -x), 180: (-x, -y), 270: (-y, x)}[angle]


def _matches(rule, cells, at, angle):
    for n, p in zip(rule['nbs'], rule['pos']):
        if n == 0:
            continue
        dx, dy = _rot(p, angle)
        same = (at[0] + dx, at[1] + dy) in cells
        if (n == 1 and not same) or (n == 2 and same):
            return False
    return True


def pick(rules, default, cells, at):
    """回 (切片名字, 順時針轉幾度)。"""
    for r in rules:
        if _matches(r, cells, at, 0):
            return r['sprite'], 0
        if r['tr'] == 1:
            for a in (90, 180, 270):
                if _matches(r, cells, at, a):
                    return r['sprite'], a
    return default, 0
