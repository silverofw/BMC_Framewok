using System;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace BMC.Core
{
    /// <summary>
    /// 開發包／Editor 專用記憶體快照。正式包編譯符號不含本類別本體呼叫路徑。
    /// 有裝 <c>com.unity.memoryprofiler</c> 才真的拍照；否則只記 log。
    /// </summary>
    public static class MemorySnapshotCmd
    {
        /// <summary>快照輸出根目錄（在 persistentDataPath 外，避免進存檔槽）。</summary>
        public static string SnapshotRoot =>
            Path.GetFullPath(Path.Combine(Application.dataPath, "..", "MemoryCaptures"));

#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION || BMC_ENABLE_MEMORY_SNAPSHOT
        static MethodInfo s_takeSnapshot;
        static bool s_resolved;

        /// <summary>
        /// 拍一張記憶體快照到 <see cref="SnapshotRoot"/>。回傳寫入路徑；失敗回 null。
        /// </summary>
        public static string Take(string label = null)
        {
            try
            {
                Directory.CreateDirectory(SnapshotRoot);
                var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                var safe = string.IsNullOrEmpty(label) ? "snap" : Sanitize(label);
                var path = Path.Combine(SnapshotRoot, $"{safe}_{stamp}.snap");

                if (!TryResolveTakeSnapshot(out var take))
                {
                    Debug.LogWarning("[BMC.Core] MemorySnapshot：專案未裝 com.unity.memoryprofiler，略過拍照。");
                    return null;
                }

                Action<string, bool> done = (p, ok) =>
                {
                    if (ok) Debug.Log($"[BMC.Core] MemorySnapshot OK: {p}");
                    else Debug.LogWarning($"[BMC.Core] MemorySnapshot failed: {p}");
                };
                var ps = take.GetParameters();
                if (ps.Length == 2)
                    take.Invoke(null, new object[] { path, done });
                else
                {
                    // CaptureFlags 預設：ManagedObjects|NativeObjects|NativeAllocations ≈ 7
                    var flags = Enum.ToObject(ps[2].ParameterType, 7);
                    take.Invoke(null, new object[] { path, done, flags });
                }
                return path;
            }
            catch (Exception e)
            {
                Debug.LogError($"[BMC.Core] MemorySnapshot 例外: {e}");
                return null;
            }
        }

        static bool TryResolveTakeSnapshot(out MethodInfo take)
        {
            take = s_takeSnapshot;
            if (s_resolved)
                return take != null;
            s_resolved = true;
            // 只在編輯器與診斷組建執行一次、結果快取；不會碰到已卸載的組件，所以關掉 UAC0005。
#pragma warning disable UAC0005
            var assemblies = AppDomain.CurrentDomain.GetAssemblies();
#pragma warning restore UAC0005
            foreach (var asm in assemblies)
            {
                var type = asm.GetType("Unity.Profiling.Memory.MemoryProfiler");
                if (type == null) continue;
                foreach (var m in type.GetMethods(BindingFlags.Public | BindingFlags.Static))
                {
                    if (m.Name != "TakeSnapshot") continue;
                    var ps = m.GetParameters();
                    if (ps.Length >= 2 && ps[0].ParameterType == typeof(string))
                    {
                        s_takeSnapshot = m;
                        take = m;
                        return true;
                    }
                }
            }
            return false;
        }

        static string Sanitize(string label)
        {
            foreach (var c in Path.GetInvalidFileNameChars())
                label = label.Replace(c, '_');
            return label;
        }
#else
        /// <summary>正式包：空實作，呼叫端可保留但不會編進量測邏輯以外的成本。</summary>
        public static string Take(string label = null) => null;
#endif
    }
}
