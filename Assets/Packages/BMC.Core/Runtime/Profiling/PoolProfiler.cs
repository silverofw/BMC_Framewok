using Unity.Profiling;

namespace BMC.Core
{
    /// <summary>
    /// 物件池取用／回收量測點。PoolMgr（wx-t734）合入後在 Get／Recycle 包 <c>using (Get.Auto())</c>。
    /// </summary>
    public static class PoolProfiler
    {
        public static readonly ProfilerMarker Get = new("BMC.Core.Pool.Get");
        public static readonly ProfilerMarker Recycle = new("BMC.Core.Pool.Recycle");
    }
}
