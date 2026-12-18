"""HTTP transport and ordered route registration for local editor tools."""

import io
import json
import urllib.parse
from http.server import BaseHTTPRequestHandler


_DISCONNECTED = (BrokenPipeError, ConnectionResetError, ConnectionAbortedError)


class Router:
    def __init__(self):
        self._routes = {}

    def add(self, method, path, callback, *, prefix=False):
        entries = self._routes.setdefault(method, [])
        key = (path, prefix)
        if any((p, is_prefix) == key for p, is_prefix, _ in entries):
            raise ValueError(f"Route already registered: {method} {path}")
        entries.append((path, prefix, callback))

    def dispatch(self, method, handler, path, data, size):
        for pattern, prefix, callback in self._routes.get(method, ()):
            if (path.startswith(pattern) if prefix else path == pattern):
                callback(handler, path, data, size)
                return True
        return False

    def file(self, url, path, content_type):
        def serve(handler, _path, _data, _size):
            with io.open(path, encoding='utf-8') as source:
                handler._send(200, source.read(), content_type)
        self.add('GET', url, serve)

    def redirect(self, url, target):
        def serve(handler, _path, _data, _size):
            handler.send_response(302)
            handler.send_header('Location', target)
            handler.end_headers()
        self.add('GET', url, serve)

    def bridge(self, prefix, callback):
        def serve(handler, path, data, _size):
            query = {k: v[-1] for k, v in handler._query().items()}
            payload = callback(handler.command, path, query, data)
            handler._json(payload)
        self.add('GET', prefix, serve, prefix=True)
        self.add('POST', prefix, serve, prefix=True)


def parse_byte_range(header, total):
    if not header:
        return None
    h = header.strip()
    if not h.lower().startswith('bytes=') or ',' in h or total <= 0:
        return False
    interval = h[6:].strip().split('-', 1)
    if len(interval) != 2:
        return False
    lo, hi = (value.strip() for value in interval)
    if not lo and not hi:
        return False
    try:
        if not lo:
            suffix = int(hi)
            return False if suffix <= 0 else (max(total - suffix, 0), total - 1)
        start = int(lo)
        end = min(total - 1, int(hi)) if hi else total - 1
        return False if not 0 <= start <= end else (start, end)
    except ValueError:
        return False


class EditorHandler(BaseHTTPRequestHandler):
    router = None

    def _send(self, code, body, ctype='application/json', head_only=False, cache='no-store'):
        raw = body.encode('utf-8') if isinstance(body, str) else body
        self.send_response(code)
        self.send_header('Content-Type', ctype + '; charset=utf-8')
        self.send_header('Content-Length', str(len(raw)))
        self.send_header('Cache-Control', cache)
        self.end_headers()
        if not head_only:
            self.wfile.write(raw)

    def _json(self, obj, code=200):
        self._send(code, json.dumps(obj, ensure_ascii=False))

    def _query(self):
        return urllib.parse.parse_qs(urllib.parse.urlparse(self.path).query)

    def _dispatch(self):
        method = self.command
        head = method == 'HEAD'
        path = urllib.parse.urlparse(self.path).path
        try:
            data, size = {}, 0
            if method == 'POST':
                size = int(self.headers.get('Content-Length', 0))
                data = json.loads(self.rfile.read(size).decode('utf-8')) if size else {}
            if not self.router.dispatch(method, self, path, data, size):
                self._send(404, 'not found', 'text/plain', head_only=head)
        except _DISCONNECTED:
            return
        except Exception as error:
            if head:
                self._send(500, str(error), 'text/plain', head_only=True)
            elif method == 'POST':
                self._json({'ok': False, 'error': str(error)}, 500)
            else:
                self._json({'error': str(error)}, 500)

    do_GET = do_POST = do_HEAD = _dispatch

    def log_message(self, fmt, *args):
        pass
