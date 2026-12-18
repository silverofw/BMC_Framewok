# -*- coding: utf-8 -*-
"""既有 editor_server 內的短期產出工作；不另開常駐服務。"""
import copy
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import threading
import time
import uuid

import cutscene_editor as ce

BUILD_SCRIPT = ce.ROOT / 'ArtProject~/Aseprite/PLAYER/build_cutscene.py'
WORK = ce.AI / 'Game001Temp/cutscene_editor_build'
LOCK = threading.RLock()
JOBS = {}


def start(data):
    src, manifest, raw, m = ce.edited(data)
    if m != json.loads(raw.decode('utf-8-sig')):
        raise ce.EditorError('請先儲存修改，再正式產出', 409)
    out = ce.path_at(data.get('out', ''), ce.OUTPUTS)
    name = m.get('name') or out.name
    if not re.fullmatch(r'[A-Za-z0-9_-]{1,60}', name):
        raise ce.EditorError('動畫名稱只能用英數、底線、減號')
    with LOCK:
        if any(j['state'] in ('queued', 'running') for j in JOBS.values()):
            raise ce.EditorError('已有動畫正在產出，請等候完成', 409)
        jid = uuid.uuid4().hex
        work = WORK / jid
        work.mkdir(parents=True, exist_ok=True)
        job = {'id': jid, 'state': 'queued', 'progress': 0, 'src': str(src), 'out': str(out), 'name': name,
               'revision': ce.digest(raw), 'frames': len(m['frames']), 'routes': len(ce.routes(m)),
               'errors': [], 'camera_warnings': [], 'sfx_warnings': [], 'work': str(work), 'started': time.time()}
        JOBS[jid] = job
        threading.Thread(target=run, args=(jid,), daemon=True).start()
    return status(jid)


def run(jid):
    job = JOBS[jid]
    work = Path(job['work'])
    stage = work / 'output'
    command = [sys.executable, '-B', '-u', str(BUILD_SCRIPT), '--src', job['src'], '--out', str(stage), '--name', job['name']]
    try:
        stage.mkdir()
        with LOCK:
            job.update(state='running', command=command)
        scratch = work / 'temp'
        scratch.mkdir()
        env = dict(os.environ, TMP=str(scratch), TEMP=str(scratch), PYTHONDONTWRITEBYTECODE='1', PYTHONIOENCODING='utf-8')
        with (work / 'build.log').open('wb') as log:
            proc = subprocess.Popen(command, cwd=ce.ROOT, stdout=log, stderr=subprocess.STDOUT,
                                    env=env, creationflags=getattr(subprocess, 'CREATE_NO_WINDOW', 0))
            try:
                code = proc.wait(timeout=1800)
            except subprocess.TimeoutExpired:
                proc.kill()
                proc.wait()
                raise ce.EditorError('產出逾時；未更新成品')
        report_path = stage / 'report.json'
        report = json.loads(report_path.read_text('utf-8-sig')) if report_path.exists() else {}
        errors = list(report.get('errors', []))
        if code != 0:
            errors.append('產出程序結束碼 %s，請查看 log' % code)
        if not (stage / 'manifest.json').is_file():
            errors.append('缺少成品 manifest，未更新成品')
        with LOCK:
            job.update(errors=errors, camera_warnings=report.get('camera_warnings', []), sfx_warnings=report.get('sfx_warnings', []))
        if errors:
            with LOCK:
                job['state'] = 'failed'
            return
        # 先完整驗證 staged manifest 的檔案，失敗不覆蓋原成品。
        product = json.loads((stage / 'manifest.json').read_text('utf-8-sig'))
        for f in product['frames']:
            p = (stage / f['file']).resolve()
            if p.parent != stage.resolve() or not p.is_file():
                raise ce.EditorError('成品缺幀或路徑不正確，未更新成品')
        with ce.LOCK:
            source = (Path(job['src']) / 'manifest.json').read_bytes()
            if ce.digest(source) != job['revision']:
                raise ce.EditorError('原稿在產出期間已變更，這輪未更新成品')
            output = ce.path_at(job['out'], ce.OUTPUTS)
            output.mkdir(parents=True, exist_ok=True)
            files = [p for p in stage.iterdir() if p.is_file() and p.name != 'manifest.json']
            publish(files + [stage / 'manifest.json'], output, work, jid)
        with LOCK:
            job.update(state='done', progress=100, product=ce.product_status(json.loads(source.decode('utf-8-sig')), str(output)))
    except Exception as e:
        with LOCK:
            job.update(state='failed', errors=job.get('errors', []) + [str(e)])
    finally:
        with LOCK:
            job['finished'] = time.time()
            (work / 'status.json').write_text(json.dumps({k: v for k, v in job.items()}, ensure_ascii=False, indent=2), encoding='utf-8')


def publish(files, output, work, jid):
    """先備妥全部檔案，manifest 最後換入；中途失敗還原本輪已換入檔。"""
    rollback = work / 'previous'
    rollback.mkdir()
    prepared, replaced = [], []
    try:
        for p in files:
            target = output / p.name
            if target.is_symlink():
                raise ce.EditorError('成品目標不能是符號連結：' + p.name)
            backup = rollback / p.name if target.exists() else None
            if backup:
                shutil.copy2(target, backup)
            temp = output / ('.cutscene_' + jid + '_' + p.name)
            prepared.append((temp, target, backup))
            shutil.copy2(p, temp)
        for temp, target, backup in prepared:
            os.replace(temp, target)
            replaced.append((target, backup))
    except Exception:
        for target, backup in reversed(replaced):
            if backup:
                os.replace(backup, target)
            elif target.exists():
                target.unlink()
        raise
    finally:
        for temp, _, _ in prepared:
            if temp.exists():
                temp.unlink()


def status(jid):
    with LOCK:
        if jid not in JOBS:
            raise ce.EditorError('找不到這輪產出工作', 404)
        result = copy.deepcopy(JOBS[jid])
    work = Path(result['work'])
    stage = work / 'output'
    if result['state'] == 'running':
        frames = len(list(stage.glob(result['name'] + '_*.png')))
        result['progress'] = min(95, 5 + int(90 * min(1, frames / max(1, result['frames']))))   # 不出 mp4（使用者 12/08），進度只看幀
    log = work / 'build.log'
    if log.exists():
        with log.open('rb') as f:
            f.seek(max(0, log.stat().st_size - 8000))
            result['log_tail'] = f.read().decode('utf-8', errors='replace')
    return result
