using BMC.UIToolkit;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.UIElements;

namespace BMC.PixelUI
{
    /// <summary>
    /// UI 圖集的取圖入口。圖集是 16x16 一格的 sprite sheet，切片名就是功能名
    /// （Assets/yoo/DefaultPackage/Sprite/UI/ 底下的 ICON.png、MENU.png）。
    ///
    /// 【為什麼要排隊而不是各自 await】同一幀可能有十幾個格子同時要圖，各自 await
    /// 就會發十幾次載入請求。這裡讓第一個呼叫者去載，其餘的把回呼排進佇列，
    /// 載完由那一個人統一叫回來。整段都在主執行緒上跑，不需要鎖。
    ///
    /// 【回呼裡千萬不要檢查 element.panel】圖集第一次要載、是非同步的；
    /// **第二次以後是快取命中，回呼會在 Request 那一行同步跑掉**。
    /// 而呼叫端普遍是「先 new 出元件、設好內容，最後才 Add 到父節點」——
    /// 同步那一刻元件還沒上樹，panel 是 null，檢查就把圖丟掉了。
    /// 症狀正是「第一次開有圖，第二次開沒圖」。
    /// 元件已經被丟掉時把 sprite 設上去是無害的（沒人看得到它），
    /// 所以這裡不需要那道檢查。要套到 Image 上直接用 <see cref="Apply"/>。
    ///
    /// 載過的圖集不會再釋放 —— UI 圖集很小而且整場都在用，留著比反覆載入划算。
    /// </summary>
    public sealed class UiIconAtlas
    {
        private readonly Dictionary<string, Sprite[]> loaded = new();
        // 圖集 → 切片名 → 圖。Object.name 每讀一次就配置一個字串，所以載入時只讀一次。
        private readonly Dictionary<string, Dictionary<string, Sprite>> byName = new();
        private readonly Dictionary<string, List<Action>> waiting = new();

        private readonly Action<string, Action<Sprite[]>> loadSprites;
        private readonly Action<string> reportWarning;
        private readonly string focusSuffix;

        public UiIconAtlas(Action<string, Action<Sprite[]>> loadSprites,
                           string focusSuffix = "_ON", Action<string> reportWarning = null)
        {
            this.loadSprites = loadSprites ?? throw new ArgumentNullException(nameof(loadSprites));
            this.focusSuffix = focusSuffix ?? throw new ArgumentNullException(nameof(focusSuffix));
            this.reportWarning = reportWarning;
        }

        public string Focus(string atlas) => atlas + focusSuffix;

        sealed class FocusBinding
        {
            public Sprite normal, focus;
            public bool on;
            public Action<Sprite> set;
            public object token;

            public void Show()
            {
                var s = on ? (focus ?? normal) : normal;
                if (s != null)
                    set?.Invoke(s);
            }
        }

        // 綁在格子本身上：格子被丟掉時跟著回收，不用另外解除訂閱
        private readonly ConditionalWeakTable<JoypadItem, FocusBinding> focusBindings = new();

        /// <summary>
        /// 格子平常顯示無框圖，被選中（owner.SetSelected(true)）時換成 _ON 圖集的有框圖。
        ///
        /// 兩張圖集一開始就一起要，第一次選中時不會因為 _ON 還在載入而閃一下空白。
        /// 同一個格子重複綁定（列表重用、換頁重畫）只會訂閱一次 OnSelectEvent，
        /// 舊那一次的載入回呼會被 token 擋掉，不會蓋掉新的圖。
        /// </summary>
        /// <param name="set">把圖套上去的方式（Image.sprite、AtomIconCell.SetIcon…）。</param>
        /// <param name="selected">初始是否選中。不給就看 owner 現在有沒有選取樣式；
        /// GamePanel 轉盤那種「中央那格就是選中、每次重畫」的要自己給。</param>
        public void BindFocus(JoypadItem owner, string atlas, string spriteName,
                                     Action<Sprite> set, bool? selected = null)
        {
            if (owner == null || set == null)
                return;

            if (!focusBindings.TryGetValue(owner, out var b))
            {
                b = new FocusBinding();
                focusBindings.Add(owner, b);
                owner.OnSelectEvent += on => { b.on = on; b.Show(); };
            }

            var token = new object();
            b.token = token;
            b.set = set;
            b.normal = b.focus = null;
            b.on = selected ?? owner.ClassListContains(JoypadItem.SelectedClass);

            Request(atlas, spriteName, s => { if (ReferenceEquals(b.token, token)) { b.normal = s; b.Show(); } });
            Request(Focus(atlas), spriteName, s => { if (ReferenceEquals(b.token, token)) { b.focus = s; b.Show(); } });
        }

