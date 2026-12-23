using System;
using BMC.Core;
using UnityEngine;

namespace BMC.PixelCamera
{
    /// <summary>
    /// 世界相機整數縮放：離屏解析度＝螢幕÷(2×倍率)，基準格與 UI 共用 <see cref="PixelGrid"/>。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public static partial class PixelCameraMath
    {
        /// <summary>離屏解析度上限（美術像素）＝基準格。</summary>
        public const int MaxOffscreenW = PixelGrid.BaseWidth;
        public const int MaxOffscreenH = PixelGrid.BaseHeight;

        public const int ScaleMax = 4;
        public const int ScaleMin = 1;

        /// <summary>世界像素／格（預設 16；專案可改）。</summary>
        public static int WorldPpu = 16;

        /// <summary>讀 UI「比最大倍率小幾級」；遊戲接 <c>UitPixelScale.Shrink</c>。</summary>
        public static Func<int> GetUiShrink;

        static (int w, int h) CurrentScreen()
        {
            int w = Screen.width, h = Screen.height;
            return (w > 0 ? w : 1280, h > 0 ? h : 720);
        }

        public static int LegacyLevelToScale(int legacyLevel) =>
            Math.Clamp(4 - legacyLevel, 1, 4);

        public static int MaxScale(int screenW, int screenH) =>
            Math.Max(ScaleMax, PixelGrid.MaxScaleFor(screenW, screenH));

        public static int MaxScale()
        {
            var (sw, sh) = CurrentScreen();
            return MaxScale(sw, sh);
        }

        public static int MinScale(int screenW, int screenH)
        {
            int max = MaxScale(screenW, screenH);
            for (int s = ScaleMin; s <= max; s++)
            {
                var r = Res(s, screenW, screenH);
                if (r.w <= MaxOffscreenW && r.h <= MaxOffscreenH)
                    return s;
            }
            return max;
        }

        public static int MinScale()
        {
            var (sw, sh) = CurrentScreen();
            return MinScale(sw, sh);
        }

        public static int DefaultScale(int screenW, int screenH)
        {
            int shrink = GetUiShrink?.Invoke() ?? 0;
            int ui = PixelGrid.ScaleFor(shrink, screenW, screenH);
            return Math.Clamp(ui, MinScale(screenW, screenH), MaxScale(screenW, screenH));
        }

        public static int DefaultScale()
        {
            var (sw, sh) = CurrentScreen();
            return DefaultScale(sw, sh);
        }

        public static int ClampScale(int scale, int screenW, int screenH)
        {
            int want = scale > 0 ? scale : DefaultScale(screenW, screenH);
            return Math.Clamp(want, MinScale(screenW, screenH), MaxScale(screenW, screenH));
        }

        public static int ClampScale(int scale)
        {
            var (sw, sh) = CurrentScreen();
            return ClampScale(scale, sw, sh);
        }

        public static int ScaleForMinTiles(float minTilesW, float minTilesH, int screenW, int screenH)
        {
            int max = MaxScale(screenW, screenH);
            int min = MinScale(screenW, screenH);
            for (int s = max; s >= min; s--)
            {
                var t = Tiles(s, screenW, screenH);
                if (t.x >= minTilesW && t.y >= minTilesH)
                    return s;
            }
            return min;
        }

        public static int ScaleForMinTiles(float minTilesW, float minTilesH)
        {
            var (sw, sh) = CurrentScreen();
            return ScaleForMinTiles(minTilesW, minTilesH, sw, sh);
        }

        public static int Points(int scale) => Math.Max(1, scale);

        public static (int w, int h) Res(int scale, int screenW, int screenH)
        {
            scale = Math.Max(1, scale);
            int div = scale * 2;
            return (Math.Max(1, screenW / div), Math.Max(1, screenH / div));
        }

        public static (int w, int h) Res(int scale)
        {
            var (sw, sh) = CurrentScreen();
            return Res(scale, sw, sh);
        }

        public static Vector2 Tiles(int scale, int screenW, int screenH)
        {
            var r = Res(scale, screenW, screenH);
            float ppu = Math.Max(1, WorldPpu);
            return new Vector2(r.w / ppu, r.h / ppu);
        }

        public static Vector2 Tiles(int scale)
        {
            var (sw, sh) = CurrentScreen();
            return Tiles(scale, sw, sh);
        }

        public static (int w, int h) Spec(int scale, int screenW, int screenH)
        {
            var r = Res(scale, screenW, screenH);
            int ppu = Math.Max(1, WorldPpu);
            return ((r.w + ppu - 1) / ppu, (r.h + ppu - 1) / ppu);
        }

        public static (int w, int h) Spec(int scale)
        {
            var (sw, sh) = CurrentScreen();
            return Spec(scale, sw, sh);
        }
    }
}
