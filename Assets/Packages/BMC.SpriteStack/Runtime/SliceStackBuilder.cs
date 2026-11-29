using UnityEngine;

namespace BMC.SpriteStack
{
    /// <summary>
    /// 橫向 <c>slices.png</c> 條帶與 <see cref="VoxelGrid"/> 的雙向轉換工具（左→右代表底層→頂層）。
    /// </summary>
    public static class SliceStackBuilder
    {
        /// <summary>從橫向切片貼圖載入並建立 <see cref="VoxelGrid"/>。</summary>
        public static VoxelGrid FromSliceStrip(Texture2D sliceStrip, int sliceCount, int layerRepeats = 1, byte alphaCutoff = 128)
        {
            if (sliceStrip == null || sliceCount <= 0)
                return null;

            int sliceW = sliceStrip.width / sliceCount;
            int sliceH = sliceStrip.height;
            if (sliceW <= 0 || sliceH <= 0)
                return null;

            Color32[] src = ReadPixelsSafe(sliceStrip);
            int rep = Mathf.Max(1, layerRepeats);
            int totalH = sliceCount * rep;
            var grid = new VoxelGrid(sliceW, sliceH, totalH);
            int texW = sliceStrip.width;

            for (int s = 0; s < sliceCount; s++)
            {
                int xOff = s * sliceW;
                for (int sy = 0; sy < sliceH; sy++)
                {
                    // Unity 貼圖座標由下而上，轉為頂視 y（由上而下）
                    int voxY = sliceH - 1 - sy;
                    int rowBase = sy * texW + xOff;
                    for (int sx = 0; sx < sliceW; sx++)
                    {
                        Color32 c = src[rowBase + sx];
                        if (c.a < alphaCutoff)
                            continue;
                        c.a = 255;
                        for (int r = 0; r < rep; r++)
                            grid.SetVoxel(sx, voxY, s * rep + r, c);
                    }
                }
            }

            grid.RebuildProjectionsFromVoxels();
            return grid;
        }

        /// <summary>將 <see cref="VoxelGrid"/> 烘焙輸出為 <see cref="FilterMode.Point"/> 的橫向 slices 貼圖（左→右：z=0→H-1）。</summary>
        public static Texture2D ToSliceStrip(VoxelGrid grid, int layerRepeats = 1)
        {
            if (grid == null)
                return null;

            int rep = Mathf.Max(1, layerRepeats);
            int sliceCount = grid.Height * rep;
            int texW = grid.Width * sliceCount;
            int texH = grid.Depth;
            var outPixels = new Color32[texW * texH];

            for (int z = 0; z < grid.Height; z++)
            {
                for (int y = 0; y < grid.Depth; y++)
                {
                    int sy = grid.Depth - 1 - y;
                    for (int x = 0; x < grid.Width; x++)
                    {
                        int vIdx = (z * grid.Depth + y) * grid.Width + x;
                        if (!grid.Occ[vIdx])
                            continue;

                        Color32 c = (grid.HasDirectVoxels && grid.DirectVoxels != null)
                            ? grid.DirectVoxels[vIdx]
                            : grid.Top[y * grid.Width + x];
                        if (c.a == 0)
                            c.a = 255;

                        for (int r = 0; r < rep; r++)
                        {
                            int sIdx = z * rep + r;
                            outPixels[sy * texW + sIdx * grid.Width + x] = c;
                        }
                    }
                }
            }

            var tex = new Texture2D(texW, texH, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                name = "BMC_SpriteStack_Slices"
            };
            tex.SetPixels32(outPixels);
            tex.Apply(false, false);
            return tex;
        }

        static Color32[] ReadPixelsSafe(Texture2D tex)
        {
            if (tex.isReadable)
                return tex.GetPixels32();

            var rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var prev = RenderTexture.active;
            try
            {
                Graphics.Blit(tex, rt);
                RenderTexture.active = rt;
                var tmp = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, false);
                tmp.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0);
                tmp.Apply(false, false);
                var px = tmp.GetPixels32();
                if (Application.isPlaying) Object.Destroy(tmp);
                else Object.DestroyImmediate(tmp);
                return px;
            }
            finally
            {
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
            }
        }
    }
}
