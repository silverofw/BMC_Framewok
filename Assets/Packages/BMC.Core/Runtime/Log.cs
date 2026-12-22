using System.Diagnostics;
using UnityEngine;
using Debug = UnityEngine.Debug;

[Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
public partial class Log
{
    public static string DefaultInfoColor = "#2ECC71"; // 一個舒服的綠色

    /// <summary>
    /// 正式版（非編輯器、沒勾 Development Build）啟動時關掉一般 Log 的堆疊擷取。
    /// 擷取堆疊是 Debug.Log 最貴的一步，正式版的一般訊息用不到；警告、錯誤、例外照常保留。
    /// </summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ApplyReleaseStackTrace()
    {
        if (!Application.isEditor && !Debug.isDebugBuild)
            SetInfoStackTrace(false);
    }

    /// <summary>
    /// 切換一般 Log 是否附呼叫堆疊。正式版預設關閉，需要追查時可在執行中打開，不用重新打包。
    /// </summary>
    public static void SetInfoStackTrace(bool enabled)
    {
        Application.SetStackTraceLogType(LogType.Log, enabled ? StackTraceLogType.ScriptOnly : StackTraceLogType.None);
    }

    public static void Info(string log)
    {
#if UNITY_EDITOR
        Debug.Log($"<color={DefaultInfoColor}>{log}</color>");
#else
        Debug.Log(log);
#endif
    }

    /// <summary>
    /// 純除錯訊息：只在編輯器與含診斷的組建編譯（Unity 6.6 起看 Managed Code Variant 是否帶 UNITY_INCLUDE_INSTRUMENTATION，勾 Development Build 會帶），正式版連呼叫和字串組合都會被移除。
    /// </summary>
#if UNITY_6000_6_OR_NEWER
    [Conditional("UNITY_EDITOR"), Conditional("UNITY_INCLUDE_INSTRUMENTATION")]
#else
    [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
#endif
    public static void Verbose(string log)
    {
        Info(log);
    }

    public static void Warning(string log)
    {
        Debug.LogWarning(log);
    }

    public static void Error(string log)
    {
        Debug.LogError(log);
    }
}
