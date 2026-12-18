using System;
using System.Collections.Generic;
using BMC.Core;
using UnityEngine;

namespace BMC.InfiniteMap
{
    /// <summary>從規則的 type 鍵解出 atomId。</summary>
    public delegate bool ScatterAtomResolver(string typeKey, out int atomId);

    /// <summary>回傳物件在 (worldX,worldY,standH) 的佔格；找不到設定時回 null／空。</summary>
    public delegate IList<Vec2> ScatterFootprintResolver(int atomId, int worldX, int worldY, int standH);

    /// <summary>
    /// Scatter 規則共用執行器（領地無限／故事地圖有限共用）。
    /// 地圖查詢與 atom footprint 由呼叫端注入；規則資料實作 <see cref="IScatterRule"/>。
    /// </summary>
    public class ScatterPlacer
    {
        public Func<int, int, int> FloorH;
        public Func<int, int, int> GroundId;
        public Func<int, int, int, bool> CoveredByWall;
        public Func<int, int, int, bool> Occupied;

        public float Seed;
        public int Difficulty = 1;

        public ScatterAtomResolver ResolveAtom;
        public ScatterFootprintResolver ResolveFootprint;

        readonly Dictionary<string, int> _atoms;

        public ScatterPlacer(Dictionary<string, int> atoms, float seed)
        {
            _atoms = atoms ?? new Dictionary<string, int>();
            Seed = seed;
            ResolveAtom = DefaultResolveAtom;
        }

        bool DefaultResolveAtom(string typeKey, out int atomId)
        {
            if (string.IsNullOrEmpty(typeKey))
            {
                atomId = 0;
                return false;
            }
            return _atoms.TryGetValue(typeKey, out atomId);
        }

        public bool Allows(IScatterRule rule, int worldX, int worldY)
        {
            if (rule.Area != null && !rule.Area.Contains(worldX, worldY)) return false;

            var noise = rule.Noise;
            if (noise != null)
            {
                for (int i = 0; i < noise.Count; i++)
                {
                    float v = NoiseAt(noise[i], worldX, worldY);
                    if (v < noise[i].Min || v > noise[i].Max) return false;
                }
            }

            if (rule.Chance > 0f)
            {
                float p = rule.Chance + rule.ChancePerDifficulty * Difficulty;
                if (rule.ChanceMax > 0f) p = Mathf.Min(p, rule.ChanceMax);
                if (UnityEngine.Random.value >= p) return false;
            }

            return true;
        }

        float NoiseAt(IScatterNoiseBand band, int worldX, int worldY)
        {
            float ox = MapNoise.SeedOffset(Seed + band.Salt, 4);
            float oy = MapNoise.SeedOffset(Seed + band.Salt, 5);
            return Mathf.PerlinNoise((worldX + ox) * band.Scale, (worldY + oy) * band.Scale);
        }

        public bool TryResolve(IScatterRule rule, int worldX, int worldY,
            out int atomId, out int standH, List<Vec2> cells)
        {
            atomId = 0;
            standH = 0;
            cells?.Clear();

            if (ResolveAtom == null || !ResolveAtom(rule.Type, out atomId))
                return false;

            if (ResolveFootprint == null)
                return false;

            int baseH = FloorH(worldX, worldY);
            if (rule.OnlyHeights != null && rule.OnlyHeights.Length > 0
                && Array.IndexOf(rule.OnlyHeights, baseH) < 0) return false;

            standH = baseH + 1;

            var footprint = ResolveFootprint(atomId, worldX, worldY, standH);
            if (footprint == null || footprint.Count == 0) return false;

            foreach (var v in footprint)
            {
                if (FloorH(v.x, v.y) != baseH) return false;
                if (CoveredByWall != null && CoveredByWall(v.x, v.y, baseH)) return false;
                if (Occupied != null && Occupied(v.x, v.y, v.h)) return false;
                if (rule.AvoidGround != null && GroundId != null)
                {
                    int g = GroundId(v.x, v.y);
                    for (int i = 0; i < rule.AvoidGround.Length; i++)
                        if (_atoms.TryGetValue(rule.AvoidGround[i], out int gid) && gid == g)
                            return false;
                }
                cells?.Add(v);
            }

            if (rule.MinSpacing > 0 && Occupied != null)
            {
                foreach (var v in footprint)
                    for (int dx = -rule.MinSpacing; dx <= rule.MinSpacing; dx++)
                        for (int dy = -rule.MinSpacing; dy <= rule.MinSpacing; dy++)
                            if (Occupied(v.x + dx, v.y + dy, v.h)) return false;
            }
            return true;
        }
    }
}
