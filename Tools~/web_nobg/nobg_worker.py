# -*- coding: utf-8 -*-
"""Offline inference worker for the background removal editor.

Reads one JSON command per stdin line and writes one response per stdout line.
The configured local cache supplies BiRefNet and SAM, and the consumer supplies
the edge rules used for mask checks and refinement.
"""
import base64
import io
import importlib.util
import json
import os
import sys

# 協定只走 OUT；函式庫（transformers 等）往 stdout 印的警告改到 stderr，不然會插進回應那一行
OUT = sys.stdout
sys.stdout = sys.stderr

os.environ['HF_HUB_OFFLINE'] = '1'
os.environ['TRANSFORMERS_OFFLINE'] = '1'

import numpy as np  # noqa: E402
import cv2  # noqa: E402
import torch  # noqa: E402
from PIL import Image  # noqa: E402

spec = importlib.util.spec_from_file_location('nobg_edge_rules', os.environ['BMC_NOBG_EDGE_RULES'])
K = importlib.util.module_from_spec(spec)
spec.loader.exec_module(K)


def _grow(m, n):
    return cv2.dilate(np.asarray(m, np.uint8), np.ones((2 * n + 1, 2 * n + 1), np.uint8), borderType=cv2.BORDER_REPLICATE) > 0


def _shrink(m, n):
    return cv2.erode(np.asarray(m, np.uint8), np.ones((2 * n + 1, 2 * n + 1), np.uint8), borderType=cv2.BORDER_REPLICATE) > 0


K.grow, K.shrink = _grow, _shrink                      # halo()／thin_outward() 照模組全域名找，換掉就生效

BIREFNET = 'ZhengPeng7/BiRefNet_dynamic'
SAM = 'facebook/sam2.1-hiera-large'

_bir = None
_sam = None
_proc = None
state = {}


def log(*a):
    print(*a, file=sys.stderr, flush=True)


def enc(mask):
    buf = io.BytesIO()
    Image.fromarray((np.asarray(mask).astype(np.uint8) * 255)).save(buf, 'PNG', optimize=True)
    return base64.b64encode(buf.getvalue()).decode('ascii')


def dec(b64):
    return np.array(Image.open(io.BytesIO(base64.b64decode(b64))).convert('L')) >= 128


def keep_main(m):
    n, lab, st, _ = cv2.connectedComponentsWithStats(m.astype(np.uint8), connectivity=8)
    if n <= 1:
        return m.astype(bool)
    return lab == 1 + int(np.argmax(st[1:, 4]))


def birefnet():
    global _bir
    if _bir is None:
        from transformers import AutoModelForImageSegmentation
        _bir = AutoModelForImageSegmentation.from_pretrained(BIREFNET, trust_remote_code=True).cuda().eval().half()
    return _bir


def sam():
    global _sam, _proc
    if _sam is None:
        from transformers import Sam2Model, Sam2Processor
        _proc = Sam2Processor.from_pretrained(SAM)
        _sam = Sam2Model.from_pretrained(SAM).cuda().eval()
    return _sam, _proc


def first_draft(img):
    """BiRefNet_dynamic：長寬各取 32 的倍數照原圖比例推論，門檻 128、只留最大一塊。"""
    from torchvision import transforms
    r32 = lambda v: max(32, int(round(v / 32)) * 32)  # noqa: E731
    size = (r32(img.width), r32(img.height))
    norm = transforms.Normalize([0.485, 0.456, 0.406], [0.229, 0.224, 0.225])
    x = norm(transforms.ToTensor()(img.resize(size, Image.BILINEAR))).unsqueeze(0).cuda().half()
    with torch.no_grad():
        p = birefnet()(x)[-1].sigmoid().float().cpu()[0, 0].numpy()
    p = cv2.resize(p, img.size, interpolation=cv2.INTER_LINEAR)
    return keep_main(p >= 0.5)


def cmd_open(path):
    img = Image.open(path).convert('RGB')
    model, proc = sam()
    inp = proc(images=img, return_tensors='pt').to('cuda')
    with torch.no_grad():
        emb = model.get_image_embeddings(inp['pixel_values'])
    state.update(path=path, img=img, org=np.array(img), emb=emb, sizes=inp['original_sizes'].cpu())
    m = first_draft(img)
    return {'w': img.width, 'h': img.height, 'mask': enc(m)}


def cmd_sam(points):
    model, proc = sam()
    pts = [[int(p[0]), int(p[1])] for p in points]
    labels = [int(p[2]) for p in points]
    inp = proc(images=state['img'], input_points=[[pts]], input_labels=[[labels]], return_tensors='pt').to('cuda')
    with torch.no_grad():
        out = model(input_points=inp['input_points'], input_labels=inp['input_labels'],
                    image_embeddings=state['emb'], multimask_output=len(pts) == 1)
    masks = proc.post_process_masks(out.pred_masks.cpu(), state['sizes'])[0][0]
    scores = out.iou_scores.cpu()[0, 0]
    order = sorted(range(len(scores)), key=lambda i: -float(scores[i]))
    # 一個點時 SAM 給三種大小的候選（局部／中／整塊），頁面可以換著看；多點時只有一個
    return {'cands': [{'mask': enc(masks[i].numpy().astype(bool)), 'score': round(float(scores[i]), 3)} for i in order]}


def bad(m):
    """要削的像素：驗收擋件（墨線外白邊、外緣背景碎屑）。
    墨線外混色邊不削：key_nobg 輸出時外緣那 1 px 改成墨線色＋半透明（工單 wx-t145）。"""
    org = state['org'].astype(int)
    return K.halo(org, m), K.bg_remnant(org, m)


def cmd_snap(mask):
    m = dec(mask)
    before = int(m.sum())
    # 削掉擋件像素 → 只留最大一塊；丟掉小塊會改邊界、露出新的白邊，所以兩步一起反覆到 0
    for _ in range(5):
        for _ in range(30):
            h, r = bad(m)
            if not (h.any() or r.any()):
                break
            m &= ~(h | r)
        m = keep_main(m)
        h, r = bad(m)
        if not (h.any() or r.any()):
            break
    return {'mask': enc(m), 'removed': before - int(m.sum()), 'left': int((h | r).sum())}


def cmd_check(mask):
    m = dec(mask)
    org = state['org'].astype(int)
    h = K.halo(org, m)
    r = K.bg_remnant(org, m)
    n, _, st, _ = cv2.connectedComponentsWithStats(m.astype(np.uint8), connectivity=8)
    return {'halo': int(h.sum()), 'remnant': int(r.sum()), 'halo_mask': enc(h | r), 'blobs': int(n - 1)}


def main():
    log('[nobg_worker] 待命')
    for line in sys.stdin:
        line = line.strip()
        if not line:
            continue
        try:
            q = json.loads(line)
            c = q.pop('cmd')
            if c != 'open' and 'img' not in state:
                raise RuntimeError('還沒開圖')
            res = {'open': cmd_open, 'sam': cmd_sam, 'snap': cmd_snap, 'check': cmd_check}[c](**q)
            res['ok'] = True
        except Exception as e:  # 錯誤回給頁面顯示，程序不死
            res = {'ok': False, 'error': '%s: %s' % (type(e).__name__, e)}
        OUT.write(json.dumps(res) + '\n')               # 中文轉 \u 跳脫：stdout 在 Windows 是 cp950，伺服器照 UTF-8 讀
        OUT.flush()


if __name__ == '__main__':
    main()
