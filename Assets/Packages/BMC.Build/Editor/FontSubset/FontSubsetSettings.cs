using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace BMC.Build.Editor
{
    /// <summary>
    /// 字型子集化設定：遊戲裡的字從哪些檔案收、每套字型收哪些語言、子集字型叫什麼名字。
    ///
    /// 【沒有這份資產＝功能關閉】專案裡找不到任何一份時，打包前的缺字檢查直接略過，選單也只會提示要先建立。
    /// 建立方式：Assets > Create > BMC > Font Subset Settings，整個專案只能有一份（跟 <see cref="BuildProfile"/> 一樣）。
    ///
    /// 【流程】
    /// 1. BMC/Build/字型/匯出字集：收字，寫到 Library/BMCFontSubset/charset_&lt;代號&gt;.txt。
    /// 2. BMC/Build/字型/重新產生子集：用 Python + fontTools 從完整字型切出子集、改名，覆蓋 outputFont。
    /// 3. 打包（BuildRunner.BuildWithProfile／BuildCodePatch）前自動檢查：完整字型有、子集沒有的字會擋下打包。
    ///    完整字型本來就沒有的字只列出來，交給系統字型備援。
    ///    暫時要跳過：環境變數 BMC_SKIP_FONTCHECK=1，或 Unity 命令列加 -bmcSkipFontCheck。
    /// </summary>
    [CreateAssetMenu(fileName = "BMCFontSubsetSettings", menuName = "BMC/Font Subset Settings", order = 2)]
    public sealed class FontSubsetSettings : ScriptableObject
    {
        [Tooltip("語言代號（例如 tc、sc、jp、en）。common（共用）不用列，一定會有。順序就是 summary.json 列出的順序。")]
        public string[] languages = Array.Empty<string>();

        [Tooltip("要收字的檔案。")]
        public List<FontTextSource> sources = new List<FontTextSource>();

        [Tooltip("每套字型都收 ASCII 可列印字（U+0020–U+007E）。")]
        public bool includeAscii = true;

        [Tooltip("每套字型都收的基本字元（常用全形標點、全形英數、符號）。這裡的字不做任何過濾。")]
        [TextArea(3, 8)]
        public string baseCharacters = FontCharsetCollector.DefaultBaseCharacters;

        [Tooltip("要子集化的字型。")]
        public List<FontSubsetTarget> fonts = new List<FontSubsetTarget>();

        /// <summary>收字結果與檢查報告放的地方（相對專案根目錄）。Library 不進版控，也不會打進包。</summary>
        public const string OutputFolder = "Library/BMCFontSubset";

        public static string ProjectRoot => Path.GetDirectoryName(Application.dataPath);

        public static string OutputFolderAbsolute => Path.Combine(ProjectRoot, OutputFolder);

        /// <summary>
        /// 找專案裡的設定。沒有任何一份時回傳 null、<paramref name="ambiguous"/> 為 false（功能關閉）；
        /// 超過一份時記錯誤、回傳 null、<paramref name="ambiguous"/> 為 true。
        /// FindAssets("t:FontSubsetSettings") 只比類別名，所以實際載入後再確認型別。
        /// </summary>
        public static FontSubsetSettings Find(out bool ambiguous)
        {
            ambiguous = false;
            var all = AssetDatabase.FindAssets($"t:{nameof(FontSubsetSettings)}")
                .Select(AssetDatabase.GUIDToAssetPath)
                .Distinct()
                .Select(path => AssetDatabase.LoadAssetAtPath<FontSubsetSettings>(path))
                .Where(s => s != null)
                .ToArray();

            if (all.Length == 0) return null;
            if (all.Length > 1)
            {
                ambiguous = true;
                Debug.LogError($"[FontSubset] 找到 {all.Length} 份 {nameof(FontSubsetSettings)}，無法判斷要用哪一份：\n  "
                               + string.Join("\n  ", all.Select(AssetDatabase.GetAssetPath)));
                return null;
            }
            return all[0];
        }

        /// <summary>專案裡有沒有任何一份設定（不載入、不記錯誤）。</summary>
        public static bool Exists() => AssetDatabase.FindAssets($"t:{nameof(FontSubsetSettings)}").Length > 0;

        private static readonly Regex NameRe = new Regex(@"^[A-Za-z0-9_\-]+$");

        /// <summary>檢查設定是否完整，有問題的話每一條都放進 <paramref name="errors"/>。</summary>
        public bool Validate(List<string> errors)
        {
            int before = errors.Count;
            var langs = new HashSet<string>(StringComparer.Ordinal) { FontCharsetCollector.Common };
            foreach (string l in languages ?? Array.Empty<string>())
            {
                if (string.IsNullOrWhiteSpace(l)) { errors.Add("languages 有空白的語言代號。"); continue; }
                langs.Add(l.Trim());
            }

            void CheckLang(string lang, string where)
            {
                string key = string.IsNullOrWhiteSpace(lang) ? FontCharsetCollector.Common : lang.Trim();
                if (!langs.Contains(key)) errors.Add($"{where} 用到沒有宣告的語言「{key}」，請加到 languages。");
            }

            if (sources == null || sources.Count == 0) errors.Add("sources 是空的：沒有任何收字來源。");
            for (int i = 0; i < (sources?.Count ?? 0); i++)
            {
                FontTextSource s = sources[i];
                string where = $"sources[{i}]（{s?.Label}）";
                if (s == null) { errors.Add($"sources[{i}] 是空的。"); continue; }
                if (s.paths == null || s.paths.All(string.IsNullOrWhiteSpace)) errors.Add($"{where} 沒有填路徑。");
                CheckLang(s.language, where);
                if (s.kind == FontTextSourceKind.XlsxColumns)
                {
                    if (s.columns == null || s.columns.Count == 0) errors.Add($"{where} 是 XlsxColumns，但沒有設定任何欄。");
                    else
                        foreach (FontColumnLanguage c in s.columns)
                        {
                            if (c == null || string.IsNullOrEmpty(c.header)) errors.Add($"{where} 有欄名空白的欄設定。");
                            else CheckLang(c.language, $"{where} 的欄「{c.header}」");
                        }
                }
                if (s.kind == FontTextSourceKind.Srt && s.srtLanguages != null)
                    foreach (FontPathLanguage r in s.srtLanguages)
                        if (r != null && !string.IsNullOrEmpty(r.contains)) CheckLang(r.language, $"{where} 的「{r.contains}」");
            }

            if (fonts == null || fonts.Count == 0) errors.Add("fonts 是空的：沒有要子集化的字型。");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < (fonts?.Count ?? 0); i++)
            {
                FontSubsetTarget f = fonts[i];
                if (f == null) { errors.Add($"fonts[{i}] 是空的。"); continue; }
                string where = $"fonts[{i}]（{f.name}）";
                if (string.IsNullOrWhiteSpace(f.name) || !NameRe.IsMatch(f.name))
                    errors.Add($"fonts[{i}] 的代號「{f.name}」只能用英數、底線、減號。");
                else if (!names.Add(f.name))
                    errors.Add($"fonts 有重複的代號「{f.name}」。");
                if (string.IsNullOrWhiteSpace(f.outputFont)) errors.Add($"{where} 沒有填 outputFont。");
                if (string.IsNullOrWhiteSpace(f.sourceFont)) errors.Add($"{where} 沒有填 sourceFont。");
                if (string.IsNullOrWhiteSpace(f.familyName)) errors.Add($"{where} 沒有填 familyName（子集字型必須改名）。");
                foreach (string l in f.languages ?? Array.Empty<string>()) CheckLang(l, where);
                if (!string.IsNullOrWhiteSpace(f.reportLanguage)) CheckLang(f.reportLanguage, $"{where} 的 reportLanguage");
            }
            return errors.Count == before;
        }

        internal FontSubsetJob ToJob()
        {
            return new FontSubsetJob
            {
                Root = ProjectRoot,
                Languages = (languages ?? Array.Empty<string>()).Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => l.Trim()).ToList(),
                Sources = sources ?? new List<FontTextSource>(),
                IncludeAscii = includeAscii,
                BaseCharacters = baseCharacters ?? "",
                Fonts = fonts ?? new List<FontSubsetTarget>(),
                OutputDir = OutputFolderAbsolute,
            };
        }
    }
}
