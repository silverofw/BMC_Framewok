using UnityEngine;

namespace BMC.Lighting
{
    public static class PixelLighting
    {
        /// <summary>衰減指數：(1－距離/半徑)^PixelPow（半徑沿用 NightLight.Radius）。</summary>
        public const float PixelPow = 0.8f;
        /// <summary>亮度分幾階。</summary>
        public const int PixelSteps = 4;
        /// <summary>每階上緣多寬用抖點過渡（0～1）。</summary>
        public const float PixelDitherEdge = 0.4f;
        /// <summary>暗處亮度（原色亮度乘這個）。</summary>
        public const float NightLum = 0.30f;
        /// <summary>暗處照亮度混一層藍的比例與色調。</summary>
        public const float NightBlueMix = 0.5f;
        public static readonly Color NightBlueTone = new Color(0.62f, 0.78f, 1.6f);
        /// <summary>暗處色相往夜色（235°）偏多少。</summary>
        public const float NightHueMix = 0.1f, NightHue = 235f / 360f;
        /// <summary>照到的地方帶多少光色。</summary>
        public const float PixelWarm = 0.45f;

        public static float PixelFalloff(float dx, float dy, float radius, float yScale)
        {
            float d = Mathf.Sqrt(dx * dx + dy * dy * yScale * yScale);
            return Mathf.Pow(Mathf.Max(0f, 1f - d / radius), PixelPow);
        }

        /// <summary>跟 shader 的 NightRecolor 同一套（角色乘色近似用）。</summary>
        public static Color NightRecolor(Color c)
        {
            float mx = Mathf.Max(c.r, Mathf.Max(c.g, c.b)), mn = Mathf.Min(c.r, Mathf.Min(c.g, c.b));
            float l = (mx + mn) * 0.5f, h = 0f, s = 0f;
            if (mx - mn > 1e-5f)
            {
                float d = mx - mn;
                s = l > 0.5f ? d / (2f - mx - mn) : d / (mx + mn);
                if (mx == c.r) h = (c.g - c.b) / d + (c.g < c.b ? 6f : 0f);
                else if (mx == c.g) h = (c.b - c.r) / d + 2f;
                else h = (c.r - c.g) / d + 4f;
                h /= 6f;
            }
            float dh = Mathf.Repeat(NightHue - h + 1.5f, 1f) - 0.5f;
            h = Mathf.Repeat(h + dh * NightHueMix, 1f);
            if (s < 0.08f) { h = NightHue; s = 0.18f; }
            l *= NightLum;
            float q = l < 0.5f ? l * (1f + s) : l + s - l * s, p = 2f * l - q;
            float Hue(float t)
            {
                t = Mathf.Repeat(t, 1f);
                if (t < 1f / 6f) return p + (q - p) * 6f * t;
                if (t < 0.5f) return q;
                if (t < 2f / 3f) return p + (q - p) * (2f / 3f - t) * 6f;
                return p;
            }
            var n = s < 1e-5f ? new Color(l, l, l) : new Color(Hue(h + 1f / 3f), Hue(h), Hue(h - 1f / 3f));
            float y = 0.299f * n.r + 0.587f * n.g + 0.114f * n.b;
            var blue = new Color(Mathf.Min(1f, y * NightBlueTone.r), Mathf.Min(1f, y * NightBlueTone.g), Mathf.Min(1f, y * NightBlueTone.b));
            return Color.Lerp(n, blue, NightBlueMix);
        }

    }
}
