namespace BMC.InfiniteMap
{
    /// <summary>
    /// 地圖噪聲共用工具。seed 偏移必須有界，否則 float 尾數吃掉世界座標變化
    /// （症狀：Perlin 取樣落在整數格線、整張圖同一個值）。
    /// </summary>
    public static class MapNoise
    {
        /// <summary>把 seed 打散成 0..1024 的偏移量。</summary>
        public static float SeedOffset(float seed, int channel)
        {
            unchecked
            {
                int h = (int)seed * 73856093 ^ (channel + 1) * 19349663;
                h ^= h >> 13;
                h *= 1274126177;
                h ^= h >> 16;
                return (h & 0xFFFF) / 65535f * 1024f;
            }
        }
    }
}
