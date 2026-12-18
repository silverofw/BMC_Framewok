# -*- coding: utf-8 -*-
"""CLI reference lookup: narrow candidates by tokens, then apply wiki's original matching rules."""
import re


class IndexedCodeRefs:
    def __init__(self, code_files, relative_path):
        self._code_files = code_files
        self._relative_path = relative_path
        self._snapshot = None
        self._rows = []
        self._words = {}

    def _rebuild(self, files):
        rows, words = [], {}
        for path, lines in sorted(files.items()):
            for number, line in enumerate(lines, 1):
                stripped = line.strip()
                if stripped.startswith('//'):
                    continue
                index = len(rows)
                rows.append((path, number, line, stripped))
                for word in set(re.findall(r'\w+', line)):
                    words.setdefault(word, []).append(index)
        self._snapshot, self._rows, self._words = files, rows, words

    def __call__(self, symbol, limit=40):
        files = self._code_files()
        # wiki.code_files returns the same dictionary until its source fingerprint changes.
        if files is not self._snapshot:
            self._rebuild(files)
        pattern = re.compile(r'(?<![\w.])' + re.escape(symbol) + r'\b') if '.' not in symbol \
            else re.compile(re.escape(symbol) + r'\b')
        if re.fullmatch(r'\w+(?:\.\w+)*', symbol):
            candidates = self._words.get(symbol.rsplit('.', 1)[-1], ())
        else:
            # Keep literal searches outside the identifier grammar compatible with the existing lookup.
            candidates = range(len(self._rows))
        out = []
        for index in candidates:
            path, number, line, stripped = self._rows[index]
            if pattern.search(line):
                out.append({'file': self._relative_path(path), 'line': number, 'text': stripped[:160]})
                if len(out) >= limit:
                    break
        return out
