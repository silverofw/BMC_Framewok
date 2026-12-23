using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace BMC.Build.Editor
{
    /// <summary>收字的結果：每個語言一組碼位，加上 summary.json 的來源統計。</summary>
    internal sealed class FontCharsetResult
    {
        /// <summary>宣告的語言＋common，依宣告順序。</summary>
        public readonly List<string> Languages = new List<string>();

        public readonly Dictionary<string, HashSet<int>> Sets = new Dictionary<string, HashSet<int>>(StringComparer.Ordinal);

        /// <summary>summary.json 的 "sources"：xlsx 依路徑排序、以檔名列出（值固定 1），其他來源依宣告順序列檔案數。</summary>
        public readonly List<KeyValuePair<string, object>> Sources = new List<KeyValuePair<string, object>>();

        public readonly List<string> Warnings = new List<string>();
    }

    /// <summary>
    /// 從專案檔案收集遊戲會顯示的字。每一種來源怎麼收寫在 <see cref="FontTextSourceKind"/>；
    /// 收完每個語言只留 Python str.isprintable() 為真的字（基本字元不過濾）。純 C#，不碰 Unity API。
    /// </summary>
    internal static class FontCharsetCollector
    {
        public const string Common = "common";

        private const RegexOptions Opts = RegexOptions.CultureInvariant;

        private static readonly Regex JsonStringRe = new Regex(@"""((?:[^""\\]|\\.)*)""", Opts);
        private static readonly Regex UxmlAttrRe = new Regex(@"(?:text|label|tooltip|value)=""([^""]*)""", Opts);
        private static readonly Regex UssContentRe = new Regex(@"content:" + PyText.RegexSpace + @"*""([^""]*)""", Opts);
        private static readonly Regex CsCommentRe = new Regex(@"//[^\n]*|/\*.*?\*/", Opts | RegexOptions.Singleline);
        private static readonly Regex CsStringRe = new Regex(@"""((?:[^""\\\n]|\\.)*)""", Opts);
        private static readonly Regex SrtTimingRe = new Regex(
            @"^\d+" + PyText.RegexSpace + @"*$|^\d\d:\d\d:\d\d[,.]\d+ --> .*$", Opts | RegexOptions.Multiline);
        private static readonly Regex SrtTagRe = new Regex(@"<[^>]+>", Opts);

        /// <summary>預設的基本字元（另外一定會加上 ASCII 可列印字 U+0020–U+007E）：常用全形標點、全形英數、符號。</summary>
        public const string DefaultBaseCharacters =
            "，。、；：？！「」『』（）《》〈〉【】〔〕［］｛｝…‥—―－～·・‧“”‘’＂＇％＋＝／＼＠＃＄＆＊＿｜＜＞＾｀"
            + "０１２３４５６７８９ＡＢＣＤＥＦＧＨＩＪＫＬＭＮＯＰＱＲＳＴＵＶＷＸＹＺａｂｃｄｅｆｇｈｉｊｋｌｍｎｏｐｑｒｓｔｕｖｗｘｙｚ"
            + "　¥€£°±×÷→←↑↓▲▼►◄▸◂●○■□◆◇★☆♪♥✓✕※〜ー々〆〇";

        public static HashSet<int> BaseSet(bool includeAscii, string baseCharacters)
        {
            var set = new HashSet<int>();
            if (includeAscii)
                for (int c = 0x20; c < 0x7F; c++) set.Add(c);
            foreach (int cp in PyText.CodePoints(baseCharacters)) set.Add(cp);
            return set;
        }

        public static HashSet<int> CharsetFor(FontCharsetResult result, FontSubsetTarget target, HashSet<int> baseSet)
        {
            var cs = new HashSet<int>(baseSet);
            if (target.languages != null)
            {
                foreach (string lang in target.languages)
                {
                    if (result.Sets.TryGetValue((lang ?? "").Trim(), out HashSet<int> s)) cs.UnionWith(s);
                }
            }
            if (target.includeCommon) cs.UnionWith(result.Sets[Common]);
            return cs;
        }

        public static List<int> Sorted(IEnumerable<int> set)
        {
            var list = set.ToList();
            list.Sort();
            return list;
        }

        /// <param name="root">專案根目錄（Assets 的上一層）。</param>
        /// <param name="languages">宣告的語言（不含 common）。</param>
        public static FontCharsetResult Collect(string root, IList<string> languages, IList<FontTextSource> sources)
        {
            var result = new FontCharsetResult();
            foreach (string lang in languages ?? Array.Empty<string>())
            {
                if (string.IsNullOrEmpty(lang) || result.Sets.ContainsKey(lang)) continue;
                result.Languages.Add(lang);
                result.Sets[lang] = new HashSet<int>();
            }
            if (!result.Sets.ContainsKey(Common))
            {
                result.Languages.Add(Common);
                result.Sets[Common] = new HashSet<int>();
            }

            sources = sources ?? Array.Empty<FontTextSource>();
            var pathComparer = Path.DirectorySeparatorChar == '\\' ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

            // ---- xlsx：全部來源的檔案合在一起依路徑排序（每個檔只處理一次，第一個符合的來源算） ----
            var xlsxFiles = new List<KeyValuePair<string, FontTextSource>>();
            var seenXlsx = new HashSet<string>(pathComparer);
            foreach (FontTextSource src in sources)
            {
                if (src == null || !src.IsXlsx) continue;
                foreach (string rel in Match(root, src))
                {
                    if (seenXlsx.Add(rel)) xlsxFiles.Add(new KeyValuePair<string, FontTextSource>(rel, src));
                    else result.Warnings.Add($"{rel} 同時符合兩個 xlsx 來源，只照第一個處理。");
                }
            }
            xlsxFiles.Sort((a, b) => PyText.CompareCodePoints(a.Key, b.Key));
            foreach (var pair in xlsxFiles)
            {
                CollectXlsx(root, pair.Key, pair.Value, result);
                SetSource(result, Path.GetFileName(pair.Key), 1);
            }

            // ---- 其他來源：依宣告順序，同名來源的檔案數加總 ----
            foreach (FontTextSource src in sources)
            {
                if (src == null || src.IsXlsx) continue;
                List<string> files = Match(root, src);
                foreach (string rel in files) CollectFile(root, rel, src, result);
                AddSourceCount(result, src.Label, files.Count);
            }

            foreach (string lang in result.Languages)
            {
                result.Sets[lang].RemoveWhere(cp => !PyText.IsPrintable(cp));
            }
            return result;
        }

        private static void SetSource(FontCharsetResult r, string key, int value)
        {
            for (int i = 0; i < r.Sources.Count; i++)
            {
                if (r.Sources[i].Key == key) { r.Sources[i] = new KeyValuePair<string, object>(key, value); return; }
            }
            r.Sources.Add(new KeyValuePair<string, object>(key, value));
        }

        private static void AddSourceCount(FontCharsetResult r, string key, int count)
        {
            for (int i = 0; i < r.Sources.Count; i++)
            {
                if (r.Sources[i].Key == key)
                {
                    r.Sources[i] = new KeyValuePair<string, object>(key, (int)r.Sources[i].Value + count);
                    return;
                }
            }
            r.Sources.Add(new KeyValuePair<string, object>(key, count));
        }

        /// <summary>來源的路徑樣式比對到的檔案（相對路徑、斜線 /），已去掉排除的與重複的。</summary>
        public static List<string> Match(string root, FontTextSource src)
        {
            var files = new List<string>();
            var seen = new HashSet<string>(Path.DirectorySeparatorChar == '\\' ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
            foreach (string pattern in src.paths ?? Array.Empty<string>())
            {
                foreach (string rel in PyText.Glob(root, pattern))
                {
                    if (!File.Exists(Path.Combine(root, rel))) continue;
                    if (IsExcluded(rel, src.excludes)) continue;
                    if (seen.Add(rel)) files.Add(rel);
                }
            }
            return files;
        }

        private static bool IsExcluded(string rel, string[] excludes)
        {
            if (excludes == null) return false;
            string probe = "/" + rel;
            foreach (string ex in excludes)
            {
                if (!string.IsNullOrEmpty(ex) && probe.IndexOf(ex, StringComparison.Ordinal) >= 0) return true;
            }
            return false;
        }

        private static HashSet<int> SetFor(FontCharsetResult r, string lang, FontTextSource src)
        {
            string key = string.IsNullOrWhiteSpace(lang) ? Common : lang.Trim();
            if (r.Sets.TryGetValue(key, out HashSet<int> set)) return set;
            throw new InvalidOperationException($"來源「{src.Label}」用到沒有宣告的語言 {key}。");
        }

        private static void AddAll(HashSet<int> set, string s)
        {
            foreach (int cp in PyText.CodePoints(s)) set.Add(cp);
        }

        private static void AddNonAscii(HashSet<int> set, string s)
        {
            foreach (int cp in PyText.CodePoints(s))
                if (cp > 0x7F) set.Add(cp);
        }

        private static bool HasNonAscii(string s)
        {
            foreach (char c in s)
                if (c > 0x7F) return true;
            return false;
        }

        private static void CollectXlsx(string root, string rel, FontTextSource src, FontCharsetResult result)
        {
            Dictionary<string, string> columnLang = null;
            if (src.kind == FontTextSourceKind.XlsxColumns && src.columns != null)
            {
                columnLang = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (FontColumnLanguage c in src.columns)
                {
                    if (c == null || string.IsNullOrEmpty(c.header) || columnLang.ContainsKey(c.header)) continue;
                    columnLang[c.header] = c.language;
                }
            }
            HashSet<int> fallback = SetFor(result, src.language, src);

            List<List<string[]>> sheets;
            try
            {
                sheets = XlsxTextReader.ReadSheets(Path.Combine(root, rel));
            }
            catch (Exception e) when (e is IOException || e is InvalidDataException || e is System.Xml.XmlException)
            {
                throw new InvalidDataException($"讀不了 {rel}：{e.Message}", e);
            }

            foreach (List<string[]> rows in sheets)
            {
                if (rows.Count == 0) continue;
                string[] hdr = rows[0];
                for (int ri = 1; ri < rows.Count; ri++)
                {
                    string[] row = rows[ri];
                    for (int i = 0; i < row.Length; i++)
                    {
                        string v = row[i];
                        if (v == null) continue;
                        string h = i < hdr.Length ? hdr[i] : null;
                        if (columnLang != null && h != null && columnLang.TryGetValue(h, out string lang))
                            AddAll(SetFor(result, lang, src), v);
                        else if (HasNonAscii(v))
                            AddNonAscii(fallback, v);
                    }
                }
            }
        }

        private static void CollectFile(string root, string rel, FontTextSource src, FontCharsetResult result)
        {
            string abs = Path.Combine(root, rel);
            bool hadErrors;
            switch (src.kind)
            {
                case FontTextSourceKind.TextFile:
                {
                    HashSet<int> set = SetFor(result, src.language, src);
                    string t = PyText.DecodeUtf8Ignore(File.ReadAllBytes(abs), 0, out _);
                    foreach (int cp in PyText.CodePoints(t))
                        if (cp > 0x7F && PyText.IsPrintable(cp)) set.Add(cp);
                    return;
                }

                case FontTextSourceKind.JsonStrings:
                {
                    HashSet<int> set = SetFor(result, src.language, src);
                    string t = PyText.ReadTextFile(abs, out hadErrors);
                    if (hadErrors) result.Warnings.Add($"{rel} 有不是 UTF-8 的位元組，已略過。");
                    foreach (Match m in JsonStringRe.Matches(t))
                    {
                        string body = m.Groups[1].Value;
                        List<int> decoded = PyText.TryJsonString(body);
                        if (decoded != null) set.UnionWith(decoded);
                        else AddAll(set, body);
                    }
                    return;
                }

                case FontTextSourceKind.Uxml:
                {
                    HashSet<int> set = SetFor(result, src.language, src);
                    string t = PyText.ReadTextFile(abs, out _);
                    foreach (Match m in UxmlAttrRe.Matches(t)) AddAll(set, m.Groups[1].Value);
                    return;
                }

                case FontTextSourceKind.UssContent:
                {
                    HashSet<int> set = SetFor(result, src.language, src);
                    string t = PyText.ReadTextFile(abs, out _);
                    foreach (Match m in UssContentRe.Matches(t)) AddAll(set, m.Groups[1].Value);
                    return;
                }

                case FontTextSourceKind.CSharpStrings:
                {
                    HashSet<int> set = SetFor(result, src.language, src);
                    string t = PyText.ReadTextFile(abs, out _);
                    t = CsCommentRe.Replace(t, "");
                    foreach (Match m in CsStringRe.Matches(t)) AddNonAscii(set, m.Groups[1].Value);
                    return;
                }

                case FontTextSourceKind.Srt:
                {
                    string t = PyText.ReadTextFile(abs, out _);
                    t = SrtTimingRe.Replace(t, "");
                    t = SrtTagRe.Replace(t, "");
                    string lang = src.language;
                    if (src.srtLanguages != null)
                    {
                        foreach (FontPathLanguage rule in src.srtLanguages)
                        {
                            if (rule == null || string.IsNullOrEmpty(rule.contains)) continue;
                            if (rel.IndexOf(rule.contains, StringComparison.Ordinal) >= 0) { lang = rule.language; break; }
                        }
                    }
                    AddAll(SetFor(result, lang, src), t);
                    return;
                }

                default:
                    throw new InvalidOperationException("未知的來源種類：" + src.kind);
            }
        }

        // ---------------- 輸出 ----------------

        /// <summary>charset 檔：依碼位排序、UTF-8 無 BOM、沒有換行。</summary>
        public static void WriteCharsetFile(string path, IEnumerable<int> charset)
        {
            File.WriteAllText(path, PyText.Join(Sorted(charset)), new UTF8Encoding(false));
        }

        public static List<KeyValuePair<string, object>> BuildSummary(FontCharsetResult result,
            IList<KeyValuePair<string, int>> charsetSizes)
        {
            var perLang = new List<KeyValuePair<string, object>>();
            foreach (string lang in result.Languages)
                perLang.Add(new KeyValuePair<string, object>(lang, result.Sets[lang].Count));

            var info = new List<KeyValuePair<string, object>>
            {
                new KeyValuePair<string, object>("sources", new List<KeyValuePair<string, object>>(result.Sources)),
                new KeyValuePair<string, object>("per_lang", perLang),
            };
            foreach (var kv in charsetSizes)
                info.Add(new KeyValuePair<string, object>("charset_" + kv.Key, kv.Value));
            return info;
        }
    }
}
