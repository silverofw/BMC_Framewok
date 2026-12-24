/* UI Toolkit → 網頁。讀遊戲真的 UXML／USS，在瀏覽器裡畫出差不多的樣子。
 *
 * 對應規則（跟 Unity 不一樣的地方都在這裡處理）：
 *   - 版面：每個元素都是 flex 直排、border-box、min-size 0（Yoga 沒有 CSS 的 min-width:auto）。
 *   - Unity 預設主題（unity-theme://default，6000.5）實測值：Button 14px 灰底 1px 框 margin 2/4 padding 10/12、
 *     Label margin 4/4/2/2 padding 4/2/4/1，兩者都不換行、不收縮。2026-10-24 在 Play 模式量的。
 *     （預設主題 .unity-label 寫 flex: 0 0 auto、white-space: nowrap；Unity 初始值本身是 flex-shrink 1、white-space normal。）
 *   - 文字元素的寬高上限：Yoga 算 flex-basis 時，沒寫 width／height 的子項用 AtMost（父的內寬／內高）量，
 *     TextElement 的量測結果再取 min(文字, 上限)（facebook/yoga YGNodeComputeFlexBasisForChild、
 *     UnityCsReference TextUtilities.PostProcessMeasuredSize）。所以不收縮的 Label 放在橫排裡也不會比父寬，
 *     white-space: normal 會在父寬內換行。CSS 的 flex-basis auto 是 max-content、不設上限 →
 *     文字元素預設 max-width/max-height: calc(100% - 自己的 margin)（父內框扣 margin，跟 Yoga 一樣；margin 另記在
 *     不繼承的 --uitk-ml/mr/mt/mb）。用百分比是因為父寬未定（absolute、自動寬的橫排）時 CSS 會把它當 none，
 *     Yoga 那時也是拿更外層的空間；-webkit-fill-available 在那種情況會塌成 0，不能用。
 *     USS 有寫 width／height 時改成 none（--uitk-mw／--uitk-mh），因為 Yoga 對寫死的尺寸不設上限。
 *   - 文字不是子元素：Unity 的字畫在 TextElement 自己的內框裡，flex-direction／align-items／justify-content
 *     只排子元素、管不到字。網頁的字在 span 裡，所以「只有文字」的元素一律直排，span 的位置只聽 -unity-text-align
 *     （--uitk-tai：左／中／右 → flex-start／center／flex-end）；字比框寬時，置中的會兩邊一起超出，跟 Unity 一樣。
 *   - 九宮格：-unity-slice-* → border-image（fill），圖片來源用不繼承的 --uitk-bg，
 *     所以 hover／選中換 background-image 時九宮格會跟著換。1 texel = --uitk-tex（參考 PPU 32 / 圖 PPU 16 = 2 點，640×360 點底版）。
 *   - -unity-text-align 是繼承屬性 → 繼承的 CSS 變數，只作用在「只有文字」的元素上（有子元素的格子不受影響）。
 *   - flex-basis: 0 的橫排子項：外框寬度跟著內容縮時，Yoga 把它的寬當 0，瀏覽器卻拿它的文字寬去撐外框，
 *     所以網頁正常、遊戲擠成一字一行。橫排裡 basis 0 的子項用 contain: inline-size，對外寬度也變 0，遊戲會壞的這裡一樣壞。
 *   - 面板根的 name：UITMgr.ShowPanel 把 root.name 設成面板類別名，USS 可以寫 #SomePanel 這種規則；
 *     loadUxml 照檔名（UIT_SomePanel.uxml）補上同一個 id，不然這類規則只在遊戲生效。
 *   - type selector（Label、Button…）→ .T-Label；:root → 範圍節點；:hover/:active 也接受 .uitk-hover/.uitk-active，好讓預覽強制顯示狀態。
 */
