using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace BMC.Build.Editor
{
    /// <summary>
    /// Project Auditor 的關卡：只擋「基準線沒有、而且符合關卡設定」的新問題。
    ///
    /// 【為什麼不直接看總數】完整分析動輒上萬筆，九成是程式配置記憶體的提示，
    /// 不分是否在熱路徑上；拿總數擋版會天天紅燈，大家很快就不看了。
    /// 所以關卡只看專案指定的規則，而且只看相對上一次出版新增的部分。
    ///
    /// 設定檔（預設 ProjectSettings/BMCAuditGate.json，沒有就用 <see cref="Config.CreateDefault"/>）：
    ///   ids           要擋的規則 ID（例：PAC0194、PAA3000、BMC0001）
    ///   categories    要擋的整個類別（例：CodeCompilerMessage）
    ///   minSeverity   這個嚴重度以上一律擋（Critical &gt; Error &gt; Major &gt; Moderate &gt; Minor &gt; Warning &gt; Info），空字串表示不用
    ///   includePaths  只看這些路徑開頭（空陣列表示全部）
    ///   excludePaths  排除這些路徑開頭（例：Assets/3rdParty/）
    ///
    /// 基準線（預設 ProjectSettings/BMCAuditBaseline.json）只存符合關卡的項目，
    /// 改了關卡設定之後要重寫一次基準線。比對用「規則 ID｜類別｜路徑｜說明」當指紋，不含行號，
    /// 程式上下移動不會被當成新問題。
    /// </summary>
    public static class AuditGate
    {
        public const int ExitOk = 0;
        public const int ExitFailed = 1;
        public const int ExitGateFailed = 2;

        public const string DefaultConfigPath = "ProjectSettings/BMCAuditGate.json";
        public const string DefaultBaselinePath = "ProjectSettings/BMCAuditBaseline.json";

        static readonly string[] SeverityOrder =
            { "Critical", "Error", "Major", "Moderate", "Minor", "Warning", "Info" };

        [Serializable]
        public class Config
        {
            public string[] ids = Array.Empty<string>();
            public string[] categories = Array.Empty<string>();
            public string minSeverity = "";
            public string[] includePaths = Array.Empty<string>();
            public string[] excludePaths = Array.Empty<string>();

            public static Config CreateDefault() => new Config
            {
                ids = new[]
                {
                    "PAC0194", // 用到過時 API
                    "PAA2001", // Surface Shader（6.7 之後不支援）
                    "PAA2002", // Fixed function Shader
                    "PAA3000", // Resources 資料夾資源
                    "PAA4000", // 很長的音檔沒設串流
                    "BMC0001", // 影片匯入時轉碼
                    "BMC0002", // 大張貼圖未壓縮
                },
                categories = new[] { "CodeCompilerMessage", "ShaderCompilerMessage" },
                minSeverity = "Major",
                includePaths = new[] { "Assets/" },
                excludePaths = Array.Empty<string>(),
            };

            public static Config Load(string path, out bool fromFile)
            {
                fromFile = false;
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    try
                    {
                        var c = JsonUtility.FromJson<Config>(File.ReadAllText(path));
                        if (c != null)
                        {
                            fromFile = true;
                            c.ids ??= Array.Empty<string>();
                            c.categories ??= Array.Empty<string>();
                            c.includePaths ??= Array.Empty<string>();
                            c.excludePaths ??= Array.Empty<string>();
                            c.minSeverity ??= "";
                            return c;
                        }
                    }
                    catch (Exception e)
                    {
                        Debug.LogError($"[AuditGate] 關卡設定讀不了：{path}：{e.Message}");
                        return null;
                    }
                }
                return CreateDefault();
            }

            public bool Matches(string id, string category, string severity, string path)
            {
                path = (path ?? "").Replace('\\', '/');
                if (includePaths.Length > 0 && !includePaths.Any(p => path.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
                    return false;
                if (excludePaths.Any(p => path.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
                    return false;
                if (!string.IsNullOrEmpty(id) && ids.Contains(id))
                    return true;
                if (categories.Contains(category))
                    return true;
                int min = Array.IndexOf(SeverityOrder, minSeverity);
                int sev = Array.IndexOf(SeverityOrder, severity);
                return min >= 0 && sev >= 0 && sev <= min;
            }
        }

        [Serializable]
        public class Item
        {
            public string id;
            public string category;
            public string severity;
            public string path;
            public int line;
            public string description;

            public string Key => $"{id}|{category}|{path}|{description}";
        }

        [Serializable]
        public class Baseline
        {
            public int version = 1;
            public string unityVersion;
            public string createdUtc;
            public List<Item> items = new List<Item>();
        }

        [Serializable]
        class Diff
        {
            public int baselineCount;
            public int currentCount;
            public List<Item> added = new List<Item>();
            public List<Item> fixedItems = new List<Item>();
        }

#if UNITY_6000_7_OR_NEWER
        internal static int Evaluate(List<ProjectAuditorRunner.IssueRecord> records, string outputDir,
                                     string gatePath, string baselinePath, bool writeBaseline)
        {
            var config = Config.Load(gatePath ?? DefaultConfigPath, out bool fromFile);
            if (config == null) return ExitFailed;
            Debug.Log(fromFile
                ? $"[AuditGate] 關卡設定：{gatePath ?? DefaultConfigPath}"
                : "[AuditGate] 沒有關卡設定檔，用預設規則");

            var current = records
                .Where(r => r.Severity != "Hidden" && r.Severity != "None" && r.Severity != "Default")
                .Where(r => config.Matches(r.Id, r.Category, r.Severity, r.Path))
                .Select(r => new Item
                {
                    id = r.Id, category = r.Category, severity = r.Severity,
                    path = (r.Path ?? "").Replace('\\', '/'), line = r.Line, description = r.Description
                })
                .OrderBy(i => i.path).ThenBy(i => i.line).ThenBy(i => i.id)
                .ToList();

            baselinePath ??= DefaultBaselinePath;
            var utf8NoBom = new UTF8Encoding(false);

            if (writeBaseline)
            {
                var b = new Baseline
                {
                    unityVersion = Application.unityVersion,
                    createdUtc = DateTime.UtcNow.ToString("o"),
                    items = current,
                };
                string dir = Path.GetDirectoryName(Path.GetFullPath(baselinePath));
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(baselinePath, JsonUtility.ToJson(b, true), utf8NoBom);
                Debug.Log($"[AuditGate] 已寫入基準線（{current.Count} 筆）：{baselinePath}");
                return ExitOk;
            }

            var baseline = new Baseline();
            if (File.Exists(baselinePath))
            {
                try { baseline = JsonUtility.FromJson<Baseline>(File.ReadAllText(baselinePath)) ?? new Baseline(); }
                catch (Exception e)
                {
                    Debug.LogError($"[AuditGate] 基準線讀不了：{baselinePath}：{e.Message}");
                    return ExitFailed;
                }
            }
            else
            {
                Debug.LogWarning($"[AuditGate] 找不到基準線 {baselinePath}，所有關卡問題都算新增。先跑一次 -bmcAuditWriteBaseline。");
            }

            var diff = Compare(baseline.items ?? new List<Item>(), current);
            File.WriteAllText(Path.Combine(outputDir, "audit_diff.json"), JsonUtility.ToJson(diff, true), utf8NoBom);
            string mdPath = Path.Combine(outputDir, "audit_diff.md");
            File.WriteAllText(mdPath, BuildMarkdown(diff, baselinePath), utf8NoBom);

            Debug.Log($"[AuditGate] 基準線 {diff.baselineCount} 筆、這次 {diff.currentCount} 筆；新增 {diff.added.Count}、已修好 {diff.fixedItems.Count}。報告：{mdPath}");
            if (diff.added.Count == 0)
                return ExitOk;

            foreach (var i in diff.added.Take(30))
                Debug.LogError($"[AuditGate] 新問題 {Label(i)}：{i.path}{(i.line > 0 ? ":" + i.line : "")} {i.description}");
            if (diff.added.Count > 30)
                Debug.LogError($"[AuditGate] 另有 {diff.added.Count - 30} 筆，見 {mdPath}");
            return ExitGateFailed;
        }
#endif

        static Diff Compare(List<Item> baseline, List<Item> current)
        {
            // 同一個指紋可能出現多次（同檔同訊息），用次數比，不用集合比。
            var left = baseline.GroupBy(i => i.Key).ToDictionary(g => g.Key, g => g.Count());
            var diff = new Diff { baselineCount = baseline.Count, currentCount = current.Count };
            foreach (var i in current)
            {
                if (left.TryGetValue(i.Key, out int n) && n > 0) left[i.Key] = n - 1;
                else diff.added.Add(i);
            }
            var stillThere = current.GroupBy(i => i.Key).ToDictionary(g => g.Key, g => g.Count());
            foreach (var g in baseline.GroupBy(i => i.Key))
            {
                stillThere.TryGetValue(g.Key, out int have);
                diff.fixedItems.AddRange(g.Skip(have));
            }
            return diff;
        }

        static string Label(Item i) => string.IsNullOrEmpty(i.id) ? i.category : i.id;

        static string BuildMarkdown(Diff d, string baselinePath)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Project Auditor 關卡比對");
            sb.AppendLine();
            sb.AppendLine($"- 基準線：`{baselinePath}`（{d.baselineCount} 筆）");
            sb.AppendLine($"- 這次符合關卡的：{d.currentCount} 筆");
            sb.AppendLine($"- **新增：{d.added.Count} 筆**（有新增就擋）");
            sb.AppendLine($"- 已修好：{d.fixedItems.Count} 筆（出版後用 -bmcAuditWriteBaseline 更新基準線）");
            sb.AppendLine();
            Section(sb, "新增", d.added);
            Section(sb, "已修好", d.fixedItems);
            return sb.ToString();
        }

        static void Section(StringBuilder sb, string title, List<Item> items)
        {
            sb.AppendLine($"## {title}（{items.Count}）");
            sb.AppendLine();
            if (items.Count == 0) { sb.AppendLine("（無）"); sb.AppendLine(); return; }
            sb.AppendLine("| 規則 | 嚴重度 | 位置 | 說明 |");
            sb.AppendLine("|---|---|---|---|");
            foreach (var i in items)
            {
                string loc = i.line > 0 ? $"{i.path}:{i.line}" : i.path;
                sb.AppendLine($"| {Label(i)} | {i.severity} | `{Esc(loc)}` | {Esc(i.description)} |");
            }
            sb.AppendLine();
        }

        static string Esc(string s) =>
            string.IsNullOrEmpty(s) ? "" : s.Replace("\r\n", " ").Replace("\n", " ").Replace("|", "\\|").Trim();
    }
}
