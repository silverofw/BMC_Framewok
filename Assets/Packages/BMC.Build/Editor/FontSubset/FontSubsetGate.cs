using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace BMC.Build.Editor
{
    /// <summary>
    /// 打包前的缺字關卡。<see cref="BuildRunner"/> 在動到任何檔案之前呼叫 <see cref="CheckBeforeBuild"/>：
    /// 專案沒有 <see cref="FontSubsetSettings"/> 就直接放行；有的話重新收字、比對子集字型，
    /// 完整字型有、子集沒有的字會擋下打包並列出來（完整字型本來就沒有的字只列出、不擋）。
    ///
    /// 輸出只寫在 Library/BMCFontSubset/（不進版控），不會改到任何受版控的檔案。
    /// 跳過：環境變數 BMC_SKIP_FONTCHECK=1，或 Unity 命令列加 -bmcSkipFontCheck。
    /// </summary>
    public static class FontSubsetGate
    {
        public const int ExitOk = 0;
        public const int ExitFailed = 1;
        public const int ExitMissing = 2;

        public const string SkipEnvironmentVariable = "BMC_SKIP_FONTCHECK";
        public const string SkipArgument = "-bmcSkipFontCheck";

        private const string Tag = "[FontSubset]";
        private const int PreviewChars = 200;

        public static bool SkipRequested()
        {
            string env = Environment.GetEnvironmentVariable(SkipEnvironmentVariable);
            if (!string.IsNullOrEmpty(env) && env.Trim() == "1") return true;
            return Environment.GetCommandLineArgs()
                              .Any(a => string.Equals(a, SkipArgument, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// 打包前呼叫。回傳 false 代表要中止打包（原因已記在 Console）。
        /// </summary>
        /// <param name="withoutPlayer">這趟不出母包（只出熱更或只出資源）。缺字時會另外提示字型要怎麼送到玩家手上。</param>
        public static bool CheckBeforeBuild(bool withoutPlayer)
        {
            if (SkipRequested())
            {
                if (FontSubsetSettings.Exists())
                    Debug.LogWarning($"{Tag} 已設 {SkipEnvironmentVariable}=1 或 {SkipArgument}，這趟略過字型缺字檢查。");
                return true;
            }
            int code = Run(withoutPlayer, out _);
            return code == ExitOk;
        }

        /// <summary>
        /// 收字並檢查，結果寫到 Library/BMCFontSubset/。回傳 <see cref="ExitOk"/>、<see cref="ExitFailed"/>（設定有誤或讀檔失敗）
        /// 或 <see cref="ExitMissing"/>（子集缺字）。專案沒有設定時回傳 ExitOk。
        /// </summary>
        public static int Run(bool withoutPlayer) => Run(withoutPlayer, out _);

        internal static int Run(bool withoutPlayer, out FontCheckReport report)
        {
            report = null;
            FontSubsetSettings settings = FontSubsetSettings.Find(out bool ambiguous);
            if (settings == null) return ambiguous ? ExitFailed : ExitOk;

            var errors = new List<string>();
            if (!settings.Validate(errors))
            {
                Debug.LogError($"{Tag} 字型子集設定有問題，請修正 {UnityEditor.AssetDatabase.GetAssetPath(settings)}：\n  "
                               + string.Join("\n  ", errors));
                return ExitFailed;
            }

            try
            {
                report = FontSubsetChecker.Check(settings.ToJob());
            }
            catch (Exception e)
            {
                Debug.LogError($"{Tag} 字型缺字檢查執行失敗：{e.Message}\n{e}");
                return ExitFailed;
            }

            foreach (string w in report.Warnings) Debug.LogWarning($"{Tag} {w}");

            var info = new StringBuilder();
            foreach (FontCheckEntry f in report.Fonts)
            {
                int notFull = FontCheckReport.CountCodePoints(f.NotInFullFont);
                if (notFull > 0)
                    info.AppendLine($"  [{f.Name}] 完整字型本來就沒有、交給系統字型 {notFull} 字：{Preview(f.NotInFullFont)}");
            }
            foreach (var kv in report.LanguageReports)
            {
                if (kv.Value.Length > 0) info.AppendLine($"  {kv.Key}：{Preview(kv.Value)}");
            }

            string checkPath = $"{FontSubsetSettings.OutputFolder}/{FontSubsetChecker.CheckFile}";
            int missing = report.MissingCount;
            if (missing == 0)
            {
                Debug.Log($"{Tag} 字型缺字檢查通過（{string.Join("、", report.Fonts.Select(f => $"{f.Name} {f.Needed} 字"))}）。"
                          + (info.Length > 0 ? "\n" + info : "") + $"\n完整報告：{checkPath}");
                return ExitOk;
            }

            var sb = new StringBuilder();
            sb.AppendLine($"{Tag} 子集字型缺 {missing} 個字（完整字型有、子集沒有），遊戲裡會變成方框或掉到系統字型，已中止打包：");
            foreach (FontCheckEntry f in report.Fonts)
            {
                int n = FontCheckReport.CountCodePoints(f.MissingInBuild);
                if (n > 0) sb.AppendLine($"  [{f.Name}] 缺 {n} 字：{Preview(f.MissingInBuild)}");
            }
            sb.AppendLine("請用 BMC/Build/字型/重新產生子集 補齊後再打包。");
            if (withoutPlayer)
                sb.AppendLine("這趟不出母包：補完子集後，字型要跟著這次更新一起送出。字型打進資源包的，重新打資源包就會帶上新字；"
                    + "母包裡也有一份（例如 Resources 或內建場景引用到）的，那一份要重新出母包才會換。");
            sb.AppendLine($"要先跳過這道檢查：設環境變數 {SkipEnvironmentVariable}=1，或命令列加 {SkipArgument}。");
            sb.Append($"完整報告：{checkPath}");
            if (info.Length > 0) sb.Append("\n另外列出（不擋）：\n" + info);
            Debug.LogError(sb.ToString());
            return ExitMissing;
        }

        private static string Preview(string chars)
        {
            int count = FontCheckReport.CountCodePoints(chars);
            if (count <= PreviewChars) return chars;
            return PyText.Join(PyText.CodePoints(chars).Take(PreviewChars)) + $"…（共 {count} 字）";
        }
    }
}
