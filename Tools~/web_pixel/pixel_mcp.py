# -*- coding: utf-8 -*-
"""像素編輯器 MCP（工單 wx-t404）：讓 AI 與美術共編 /pixel 分頁裡的即時畫布。

架構：MCP 用戶端 ──stdio──> 這支程式 ──HTTP──> editor_server（127.0.0.1:8777）/api/pixel_bridge/* ──長輪詢──> /pixel 分頁
  畫布的唯一即時狀態只在分頁裡（含未存檔繪製、圖層、幀、Undo/Redo）。
  只連本機；editor_server 由 editor.bat 啟動，這支不開任何埠。
"""
import base64
import json
import os
import urllib.error
import urllib.parse
import urllib.request
from typing import Any

from mcp.server.mcpserver import Image, MCPServer

BASE = os.environ.get('PIXEL_EDITOR_URL', os.environ.get('SCENE_EDITOR_URL', 'http://127.0.0.1:8777')).rstrip('/')
if urllib.parse.urlparse(BASE).hostname not in ('127.0.0.1', 'localhost'):
    raise SystemExit('PIXEL_EDITOR_URL 只能是本機（127.0.0.1／localhost）')

server = MCPServer(
    name='bmc-pixel',
    instructions=(
        '操作 BMC 像素編輯器（/pixel）分頁裡的即時畫布。先 pixel_sessions 找分頁；只有一個分頁時可省略 session，'
        '多個時一定要指定。讀畫布會拿到 revision，所有修改（pixel_apply／undo／redo／save／export）都要帶 expected_revision，'
        '版本不符回 REVISION_CONFLICT 與 latest_revision，請重讀再改。'
        '座標以左上角為 (0, 0)，x 向右、y 向下。修改後可用 pixel_audit 檢查專案規範，用 pixel_render 看實際放大圖。'),
)


def _http(method, path, body=None, timeout=40):
    data = json.dumps(body, ensure_ascii=False).encode('utf-8') if body is not None else None
    req = urllib.request.Request(BASE + path, data=data, method=method)
    if data is not None:
        req.add_header('Content-Type', 'application/json')
    try:
        with urllib.request.urlopen(req, timeout=timeout) as r:
            return json.loads(r.read().decode('utf-8'))
    except urllib.error.HTTPError as e:
        if e.code == 404:
            return {'ok': False, 'code': 'BRIDGE_MISSING', 'message': 'editor_server 沒有 /api/pixel_bridge（請重開 editor.bat）'}
        return {'ok': False, 'code': 'SERVER_ERROR', 'message': 'HTTP %d：%s' % (e.code, e.read()[:300].decode('utf-8', 'replace'))}
    except (urllib.error.URLError, ConnectionError, TimeoutError) as e:
        return {'ok': False, 'code': 'SERVER_UNREACHABLE', 'message': '連不到 %s（editor.bat 有開嗎？）：%s' % (BASE, e)}


def _sessions():
    return _http('GET', '/api/pixel_bridge/sessions')


def _sid(session):
    if session:
        return session, None
    r = _sessions()
    if not r.get('ok'):
        return None, r
    ss = r['sessions']
    if len(ss) == 1:
        return ss[0]['sid'], None
    if not ss:
        return None, {'ok': False, 'code': 'NO_SESSION', 'message': '沒有連著的 /pixel 分頁；請在瀏覽器開 http://127.0.0.1:8777/pixel'}
    return None, {'ok': False, 'code': 'AMBIGUOUS_SESSION', 'message': '有 %d 個 /pixel 分頁，請用 session 指定' % len(ss), 'sessions': ss}


def _call(session, op, args=None, timeout=30):
    sid, err = _sid(session)
    if err:
        return err
    r = _http('POST', '/api/pixel_bridge/call', {'sid': sid, 'op': op, 'args': args or {}, 'timeout': timeout}, timeout=timeout + 15)
    if r.get('ok'):
        r['session'] = sid
    return r


# ---------------------------------------------------------------- 讀與資料目錄
@server.tool()
def pixel_sessions() -> dict:
    """列出連著的 /pixel 分頁（session id、原檔名、preset、尺寸、revision、dirty、目前圖層／幀）。"""
    return _sessions()


@server.tool()
def pixel_info(session: str | None = None) -> dict:
    """讀分頁摘要：原檔名、preset、尺寸、圖層清單、幀清單、revision、dirty、Undo/Redo 深度、匯出目標。"""
    return _call(session, 'info')


