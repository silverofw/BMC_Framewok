# -*- coding: utf-8 -*-
"""
把 png 轉成同名的 .aseprite，讓 Aseprite 原檔永遠是最終狀態。

【為什麼要有這一支】幾支 Python 產生器（五輪之洞、木樁圍牆、水／泥土、五輪玉對齊）
直接吐 png，Aseprite 那邊就沒有原檔可開、或開到的是舊圖（2026-09-24 使用者指出）。
產生器結尾呼叫 sync()，之後每次重跑 .aseprite 都跟著更新。

用法：
    from png2ase import sync
    sync(['D:/.../120/120_NONE.png', ...])
或命令列：python png2ase.py a.png b.png
"""
import os
import subprocess
import sys

ASEPRITE = os.environ.get(
    'ASEPRITE',
    r'D:\SteamLibrary\steamapps\common\Aseprite\Aseprite.exe',
)


def sync(pngs, aseprite=None):
    exe = aseprite or ASEPRITE
    for png in pngs:
        png = os.path.abspath(png)
        ase = os.path.splitext(png)[0] + '.aseprite'
        # --oneframe：檔名結尾是數字（例 101210_C1_F2.png）時 Aseprite 會把同資料夾的連號檔當成動畫一起讀進來（wx-t104 踩過）
        r = subprocess.run([exe, '-b', '--oneframe', png, '--save-as', ase], capture_output=True, text=True)
        if r.returncode != 0 or not os.path.exists(ase):
            raise RuntimeError('aseprite failed: %s\n%s%s' % (png, r.stdout, r.stderr))
        try:
            print('  ->', os.path.relpath(ase, os.path.dirname(os.path.dirname(os.path.dirname(__file__)))))
        except ValueError:                                   # 不同磁碟（例 暫存區在 C:）算不出相對路徑
            print('  ->', ase)


if __name__ == '__main__':
    sync(sys.argv[1:])
