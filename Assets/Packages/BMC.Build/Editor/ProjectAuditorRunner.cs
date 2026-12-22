using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
#if UNITY_6000_7_OR_NEWER
using Unity.ProjectAuditor.Editor;
#endif

namespace BMC.Build.Editor
{
    /// <summary>
    /// 批次執行 Unity Project Auditor（Unity 6.7+ 內建 UnityEditor.ProjectAuditorModule），
    /// 輸出原生 .projectauditor 檔、結構化 audit_report.json 與可讀的 audit_report.md。
    ///
    /// 設計目的：讓任何使用 BMC.Build 的專案在升級 Unity 版本或評估 CoreCLR 遷移時，
    /// 都能一行命令重跑完整靜態分析，不污染專案 ProjectSettings。
    /// </summary>
    public static class ProjectAuditorRunner
    {
        public static bool Run(string outputDir, string codeFlagsArg = null)
            => RunGate(outputDir, codeFlagsArg, null, null, false) == AuditGate.ExitOk;

        /// <summary>
        /// 跑完整分析後，再依關卡設定與基準線比對。
        /// 傳回 <see cref="AuditGate.ExitOk"/>、<see cref="AuditGate.ExitFailed"/>（分析本身失敗）
        /// 或 <see cref="AuditGate.ExitGateFailed"/>（出現基準線沒有的關卡問題）。
        /// gatePath、baselinePath 都是 null 且不寫基準線時，只產報告，等同舊的 Run。
        /// </summary>
        public static int RunGate(string outputDir, string codeFlagsArg, string gatePath,
                                  string baselinePath, bool writeBaseline)
        {
#if UNITY_6000_7_OR_NEWER
            if (string.IsNullOrWhiteSpace(outputDir))
            {
                string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
                outputDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", $"audit-{stamp}"));
            }
            else
            {
                outputDir = Path.GetFullPath(outputDir);
            }

            Directory.CreateDirectory(outputDir);

            var flags = ParseFlags(codeFlagsArg);
            Debug.Log($"[ProjectAuditorRunner] 開始分析：Unity={Application.unityVersion}, Platform={EditorUserBuildSettings.activeBuildTarget}, Flags={flags}, Out={outputDir}");

            var sw = System.Diagnostics.Stopwatch.StartNew();
            var auditor = new ProjectAuditor();
            var failedModules = new List<string>();
            var analysisParams = new AnalysisParams(true)
            {
                Categories = null,
                CodeAnalysisFlags = flags,
                Platform = EditorUserBuildSettings.activeBuildTarget,
                OnModuleCompleted = (moduleName, result, durationMs) =>
                {
                    Debug.Log($"[ProjectAuditorRunner] Module {moduleName}: {result} ({durationMs}ms)");
                    if (result == AnalysisResult.Failure)
                        failedModules.Add(moduleName);
                }
            };

            Report report = auditor.Audit(analysisParams);
            sw.Stop();

            if (report == null)
            {
                Debug.LogError("[ProjectAuditorRunner] ProjectAuditor.Audit 回傳 null");
                return AuditGate.ExitFailed;
            }

            if (failedModules.Count > 0)
                Debug.LogWarning($"[ProjectAuditorRunner] 以下模組執行失敗：{string.Join(", ", failedModules)}");

            string rawPath = Path.Combine(outputDir, "report.projectauditor");
            try
            {
                report.Save(rawPath);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[ProjectAuditorRunner] 儲存原生 .projectauditor 失敗（不影響 JSON/MD 產出）：{e.Message}");
            }

            var records = ExtractRecords(report);
            string jsonPath = Path.Combine(outputDir, "audit_report.json");
            string mdPath = Path.Combine(outputDir, "audit_report.md");

            var utf8NoBom = new UTF8Encoding(false);
            File.WriteAllText(jsonPath, BuildJson(records, flags, sw.Elapsed.TotalSeconds), utf8NoBom);
            File.WriteAllText(mdPath, BuildMarkdown(records, flags, sw.Elapsed.TotalSeconds), utf8NoBom);

            int upgradeCount = records.Count(r => r.IsUpgrade);
            int coreClrCount = records.Count(r => r.IsCoreClr);
            Debug.Log($"[ProjectAuditorRunner] 完成（{sw.Elapsed.TotalSeconds:F1}s）：總筆數={records.Count}, Upgrade={upgradeCount}, CoreCLR={coreClrCount}");
            Debug.Log($"[ProjectAuditorRunner] 產出：\n  JSON: {jsonPath}\n  MD  : {mdPath}\n  RAW : {rawPath}");

            if (gatePath == null && baselinePath == null && !writeBaseline)
                return AuditGate.ExitOk;
            return AuditGate.Evaluate(records, outputDir, gatePath, baselinePath, writeBaseline);
#else
            Debug.LogError($"[ProjectAuditorRunner] 需要 Unity 6.7 以上（內建 UnityEditor.ProjectAuditorModule）；目前版本：{Application.unityVersion}");
            return AuditGate.ExitFailed;
#endif
        }

#if UNITY_6000_7_OR_NEWER
        internal sealed class IssueRecord
        {
            public string Id;
            public string Title;
            public string Category;
            public string Severity;
            public string LogLevel;
            public string AreasText;
            public bool IsUpgrade;
            public bool IsCoreClr;
            public string Description;
            public string Recommendation;
            public string DocUrl;
            public string Path;
            public int Line;
            public string MinVersion;
            public string MaxVersion;
            public string UpgradeRecommendation;
        }

