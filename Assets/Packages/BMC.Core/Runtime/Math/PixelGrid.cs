using UnityEngine;

namespace BMC.Core
{
    /// <summary>
    /// 畫面基準格與整數倍率（UI／世界相機共用）。640×360 點底版（art_ui_pixel_grid）。
    /// </summary>
    public static class PixelGrid
    {
        public const int BaseWidth = 640;
        public const int BaseHeight = 360;
        /// <summary>介面大小最小只到 x2（字 22px）；視窗本身只放得下 x1 時才是 x1。</summary>
        public const int MinChoice = 2;
        public const int MaxScale = 8;

        /// <summary>塞得下基準格的最大整數倍（至少 1）。</summary>
        public static int MaxScaleFor(int width, int height)
            => Mathf.Clamp(Mathf.Min(width / BaseWidth, height / BaseHeight), 1, MaxScale);

        /// <summary>這個視窗能選的最小倍率。</summary>
        public static int MinScaleFor(int width, int height)
            => Mathf.Min(MinChoice, MaxScaleFor(width, height));

        /// <summary>「比最大倍率小 shrink 級」在這個視窗大小下的倍率。</summary>
        public static int ScaleFor(int shrink, int width, int height)
        {
            int max = MaxScaleFor(width, height);
            return Mathf.Clamp(max - Mathf.Max(0, shrink), MinScaleFor(width, height), max);
        }
    }
}
