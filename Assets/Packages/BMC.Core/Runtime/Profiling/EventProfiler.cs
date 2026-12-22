using System;
using System.Collections.Generic;
using Unity.Profiling;

namespace BMC.Core
{
    /// <summary>
    /// EventHandler.Send 用的 ProfilerMarker 快取：每個 event id 只在第一次配置名稱字串。
    /// 只有定義 ENABLE_PROFILER 的組建（編輯器、Development Build）才會上鎖查表，正式版的 Begin 什麼都不做。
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

        /// <summary>用在 using 區塊：有 Profiler 時記錄這次 Send，正式版是空操作、不配置記憶體。</summary>
        public static SendScope Begin(int id)
        {
#if ENABLE_PROFILER
            return new SendScope(Send(id).Auto());
#else
            return default;
#endif
        }

        public struct SendScope : IDisposable
        {
#if ENABLE_PROFILER
            ProfilerMarker.AutoScope scope;
            internal SendScope(ProfilerMarker.AutoScope scope) { this.scope = scope; }
            public void Dispose() => scope.Dispose();
#else
            public void Dispose() { }
#endif
        }
    }
}
