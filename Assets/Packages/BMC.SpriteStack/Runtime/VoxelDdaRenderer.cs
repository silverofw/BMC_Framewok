using UnityEngine;

namespace BMC.SpriteStack
{
    /// <summary>
    /// 零 GC 3D 正交 Voxel DDA 光線追蹤繪製器。
    /// 在任意俯仰角 (<c>pitchDeg</c>) 與偏航角 (<c>yawDeg</c>) 下對 <see cref="VoxelGrid"/> 發射平行光線並繪入 <see cref="PixelCanvas"/>。
    /// </summary>
    public static class VoxelDdaRenderer
    {
        public struct RenderOptions
        {
            /// <summary>是否在側面遇到非最前緣邊框時將指定 <see cref="RimMatch"/> 替換為 <see cref="BevelRim"/>。</summary>
            public bool ReplaceBevelRim;
            public Color32 RimMatch;
            public Color32 BevelRim;

            /// <summary>是否針對直接體素模式套用方向面微幅壓暗（讓 3D 層次更分明）。</summary>
            public bool ShadeDirectVoxelNormals;
        }

        public static void Render(VoxelGrid grid, PixelCanvas canvas, float pitchDeg, float yawDeg, in RenderOptions options = default)
        {
            if (grid == null || canvas == null)
                return;

            int vw = grid.Width;
            int vd = grid.Depth;
            int vh = grid.Height;
            int texW = canvas.TexW;
            int texH = canvas.TexH;
            int subScale = canvas.SubScale;
            Color32[] pixels = canvas.Pixels;

            float pitch = pitchDeg * Mathf.Deg2Rad;
            float yaw = yawDeg * Mathf.Deg2Rad;
            float sp = Mathf.Sin(pitch), cp = Mathf.Cos(pitch);
            float cya = Mathf.Cos(yaw), sya = Mathf.Sin(yaw);

            float dxD = -sya * cp;
            float dyD = -cya * cp;
            float dzD = -sp;

            float ox = (vw - 1) * 0.5f + 0.5f;
            float oy = (vd - 1) * 0.5f + 0.5f;
            float oz = (vh - 1) * 0.5f + 0.5f;

            const float eps = 1e-6f;
            bool hasX = Mathf.Abs(dxD) > eps;
            bool hasY = Mathf.Abs(dyD) > eps;
            bool hasZ = Mathf.Abs(dzD) > eps;

            int stepX = dxD >= 0f ? 1 : -1;
            int stepY = dyD >= 0f ? 1 : -1;
            int stepZ = dzD >= 0f ? 1 : -1;

            float tDX = hasX ? Mathf.Abs(1f / dxD) : 1e9f;
            float tDY = hasY ? Mathf.Abs(1f / dyD) : 1e9f;
            float tDZ = hasZ ? Mathf.Abs(1f / dzD) : 1e9f;
            int maxSteps = vw + vd + vh + 32;

            bool[] occ = grid.Occ;
            int[] minX = grid.MinX;
            bool direct = grid.HasDirectVoxels && grid.DirectVoxels != null;
            Color32[] voxCol = grid.DirectVoxels;
            Color32[] top = grid.Top;
            Color32[] front = grid.Front;
            Color32[] back = grid.Back;
            Color32[] side = grid.Side;
            bool[] frontMask = grid.FrontMask;

            for (int py = 0; py < texH; py++)
            {
                float v = (py + 0.5f - texH * 0.5f) / subScale;
                float ry0 = v * sp;
                float z0 = oz - v * cp;
                int outRow = (texH - 1 - py) * texW;

                for (int px = 0; px < texW; px++)
                {
                    float u = (px + 0.5f - texW * 0.5f) / subScale;
                    float x0 = ox + u * cya + ry0 * sya;
                    float y0 = oy - u * sya + ry0 * cya;

                    float tMin = -100f, tMax = 100f;
                    int hitAxis = -1;

                    if (hasX)
                    {
                        float a = (0f - x0) / dxD, b = (vw - x0) / dxD;
                        if (a > b) { float tmp = a; a = b; b = tmp; }
                        if (a > tMin) { tMin = a; hitAxis = 0; }
                        if (b < tMax) tMax = b;
                    }
                    else if (x0 < 0f || x0 >= vw) continue;

                    if (hasY)
                    {
                        float a = (0f - y0) / dyD, b = (vd - y0) / dyD;
                        if (a > b) { float tmp = a; a = b; b = tmp; }
                        if (a > tMin) { tMin = a; hitAxis = 1; }
                        if (b < tMax) tMax = b;
                    }
                    else if (y0 < 0f || y0 >= vd) continue;

                    if (hasZ)
                    {
                        float a = (0f - z0) / dzD, b = (vh - z0) / dzD;
                        if (a > b) { float tmp = a; a = b; b = tmp; }
                        if (a > tMin) { tMin = a; hitAxis = 2; }
                        if (b < tMax) tMax = b;
                    }
                    else if (z0 < 0f || z0 >= vh) continue;

                    if (tMin >= tMax)
                        continue;

                    float tStart = tMin + 1e-4f;
                    float gx = x0 + tStart * dxD;
                    float gy = y0 + tStart * dyD;
                    float gz = z0 + tStart * dzD;

                    int ix = Mathf.FloorToInt(gx);
                    int iy = Mathf.FloorToInt(gy);
                    int iz = Mathf.FloorToInt(gz);

                    float tMX = hasX ? ((ix + (stepX > 0 ? 1 : 0)) - gx) / dxD : 1e9f;
                    float tMY = hasY ? ((iy + (stepY > 0 ? 1 : 0)) - gy) / dyD : 1e9f;
                    float tMZ = hasZ ? ((iz + (stepZ > 0 ? 1 : 0)) - gz) / dzD : 1e9f;

                    for (int step = 0; step < maxSteps; step++)
                    {
                        if (ix < 0 || ix >= vw || iy < 0 || iy >= vd || iz < 0 || iz >= vh)
                            break;

                        int vIdx = (iz * vd + iy) * vw + ix;
                        if (occ[vIdx])
                        {
                            Color32 col;
                            if (direct)
                            {
                                col = voxCol[vIdx];
                                if (options.ShadeDirectVoxelNormals)
                                {
                                    float mul = hitAxis == 2 ? (stepZ < 0 ? 1f : 0.72f) : (hitAxis == 1 ? 0.90f : 0.80f);
                                    if (mul < 0.999f)
                                        col = PixelCanvas.ScaleRgb(col, mul);
                                }
                            }
                            else
                            {
                                int r = vh - 1 - iz;
                                if (hitAxis == 2)
                                {
                                    col = top[iy * vw + ix];
                                }
                                else if (hitAxis == 1)
                                {
                                    int fi = r * vw + (stepY < 0 ? ix : vw - 1 - ix);
                                    col = frontMask[fi]
                                        ? (stepY < 0 ? front[r * vw + ix] : back[r * vw + (vw - 1 - ix)])
                                        : top[iy * vw + ix];
                                }
                                else
                                {
                                    if (stepX > 0 && ix != minX[iz * vd + iy])
                                    {
                                        Color32 fC = front[r * vw + ix];
                                        col = (options.ReplaceBevelRim && PixelCanvas.EqColor(fC, options.RimMatch))
                                            ? options.BevelRim
                                            : fC;
                                    }
                                    else
                                    {
                                        col = side[r * vd + iy];
                                    }
                                }
                            }

                            pixels[outRow + px] = col;
                            break;
                        }

                        if (tMX < tMY)
                        {
                            if (tMX < tMZ) { ix += stepX; tMX += tDX; hitAxis = 0; }
                            else { iz += stepZ; tMZ += tDZ; hitAxis = 2; }
                        }
                        else
                        {
                            if (tMY < tMZ) { iy += stepY; tMY += tDY; hitAxis = 1; }
                            else { iz += stepZ; tMZ += tDZ; hitAxis = 2; }
                        }
                    }
                }
            }
        }
    }
}
