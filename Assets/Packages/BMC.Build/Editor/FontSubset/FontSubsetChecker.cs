using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace BMC.Build.Editor
{
    /// <summary>一次收字／檢查需要的全部資料（從 <see cref="FontSubsetSettings"/> 轉來，純資料，方便在 Unity 外測試）。</summary>
    internal sealed class FontSubsetJob
    {
        public string Root;
        public IList<string> Languages;
        public IList<FontTextSource> Sources;
        public bool IncludeAscii = true;
        public string BaseCharacters = FontCharsetCollector.DefaultBaseCharacters;
        public IList<FontSubsetTarget> Fonts;

        /// <summary>charset_*.txt、summary.json、check.json 寫到這裡（絕對路徑）。</summary>
        public string OutputDir;
    }

    internal sealed class FontCheckEntry
    {
        public string Name;
        public int Needed;
        /// <summary>完整字型有、子集沒有：一定要重新產生子集。</summary>
        public string MissingInBuild = "";
        /// <summary>完整字型本來就沒有：只列出，交給系統字型備援。</summary>
        public string NotInFullFont = "";
        public bool UsedOutputAsFull;
    }

    internal sealed class FontCheckReport
    {
        public readonly List<FontCheckEntry> Fonts = new List<FontCheckEntry>();
        /// <summary>(key, 字)：例如 tc_not_in_TW_font。</summary>
        public readonly List<KeyValuePair<string, string>> LanguageReports = new List<KeyValuePair<string, string>>();
        public readonly List<string> Warnings = new List<string>();
        public FontCharsetResult Charset;

        public int MissingCount
        {
            get
            {
                int n = 0;
                foreach (FontCheckEntry f in Fonts) n += CountCodePoints(f.MissingInBuild);
                return n;
            }
        }

        public static int CountCodePoints(string s)
        {
            int n = 0;
            foreach (int _ in PyText.CodePoints(s)) n++;
            return n;
        }
    }

    /// <summary>收字、寫出字集檔，並比對子集字型有沒有缺字。純 C#，不碰 Unity API。</summary>
    internal static class FontSubsetChecker
    {
        public const string SummaryFile = "summary.json";
        public const string CheckFile = "check.json";

        public static string CharsetFileName(string fontName) => $"charset_{fontName}.txt";

        /// <summary>收字並寫出 charset_*.txt 與 summary.json。</summary>
        public static FontCharsetResult ExportCharsets(FontSubsetJob job)
        {
            FontCharsetResult result = FontCharsetCollector.Collect(job.Root, job.Languages, job.Sources);
            HashSet<int> baseSet = FontCharsetCollector.BaseSet(job.IncludeAscii, job.BaseCharacters);
            Directory.CreateDirectory(job.OutputDir);

            var sizes = new List<KeyValuePair<string, int>>();
            foreach (FontSubsetTarget font in job.Fonts)
            {
                HashSet<int> cs = FontCharsetCollector.CharsetFor(result, font, baseSet);
                sizes.Add(new KeyValuePair<string, int>(font.name, cs.Count));
                FontCharsetCollector.WriteCharsetFile(Path.Combine(job.OutputDir, CharsetFileName(font.name)), cs);
            }

            string summary = PyText.ToPyJson(FontCharsetCollector.BuildSummary(result, sizes));
            File.WriteAllText(Path.Combine(job.OutputDir, SummaryFile), summary, new UTF8Encoding(false));
            return result;
        }

        /// <summary>收字、寫字集檔，再比對每套子集字型，結果寫到 check.json。字型讀不到會丟例外。</summary>
        public static FontCheckReport Check(FontSubsetJob job)
        {
            var report = new FontCheckReport();
            FontCharsetResult result = ExportCharsets(job);
            report.Charset = result;
            report.Warnings.AddRange(result.Warnings);
            HashSet<int> baseSet = FontCharsetCollector.BaseSet(job.IncludeAscii, job.BaseCharacters);

            var json = new List<KeyValuePair<string, object>>();
            var fullCmaps = new Dictionary<string, HashSet<int>>(StringComparer.Ordinal);

            foreach (FontSubsetTarget font in job.Fonts)
            {
                HashSet<int> cs = FontCharsetCollector.CharsetFor(result, font, baseSet);
                cs.Remove(0x20);
                cs.Remove(0x3000);

                string outputAbs = Path.Combine(job.Root, font.outputFont);
                if (!File.Exists(outputAbs))
                    throw new FileNotFoundException($"[{font.name}] 找不到子集字型 {font.outputFont}，請先產生子集。", outputAbs);

                string fullAbs = Path.Combine(job.Root, font.sourceFont ?? "");
                var entry = new FontCheckEntry { Name = font.name, Needed = cs.Count };
                if (string.IsNullOrEmpty(font.sourceFont) || !File.Exists(fullAbs))
                {
                    // 完整字型不在這台機器上：拿子集本身當完整字型，只能列出字型沒有的字，看不出子集少了什麼
                    entry.UsedOutputAsFull = true;
                    fullAbs = outputAbs;
                    report.Warnings.Add($"[{font.name}] 找不到完整字型 {font.sourceFont}，改用子集本身比對：只能列出字型沒有的字，無法判斷子集是否缺字。");
                }

                HashSet<int> cur = FontCmapReader.ReadCodePoints(outputAbs);
                HashSet<int> full = fullAbs == outputAbs ? cur : FontCmapReader.ReadCodePoints(fullAbs);
                fullCmaps[font.name] = full;

                var missing = new List<int>();
                var notFull = new List<int>();
                foreach (int cp in cs)
                {
                    if (!full.Contains(cp)) notFull.Add(cp);
                    else if (!cur.Contains(cp)) missing.Add(cp);
                }
                missing.Sort();
                notFull.Sort();
                entry.MissingInBuild = PyText.Join(missing);
                entry.NotInFullFont = PyText.Join(notFull);
                report.Fonts.Add(entry);

                json.Add(new KeyValuePair<string, object>(font.name, new List<KeyValuePair<string, object>>
                {
                    new KeyValuePair<string, object>("missing_in_build", entry.MissingInBuild),
                    new KeyValuePair<string, object>("not_in_full_font", entry.NotInFullFont),
                }));
            }

            // 指定語言但完整字型本來就沒有的字（空白類不算）
            foreach (FontSubsetTarget font in job.Fonts)
            {
                if (string.IsNullOrWhiteSpace(font.reportLanguage)) continue;
                string lang = font.reportLanguage.Trim();
                if (!result.Sets.TryGetValue(lang, out HashSet<int> set)) continue;
                HashSet<int> full = fullCmaps[font.name];
                var list = new List<int>();
                foreach (int cp in set)
                    if (!full.Contains(cp) && !PyText.IsSpace(cp)) list.Add(cp);
                list.Sort();
                string key = $"{lang}_not_in_{font.name}_font";
                string chars = PyText.Join(list);
                report.LanguageReports.Add(new KeyValuePair<string, string>(key, chars));
                json.Add(new KeyValuePair<string, object>(key, chars));
            }

            File.WriteAllText(Path.Combine(job.OutputDir, CheckFile), PyText.ToPyJson(json), new UTF8Encoding(false));
            return report;
        }
    }
}