        private static CodeAnalysisFlags ParseFlags(string arg)
        {
            if (string.IsNullOrWhiteSpace(arg))
                return CodeAnalysisFlags.All;

            if (Enum.TryParse<CodeAnalysisFlags>(arg, true, out var parsed))
                return parsed;

            Debug.LogWarning($"[ProjectAuditorRunner] 無法解析 -bmcAuditFlags '{arg}'，改用 CodeAnalysisFlags.All");
            return CodeAnalysisFlags.All;
        }

        private static List<IssueRecord> ExtractRecords(Report report)
        {
            var list = new List<IssueRecord>();
            var allIssues = report.GetAllIssues();
            if (allIssues == null)
                return list;

            foreach (var item in allIssues)
            {
                if (item == null)
                    continue;

                Descriptor desc = null;
                try
                {
                    if (item.Id.IsValid())
                        desc = item.Id.GetDescriptor();
                }
                catch
                {
                    // 部分內建項目可能沒有對應 Descriptor
                }

                string idStr = item.Id.IsValid() ? item.Id.AsString() : string.Empty;
                bool isUpgrade = item.IsUpgradeIssue
                                 || item.HasAnyAreas(Areas.Upgrade)
                                 || item.Category == IssueCategory.UpgradeSummary;
                bool isCoreClr = item.HasAnyAreas(Areas.MigrationToCoreCLR)
                                 || item.Category == IssueCategory.MigrateToCoreCLRSummary;

                string areasText = FormatAreas(item, desc);
                string path = !string.IsNullOrEmpty(item.RelativePath)
                    ? item.RelativePath
                    : (item.Location != null && item.Location.IsValid ? item.Location.Path : item.Filename);

                var upg = item.UpgradeProperties;
                list.Add(new IssueRecord
                {
                    Id = idStr ?? string.Empty,
                    Title = desc?.Title ?? string.Empty,
                    Category = item.Category.ToString(),
                    Severity = item.Severity.ToString(),
                    LogLevel = item.LogLevel.ToString(),
                    AreasText = areasText,
                    IsUpgrade = isUpgrade,
                    IsCoreClr = isCoreClr,
                    Description = item.Description ?? string.Empty,
                    Recommendation = desc?.Recommendation ?? string.Empty,
                    DocUrl = desc?.DocumentationUrl ?? string.Empty,
                    Path = path ?? string.Empty,
                    Line = item.Line,
                    MinVersion = GetUpgradeProp(upg, UpgradeProperties.MinVersion),
                    MaxVersion = GetUpgradeProp(upg, UpgradeProperties.MaxVersion),
                    UpgradeRecommendation = GetUpgradeProp(upg, UpgradeProperties.Recommendation)
                });
            }

            return list;
        }

        private static string GetUpgradeProp(string[] props, UpgradeProperties key)
        {
            int idx = (int)key;
            if (props == null || idx < 0 || idx >= props.Length)
                return string.Empty;
            return props[idx] ?? string.Empty;
        }

        private static string FormatAreas(ReportItem item, Descriptor desc)
        {
            if (desc != null && desc.Areas != Areas.None)
                return desc.Areas.ToString();

            var matched = new List<string>();
            foreach (Areas area in Enum.GetValues(typeof(Areas)))
            {
                if (area == Areas.None)
                    continue;
                if (item.HasAnyAreas(area))
                    matched.Add(area.ToString());
            }
            return matched.Count > 0 ? string.Join(", ", matched) : "None";
        }

