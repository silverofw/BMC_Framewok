using System.Collections.Generic;
using Unity.Profiling;

namespace BMC.Core
{
    /// <summary>
    /// EventHandler.Send 用的 ProfilerMarker 快取：每個 event id 只在第一次配置名稱字串。
    /// </summary>
    public static class EventProfiler
    {
        static readonly Dictionary<int, ProfilerMarker> SendMarkers = new();
        static readonly object Gate = new();

        public static ProfilerMarker Send(int id)
        {
            lock (Gate)
            {
                if (!SendMarkers.TryGetValue(id, out var marker))
                {
                    marker = new ProfilerMarker($"BMC.Core.Event.Send.{id}");
                    SendMarkers[id] = marker;
                }
                return marker;
            }
        }
    }
}
