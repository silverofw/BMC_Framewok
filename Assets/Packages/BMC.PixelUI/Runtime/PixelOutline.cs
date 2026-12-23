using UnityEngine;

namespace BMC.PixelUI
{
    /// <summary>
    /// 給像素圖的輪廓外面包一圈實色（貼紙那種白邊）。
    ///
    /// 【為什麼是 CPU 不是 shader】UI Toolkit 不能給單一元素指定材質 —— UIT 那邊
    /// 根本沒有「掛一個描邊 shader」這個選項。而會用到的地方（HUD 頭像、各種圖示）
    /// 都是靜態的，只在內容改變時重算一次，一張 128x128 的膨脹是幾毫秒的事。
    ///
    /// 【厚度的單位是美術像素，不是貼圖像素】呼叫端不該去算「這張圖被放大了幾倍」。
    /// 傳 scale 進來（1 個美術像素佔幾個貼圖像素），這裡自己乘 —— 同一份設定
    /// 在 1 倍與 4 倍的 UI 縮放下看起來才會一樣粗。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public static partial class PixelOutline
    {
        /// <summary>
        /// 把 RenderTexture 讀進 Texture2D。<paramref name="dst"/> 是 null 或尺寸不合就重建／改尺寸。
        ///
        /// 【回傳同一個物件】呼叫端常常已經把它指給 UI 了，換掉物件的話那邊要重新指一次。
        /// 尺寸變更走 Reinitialize，物件本身不換。
        /// </summary>
        public static Texture2D Read(RenderTexture src, Texture2D dst)
        {
            if (src == null)
                return dst;

            if (dst == null)
            {
                dst = new Texture2D(src.width, src.height, TextureFormat.RGBA32, false)
                {
                    name = "PixelOutlineTarget",
                    filterMode = FilterMode.Point,   // 像素圖放大不能內插
                    wrapMode = TextureWrapMode.Clamp,
                };
            }
            else if (dst.width != src.width || dst.height != src.height)
            {
                dst.Reinitialize(src.width, src.height);
            }

            var prev = RenderTexture.active;
            RenderTexture.active = src;
            dst.ReadPixels(new Rect(0, 0, src.width, src.height), 0, 0);
            RenderTexture.active = prev;
            return dst;
        }

        /// <summary>整張填成同一個顏色（通常是全透明），並上傳。</summary>
        public static void Fill(Texture2D tex, Color32 color)
        {
            if (tex == null)
                return;
            var px = tex.GetPixels32();
            for (int i = 0; i < px.Length; i++)
                px[i] = color;
            tex.SetPixels32(px);
            tex.Apply(false);
        }

        /// <summary>
        /// 在不透明區域外面塗 <paramref name="texels"/> 個美術像素寬的 <paramref name="color"/>。
        /// 原本就不透明的地方不動。做完會上傳（呼叫端不必再 Apply）。
        /// </summary>
        /// <param name="scale">1 個美術像素佔幾個貼圖像素。例：RT 128 ÷ 美術 32 = 4。</param>
        public static void Apply(Texture2D tex, Color32 color, int texels = 1, int scale = 1)
        {
            if (tex == null)
                return;

            int r = Mathf.Max(0, texels) * Mathf.Max(1, scale);
            if (r > 0)
                Dilate(tex, color, r);

            // texels = 0（不要外框）時也要上傳 —— Read 只改了 CPU 那一份
            tex.Apply(false);
        }

        // 同一張圖 + 同一個顏色 + 同一個粗細只做一次。閃爍是在幾張做好的圖之間換，
        // 不是每次都重畫。
        static readonly System.Collections.Generic.Dictionary<(Sprite, uint, int, bool), Sprite> cache = new();

        /// <summary>
        /// 產生一張「把描邊烘進去」的 Sprite，給世界上的 SpriteRenderer 用。
        ///
        /// 【為什麼不掛描邊材質】專案裡的 Outline Shader Graph 只吃單張 Texture2D，
        /// 而且要嘛得改 prefab 的 materials、要嘛得靠 Shader.Find（出包時要進
        /// Always Included Shaders）。烘進圖裡的話呼叫端只要換 sprite，什麼都不用接。
        ///
        /// 【一定要走 GPU 複製】來源貼圖幾乎都是 isReadable = 0，直接 GetPixels 會丟例外。
        /// Blit 到暫存 RT 再 ReadPixels 沒有這個限制，也不必去改一堆 .meta。
        ///
        /// <param name="pad">
        /// true：產出的圖比原圖大 texels x 2（四邊各留一格），pivot 跟著平移，
        /// 所以放在世界上的位置跟原本一模一樣。世界物件用這個。
        ///
        /// false：不留邊，尺寸不變。**UI 要用這個** —— 32 的圖放進 64 的格子剛好 2 倍，
        /// 留了邊變成 34 就是 1.88 倍，非整數縮放會把像素圖糊掉
        /// （見 uit-layout-pixel-rules）。代價是貼著邊緣的內容那一側描不出來，
        /// 而道具圖示本來就都有留白。
        /// </param>
        /// </summary>
        public static Sprite BuildOutlined(Sprite src, Color32 color, int texels = 1, bool pad = true, bool centerOnCanvas = false)
        {
            if (src == null || (texels <= 0 && !centerOnCanvas))
                return src;

            // 【不要用 GetInstanceID】Unity 6.5 已經把它標成過時（會編不過）。
            // 直接拿 Sprite 本身當鍵，比對的就是參照，正好是要的語意。
            var key = (src,
                       ((uint)color.r << 24) | ((uint)color.g << 16) | ((uint)color.b << 8) | color.a,
                       pad ? texels : -texels, centerOnCanvas);
            if (cache.TryGetValue(key, out var hit) && hit != null)
                return hit;

            // 【要用 rect，不是 textureRect】Tight 網格(meta 的 spriteMeshType: 1，圖示裡有 56 張)
            // 的 textureRect 是「不透明像素的緊貼範圍」，不是整張切片 —— 拿它去裁，32x32 的圖示
            // 會只剩中間那顆 14x14 的東西，塞進 64 的格子就被放到滿(2026-09-24 五輪屬性面板：
            // 地／風／空比火／水大一倍，就是這個)。rect 才是切片本身的範圍，跟 pivot 也是同一個基準。
            // 只有真的打進 SpriteAtlas 的 sprite，rect 指的是原圖、texture 卻是圖集，才要用 textureRect。
            var rect = src.packed ? src.textureRect : src.rect;
            int sw = Mathf.RoundToInt(rect.width), sh = Mathf.RoundToInt(rect.height);
            if (sw <= 0 || sh <= 0)
                return src;

            int margin = pad ? texels : 0;
            int w = sw + margin * 2, h = sh + margin * 2;

            // 【要用 scale/offset 版的 Blit】sprite 可能只是圖集裡的一塊，
            // 整張複製過來的話會把隔壁的圖也帶進來。
            var tex = src.texture;
            var scale = new Vector2(rect.width / tex.width, rect.height / tex.height);
            var offset = new Vector2(rect.x / tex.width, rect.y / tex.height);

            var rt = RenderTexture.GetTemporary(sw, sh, 0, RenderTextureFormat.ARGB32);
            var prevActive = RenderTexture.active;
            Graphics.Blit(tex, rt, scale, offset);

            var cut = new Texture2D(sw, sh, TextureFormat.RGBA32, false);
            RenderTexture.active = rt;
            cut.ReadPixels(new Rect(0, 0, sw, sh), 0, 0);
            RenderTexture.active = prevActive;
            RenderTemporaryRelease(rt);

            // 放進留了邊的畫布，描邊才不會被裁掉
            var padded = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = src.name + "_outline",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
            var blank = new Color32[w * h];
            padded.SetPixels32(blank);
            padded.SetPixels32(margin, margin, sw, sh, cut.GetPixels32());
            Object.Destroy(cut);

            if (centerOnCanvas) CenterOpaquePixels(padded);
            Apply(padded, color, texels);

            // pivot 要跟著往內縮的那一格平移，東西才不會在世界上偏掉
            var pivot = new Vector2((src.pivot.x + margin) / w, (src.pivot.y + margin) / h);
            var made = Sprite.Create(padded, new Rect(0, 0, w, h), pivot, src.pixelsPerUnit,
                                     0, SpriteMeshType.FullRect);
            made.name = padded.name;
            cache[key] = made;
            return made;
        }

        // Center the alpha bounds within the existing canvas at whole source pixels.
        static void CenterOpaquePixels(Texture2D texture)
        {
            var pixels = texture.GetPixels32();
            int w = texture.width, h = texture.height;
            int left = w, bottom = h, right = -1, top = -1;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if (pixels[y * w + x].a == 0) continue;
                left = Mathf.Min(left, x);
                right = Mathf.Max(right, x);
                bottom = Mathf.Min(bottom, y);
                top = Mathf.Max(top, y);
            }
            if (right < left) return;
            int width = right - left + 1, height = top - bottom + 1;
            int x0 = (w - width) / 2, y0 = (h - height + 1) / 2;
            if (x0 == left && y0 == bottom) return;
            var centered = new Color32[pixels.Length];
            for (int y = 0; y < height; y++)
                System.Array.Copy(pixels, (y + bottom) * w + left, centered, (y + y0) * w + x0, width);
            texture.SetPixels32(centered);
        }

