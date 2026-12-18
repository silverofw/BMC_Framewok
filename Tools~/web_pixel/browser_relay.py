"""Long-poll commands for a local browser editor."""

import re
import threading
import time
import uuid


class BrowserRelay:
    def __init__(self, fields, integer_fields=(), errors=None,
                 op_pattern=r'[a-z0-9_]{1,32}', state=None, poll_wait=20, alive=45):
        self.fields = ('sid', *fields, 'dirty')
        self.integer_fields = integer_fields
        self.errors = errors or {}
        self.op_pattern = op_pattern
        self.state = state if state is not None else self.new_state()
        self.poll_wait = poll_wait
        self.alive = alive

    @staticmethod
    def new_state():
        return {'lock': threading.Condition(), 'sessions': {}, 'replies': {}}

    def error(self, code, message=None, **extra):
        return {'ok': False, 'code': code, 'message': message or self.errors.get(code, code), **extra}

    @staticmethod
    def _now():
        return time.time()


    def _alive(self, s):
        return self._now() - s['seen'] < self.alive and not s.get('closed')


    def _public(self, s):
        keys = self.fields
        return {k: s[k] for k in keys if k in s} | {'last_seen_sec': round(self._now() - s['seen'], 1)}


    def poll(self, q):
        sid = q.get('sid', '')
        if not re.fullmatch(r'[A-Za-z0-9_\-]{4,40}', sid):
            return self.error('BAD_REQUEST', 'sid 不合法')
        st = self.state
        with st['lock']:
            s = st['sessions'].get(sid)
            if s is None or s.get('closed'):
                s = st['sessions'][sid] = {'sid': sid, 'queue': [], 'created': self._now()}
            s['seen'] = self._now()
            for k in self.fields:
                if k in self.integer_fields or k in ('sid', 'dirty'):
                    continue
                if k in q:
                    s[k] = q[k]
            for k in self.integer_fields:
                if k in q and q[k].isdigit():
                    s[k] = int(q[k])
            if 'dirty' in q:
                s['dirty'] = q['dirty'] == '1'
            deadline = self._now() + self.poll_wait
            while not s['queue'] and self._now() < deadline and not s.get('closed'):
                st['lock'].wait(timeout=max(0.05, deadline - self._now()))
            cmds, s['queue'] = s['queue'], []
            s['seen'] = self._now()
        return {'ok': True, 'commands': cmds}


    def reply(self, data):
        st = self.state
        with st['lock']:
            cmd = data.get('cmd')
            if cmd in st['replies'] and st['replies'][cmd] is None:
                st['replies'][cmd] = data
                s = st['sessions'].get(data.get('sid'))
                if s is not None:
                    s['seen'] = self._now()
                    if data.get('revision'):
                        s['revision'] = data['revision']
                st['lock'].notify_all()
        return {'ok': True}


    def bye(self, data):
        st = self.state
        with st['lock']:
            s = st['sessions'].get(data.get('sid'))
            if s is not None:
                s['closed'] = True
                st['lock'].notify_all()
        return {'ok': True}


    def sessions(self):
        st = self.state
        with st['lock']:
            for sid in [k for k, s in st['sessions'].items() if not self._alive(s) and self._now() - s['seen'] > self.alive * 4]:
                del st['sessions'][sid]
            return {'ok': True, 'sessions': [self._public(s) for s in st['sessions'].values() if self._alive(s)]}


    def call(self, sid, op, args=None, timeout=30):
        st = self.state
        if not isinstance(op, str) or not re.fullmatch(self.op_pattern, op):
            return self.error('BAD_REQUEST', 'op 不合法')
        timeout = max(1, min(float(timeout or 30), 120))
        cid = uuid.uuid4().hex
        with st['lock']:
            s = st['sessions'].get(sid)
            if s is None or not self._alive(s):
                return self.error('NO_SESSION', available=[x['sid'] for x in st['sessions'].values() if self._alive(x)])
            st['replies'][cid] = None
            s['queue'].append({'cmd': cid, 'op': op, 'args': args or {}})
            st['lock'].notify_all()
            deadline = self._now() + timeout
            while st['replies'][cid] is None:
                if s.get('closed'):
                    del st['replies'][cid]
                    return self.error('SESSION_GONE')
                if self._now() >= deadline:
                    del st['replies'][cid]
                    s['queue'] = [c for c in s['queue'] if c['cmd'] != cid]
                    return self.error('TIMEOUT', timeout_sec=timeout)
                st['lock'].wait(timeout=min(1.0, deadline - self._now()))
            r = st['replies'].pop(cid)
        return {k: v for k, v in r.items() if k not in ('sid', 'cmd')}