@server.tool()
def pixel_palettes() -> dict:
    """讀專案預設規格模板（item32／ui16／tile16／world128）與內建色票（外框、髮色、火紅版地表、DOTOWN）。"""
    return _http('GET', '/api/pixel/palettes')


@server.tool()
def pixel_list() -> dict:
    """列出已存的像素原檔（ArtProject~/Pixel/*.px.json）。"""
    return _http('GET', '/api/pixel/list')


@server.tool()
def pixel_sprites(query: str = '', limit: int = 100) -> dict:
    """搜尋遊戲專案既有 PNG（Assets/yoo/DefaultPackage/Sprite/），供匯入修圖參考。"""
    q = urllib.parse.urlencode({'q': query, 'limit': limit})
    return _http('GET', '/api/pixel/sprites?' + q)


@server.tool()
def pixel_get(session: str | None = None, layer: str | None = None, frame: int | None = None,
              format: str = 'pixels', x0: int | None = None, y0: int | None = None,
              x1: int | None = None, y1: int | None = None) -> dict:
    """讀取畫布像素內容與 revision。
    - layer：圖層 id／名稱，或 'composite'（合成全部可見圖層，預設為當前作用中圖層）。
    - frame：0 起算幀索引（預設當前幀）。
    - format：'pixels'（回 [[x, y, "#rrggbb"]]）、'rows'（回色票表＋字元矩陣，小圖極易讀）、'summary'（只回統計與邊界）。
    - 可選給 x0,y0,x1,y1 只取矩形範圍。"""
    args: dict[str, Any] = {'format': format}
    if layer is not None:
        args['layer'] = layer
    if frame is not None:
        args['frame'] = frame
    if None not in (x0, y0, x1, y1):
        args['region'] = {'x0': x0, 'y0': y0, 'x1': x1, 'y1': y1}
    elif any(v is not None for v in (x0, y0, x1, y1)):
        return {'ok': False, 'code': 'BAD_REQUEST', 'message': '範圍要 x0,y0,x1,y1 四個都給'}
    return _call(session, 'get_canvas', args)


# ---------------------------------------------------------------- 檢查與渲染
@server.tool()
def pixel_audit(session: str | None = None, frame: int | None = None) -> dict:
    """依專案美術規範檢查畫布：半透明像素、2×2 外框線段、32×32 道具第 28 列地板／置中／內部誤用 #202020、16×16 UI 留白等。"""
    args = {} if frame is None else {'frame': frame}
    return _call(session, 'audit', args)


@server.tool()
def pixel_render(zoom: int = 8, clean: bool = True, grid: bool = False, guides: bool = True,
                 frame: int | None = None, bg: str = 'checker', session: str | None = None) -> list:
    """輸出分頁當前畫布的放大 PNG 圖片（預設 8×，不影響使用者畫面縮放與游標）。
    bg 可選 'checker'（透明棋盤）、'grass'（#70c8a0 遊戲草地）、'dark'（深底）。"""
    args: dict[str, Any] = {'zoom': zoom, 'clean': clean, 'grid': grid, 'guides': guides, 'bg': bg}
    if frame is not None:
        args['frame'] = frame
    r = _call(session, 'render', args, timeout=60)
    if not r.get('ok'):
        return [json.dumps(r, ensure_ascii=False)]
    res = r['result']
    png = base64.b64decode(res.pop('png').split(',', 1)[1])
    res['session'] = r['session']
    return [Image(data=png, format='png'), json.dumps(res, ensure_ascii=False)]


# ---------------------------------------------------------------- 改
@server.tool()
def pixel_apply(expected_revision: str, ops: list[dict], label: str | None = None, session: str | None = None) -> dict:
    """一次套用一批像素／圖層／幀修改（交易：全部在副本驗證成功才套用，失敗整批退回），整批成為一個 Undo 單位。
    ops（每個是 {op: 名稱, ...參數}，未指定 layer/frame 則作用在當前層與幀）：
      set_pixels      {layer?, frame?, pixels: [[x, y, "#rrggbb"|null]]}   null＝擦成透明
      draw_line       {layer?, frame?, x0, y0, x1, y1, color}
      fill_rect       {layer?, frame?, x, y, w, h, color, outline_only?}
      flood_fill      {layer?, frame?, x, y, color}
      replace_color   {layer?, frame?, from: "#rrggbb", to: "#rrggbb"|null}
      shift           {layer?, frame?, dx, dy}
      flip            {layer?, frame?, axis: "h"|"v"}
      outline4        {layer?, frame?, color?: "#202020"}                  透明像素四鄰接描 1px 框
      align_item32    {layer?, frame?}                                     水平置中＋最低點貼第 28 列
      de_semitrans    {layer?, frame?}                                     去除半透明（alpha 二值化）
      add_layer       {name?, visible?, opacity?}
      remove_layer    {layer}
      set_layer       {layer, name?, visible?, opacity?}
      add_frame       {duration?, copy_from?: int}
      remove_frame    {frame}
      set_frame       {frame, duration}
      set_preset      {preset: "item32"|"ui16"|"tile16"|"world128"|"custom", width?, height?}
      set_export      {target?, generate_on?}"""
    return _call(session, 'apply', {'expected_revision': expected_revision, 'ops': ops, 'label': label}, timeout=60)


