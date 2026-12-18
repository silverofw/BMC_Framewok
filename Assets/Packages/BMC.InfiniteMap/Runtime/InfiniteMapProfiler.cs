using Unity.Profiling;

namespace InfiniteMap.Unity
{
    /// <summary>區塊載入／卸載／生成量測點。</summary>
    public static class InfiniteMapProfiler
    {
        public static readonly ProfilerMarker ChunkLoad = new("BMC.InfiniteMap.Chunk.Load");
        public static readonly ProfilerMarker ChunkUnload = new("BMC.InfiniteMap.Chunk.Unload");
        public static readonly ProfilerMarker ChunkGenerate = new("BMC.InfiniteMap.Chunk.Generate");
    }
}
