using System;
using System.Collections.Generic;
using UnityEngine;

namespace BMC.SpriteStack
{
    /// <summary>
    /// 通用 3D 體素模型容器（W × D × H）。
    /// 支援兩種資料來源：
    /// 1. 四向正交視覺殼體（Top / Front / Back / Side Visual Hull）自動交集雕刻；
    /// 2. 逐體素直接上色（例如由橫向 <c>slices.png</c> 條帶匯入）。
    /// </summary>
    public sealed class VoxelGrid
    {
        public struct IntPoint
        {
            public int X;
            public int Y;
        }

        public int Width { get; }
        public int Depth { get; }
        public int Height { get; }

        public bool[] TopMask { get; }
        public bool[] SideMask { get; }
        public bool[] FrontMask { get; }

        public Color32[] Top { get; }
        public Color32[] Front { get; }
        public Color32[] Back { get; }
        public Color32[] Side { get; }

        public bool[] Occ { get; }
        public int[] MinX { get; }

        public bool HasDirectVoxels { get; private set; }
        public Color32[] DirectVoxels { get; private set; }

        public VoxelGrid(int width, int depth, int height)
        {
            Width = Mathf.Max(1, width);
            Depth = Mathf.Max(1, depth);
            Height = Mathf.Max(1, height);

            TopMask = new bool[Depth * Width];
            SideMask = new bool[Height * Depth];
            FrontMask = new bool[Height * Width];

            Top = new Color32[Depth * Width];
            Front = new Color32[Height * Width];
            Back = new Color32[Height * Width];
            Side = new Color32[Height * Depth];

            Occ = new bool[Height * Depth * Width];
            MinX = new int[Height * Depth];
        }

        public void SetTop(int x, int y, bool solid, Color32 color)
        {
            if (x < 0 || x >= Width || y < 0 || y >= Depth)
                return;
            int idx = y * Width + x;
            TopMask[idx] = solid;
            Top[idx] = color;
        }

        public bool IsTopSolid(int x, int y)
        {
            return x >= 0 && x < Width && y >= 0 && y < Depth && TopMask[y * Width + x];
        }

        public void SetFront(int x, int rowFromTop, bool solid, Color32 color)
        {
            if (x < 0 || x >= Width || rowFromTop < 0 || rowFromTop >= Height)
                return;
            FrontMask[rowFromTop * Width + x] = solid;
            Front[rowFromTop * Width + x] = color;
            Back[rowFromTop * Width + (Width - 1 - x)] = color;
        }

        public void SetSide(int y, int rowFromTop, bool solid, Color32 color)
        {
            if (y < 0 || y >= Depth || rowFromTop < 0 || rowFromTop >= Height)
                return;
            int idx = rowFromTop * Depth + y;
            SideMask[idx] = solid;
            Side[idx] = color;
        }

        public bool IsSideSolid(int y, int rowFromTop)
        {
            return y >= 0 && y < Depth && rowFromTop >= 0 && rowFromTop < Height && SideMask[rowFromTop * Depth + y];
        }

        /// <summary>啟用直接 3D 體素模式並寫入指定體素顏色。</summary>
        public void SetVoxel(int x, int y, int z, Color32 color)
        {
            if (x < 0 || x >= Width || y < 0 || y >= Depth || z < 0 || z >= Height)
                return;
            if (DirectVoxels == null)
                DirectVoxels = new Color32[Height * Depth * Width];

            HasDirectVoxels = true;
            int idx = (z * Depth + y) * Width + x;
            bool solid = color.a > 0;
            Occ[idx] = solid;
            DirectVoxels[idx] = color;
        }

        /// <summary>
        /// 依 Top ∩ Side ∩ Front 四向輪廓交集雕刻 3D 體素，並預計算每列最左端索引 MinX 供 Bevel 判斷。
        /// </summary>
        public void CarveVisualHull()
        {
            HasDirectVoxels = false;
            for (int z = 0; z < Height; z++)
            {
                int r = Height - 1 - z;
                for (int y = 0; y < Depth; y++)
                {
                    int mx = Width;
                    bool sideHit = SideMask[r * Depth + y];
                    for (int x = 0; x < Width; x++)
                    {
                        bool solid = TopMask[y * Width + x] && sideHit && FrontMask[r * Width + x];
                        Occ[(z * Depth + y) * Width + x] = solid;
                        if (solid && x < mx)
                            mx = x;
                    }
                    MinX[z * Depth + y] = mx;
                }
            }
        }

        /// <summary>重新計算各投影面 MinX 與簡易正交面投影（適用直接寫入體素模式）。</summary>
        public void RebuildProjectionsFromVoxels()
        {
            Array.Clear(TopMask, 0, TopMask.Length);
            Array.Clear(FrontMask, 0, FrontMask.Length);
            Array.Clear(SideMask, 0, SideMask.Length);

            for (int z = 0; z < Height; z++)
            {
                int r = Height - 1 - z;
                for (int y = 0; y < Depth; y++)
                {
                    int mx = Width;
                    for (int x = 0; x < Width; x++)
                    {
                        int idx = (z * Depth + y) * Width + x;
                        if (!Occ[idx])
                            continue;
                        if (x < mx)
                            mx = x;

                        Color32 c = DirectVoxels != null ? DirectVoxels[idx] : new Color32(255, 255, 255, 255);
                        TopMask[y * Width + x] = true;
                        Top[y * Width + x] = c;

                        if (!FrontMask[r * Width + x])
                        {
                            FrontMask[r * Width + x] = true;
                            Front[r * Width + x] = c;
                        }
                        Back[r * Width + (Width - 1 - x)] = c;

                        if (!SideMask[r * Depth + y])
                        {
                            SideMask[r * Depth + y] = true;
                            Side[r * Depth + y] = c;
                        }
                    }
                    MinX[z * Depth + y] = mx;
                }
            }
        }

        /// <summary>將 Top 輪廓點依指定原點由近到遠（同距離依極角）排序，供片頭／登場動畫展開使用。</summary>
        public IntPoint[] BuildTopRevealOrder(float originX, float originY)
        {
            var pts = new List<IntPoint>(Width * Depth);
            for (int y = 0; y < Depth; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    if (TopMask[y * Width + x])
                        pts.Add(new IntPoint { X = x, Y = y });
                }
            }

            pts.Sort((a, b) =>
            {
                float da = (a.X - originX) * (a.X - originX) + (a.Y - originY) * (a.Y - originY);
                float db = (b.X - originX) * (b.X - originX) + (b.Y - originY) * (b.Y - originY);
                if (!Mathf.Approximately(da, db))
                    return da.CompareTo(db);
                return Mathf.Atan2(a.Y - originY, a.X - originX).CompareTo(Mathf.Atan2(b.Y - originY, b.X - originX));
            });
            return pts.ToArray();
        }
    }
}