        static readonly System.Collections.Generic.Dictionary<Sprite, Sprite> shadowCache = new();

        // One source pixel of hard grey shadow to the right and below. No importer changes.
        public static Sprite MenuShadow(Sprite src)
        {
            if (src == null) return null;
            if (shadowCache.TryGetValue(src, out var cached) && cached != null) return cached;
            var rect = src.textureRect;
            int w = Mathf.RoundToInt(rect.width), h = Mathf.RoundToInt(rect.height);
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
            Texture2D cut = null;
            var previous = RenderTexture.active;
            Color32[] pixels;
            try
            {
                Graphics.Blit(src.texture, rt, new Vector2(rect.width / src.texture.width, rect.height / src.texture.height), new Vector2(rect.x / src.texture.width, rect.y / src.texture.height));
                cut = new Texture2D(w, h, TextureFormat.RGBA32, false);
                RenderTexture.active = rt;
                cut.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                pixels = cut.GetPixels32();
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
                if (cut != null) Object.Destroy(cut);
            }
            var output = new Color32[(w + 1) * (h + 1)];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (pixels[y * w + x].a >= 128) output[y * (w + 1) + x + 1] = new Color32(128, 128, 128, 255);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (pixels[y * w + x].a > 0) output[(y + 1) * (w + 1) + x] = pixels[y * w + x];
            var texture = new Texture2D(w + 1, h + 1, TextureFormat.RGBA32, false) { name = src.name + "_menu_shadow", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels32(output); texture.Apply(false);
            var sprite = Sprite.Create(texture, new Rect(0, 0, w + 1, h + 1), new Vector2(0.5f, 0.5f), src.pixelsPerUnit, 0, SpriteMeshType.FullRect);
            shadowCache[src] = sprite;
            return sprite;
        }

        static void RenderTemporaryRelease(RenderTexture rt) => RenderTexture.ReleaseTemporary(rt);

        static void Dilate(Texture2D tex, Color32 color, int r)
        {
            int w = tex.width, h = tex.height;
            var px = tex.GetPixels32();

            // 【判斷要看「原本」的 alpha】邊塗邊判斷的話，第一圈塗完會被當成實心、
            // 第二圈再從它長出去，厚度就不是設定的那個數字了。
            var solid = new bool[px.Length];
            for (int i = 0; i < px.Length; i++)
                solid[i] = px[i].a >= 128;

            // 【從實心的點往外塗，不要每個透明點都去掃鄰居】實心通常只佔全圖兩成，
            // 反過來做要多掃四倍的點。
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (!solid[y * w + x])
                        continue;

                    int x0 = Mathf.Max(0, x - r), x1 = Mathf.Min(w - 1, x + r);
                    int y0 = Mathf.Max(0, y - r), y1 = Mathf.Min(h - 1, y + r);
                    for (int ny = y0; ny <= y1; ny++)
                    {
                        int row = ny * w;
                        for (int nx = x0; nx <= x1; nx++)
                        {
                            int i = row + nx;
                            if (!solid[i])
                                px[i] = color;
                        }
                    }
                }
            }

            tex.SetPixels32(px);
        }
    }
}