        /// <summary>
        /// 把圖集裡的某一格套到 Image 上。這是最常見的用法，
        /// 呼叫端不必知道「同步或非同步」也不會寫錯（見類別註解）。
        /// </summary>
        /// <param name="hideUntilLoaded">載到之前先隱藏，避免空白框一閃。</param>
        public void Apply(UnityEngine.UIElements.Image target, string atlas,
                                 string spriteName, bool hideUntilLoaded = true)
        {
            if (target == null)
                return;

            // 每次呼叫換一個 token 寫進 userData，回呼只認自己那一次 ——
            // 同一個元件被重複綁定時（換頁、重畫），舊的回呼不會蓋掉新的圖。
            var token = new object();
            target.userData = token;
            target.sprite = null;
            if (hideUntilLoaded)
                target.style.display = UnityEngine.UIElements.DisplayStyle.None;

            Request(atlas, spriteName, sprite =>
            {
                if (!ReferenceEquals(target.userData, token) || sprite == null)
                    return;
                target.sprite = sprite;
                if (hideUntilLoaded)
                    target.style.display = UnityEngine.UIElements.DisplayStyle.Flex;
            });
        }

        public void Request(string atlas, string spriteName, Action<Sprite> onReady)
        {
            if (string.IsNullOrEmpty(atlas) || string.IsNullOrEmpty(spriteName) || onReady == null)
                return;

            if (loaded.TryGetValue(atlas, out var sprites))
            {
                onReady(Find(atlas, sprites, spriteName));
                return;
            }

            void Deliver() => onReady(Find(atlas, loaded.GetValueOrDefault(atlas), spriteName));

            if (waiting.TryGetValue(atlas, out var queue))
            {
                queue.Add(Deliver);
                return;
            }

            waiting[atlas] = new List<Action> { Deliver };
            loadSprites(atlas, result => Complete(atlas, result));
        }

        private void Complete(string atlas, Sprite[] sprites)
        {
            if (!waiting.TryGetValue(atlas, out var queue)) return;
            if (sprites != null)
            {
                loaded[atlas] = sprites;
                var names = new Dictionary<string, Sprite>(sprites.Length);
                foreach (var s in sprites)
                    if (s != null)
                        names.TryAdd(s.name, s); // 同名取第一張
                byName[atlas] = names;
            }

            // 先取出再移除：回呼裡如果又排了新的等待者（例如同一幀又開了一次面板），
            // 不會在走訪途中改到集合。
            var pending = queue.ToArray();
            waiting.Remove(atlas);

            foreach (var p in pending)
                p();
        }

        private Sprite Find(string atlas, Sprite[] sprites, string spriteName)
        {
            if (byName.TryGetValue(atlas, out var names) && names.TryGetValue(spriteName, out var cached) && cached != null)
                return cached;

            // 查不到（或那張圖已被銷毀）才整份掃一次
            if (sprites != null)
            {
                foreach (var s in sprites)
                    if (s != null && s.name == spriteName)
                        return s;
            }

            reportWarning?.Invoke($"[UiIconAtlas] 圖集 {atlas} 裡沒有切片 {spriteName}");
            return null;
        }
    }
}