const UITK = (() => {
  'use strict';
  const config = globalThis.BMC_UITK_CONFIG || {};
  const assetPrefix = config.assetPrefix || '/game/';
  const UIT_DIR = config.uitDir || assetPrefix;
  const FONT = config.fontUrl;
  const FONT_FAMILY = config.fontFamily || 'BMCPreview';
  const TEXTURE_ENDPOINT = config.textureEndpoint || '/api/ui/tex';
  for (const name of ['--uitk-bg', '--uitk-mw', '--uitk-mh', '--uitk-ml', '--uitk-mr', '--uitk-mt', '--uitk-mb']) try { CSS.registerProperty({ name, syntax: '*', inherits: false }); } catch (e) {}

  // ------------------------------------------------------------------ USS → CSS
  function splitTop(s, sep) {          // 在括號、引號外面切
    const out = []; let depth = 0, q = '', cur = '';
    for (const ch of s) {
      if (q) { if (ch === q) q = ''; cur += ch; continue; }
      if (ch === '"' || ch === "'") { q = ch; cur += ch; continue; }
      if (ch === '(') depth++; else if (ch === ')') depth--;
      if (ch === sep && depth === 0) { out.push(cur); cur = ''; } else cur += ch;
    }
    if (cur.trim()) out.push(cur);
    return out;
  }

  function resolveUrl(u, base, urlMap) {
    u = u.trim().replace(/^["']|["']$/g, '');
    let path;
    if (u.startsWith('project://database/')) path = assetPrefix + decodeURIComponent(u.slice(19).split(/[?#]/)[0]);
    else if (u.startsWith('resource(') || u.startsWith('unity-theme')) return null;
    else path = new URL(u, location.origin + base).pathname;
    for (const [from, to] of urlMap || []) if (path.includes(from)) path = path.replace(from, to);
    return path;
  }

  function mapValue(v, base, urlMap) {
    return v.replace(/url\(([^)]*)\)/g, (m, u) => {
      const p = resolveUrl(u, base, urlMap);
      return p ? `url("${p}")` : 'none';
    });
  }

  // 只在自己這層有效，由父層的方向決定要不要套（見檔頭 flex-basis: 0）
  for (const [name, initialValue] of [['--uitk-dir', 'column'], ['--uitk-fb', 'none']]) try { CSS.registerProperty({ name, syntax: '*', inherits: false, initialValue }); } catch (e) {}
  const ALIGN_V = { upper: 'flex-start', middle: 'center', lower: 'flex-end' };
  const ALIGN_H = { left: 'flex-start', center: 'center', right: 'flex-end' };
  // 文字元素的父寬／父高上限（見檔頭）
  const CAP_W = 'calc(100% - var(--uitk-ml, 0px) - var(--uitk-mr, 0px))', CAP_H = 'calc(100% - var(--uitk-mt, 0px) - var(--uitk-mb, 0px))';
  const MARGIN_VAR = { 'margin-left': '--uitk-ml', 'margin-right': '--uitk-mr', 'margin-top': '--uitk-mt', 'margin-bottom': '--uitk-mb' };
  const DROP = new Set(['-unity-font-definition', '-unity-font', '--unity-font-definition', '-unity-paragraph-spacing',
    '-unity-overflow-clip-box', '-unity-text-generator', '-unity-editor-text-rendering-mode', '-unity-text-auto-size',
    '-unity-material', '-unity-text-overflow-position', 'cursor']);

  function convertDecls(body, base, urlMap) {
    const out = []; const slice = {};
    for (const d of splitTop(body, ';')) {
      const i = d.indexOf(':'); if (i < 0) continue;
      const p = d.slice(0, i).trim(); let v = d.slice(i + 1).trim();
      if (!p || DROP.has(p)) continue;
      v = mapValue(v, base, urlMap);
      switch (p) {
        case '-unity-font-style':
          out.push(['font-weight', /bold/.test(v) ? 'bold' : 'normal'], ['font-style', /italic/.test(v) ? 'italic' : 'normal']); break;
        case '-unity-text-align': {
          const [vv, hh] = v.split('-'); out.push(['--uitk-tav', ALIGN_V[vv] || 'flex-start'], ['--uitk-tah', hh || 'left'], ['--uitk-tai', ALIGN_H[hh] || 'flex-start']); break;
        }
        case '-unity-text-outline-width': out.push(['--uitk-tow', v]); break;
        case '-unity-text-outline-color': out.push(['--uitk-toc', v]); break;
        case '-unity-text-outline': {
          const m = v.match(/^(\S+)\s+(.+)$/); if (m) out.push(['--uitk-tow', m[1]], ['--uitk-toc', m[2]]); break;
        }
        case '-unity-slice-left': slice.l = parseFloat(v); break;
        case '-unity-slice-top': slice.t = parseFloat(v); break;
        case '-unity-slice-right': slice.r = parseFloat(v); break;
        case '-unity-slice-bottom': slice.b = parseFloat(v); break;
        case '-unity-slice-scale': slice.s = parseFloat(v); break;
        case '-unity-background-scale-mode':
          out.push(['background-size', { 'scale-to-fit': 'contain', 'scale-and-crop': 'cover' }[v] || '100% 100%']); break;
        case '-unity-background-image-tint-color': out.push(['--uitk-tint', v]); break;
        case '-unity-letter-spacing': out.push(['letter-spacing', v]); break;
        case '-unity-word-spacing': out.push(['word-spacing', v]); break;
        case 'background-image': out.push(['background-image', v], ['--uitk-bg', v]); break;
        case 'flex-direction': out.push([p, v], ['--uitk-dir', /^row/.test(v) ? 'row' : 'column']); break;
        case 'flex-basis': out.push([p, v], ['--uitk-fb', /^0(px|%)?\b(?!\.)/.test(v) ? 'inline-size' : 'none']); break;
        case 'width': case 'height':   // 寫死尺寸的文字元素不套 Yoga 的父寬／父高上限（見檔頭）
          out.push([p, v], [p === 'width' ? '--uitk-mw' : '--uitk-mh', /^auto\b/.test(v) ? (p === 'width' ? CAP_W : CAP_H) : 'none']); break;
        case 'margin': case 'margin-left': case 'margin-right': case 'margin-top': case 'margin-bottom': {
          out.push([p, v]);
          const t = splitTop(v.replace(/\s*!important/, ''), ' ').map(x => x.trim()).filter(Boolean).map(x => x === 'auto' ? '0px' : /^-?[\d.]+$/.test(x) ? x + 'px' : x);
          const side = p === 'margin' ? { '--uitk-mt': t[0], '--uitk-mr': t[1] ?? t[0], '--uitk-mb': t[2] ?? t[0], '--uitk-ml': t[3] ?? t[1] ?? t[0] }
            : { [MARGIN_VAR[p]]: t[0] };
          for (const [k, x] of Object.entries(side)) if (x) out.push([k, x]);
          break;
        }
        default: out.push([p, v]);
      }
    }
    if (Object.keys(slice).length) {
      const s = isNaN(slice.s) ? 1 : slice.s;
      const t = slice.t || 0, r = slice.r || 0, b = slice.b || 0, l = slice.l || 0;
      if (t + r + b + l > 0) {
        const w = n => `calc(var(--uitk-tex) * ${n * s})`;
        out.push(['border-image-source', 'var(--uitk-bg)'], ['border-image-slice', `${t} ${r} ${b} ${l} fill`],
          ['border-image-width', `${w(t)} ${w(r)} ${w(b)} ${w(l)}`], ['border-image-repeat', 'stretch'],
          ['background-image', 'none !important']);
      } else out.push(['border-image', 'none']);
    }
    return out;
  }

  function convertSelector(sel, scope) {
    let s = sel.trim();
    if (!s) return null;
    s = s.replace(/:root\b/g, '__ROOT__');
    s = s.replace(/(^|[\s>+~(,])([A-Za-z][\w-]*)/g, (m, pre, word) => pre + '.T-' + word);
    s = s.replace(/:hover\b/g, ':is(:hover,.uitk-hover)').replace(/:active\b/g, ':is(:active,.uitk-active)');
    if (s.startsWith('__ROOT__')) return s.replace('__ROOT__', scope);
    return scope + ' ' + s.replace(/__ROOT__/g, scope);
  }

  /** USS 文字 → CSS 文字。base 是 USS 所在資料夾（解析相對 url 用），urlMap 可把某些路徑換到別處。 */
  function ussToCss(text, base, scope, urlMap) {
    text = text.replace(/^﻿/, '').replace(/\/\*[\s\S]*?\*\//g, '').replace(/@import[^;]*;/g, '');
    const out = [];
    const re = /([^{}]+)\{([^{}]*)\}/g; let m;
    while ((m = re.exec(text))) {
      const sels = splitTop(m[1], ',').map(x => convertSelector(x, scope)).filter(Boolean);
      const decls = convertDecls(m[2], base, urlMap);
      if (!sels.length || !decls.length) continue;
      out.push(sels.join(',\n') + ' {\n' + decls.map(([p, v]) => `  ${p}: ${v};`).join('\n') + '\n}');
    }
    return out.join('\n');
  }

  /** 範圍節點的基礎樣式：Unity 預設主題＋版面規則。 */
  function baseCss(scope) {
    const W = s => `:where(${s.split(',').map(x => scope + ' ' + x.trim()).join(',')})`;
    return `
${FONT ? `@font-face { font-family: '${FONT_FAMILY}'; src: url('${FONT}'); }` : ''}
${scope} { --ui-px: 2px; --uitk-tex: 2px; font-family: '${FONT_FAMILY}', monospace; font-size: 14px; color: rgb(27,27,27);
  -webkit-font-smoothing: none; image-rendering: pixelated; }
${W('*')} { box-sizing: border-box; display: flex; flex-direction: column; flex-shrink: 1; min-width: 0; min-height: 0;
  position: relative; border: 0 solid transparent; margin: 0; padding: 0;
  background-repeat: no-repeat; background-size: 100% 100%; background-position: center; }
@container style(--uitk-dir: row) { ${W('*')} { contain: var(--uitk-fb, none); } }
${W('.uitk-text')} { display: block; flex-shrink: 0; line-height: 1.16667; /* Unity TextCore：Cubic 11 行高 14／12 em（app.js pixel-game-text-metrics 同值） */ text-align: var(--uitk-tah, left); white-space: inherit; overflow: inherit;
  text-overflow: inherit; -webkit-text-stroke: calc(var(--uitk-tow, 0px) * 2) var(--uitk-toc, transparent); paint-order: stroke fill; }
${W('.uitk-textonly')} { justify-content: var(--uitk-tav, flex-start); }
${W('.unity-text-element')} { white-space: nowrap; flex-shrink: 0;
  max-width: var(--uitk-mw, ${CAP_W}); max-height: var(--uitk-mh, ${CAP_H}); }
${W('.unity-text-element:has(> .uitk-text):not(:has(> :not(.uitk-text)))')} { flex-direction: column !important;
  align-items: var(--uitk-tai, flex-start) !important; justify-content: var(--uitk-tav, flex-start) !important; }
${W('.unity-label')} { margin: 4px 4px 2px 2px; --uitk-mt: 4px; --uitk-mr: 4px; --uitk-mb: 2px; --uitk-ml: 2px; padding: 4px 2px 4px 1px; }
${W('.unity-button')} { background-color: rgb(188,188,188); border-width: 1px; border-color: rgb(149,149,149);
  margin: 2px 4px; --uitk-mt: 2px; --uitk-mr: 4px; --uitk-mb: 2px; --uitk-ml: 4px; padding: 10px 12px;
  --uitk-tav: center; --uitk-tah: center; --uitk-tai: center; }
${W('.unity-image')} { background-size: contain; }
${W('.unity-scroll-view__content-viewport')} { flex-grow: 1; overflow: hidden; }
${W('.unity-base-text-field__input, .unity-text-input')} { background-color: rgb(255,255,255); border-width: 1px; border-color: rgb(149,149,149); padding: 2px 4px; }
`;
  }

  // ------------------------------------------------------------------ 元素
  const TEXT_TYPES = { Label: 'unity-label', Button: 'unity-button', UIButton: 'unity-button', JoypadItem: 'unity-button',
    AtomIconCell: 'unity-button', TextElement: '' };
  const SUPERS = { UIButton: ['Button'], JoypadItem: ['UIButton', 'Button'], AtomIconCell: ['JoypadItem', 'UIButton', 'Button'] };

  function el(type, cls, text) {
    const d = document.createElement('div');
    d.classList.add('T-' + type, ...(SUPERS[type] || []).map(t => 'T-' + t));
    if (type in TEXT_TYPES) { d.classList.add('unity-text-element'); if (TEXT_TYPES[type]) d.classList.add(TEXT_TYPES[type]); }
    if (type === 'Image') d.classList.add('unity-image');
    if (cls) d.classList.add(...String(cls).split(/\s+/).filter(Boolean));
    if (text != null) setText(d, text);
    return d;
  }
  function setText(d, text) {
    let span = d.querySelector(':scope > .uitk-text');
    if (!text) { if (span) span.remove(); refresh(d); return d; }
    if (!span) { span = document.createElement('span'); span.className = 'uitk-text'; d.prepend(span); }
    span.textContent = text;
    refresh(d);
    return d;
  }
  function refresh(d) {
    const kids = [...d.children].filter(c => !c.classList.contains('uitk-text'));
    d.classList.toggle('uitk-textonly', !!d.querySelector(':scope > .uitk-text') && kids.length === 0);
  }
  function add(parent, ...kids) { for (const k of kids.flat()) if (k) parent.appendChild(k); refresh(parent); return parent; }
  function image(cls, src, mode) {
    const d = el('Image', cls);
    if (src) { d.style.backgroundImage = `url("${src}")`; if (mode) d.style.backgroundSize = mode; }
    return d;
  }

  // ------------------------------------------------------------------ UXML
  function inlineStyle(d, style, base, urlMap) {
    for (const [p, v] of convertDecls(style, base, urlMap)) d.style.setProperty(p, v.replace(' !important', ''), v.includes('!important') ? 'important' : '');
  }
  function fromXml(node, base, urlMap) {
    const type = node.localName;
    let d;
    if (type === 'ScrollView' || type === 'ListView') {
      d = el(type, 'unity-scroll-view ' + (node.getAttribute('class') || ''));
      const vp = el('VisualElement', 'unity-scroll-view__content-viewport');
      const cc = el('VisualElement', 'unity-scroll-view__content-container');
      add(d, add(vp, cc)); d._content = cc;
    } else if (type === 'TextField') {
      d = el('TextField', 'unity-base-field unity-text-field ' + (node.getAttribute('class') || ''));
      add(d, el('VisualElement', 'unity-base-text-field__input unity-text-input'));
    } else {
      d = el(type, node.getAttribute('class'));
    }
    const name = node.getAttribute('name');
    if (name) { d.id = name; d.dataset.name = name; }
    if (node.getAttribute('text')) setText(d, node.getAttribute('text'));
    if (node.getAttribute('style')) inlineStyle(d, node.getAttribute('style'), base, urlMap);
    const host = d._content || d;
    for (const c of node.children) {
      if (c.localName === 'Style' || c.localName === 'Template') continue;
      host.appendChild(fromXml(c, base, urlMap));
    }
    refresh(host);
    return d;
  }

  /** 讀一份 uxml。回 { root（TemplateContainer，撐滿父層）, styles（引用到的 uss 網址） }。 */
  async function loadUxml(url, urlMap) {
    const text = await (await fetch(url)).text();
    const xml = new DOMParser().parseFromString(text.replace(/^﻿/, ''), 'application/xml');
    const base = url.slice(0, url.lastIndexOf('/') + 1);
    const top = xml.documentElement;
    const styles = [...top.getElementsByTagName('Style')].map(s => new URL(s.getAttribute('src'), location.origin + base).pathname);
    const root = el('TemplateContainer', 'uitk-template');
    root.style.cssText = 'position:absolute;left:0;top:0;right:0;bottom:0;';
    const panel = /UIT_(\w+)\.uxml/.exec(url); if (panel) root.id = panel[1];
    for (const c of top.children) if (c.localName !== 'Style' && c.localName !== 'Template') root.appendChild(fromXml(c, base, urlMap));
    return { root, styles };
  }

  // ------------------------------------------------------------------ 執行期 UI 樹的快照（unity/snapshot.cs 匯出）
  const texCache = {};
  /** 貼圖名 → { path, outline }。執行期描過白邊的圖（*_outline）伺服器回原圖，這裡自己描。 */
  function texInfo(name) {
    return texCache[name] = texCache[name] || fetch(TEXTURE_ENDPOINT + '?name=' + encodeURIComponent(name)).then(r => r.json())
      .then(async j => j.path && j.outline ? { path: await outlined(j.path) } : j);
  }
  /** 照 view.PixelOutline：畫布四邊各加 1 格，原本 alpha≥128 的點往外方形膨脹 1 格，塗白。 */
  async function outlined(path) {
    const img = await loadImg(path);
    const w = img.width + 2, h = img.height + 2;
    const c = document.createElement('canvas'); c.width = w; c.height = h;
    const g = c.getContext('2d'); g.drawImage(img, 1, 1);
    const d = g.getImageData(0, 0, w, h), px = d.data;
    const solid = new Uint8Array(w * h);
    for (let i = 0; i < w * h; i++) solid[i] = px[i * 4 + 3] >= 128 ? 1 : 0;
    for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) {
      if (!solid[y * w + x]) continue;
      for (let ny = Math.max(0, y - 1); ny <= Math.min(h - 1, y + 1); ny++)
        for (let nx = Math.max(0, x - 1); nx <= Math.min(w - 1, x + 1); nx++) {
          const i = ny * w + nx;
          if (!solid[i]) { px[i * 4] = px[i * 4 + 1] = px[i * 4 + 2] = px[i * 4 + 3] = 255; }
        }
    }
    g.putImageData(d, 0, 0);
    return c.toDataURL();
  }
  const cropCache = {};
  /** 快照裡的 sprite → 網址。整張圖直接用；切片（圖集的一格）用 canvas 裁。Unity rect 的 y 從圖底算。 */
  async function spriteUrl(sp) {
    if (!sp) return null;
    const path = sp.path ? assetPrefix + sp.path : (sp.tex ? (await texInfo(sp.tex)).path : null);
    if (!path) return null;
    if (sp.x === 0 && sp.y === 0 && sp.w === sp.tw && sp.h === sp.th) return path;
    const key = [path, sp.x, sp.y, sp.w, sp.h].join(',');
    return cropCache[key] = cropCache[key] || loadImg(path).then(img => {
      const c = document.createElement('canvas'); c.width = sp.w; c.height = sp.h;
      c.getContext('2d').drawImage(img, sp.x, img.height - sp.y - sp.h, sp.w, sp.h, 0, 0, sp.w, sp.h);
      return c.toDataURL();
    }).catch(error => {
      delete cropCache[key]; // A failed in-flight request must not poison later previews.
      throw error;
    });
  }
  // C# IStyle 的屬性名／列舉值 → USS 寫法，之後跟 USS 走同一條轉換
  const ussProp = p => p === 'unityFontStyleAndWeight' ? '-unity-font-style'
    : p.replace(/[A-Z]/g, m => '-' + m.toLowerCase()).replace(/^unity-/, '-unity-');
  const ussVal = v => typeof v === 'number' || /^-?[\d.]+(px|%)?$/.test(v) || /^rgba?\(/.test(v) ? v
    : v === 'NoWrap' ? 'nowrap' : String(v).replace(/([a-z])([A-Z])/g, '$1-$2').toLowerCase();

  /** 快照過期：遊戲已拿掉的節點，由專案設定 snapshotSkipClasses 列 class 名略過。 */
  const skipClass = n => (config.snapshotSkipClasses || []).some(c => (n.cls || '').split(' ').includes(c));
  /** 快照節點 → DOM。回 Promise（圖要非同步裁）。 */
  async function fromSnapshot(n) {
    const types = n.type.split(',');
    const d = document.createElement('div');
    d.classList.add(...types.map(t => 'T-' + t));
    // 外框皮膚（bmc-skin--*）由網頁的欄位決定，快照裡實機當下的那一個不要帶進來，不然「DOTOWN」欄也會被蓋成實機的皮膚
    if (n.cls) d.classList.add(...n.cls.split(' ').filter(c => c && !c.startsWith('bmc-skin--')));
    if (n.name) { d.id = n.name; d.dataset.name = n.name; }
    if (n.text) setText(d, n.text);
    const st = n.style || {};
    const decls = Object.entries(st).filter(([k, v]) => k !== 'backgroundImage' && k !== 'unityBackgroundScaleMode' && typeof v !== 'object')
      .map(([k, v]) => `${ussProp(k)}: ${ussVal(v)}`).join(';');
    for (const [p, v] of convertDecls(decls, '/', [])) d.style.setProperty(p, v.replace(' !important', ''));
    const bg = typeof st.backgroundImage === 'object' ? st.backgroundImage : null;
    const img = n.sprite || bg;
    if (img) {
      try {
        const u = await spriteUrl(img);
        if (u) { d.style.backgroundImage = `url("${u}")`; d.style.setProperty('--uitk-bg', `url("${u}")`); }
      } catch (error) {
        // Asset files can be replaced while a preview is loading. Keep the UI tree usable.
        const source = img.path || img.tex || String(error);
        d.classList.add('uitk-asset-missing');
        d.dataset.assetError = source;
        d.title = '圖像暫時無法載入：' + source;
        d.style.backgroundColor = '#ccd7cd';
        console.warn('UI preview image unavailable:', source, error);
      }
    } else if (n.tex) d.style.backgroundColor = 'rgba(0,0,0,.35)';   // RenderTexture（小地圖）：只留位置
    const kids = await Promise.all((n.kids || []).filter(k => !skipClass(k)).map(fromSnapshot));
    for (const k of kids) d.appendChild(k);
    refresh(d);
    return d;
  }

  // ------------------------------------------------------------------ 圖集切片
  const atlasCache = {};
  /** 讀 Sprite/UI 底下的圖集＋.meta，回 { 切片名: dataURL }。Unity rect 的 y 從圖底算。 */
  async function atlas(path) {
    if (atlasCache[path]) return atlasCache[path];
    return atlasCache[path] = (async () => {
      const [img, meta] = await Promise.all([loadImg(path), fetch(path + '.meta').then(r => r.ok ? r.text() : '')]);
      const out = {};
      const re = /name: (\S+)\n(?:.*\n){0,3}?\s+rect:\s*\n\s+serializedVersion: \d+\n\s+x: ([\d.]+)\n\s+y: ([\d.]+)\n\s+width: ([\d.]+)\n\s+height: ([\d.]+)/g;
      let m;
      while ((m = re.exec(meta.replace(/\r/g, '')))) {
        const [x, y, w, h] = m.slice(2).map(Number);
        const c = document.createElement('canvas'); c.width = w; c.height = h;
        c.getContext('2d').drawImage(img, x, img.height - y - h, w, h, 0, 0, w, h);
        out[m[1]] = c.toDataURL();
      }
      return out;
    })();
  }
  function loadImg(src) {
    return new Promise((ok, ng) => { const i = new Image(); i.onload = () => ok(i); i.onerror = () => ng(src); i.src = src; });
  }

  // ------------------------------------------------------------------ 樣式表管理
  const sheets = {};
  /** 把一份 uss 轉好塞進 <style id>。同 id 重複呼叫會覆蓋（改設計檔後重載用）。 */
  async function useUss(id, url, scope, urlMap, baseOverride) {
    const text = await (await fetch(url, { cache: 'no-store' })).text();
    const base = baseOverride || url.slice(0, url.lastIndexOf('/') + 1);
    return useCss(id, ussToCss(text, base, scope, urlMap));
  }
  function useCss(id, css) {
    let s = sheets[id] || document.getElementById(id);
    if (!s) { s = document.createElement('style'); s.id = id; document.head.appendChild(s); }
    s.textContent = css; sheets[id] = s;
    return s;
  }

  return { UIT_DIR, el, setText, add, image, refresh, loadUxml, atlas, ussToCss, baseCss, useUss, useCss, convertDecls, fromSnapshot };
})();
