using System;
using UnityEngine;

namespace BMC.SpriteStack
{
    /// <summary>
    /// 零 GC 固定邏輯解析度像素緩衝畫布，支援整數倍 <see cref="SubScale"/> 放大至
    /// <see cref="FilterMode.Point"/> <see cref="Texture2D"/> 與 UI <see cref="UnityEngine.Sprite"/>。
    /// 邏輯座標採用左上角為原點 (0, 0)，寫入貼圖時自動轉為 Unity 左下原點。
    /// </summary>
    public sealed class PixelCanvas : IDisposable
    {
        public int FrameW { get; }
        public int FrameH { get; }
        public int SubScale { get; }
        public int TexW { get; }
        public int TexH { get; }

        public Color32[] Pixels { get; }
        public Texture2D Texture { get; private set; }
        public Sprite Sprite { get; private set; }

        public PixelCanvas(int frameW, int frameH, int subScale = 4, float pixelsPerUnit = 16f, string textureName = "BMC_SpriteStack_Canvas")
        {
            FrameW = Mathf.Max(1, frameW);
            FrameH = Mathf.Max(1, frameH);
            SubScale = Mathf.Max(1, subScale);
            TexW = FrameW * SubScale;
            TexH = FrameH * SubScale;

            Pixels = new Color32[TexW * TexH];
            Texture = new Texture2D(TexW, TexH, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                name = textureName
            };
            Sprite = Sprite.Create(Texture, new Rect(0, 0, TexW, TexH), new Vector2(0.5f, 0.5f), Mathf.Max(1f, pixelsPerUnit));
        }

        public void Clear()
        {
            Array.Clear(Pixels, 0, Pixels.Length);
        }

        /// <summary>在邏輯座標 (gx, gy) 繪製一個 SubScale×SubScale 像素方塊（左上角為原點）。</summary>
        public void PutBlock(int gx, int gy, Color32 c)
        {
            if (gx < 0 || gx >= FrameW || gy < 0 || gy >= FrameH)
                return;

            int x0 = gx * SubScale;
            int yTop = TexH - 1 - gy * SubScale;
            for (int dy = 0; dy < SubScale; dy++)
            {
                int rowOff = (yTop - dy) * TexW + x0;
                for (int dx = 0; dx < SubScale; dx++)
                    Pixels[rowOff + dx] = c;
            }
        }

        /// <summary>繪製像素星芒特效。</summary>
        public void DrawStar(int cx, int cy, int arm, Color32 coreColor, Color32 armColor)
        {
            if (arm <= 0)
                return;

            PutBlock(cx, cy, coreColor);
            int half = Math.Max(1, arm >> 1);
            for (int d = 1; d <= arm; d++)
            {
                Color32 c = d > half ? armColor : coreColor;
                PutBlock(cx + d, cy, c);
                PutBlock(cx - d, cy, c);
                PutBlock(cx, cy + d, c);
                PutBlock(cx, cy - d, c);
            }
            for (int d = 1; d <= (arm >> 1); d++)
            {
                PutBlock(cx + d, cy + d, armColor);
                PutBlock(cx - d, cy + d, armColor);
                PutBlock(cx + d, cy - d, armColor);
                PutBlock(cx - d, cy - d, armColor);
            }
        }

        public void Apply()
        {
            if (Texture == null)
                return;
            Texture.SetPixels32(Pixels);
            Texture.Apply(false, false);
        }

        public static Color32 Hex(string htmlHex)
        {
            if (ColorUtility.TryParseHtmlString(htmlHex, out var c))
                return c;
            return new Color32(255, 255, 255, 255);
        }

        public static bool EqColor(Color32 a, Color32 b)
        {
            return a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;
        }

        public static Color32 ScaleRgb(Color32 c, float multiplier)
        {
            return new Color32(
                (byte)Mathf.Clamp(Mathf.RoundToInt(c.r * multiplier), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(c.g * multiplier), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(c.b * multiplier), 0, 255),
                c.a);
        }

        public void Dispose()
        {
            if (Sprite != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(Sprite);
                else UnityEngine.Object.DestroyImmediate(Sprite);
                Sprite = null;
            }
            if (Texture != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(Texture);
                else UnityEngine.Object.DestroyImmediate(Texture);
                Texture = null;
            }
        }
    }
}
