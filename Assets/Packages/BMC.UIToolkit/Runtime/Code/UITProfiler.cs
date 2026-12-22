using System;
using System.Collections.Generic;
using Unity.Profiling;

namespace BMC.UIToolkit
{
    /// <summary>
    /// UIT 面板開／關／換頁量測點；名稱帶面板類別名，每個 Type 只配置一次。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public static partial class UITProfiler
    {
        static readonly Dictionary<Type, ProfilerMarker> OpenMarkers = new();
        static readonly Dictionary<Type, ProfilerMarker> CloseMarkers = new();
        static readonly Dictionary<Type, ProfilerMarker> SwitchMarkers = new();
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // 唯讀物件沒有 Clear，整個 Editor 期間共用同一份即可
        static readonly object Gate = new();

        public static ProfilerMarker Open(Type panelType) => Get(OpenMarkers, panelType, "Open");
        public static ProfilerMarker Close(Type panelType) => Get(CloseMarkers, panelType, "Close");
        public static ProfilerMarker Switch(Type panelType) => Get(SwitchMarkers, panelType, "Switch");

        static ProfilerMarker Get(Dictionary<Type, ProfilerMarker> map, Type panelType, string kind)
        {
            lock (Gate)
            {
                if (!map.TryGetValue(panelType, out var marker))
                {
                    marker = new ProfilerMarker($"BMC.UIToolkit.{kind}.{panelType.Name}");
                    map[panelType] = marker;
                }
                return marker;
            }
        }
    }
}
