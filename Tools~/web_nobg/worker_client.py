"""A serialized JSON-lines client for the background removal worker."""
import json
import os
from pathlib import Path
import subprocess
import threading


class WorkerClient:
    def __init__(self, python, cache, edge_rules):
        self.python = Path(python)
        self.environment = {
            **os.environ,
            'HF_HOME': os.environ.get('HF_HOME') or os.fspath(cache),
            'BMC_NOBG_EDGE_RULES': os.fspath(edge_rules),
        }
        self.entry = Path(__file__).with_name('nobg_worker.py')
        self.process = None
        self.lock = threading.Lock()

    def _start(self):
        if self.process is not None and self.process.poll() is None:
            return self.process
        if not self.python.is_file():
            raise RuntimeError('Missing background removal Python: %s' % self.python)
        self._stop()
        self.process = subprocess.Popen(
            [self.python, self.entry], env=self.environment,
            stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
            text=True, encoding='utf-8',
            creationflags=getattr(subprocess, 'CREATE_NO_WINDOW', 0),
        )
        return self.process

    def ask(self, command, data):
        with self.lock:
            process = self._start()
            try:
                process.stdin.write(json.dumps(dict(data, cmd=command)) + '\n')
                process.stdin.flush()
                line = process.stdout.readline()
            except OSError as exc:
                self._stop()
                raise RuntimeError('Background removal worker disconnected') from exc
            if not line:
                self._stop()
                raise RuntimeError('Background removal worker exited')
            try:
                return json.loads(line)
            except ValueError as exc:
                self._stop()
                raise RuntimeError('Invalid background removal worker response') from exc

    def _stop(self):
        if self.process is None:
            return
        if self.process.poll() is None:
            self.process.kill()
        self.process.wait()
        self.process.stdin.close()
        self.process.stdout.close()
        self.process = None

    def shutdown(self):
        with self.lock:
            self._stop()
