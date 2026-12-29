using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using Debug = UnityEngine.Debug;

namespace BMC.Build.Editor
{
    /// <summary>
    /// 出完母包立刻在那份包裡跑 BMC.Update 的 HotMethodCheck，有熱更方法跑不起來就擋下。
    ///
    /// 【為什麼要強制】母包缺泛型這類錯在編輯器裡看不到，啟動到標題的紀錄也看不到，要玩家走到那一步才壞。
    /// 沒有報告、逾時、檢查自己出錯都算不過，不能當成通過。
    ///
    /// 只在 Windows 編輯器出 Windows 包時跑得起來；其他情況，或專案沒有用 BMC.Update 1.1.0 以上，會寫明沒有檢查並放行。
    /// 跳過：環境變數 BMC_SKIP_HOTCHECK=1，或 Unity 命令列加 -bmcSkipHotCheck。
    /// </summary>
    public static class HotMethodGate
    {
        public const string SkipEnvironmentVariable = "BMC_SKIP_HOTCHECK";
        public const string SkipArgument = "-bmcSkipHotCheck";

        private const string PlayerArgument = "-bmcCheckHotMethods";
        private const string CheckerType = "BMC.Update.HotMethodCheck, BMC.Update";
        private const string Tag = "[HotMethodGate]";
        private const int TimeoutMs = 5 * 60 * 1000;
        private const int PreviewLines = 40;

        /// <summary>報告與那次啟動的紀錄放在這裡，每次覆寫。</summary>
        public const string OutputFolder = "Library/BMCHotCheck";

        /// <summary>母包建好後呼叫。回傳 false 代表這份包不能出（原因已記在 Console）。</summary>
        public static bool CheckPlayer(BuildTarget target, string playerPath)
        {
            string env = Environment.GetEnvironmentVariable(SkipEnvironmentVariable);
            if ((env != null && env.Trim() == "1")
                || Environment.GetCommandLineArgs().Any(a => string.Equals(a, SkipArgument, StringComparison.OrdinalIgnoreCase)))
            {
                Debug.LogWarning($"{Tag} 已設 {SkipEnvironmentVariable}=1 或 {SkipArgument}，這份母包沒有檢查熱更方法。");
                return true;
            }
            if (Type.GetType(CheckerType) == null)
            {
                Debug.LogWarning($"{Tag} 專案沒有 BMC.Update 1.1.0 以上，這份母包沒有檢查熱更方法。");
                return true;
            }
            if (target != BuildTarget.StandaloneWindows64 || UnityEngine.Application.platform != UnityEngine.RuntimePlatform.WindowsEditor)
            {
                Debug.LogWarning($"{Tag} 這台電腦不能直接執行 {target} 的包，這份母包沒有檢查熱更方法。");
                return true;
            }

            try
            {
                string error = Run(Path.GetFullPath(playerPath), Path.GetFullPath(OutputFolder), TimeoutMs, out string report);
                if (error == null)
                {
                    Debug.Log($"{Tag} 通過。\n{report}");
                    return true;
                }
                Debug.LogError($"{Tag} 不通過：{error}\n{report}\n完整報告與啟動紀錄在 {OutputFolder}。"
                               + $"確定要略過時加 {SkipArgument}。");
            }
            catch (Exception e)
            {
                Debug.LogError($"{Tag} 檢查跑不起來：{e.Message}。確定要略過時加 {SkipArgument}。");
            }
            return false;
        }

        /// <summary>啟動一次包並讀報告。通過回傳 null，否則回傳原因。只會停掉自己啟動的那個行程。</summary>
        public static string Run(string playerPath, string outputFolder, int timeoutMs, out string report)
        {
            report = string.Empty;
            Directory.CreateDirectory(outputFolder);
            string reportPath = Path.Combine(outputFolder, "report.txt");
            string logPath = Path.Combine(outputFolder, "player.log");
            // 舊報告留著會被當成這次的結果
            File.Delete(reportPath);
            File.Delete(logPath);

            var info = new ProcessStartInfo(playerPath,
                $"-batchmode -nographics -logFile \"{logPath}\" {PlayerArgument} \"{reportPath}\"")
            {
                WorkingDirectory = Path.GetDirectoryName(playerPath),
                UseShellExecute = false,
                CreateNoWindow = true,
            };

            int code;
            using (Process process = Process.Start(info))
            {
                if (process == null) return "啟動不了 " + playerPath;
                if (!process.WaitForExit(timeoutMs))
                {
                    process.Kill();
                    process.WaitForExit();
                    return $"等了 {timeoutMs / 1000} 秒還沒跑完，已停掉。啟動流程可能沒有走 BMC.Update 的 PatchLauncher，或停在載入。";
                }
                code = process.ExitCode;
            }

            if (!File.Exists(reportPath)) return $"沒有產生報告（結束代碼 {code}）。";
            string[] lines = File.ReadAllLines(reportPath, Encoding.UTF8);
            report = string.Join("\n", lines.Take(PreviewLines));
            if (lines.Length > PreviewLines) report += $"\n……另有 {lines.Length - PreviewLines} 行";
            return code == 0 ? null : code == 1 ? "有熱更方法在這份包裡跑不起來。" : $"檢查沒有跑完（結束代碼 {code}）。";
        }
    }
}
