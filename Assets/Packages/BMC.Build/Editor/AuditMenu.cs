using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace BMC.Build.Editor
{
    /// <summary>
    /// 在編輯器裡跑 Project Auditor 關卡（和 CI.RunAudit 同一套邏輯）。
    /// 分析會卡住編輯器一到數分鐘；播放中不准跑，避免在 Play Mode 觸發重新編譯。
    /// </summary>
    internal static class AuditMenu
    {
        const string Root = "BMC/Build/Project Auditor/";

        [MenuItem(Root + "與基準線比對", false, 410)]
        static void Compare() => RunFromMenu(false);

        [MenuItem(Root + "更新基準線", false, 411)]
        static void UpdateBaseline()
        {
            if (!EditorUtility.DisplayDialog("更新基準線",
                    $"會用這次的分析結果覆蓋 {AuditGate.DefaultBaselinePath}，現有的問題之後都不會再被擋。\n確定要更新嗎？",
                    "更新", "取消"))
                return;
            RunFromMenu(true);
        }

        [MenuItem(Root + "建立關卡設定檔", false, 412)]
        static void CreateConfig()
        {
            string path = AuditGate.DefaultConfigPath;
            if (File.Exists(path))
            {
                EditorUtility.RevealInFinder(path);
                return;
            }
            File.WriteAllText(path, JsonUtility.ToJson(AuditGate.Config.CreateDefault(), true));
            Debug.Log($"[AuditGate] 已建立 {path}，改完後記得重寫基準線。");
            EditorUtility.RevealInFinder(path);
        }

        [MenuItem(Root + "與基準線比對", true)]
        [MenuItem(Root + "更新基準線", true)]
        static bool CanRun() => !EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling;

        static void RunFromMenu(bool writeBaseline)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[AuditGate] 播放中不能跑分析，請先停止播放。");
                return;
            }

            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", $"audit-{stamp}"));
            int code;
            try
            {
                EditorUtility.DisplayProgressBar("Project Auditor", "分析中，可能要幾分鐘…", 0.5f);
                code = ProjectAuditorRunner.RunGate(outDir, "Player", AuditGate.DefaultConfigPath,
                                                    AuditGate.DefaultBaselinePath, writeBaseline);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            string summary = Path.Combine(outDir, writeBaseline ? "audit_report.md" : "audit_diff.md");
            string message = code switch
            {
                AuditGate.ExitOk => writeBaseline ? "基準線已更新。" : "通過：沒有比基準線多出新問題。",
                AuditGate.ExitGateFailed => "不通過：有新問題，詳見 audit_diff.md 與 Console。",
                _ => "分析失敗，詳見 Console。",
            };
            EditorUtility.DisplayDialog("Project Auditor", message, "確定");
            if (File.Exists(summary)) EditorUtility.RevealInFinder(summary);
        }
    }
}
