"""Serve a configured Unity UI preview without coupling it to a game repository."""

import mimetypes
from pathlib import Path

TYPES = {
    '.uss': 'text/css', '.uxml': 'text/xml', '.meta': 'text/plain', '.ttf': 'font/ttf',
    '.js': 'text/javascript', '.css': 'text/css', '.html': 'text/html', '.png': 'image/png',
    '.md': 'text/plain', '.json': 'application/json',
}


def _within(path, root):
    return path == root or root in path.parents


class PreviewAssets:
    def __init__(self, root, web_dir, readable, writable_dirs, writable_files,
                 listings, texture_dir, asset_prefix='/game/'):
        self.root = Path(root).resolve()
        self.web_dir = self._project_path(web_dir)
        self.readable = tuple(self._project_path(p) for p in readable)
        self.writable_dirs = tuple(self._project_path(p) for p in writable_dirs)
        self.writable_files = frozenset(self._project_path(p) for p in writable_files)
        self.listings = {key: (self._project_path(directory), ext)
                         for key, (directory, ext) in listings.items()}
        self.texture_dir = self._project_path(texture_dir)
        self.asset_prefix = asset_prefix
        self._textures = None

    def _project_path(self, path):
        return (self.root / path).resolve()

    def _read(self, path):
        if not path.is_file():
            return None
        media = TYPES.get(path.suffix.lower()) or mimetypes.guess_type(path)[0]
        return path.read_bytes(), media or 'application/octet-stream'

    def read(self, relative):
        path = self._project_path(relative.lstrip('/'))
        if any(_within(path, root) for root in self.readable):
            return self._read(path)
        return None

    def web(self, name):
        path = (self.web_dir / (name or 'index.html')).resolve()
        if _within(path, self.web_dir):
            return self._read(path)
        return None

    def listing(self):
        def matches(directory, ext):
            if not directory.is_dir():
                return []
            return sorted(self.asset_prefix + file.relative_to(self.root).as_posix()
                          for file in directory.iterdir() if file.name.lower().endswith(ext))

        return {key: matches(directory, ext) for key, (directory, ext) in self.listings.items()}

    def find_texture(self, name):
        if self._textures is None:
            self._textures = {}
            for file in self.texture_dir.rglob('*'):
                if file.is_file() and file.suffix.lower() == '.png':
                    self._textures.setdefault(file.stem, self.asset_prefix + file.relative_to(self.root).as_posix())
        return self._textures.get(name)

    def texture_info(self, name):
        path = self.find_texture(name)
        if path or not name.endswith('_outline'):
            return {'path': path, 'outline': False}
        return {'path': self.find_texture(name[:-len('_outline')]), 'outline': True}

    def save(self, relative, raw):
        path = self._project_path(relative.lstrip('/'))
        if path not in self.writable_files and not any(root in path.parents for root in self.writable_dirs):
            return None
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(raw)
        return path.relative_to(self.root).as_posix()