        private static string BuildJson(List<IssueRecord> records, CodeAnalysisFlags flags, double elapsedSeconds)
        {
            var sb = new StringBuilder(64 * 1024);
            sb.AppendLine("{");
            sb.Append("  \"unityVersion\": ").Append(JsonStr(Application.unityVersion)).AppendLine(",");
            sb.Append("  \"productName\": ").Append(JsonStr(Application.productName)).AppendLine(",");
            sb.Append("  \"platform\": ").Append(JsonStr(EditorUserBuildSettings.activeBuildTarget.ToString())).AppendLine(",");
            sb.Append("  \"codeAnalysisFlags\": ").Append(JsonStr(flags.ToString())).AppendLine(",");
            sb.Append("  \"timestampUtc\": ").Append(JsonStr(DateTime.UtcNow.ToString("o"))).AppendLine(",");
            sb.Append("  \"elapsedSeconds\": ").Append(elapsedSeconds.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)).AppendLine(",");
            sb.Append("  \"totalIssues\": ").Append(records.Count).AppendLine(",");
            sb.Append("  \"upgradeIssues\": ").Append(records.Count(r => r.IsUpgrade)).AppendLine(",");
            sb.Append("  \"coreClrIssues\": ").Append(records.Count(r => r.IsCoreClr)).AppendLine(",");

            AppendCountMap(sb, "categoryCounts", records.GroupBy(r => r.Category).OrderByDescending(g => g.Count()));
            sb.AppendLine(",");
            AppendCountMap(sb, "severityCounts", records.GroupBy(r => r.Severity).OrderByDescending(g => g.Count()));
            sb.AppendLine(",");

            sb.AppendLine("  \"issues\": [");
            for (int i = 0; i < records.Count; i++)
            {
                var r = records[i];
                sb.Append("    {");
                sb.Append("\"id\":").Append(JsonStr(r.Id)).Append(",");
                sb.Append("\"title\":").Append(JsonStr(r.Title)).Append(",");
                sb.Append("\"category\":").Append(JsonStr(r.Category)).Append(",");
                sb.Append("\"severity\":").Append(JsonStr(r.Severity)).Append(",");
                sb.Append("\"logLevel\":").Append(JsonStr(r.LogLevel)).Append(",");
                sb.Append("\"areas\":").Append(JsonStr(r.AreasText)).Append(",");
                sb.Append("\"isUpgrade\":").Append(r.IsUpgrade ? "true" : "false").Append(",");
                sb.Append("\"isCoreClr\":").Append(r.IsCoreClr ? "true" : "false").Append(",");
                sb.Append("\"path\":").Append(JsonStr(r.Path)).Append(",");
                sb.Append("\"line\":").Append(r.Line).Append(",");
                sb.Append("\"description\":").Append(JsonStr(r.Description)).Append(",");
                sb.Append("\"recommendation\":").Append(JsonStr(r.Recommendation)).Append(",");
                sb.Append("\"docUrl\":").Append(JsonStr(r.DocUrl)).Append(",");
                sb.Append("\"minVersion\":").Append(JsonStr(r.MinVersion)).Append(",");
                sb.Append("\"maxVersion\":").Append(JsonStr(r.MaxVersion)).Append(",");
                sb.Append("\"upgradeRecommendation\":").Append(JsonStr(r.UpgradeRecommendation));
                sb.Append(i + 1 < records.Count ? "}," : "}");
                sb.AppendLine();
            }
            sb.AppendLine("  ]");
            sb.AppendLine("}");
            return sb.ToString();
        }