@server.tool()
def pixel_undo(expected_revision: str, session: str | None = None) -> dict:
    """復原一步（共用分頁的 Undo 堆疊）。"""
    return _call(session, 'undo', {'expected_revision': expected_revision})


@server.tool()
def pixel_redo(expected_revision: str, session: str | None = None) -> dict:
    """重做一步。"""
    return _call(session, 'redo', {'expected_revision': expected_revision})


# ---------------------------------------------------------------- 檔案管理與匯出
@server.tool()
def pixel_new(preset: str = 'item32', width: int | None = None, height: int | None = None,
              name: str = '', discard_unsaved: bool = False, session: str | None = None) -> dict:
    """在分頁建立空白畫布（可用 item32 / ui16 / tile16 / world128 / custom）。"""
    args: dict[str, Any] = {'preset': preset, 'name': name, 'discard_unsaved': discard_unsaved}
    if width is not None:
        args['width'] = width
    if height is not None:
        args['height'] = height
    return _call(session, 'new_doc', args)


@server.tool()
def pixel_open(name: str, discard_unsaved: bool = False, session: str | None = None) -> dict:
    """在分頁載入已存的原檔（ArtProject~/Pixel/<name>.px.json）。"""
    return _call(session, 'open_doc', {'name': name, 'discard_unsaved': discard_unsaved}, timeout=60)


@server.tool()
def pixel_import_png(path: str, preset: str = 'custom', doc_name: str = '',
                     discard_unsaved: bool = False, session: str | None = None) -> dict:
    """從遊戲 Sprite 或 ArtProject~ 匯入現有 PNG 到分頁開始編輯（例如 Assets/yoo/DefaultPackage/Sprite/Atom/100010/100010_NONE.png）。"""
    return _call(session, 'import_png', {
        'path': path, 'preset': preset, 'doc_name': doc_name, 'discard_unsaved': discard_unsaved,
    }, timeout=60)


@server.tool()
def pixel_save(name: str, expected_revision: str, session: str | None = None) -> dict:
    """把分頁即時畫布存成 ArtProject~/Pixel/<name>.px.json：先備份舊檔到 _backup/（最多 30 份），寫入後讀回逐筆核對。"""
    sid, err = _sid(session)
    if err:
        return err
    r = _http('POST', '/api/pixel_bridge/save', {'sid': sid, 'name': name, 'expected_revision': expected_revision}, timeout=60)
    if r.get('ok'):
        r['session'] = sid
    return r


@server.tool()
def pixel_backups(name: str) -> dict:
    """列出某原檔的備份清單（新的在前）。"""
    return _http('GET', '/api/pixel_bridge/backups?name=' + urllib.parse.quote(name))


@server.tool()
def pixel_restore_backup(name: str, backup: str) -> dict:
    """把備份放回原檔（放回前會先備份目前的檔案）。只改檔案，不改分頁；要看結果請 pixel_open。"""
    return _http('POST', '/api/pixel_bridge/restore', {'name': name, 'backup': backup})


@server.tool()
def pixel_export(expected_revision: str, target: str | None = None, frame: int | None = None,
                 generate_on: bool = False, session: str | None = None) -> dict:
    """將合成後的畫布匯出成遊戲 .png（寫入白名單只限 Assets/yoo/DefaultPackage/Sprite/ 或 ArtProject~/；絕不動 .meta）。
    target 可省略（若文件已設定 export.target）。generate_on=true 時會額外以 #312c42 4 鄰接外框產出 *_ON.png。"""
    sid, err = _sid(session)
    if err:
        return err
    body: dict[str, Any] = {'sid': sid, 'expected_revision': expected_revision, 'generate_on': generate_on}
    if target is not None:
        body['target'] = target
    if frame is not None:
        body['frame'] = frame
    r = _http('POST', '/api/pixel_bridge/export', body, timeout=60)
    if r.get('ok'):
        r['session'] = sid
    return r


if __name__ == '__main__':
    server.run('stdio')
