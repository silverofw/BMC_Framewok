# -*- coding: utf-8 -*-
"""Luban game_tbatom.bytes 的共用讀取。

editor_server 與 scene.py 原本各寫一份變長整數解析，欄位一改就要改兩處。
編碼看 ByteBuf.WriteUint：首位元組的高位決定長度。
"""
import io
import os
import struct
import threading

_lock = threading.Lock()
_cache = {}  # path -> (mtime, {id: rec})


class Buf:
    def __init__(self, b):
        self.b, self.i = b, 0

    def u32(self):
        b, i = self.b, self.i
        h = b[i]
        if h < 0x80:
            self.i = i + 1
            return h
        if h < 0xC0:
            self.i = i + 2
            return ((h & 0x3F) << 8) | b[i + 1]
        if h < 0xE0:
            self.i = i + 3
            return ((h & 0x1F) << 16) | (b[i + 1] << 8) | b[i + 2]
        if h < 0xF0:
            self.i = i + 4
            return ((h & 0x0F) << 24) | (b[i + 1] << 16) | (b[i + 2] << 8) | b[i + 3]
        self.i = i + 5
        return struct.unpack('>I', b[i + 1:i + 5])[0]

    def i32(self):
        v = self.u32()
        return v - (1 << 32) if v >= (1 << 31) else v

    def string(self):
        n = self.u32()
        s = self.b[self.i:self.i + n].decode('utf-8')
        self.i += n
        return s


def read_atoms(path):
    """{id: {id, name, type, prefab, poss, values{int:int}}}。mtime 變了才重讀。"""
    try:
        m = os.path.getmtime(path)
    except OSError:
        return {}
    hit = _cache.get(path)
    if hit and hit[0] == m:
        return hit[1]
    with _lock:
        hit = _cache.get(path)
        if hit and hit[0] == m:
            return hit[1]
        try:
            b = Buf(io.open(path, 'rb').read())
        except OSError:
            out = {}
            _cache[path] = (m, out)
            return out
        out = {}
        for _ in range(b.u32()):
            aid = b.i32()
            name = b.string()
            atype = b.i32()
            prefab = b.i32()
            poss = [b.i32() for _j in range(b.u32())]
            values = {}
            for _j in range(b.u32()):
                k, v = b.i32(), b.i32()
                values[k] = v
            out[aid] = {'id': aid, 'name': name, 'type': atype, 'prefab': prefab,
                        'poss': poss, 'values': values}
        _cache[path] = (m, out)
        return out


def invalidate(path=None):
    with _lock:
        if path:
            _cache.pop(path, None)
        else:
            _cache.clear()