        private static void AppendCountMap(StringBuilder sb, string key, IEnumerable<IGrouping<string, IssueRecord>> groups)
        {
            var list = groups.ToList();
            sb.Append("  ").Append(JsonStr(key)).Append(": {");
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(JsonStr(list[i].Key)).Append(": ").Append(list[i].Count());
            }
            sb.Append("}");
        }

        private static string BuildMarkdown(List<IssueRecord> records, CodeAnalysisFlags flags, double elapsedSeconds)
        {
            var sb = new StringBuilder(32 * 1024);
            var upgrades = records.Where(r => r.IsUpgrade).ToList();
            var coreClrs = records.Where(r => r.IsCoreClr).ToList();

            sb.AppendLine("# Project Auditor 靜態分析報告");
            sb.AppendLine();
            sb.AppendLine($"- **專案**：{Application.productName}");
            sb.AppendLine($"- **Unity 版本**：`{Application.unityVersion}`");
            sb.AppendLine($"- **目標平台**：`{EditorUserBuildSettings.activeBuildTarget}`");
            sb.AppendLine($"- **分析範圍**：`{flags}`");
            sb.AppendLine($"- **產出時間（UTC）**：`{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}Z`（耗時 {elapsedSeconds:F1}s）");
            sb.AppendLine($"- **總項目數**：{records.Count}（Upgrade：{upgrades.Count}，MigrationToCoreCLR：{coreClrs.Count}）");
            sb.AppendLine();

            sb.AppendLine("## 1. 分類統計（IssueCategory）");
            sb.AppendLine();
            sb.AppendLine("| Category | 數量 |");
            sb.AppendLine("|---|---:|");
            foreach (var g in records.GroupBy(r => r.Category).OrderByDescending(g => g.Count()))
                sb.AppendLine($"| `{g.Key}` | {g.Count()} |");
            sb.AppendLine();

            sb.AppendLine("## 2. 嚴重度統計（Severity）");
            sb.AppendLine();
            sb.AppendLine("| Severity | 數量 |");
            sb.AppendLine("|---|---:|");
            foreach (var g in records.GroupBy(r => r.Severity).OrderByDescending(g => g.Count()))
                sb.AppendLine($"| `{g.Key}` | {g.Count()} |");
            sb.AppendLine();

            AppendSection(sb, "3. 升級分析（Upgrade）", upgrades);
            AppendSection(sb, "4. CoreCLR 遷移分析（MigrationToCoreCLR）", coreClrs);

            var notable = records
                .Where(r => !r.IsUpgrade && !r.IsCoreClr &&
                            (r.Category == "ObsoleteAPI"
                             || r.Category == "Package"
                             || r.Category == "PrecompiledAssembly"
                             || r.Category == "CodeCompilerMessage"
                             || r.Category == "ShaderCompilerMessage"
                             || r.Severity == "Critical"
                             || r.Severity == "Error"
                             || r.Severity == "Major"))
                .ToList();
            AppendSection(sb, "5. 其他高優先／套件／過時 API 警告", notable, maxPerGroup: 25);

            return sb.ToString();
        }

        private static void AppendSection(StringBuilder sb, string heading, List<IssueRecord> items, int maxPerGroup = 100)
        {
            sb.AppendLine($"## {heading}（共 {items.Count} 筆）");
            sb.AppendLine();
            if (items.Count == 0)
            {
                sb.AppendLine("（無）");
                sb.AppendLine();
                return;
            }

            foreach (var g in items.GroupBy(r => $"{r.Id} | {r.Title}").OrderByDescending(g => g.Count()))
            {
                var first = g.First();
                string label = string.IsNullOrEmpty(first.Title) ? first.Id : $"{first.Id}：{first.Title}";
                sb.AppendLine($"### {EscapeMd(label)}（{g.Count()} 筆，{first.Category} / {first.Severity}）");
                sb.AppendLine();
                if (!string.IsNullOrEmpty(first.Recommendation))
                    sb.AppendLine($"- **建議**：{EscapeMd(first.Recommendation)}");
                if (!string.IsNullOrEmpty(first.UpgradeRecommendation))
                    sb.AppendLine($"- **升級建議**：{EscapeMd(first.UpgradeRecommendation)}");
                if (!string.IsNullOrEmpty(first.MinVersion) || !string.IsNullOrEmpty(first.MaxVersion))
                    sb.AppendLine($"- **版本區間**：`{first.MinVersion}` ～ `{first.MaxVersion}`");
                if (!string.IsNullOrEmpty(first.DocUrl))
                    sb.AppendLine($"- **文件**：{first.DocUrl}");

                sb.AppendLine();
                sb.AppendLine("| 路徑 | 行號 | 說明 |");
                sb.AppendLine("|---|---:|---|");
                int shown = 0;
                foreach (var it in g)
                {
                    if (shown >= maxPerGroup)
                    {
                        sb.AppendLine($"| … | | （其餘 {g.Count() - shown} 筆請見 `audit_report.json`） |");
                        break;
                    }
                    string loc = string.IsNullOrEmpty(it.Path) ? "—" : $"`{EscapeMd(it.Path)}`";
                    string line = it.Line > 0 ? it.Line.ToString() : "—";
                    sb.AppendLine($"| {loc} | {line} | {EscapeMd(it.Description)} |");
                    shown++;
                }
                sb.AppendLine();
            }
        }

        private static string EscapeMd(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return s.Replace("\r\n", " ").Replace("\n", " ").Replace("|", "\\|").Trim();
        }

        private static string JsonStr(string s)
        {
            if (s == null) return "null";
            var sb = new StringBuilder(s.Length + 2);
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20)
                            sb.AppendFormat("\\u{0:x4}", (int)c);
                        else
                            sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }
#endif
    }
}
