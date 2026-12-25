using BMC.UIToolkit;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace BMC.PixelUI
{
    /// <summary>
    /// 一張面板的動效，一張面板建一個：開窗、依序打開、按下、換頁、不能按、數字跑動、拿到東西、蓋印、停著換圖。
    /// 長度與快慢都在 <see cref="UiMotion"/>。
    ///
    /// 【不擋操作】給了 <c>panel</c> 就會在每次按鍵送到面板之前先跳到演完，滑鼠按下也一樣，
    /// 所以那一下按鍵看到的一定是演完的畫面，也照常有作用。
    /// 【不改佔位】只動透明度、位移與另外疊上去的小方塊，不動元素自己的寬高，量版面的程式不受影響。
    /// </summary>
    public sealed class UiMotionPlayer
    {
        static readonly Color denyColor = new Color32(0xd6, 0x40, 0x30, 255);
        static readonly Color countColor = new Color32(0xd0, 0x80, 0x20, 255);
        static readonly Color sparkColor = new Color32(0xff, 0xd6, 0x5e, 255);
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly Color[] bitColors =
        {
            new Color32(0xb8, 0x32, 0x28, 255), new Color32(0xff, 0xd6, 0x5e, 255), new Color32(0xff, 0xfc, 0xeb, 255),
            new Color32(0xf0, 0x78, 0x30, 255), new Color32(0x58, 0x98, 0xe0, 255),
        };

        readonly UiTimeline time;
        readonly VisualElement host;
        readonly JoypadPanel panel;
        readonly Func<UiMotionMode> mode;
        /// <summary>正在演的元素：還沒演完又叫一次就不重來，才不會把演到一半的樣子當成原本的樣子。</summary>
        readonly HashSet<VisualElement> busy = new();
        readonly Dictionary<Label, int> counts = new();
        float lastPage = float.NegativeInfinity;

        /// <param name="host">面板的根節點；null 就不自己走，由呼叫端給 <see cref="Advance"/>。</param>
        /// <param name="panel">手把面板，按鍵前先跳到演完。</param>
        /// <param name="mode">不照玩家的設定、固定用某一種（設定頁的預覽）；平常不給。</param>
        /// <param name="skipOnPointer">滑鼠按下先跳到演完。「還在演的第一下只跳到演完」的畫面給 false、也不給 panel，自己看 <see cref="Skip"/> 的回傳。</param>
        public UiMotionPlayer(VisualElement host, JoypadPanel panel = null, Func<UiMotionMode> mode = null, bool skipOnPointer = true)
        {
            this.host = host;
            this.panel = panel;
            this.mode = mode ?? (() => UiMotion.Mode);
            time = new UiTimeline(host);
            if (panel != null)
                panel.BeforeInput += SkipNow;
            if (skipOnPointer)
                host?.RegisterCallback<PointerDownEvent>(OnPointerDown, TrickleDown.TrickleDown);
        }

        public UiMotionMode Mode => mode();
        bool Still => UiMotion.ScaleOf(Mode) <= 0f;

        /// <summary>還有動作在演。停著的換圖不算。</summary>
        public bool Playing => !time.Finished;

        /// <summary>直接到演完的樣子，演完才接著演的（<see cref="After"/> 裡叫的、蓋印的碎片）也一起；本來就演完了回 false。</summary>
        public bool Skip()
        {
            // 一段接一段最多跟十六層：萬一有人寫成演完又叫自己，不會卡死
            int turns = 0;
            while (turns < 16 && time.Skip())
                turns++;
            return turns > 0;
        }

        void SkipNow() => Skip();
        void OnPointerDown(PointerDownEvent _) => Skip();

        public void Advance(float seconds) => time.Advance(seconds);

        /// <summary>面板關掉時叫：全部到演完的樣子，之後不再動。</summary>
        public void Stop()
        {
            Skip();
            time.Stop();
            if (panel != null)
                panel.BeforeInput -= SkipNow;
            host?.UnregisterCallback<PointerDownEvent>(OnPointerDown, TrickleDown.TrickleDown);
        }

        /// <summary>
        /// 自訂一段：馬上給一次 0，之後給 0～1 的進度，最後一定給 1。秒數照標準速度寫，快慢在這裡換算；
        /// 玩家選「減少」時當場只給一次 1。
        /// </summary>
        public void Play(float seconds, Action<float> step, float delay = 0f)
        {
            float scale = UiMotion.ScaleOf(Mode);
            if (scale <= 0f)
            {
                step(1f);
                return;
            }
            step(0f);
            time.Run(time.Now + delay * scale, seconds * scale, step);
        }

        /// <summary>
        /// 過 <paramref name="seconds"/> 秒做一件事，把好幾個動作排成一段用；裡面可以再叫其他動作。
        /// 秒數照標準速度寫；跳過時會補做，玩家選「減少」時當場做。
        /// </summary>
        public void After(float seconds, Action action) => Play(0f, t =>
        {
            if (t >= 1f)
                action();
        }, seconds);

        // ---- 打開 ----

        /// <summary>開窗：外框從中間往上下打開，開完內容才出現。</summary>
        public void Open(VisualElement box) => Grow(box, UiMotion.Open, 0f);

        /// <summary>依序打開：一格接一格原位打開；第九格起直接出現。</summary>
        public void Cells(IEnumerable<VisualElement> cells)
        {
            int i = 0;
            foreach (var cell in cells)
            {
                if (i >= UiMotion.MaxCells)
                    return;
                Grow(cell, UiMotion.Cell, UiMotion.CellGap * i++);
            }
        }

        // 本體先透明、按得到也量得到；看得見的是另外疊上去的空框，高度一格一格長到本體的大小
        void Grow(VisualElement el, float seconds, float delay)
        {
            if (!Take(el))
                return;
            var opacity = el.style.opacity;
            VisualElement shell = null;
            Play(seconds, t =>
            {
                if (t >= 1f)
                {
                    shell?.RemoveFromHierarchy();
                    el.style.opacity = opacity;
                    busy.Remove(el);
                    return;
                }
                el.style.opacity = 0f;
                if (t <= 0f)
                    return;
                if (shell == null && (shell = Shell(el)) == null)
                    return;   // 還沒排版，不知道多大
                int cut = UiMotion.OpenCut(el.layout.height, t);
                shell.style.top = Origin(el).y + cut;
                shell.style.height = el.layout.height - cut * 2;
            }, delay);
        }

        static Vector2 Origin(VisualElement el)
        {
            var parent = el.parent.resolvedStyle;
            return new Vector2(el.layout.x - parent.borderLeftWidth, el.layout.y - parent.borderTopWidth);
        }

        static VisualElement Shell(VisualElement el)
        {
            if (el.parent == null || float.IsNaN(el.layout.height) || el.layout.height <= 0f)
                return null;
            var from = el.resolvedStyle;
            var shell = new VisualElement { pickingMode = PickingMode.Ignore };
            var to = shell.style;
            to.position = Position.Absolute;
            to.left = Origin(el).x;
            to.width = el.layout.width;
            to.backgroundColor = from.backgroundColor;
            to.backgroundImage = from.backgroundImage;
            to.unityBackgroundImageTintColor = from.unityBackgroundImageTintColor;
            to.unitySliceLeft = from.unitySliceLeft;
            to.unitySliceRight = from.unitySliceRight;
            to.unitySliceTop = from.unitySliceTop;
            to.unitySliceBottom = from.unitySliceBottom;
            to.unitySliceScale = from.unitySliceScale;
            to.borderLeftWidth = from.borderLeftWidth;
            to.borderRightWidth = from.borderRightWidth;
            to.borderTopWidth = from.borderTopWidth;
            to.borderBottomWidth = from.borderBottomWidth;
            to.borderLeftColor = from.borderLeftColor;
            to.borderRightColor = from.borderRightColor;
            to.borderTopColor = from.borderTopColor;
            to.borderBottomColor = from.borderBottomColor;
            el.parent.Add(shell);
            return shell;
        }

        // ---- 操作 ----

        /// <summary>按下：底邊收起、往下 2 點。</summary>
        public void Press(VisualElement el)
        {
            if (!Take(el))
                return;
            var translate = el.style.translate;
            var border = el.style.borderBottomColor;
            Play(UiMotion.Press, t =>
            {
                bool down = t < 1f;
                el.style.translate = down ? At(0, 2) : translate;
                el.style.borderBottomColor = down ? Color.clear : border;
                if (!down)
                    busy.Remove(el);
            });
        }

        /// <summary>
        /// 換頁、換分類：<paramref name="change"/> 當場執行，新內容晚一點點出現，箭頭往外跳 2 點。
        /// 按住連翻時只換內容，不播動作。
        /// </summary>
        /// <param name="direction">箭頭往哪邊跳：-1 左、1 右。</param>
        public void Page(VisualElement body, VisualElement arrow, int direction, Action change)
        {
            bool held = time.Now - lastPage < UiMotion.PageRepeat;
            lastPage = time.Now;
            change?.Invoke();
            if (held)
                return;
            if (Take(body))
            {
                var opacity = body.style.opacity;
                Play(UiMotion.Page / 2f, t =>
                {
                    body.style.opacity = t < 1f ? 0f : opacity;
                    if (t >= 1f)
                        busy.Remove(body);
                });
            }
            Shift(arrow, UiMotion.Page, _ => new Vector2Int(Math.Sign(direction) * 2, 0));
        }

        /// <summary>不能按：那一列左右晃 2 點，寫原因的字閃一下。</summary>
        public void Deny(VisualElement row, Label why = null)
        {
            Shift(row, UiMotion.Deny, t => new Vector2Int(UiMotion.DenyX(t), 0));
            Flash(why, denyColor, UiMotion.Deny * 2f);
        }

        // ---- 停著 ----

        /// <summary>停著時換圖：每 <paramref name="seconds"/> 秒換下一格；玩家選「減少」時停在第 0 格。</summary>
        /// <returns>叫一次就停掉這一個。</returns>
        public Action Loop(float seconds, Action<int> show)
            => time.Loop(time.Now, () => UiMotion.PeriodOf(Mode, seconds), show);

        /// <summary>停著的角色：照遊戲原速換格，不跟玩家選的快慢走。</summary>
        public Action Idle(Action<int> show) => time.Loop(time.Now, UiMotion.Idle, show);

        // ---- 重要時刻 ----

        /// <summary>數字跑動，停下時閃一下。跑到一半又叫一次就改跑新的。</summary>
        public void Count(Label label, long from, long to, Func<long, string> text = null)
        {
            if (label == null)
                return;
            counts.TryGetValue(label, out int turn);
            counts[label] = ++turn;
            Play(UiMotion.Count, t =>
            {
                if (counts[label] != turn)
                    return;
                long value = UiMotion.CountAt(from, to, t);
                label.text = text != null ? text(value) : value.ToString();
                if (t >= 1f && !Still)
                    Flash(label, countColor, UiMotion.CountFlash);
            });
        }

        /// <summary>拿到東西：圖示跳起 4 點，四角閃一下。</summary>
        /// <param name="scene">閃光加在哪一層；圖示的上層會裁切時才要給。</param>
        public void Got(VisualElement icon, VisualElement scene = null)
        {
            if (icon == null || busy.Contains(icon) || Still)
                return;
            Shift(icon, UiMotion.Got, t => new Vector2Int(0, UiMotion.GotY(t)));
            VisualElement[] sparks = null;
            Play(UiMotion.Got, t =>
            {
                if (t >= 1f)
                {
                    if (sparks != null)
                        foreach (var one in sparks)
                            one.RemoveFromHierarchy();
                    return;
                }
                var layer = scene ?? icon.parent;
                if (t <= 0f || sparks != null || layer == null || !(icon.worldBound.width > 0f))
                    return;
                var at = layer.WorldToLocal(icon.worldBound);
                sparks = new[]
                {
                    Bit(layer, sparkColor, at.xMin - 6, at.yMin + 4), Bit(layer, sparkColor, at.xMax + 4, at.yMin - 2),
                    Bit(layer, sparkColor, at.xMax + 6, at.yMax - 8), Bit(layer, sparkColor, at.xMin - 4, at.yMax - 6),
                };
            });
        }

        /// <summary>蓋印：印章從大落下，場景晃一下，碎片散開。</summary>
        /// <param name="bits">不是好消息的印給 false：只晃，不散碎片。</param>
        public void Stamp(VisualElement stamp, VisualElement scene, bool bits = true)
        {
            if (!Take(stamp))
                return;
            var scale = stamp.style.scale;
            Play(UiMotion.Stamp, t =>
            {
                int k = UiMotion.StampScale(t);
                stamp.style.scale = t < 1f ? new Scale(new Vector2(k, k)) : scale;
                if (t < 1f)
                    return;
                busy.Remove(stamp);
                if (bits)
                    Burst(stamp, scene);
                else
                    Shake(scene);
            });
        }

        void Shake(VisualElement scene) => Shift(scene, UiMotion.Bits, t => new Vector2Int(UiMotion.ShakeX(t), 0));

        /// <summary>場景晃一下，碎片從 <paramref name="origin"/> 的中心散開（開寶箱這類沒有印章的時刻）。</summary>
        public void Burst(VisualElement origin, VisualElement scene)
        {
            if (Still || scene == null || !(origin.worldBound.width > 0f))
                return;
            Shake(scene);
            var from = scene.WorldToLocal(origin.worldBound).center;
            var bits = new VisualElement[24];
            for (int i = 0; i < bits.Length; i++)
                bits[i] = Bit(scene, bitColors[i % bitColors.Length], from.x, from.y);
            Play(UiMotion.Bits, t =>
            {
                for (int i = 0; i < bits.Length; i++)
                {
                    bits[i].style.left = UiMotion.Even(from.x + Mathf.Cos(i * 2.4f) * 90f * t);
                    bits[i].style.top = UiMotion.Even(from.y - (60 + i * 37 % 70) * t + 120f * t * t);
                    if (t >= 1f)
                        bits[i].RemoveFromHierarchy();
                }
            });
        }

        // ---- 共用 ----

        bool Take(VisualElement el) => el != null && !Still && busy.Add(el);

        static Translate At(int x, int y) => new(new Length(x), new Length(y));

        void Shift(VisualElement el, float seconds, Func<float, Vector2Int> offset)
        {
            if (!Take(el))
                return;
            var translate = el.style.translate;
            Play(seconds, t =>
            {
                var to = offset(t);
                el.style.translate = t < 1f ? At(to.x, to.y) : translate;
                if (t >= 1f)
                    busy.Remove(el);
            });
        }

        void Flash(Label label, Color color, float seconds)
        {
            if (!Take(label))
                return;
            var old = label.style.color;
            Play(seconds, t =>
            {
                label.style.color = UiMotion.FlashOn(t) ? color : old;
                if (t >= 1f)
                    busy.Remove(label);
            });
        }

        static VisualElement Bit(VisualElement scene, Color color, float x, float y)
        {
            var bit = new VisualElement { pickingMode = PickingMode.Ignore };
            bit.style.position = Position.Absolute;
            bit.style.left = UiMotion.Even(x);
            bit.style.top = UiMotion.Even(y);
            bit.style.width = 4;
            bit.style.height = 4;
            bit.style.backgroundColor = color;
            scene.Add(bit);
            return bit;
        }
    }
}
