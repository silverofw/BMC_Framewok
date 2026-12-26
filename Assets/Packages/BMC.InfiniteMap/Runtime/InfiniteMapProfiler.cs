using Unity.Profiling;

namespace InfiniteMap.Unity
{
    /// <summary>區塊載入／卸載／生成量測點。卸載另外分三段：清圖、抄內容、銷毀實體。</summary>
    public static class InfiniteMapProfiler
    {
        public static readonly ProfilerMarker ChunkLoad = new("BMC.InfiniteMap.Chunk.Load");
        public static readonly ProfilerMarker ChunkUnload = new("BMC.InfiniteMap.Chunk.Unload");
        public static readonly ProfilerMarker ChunkUnloadClear = new("BMC.InfiniteMap.Chunk.Unload.Clear");
        public static readonly ProfilerMarker ChunkUnloadBuild = new("BMC.InfiniteMap.Chunk.Unload.Build");
        public static readonly ProfilerMarker ChunkUnloadDestroy = new("BMC.InfiniteMap.Chunk.Unload.Destroy");
        public static readonly ProfilerMarker ChunkGenerate = new("BMC.InfiniteMap.Chunk.Generate");
    }
}
