using UnityEngine;
using UnityEngine.UIElements;

namespace BMC.PixelUI
{
    /// <summary>依 UI panel 的邏輯點數提供小螢幕判斷及整數尺寸對齊。</summary>
    public sealed class UiCompact
    {
        private readonly int compactPointHeight;
        private readonly float availableRatio;
        private readonly int snap;

        public UiCompact(int compactPointHeight, float availableRatio, int snap)
        {
            if (snap <= 0) throw new System.ArgumentOutOfRangeException(nameof(snap));
            this.compactPointHeight = compactPointHeight;
            this.availableRatio = availableRatio;
            this.snap = snap;
        }

        /// <summary>外框一邊的長度：panelLength（Root 量到的點數）× AvailRatio 往下取 Snap 的倍數，最大 max（大螢幕的固定值）。</summary>
        public int Fit(float panelLength, int max) => Mathf.Min(max, Mathf.FloorToInt(panelLength * availableRatio / snap) * snap);

        /// <summary>root 要傳鋪滿整個面板的那一層（各面板的遮罩 Root）。</summary>
        public bool IsCompact(VisualElement root)
        {
            float h = PanelHeight(root);
            return h > 0 && h < compactPointHeight;
        }

        /// <summary>
        /// 面板點數高：先用 root 排版後的高；還沒排版（0／NaN）時用 Screen.height ÷ scaledPixelsPerPoint 推，
        /// 連 panel 都還沒有就當倍率 1（排版後 GeometryChangedEvent 會再進來重判）。
        /// </summary>
        public static float PanelHeight(VisualElement root)
        {
            if (root == null)
                return Screen.height;
            float h = root.resolvedStyle.height;
            if (h > 0 && !float.IsNaN(h))
                return h;
            float ppp = root.panel != null ? root.panel.scaledPixelsPerPoint : 0f;
            return ppp > 0 ? Screen.height / ppp : Screen.height;
        }

        // ==========================================
        // 排版回呼的防護（wx-t518）
        // ==========================================
        // GeometryChangedEvent 回呼裡改尺寸會讓同一次排版再跑一輪；值沒變也寫、或兩個回呼互相拉扯時，
        // Unity 會報「Layout update is struggling」。回呼裡改 class／寬高一律走這裡：差不到 1 px 就不寫、class 狀態一樣就不動。

        /// <summary>class 狀態跟目前不同才切換。</summary>
        public static void SetClass(VisualElement e, string cls, bool on)
        {
            if (e != null && e.ClassListContains(cls) != on)
                e.EnableInClassList(cls, on);
        }

        /// <summary>寫行內寬度；目前已經是這個值（差不到 1 px）就不寫。</summary>
        public static void SetWidth(VisualElement e, float px)
        {
            if (e == null)
                return;
            var cur = e.style.width;
            if (cur.keyword == StyleKeyword.Undefined && cur.value.unit == LengthUnit.Pixel && Mathf.Abs(cur.value.value - px) < 1f)
                return;
            e.style.width = px;
        }

        /// <summary>寫行內高度；目前已經是這個值（差不到 1 px）就不寫。</summary>
        public static void SetHeight(VisualElement e, float px)
        {
            if (e == null)
                return;
            var cur = e.style.height;
            if (cur.keyword == StyleKeyword.Undefined && cur.value.unit == LengthUnit.Pixel && Mathf.Abs(cur.value.value - px) < 1f)
                return;
            e.style.height = px;
        }

        /// <summary>拿掉行內寬度（回到 USS）；本來就沒寫就不動。</summary>
        public static void ClearWidth(VisualElement e)
        {
            if (e != null && e.style.width.keyword != StyleKeyword.Null)
                e.style.width = StyleKeyword.Null;
        }

        /// <summary>拿掉行內高度（回到 USS）；本來就沒寫就不動。</summary>
        public static void ClearHeight(VisualElement e)
        {
            if (e != null && e.style.height.keyword != StyleKeyword.Null)
                e.style.height = StyleKeyword.Null;
        }
    }
}
