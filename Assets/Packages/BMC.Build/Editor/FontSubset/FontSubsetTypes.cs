using System;
using System.Collections.Generic;
using UnityEngine;

namespace BMC.Build.Editor
{
    /// <summary>字集來源的種類。每一種「收哪些字」寫在各值的說明裡。</summary>
    public enum FontTextSourceKind
    {
        /// <summary>
        /// xlsx，第 1 列是標題列（不收）。標題符合 <see cref="FontTextSource.columns"/> 的欄：整格文字都收進該欄的語言；
        /// 其他欄：字串格裡的非 ASCII 字收進 <see cref="FontTextSource.language"/>。
        /// </summary>
        XlsxColumns,

        /// <summary>xlsx，第 1 列是標題列（不收）。所有字串格裡的非 ASCII 字收進 <see cref="FontTextSource.language"/>。</summary>
        XlsxAll,

        /// <summary>任何檔案（例如 .bytes）以 UTF-8 解讀（解不開的位元組略過），收非 ASCII 的可列印字。</summary>
        TextFile,

        /// <summary>JSON：檔案裡每一個字串（鍵與值）解開跳脫後整段收進。</summary>
        JsonStrings,

        /// <summary>UXML：text／label／tooltip／value 屬性的值整段收進（不解 XML 實體）。</summary>
        Uxml,

        /// <summary>USS：content:"…" 的值整段收進。</summary>
        UssContent,

        /// <summary>C#：先去掉 // 與 /* */ 註解，再收字串常值裡的非 ASCII 字（不解跳脫）。</summary>
        CSharpStrings,

        /// <summary>
        /// SRT 字幕：去掉序號列、時間碼列與 &lt;…&gt; 標籤後整段收進。
        /// 語言依 <see cref="FontTextSource.srtLanguages"/>（路徑含某字樣→語言，第一個符合的算），都不符合用 <see cref="FontTextSource.language"/>。
        /// </summary>
        Srt,
    }

    [Serializable]
    public sealed class FontColumnLanguage
    {
        [Tooltip("標題列（第 1 列）的欄名，大小寫要一致。")]
        public string header;

        [Tooltip("這一欄的字收進哪個語言。")]
        public string language;
    }

    [Serializable]
    public sealed class FontPathLanguage
    {
        [Tooltip("檔案路徑（相對專案根目錄，斜線用 /）含這段字樣就算這個語言，大小寫要一致。")]
        public string contains;

        [Tooltip("語言代號。")]
        public string language;
    }

    [Serializable]
    public sealed class FontTextSource
    {
        public FontTextSourceKind kind;

        [Tooltip("summary.json 裡這筆來源的名稱（同名的來源檔案數會加總）。空白時用種類的預設名稱。xlsx 來源固定以檔名列出。")]
        public string label;

        [Tooltip("相對專案根目錄的路徑樣式，斜線用 /。* 和 ? 是萬用字元，** 代表任意層資料夾，例如 Assets/**/*.uxml。"
                 + "萬用字元不會比對到 . 開頭的檔案與資料夾。")]
        public string[] paths = Array.Empty<string>();

        [Tooltip("路徑（前面加 /，例如 /Assets/Samples/x.uxml）含這些字樣的檔案不收，大小寫要一致。")]
        public string[] excludes = Array.Empty<string>();

        [Tooltip("收進哪個語言。common 是共用（每套字型都可以選擇收進去）。")]
        public string language = FontCharsetCollector.Common;

        [Tooltip("只用在 XlsxColumns：標題欄名 → 語言。")]
        public List<FontColumnLanguage> columns = new List<FontColumnLanguage>();

        [Tooltip("只用在 Srt：路徑字樣 → 語言，由上往下第一個符合的算。")]
        public List<FontPathLanguage> srtLanguages = new List<FontPathLanguage>();

        public string Label => string.IsNullOrWhiteSpace(label) ? DefaultLabel(kind) : label.Trim();

        public static string DefaultLabel(FontTextSourceKind kind)
        {
            switch (kind)
            {
                case FontTextSourceKind.TextFile: return "text_file";
                case FontTextSourceKind.JsonStrings: return "json";
                case FontTextSourceKind.Uxml: return "uxml";
                case FontTextSourceKind.UssContent: return "uss";
                case FontTextSourceKind.CSharpStrings: return "cs";
                case FontTextSourceKind.Srt: return "srt";
                default: return "xlsx";
            }
        }

        public bool IsXlsx => kind == FontTextSourceKind.XlsxColumns || kind == FontTextSourceKind.XlsxAll;
    }

    [Serializable]
    public sealed class FontSubsetTarget
    {
        [Tooltip("這套字型的代號，用在 charset_<代號>.txt 與報告裡。只用英數、底線、減號。")]
        public string name;

        [Tooltip("完整字型原檔，相對專案根目錄。建議放在 Assets 外面，才不會被打進包。")]
        public string sourceFont;

        [Tooltip("遊戲實際使用的子集字型，相對專案根目錄（通常在 Assets 底下）。")]
        public string outputFont;

        [Tooltip("收哪些語言的字。基本字元一定會收。")]
        public string[] languages = Array.Empty<string>();

        [Tooltip("也收共用（common）的字。")]
        public bool includeCommon = true;

        [Tooltip("子集字型的家族名（nameID 1/4/16 與 CFF 名稱），必填。"
                 + "原字型的授權若有保留字型名稱（例如 SIL OFL），改過的字型不能沿用原名。")]
        public string familyName;

        [Tooltip("PostScript 名（nameID 6）。空白時用家族名去掉空白再加 -Regular。")]
        public string postScriptName;

        [Tooltip("nameID 3（唯一識別名）＝PostScript 名＋這段字樣。")]
        public string uniqueIdSuffix = " (subset)";

        [Tooltip("選填：額外列出這個語言裡、完整字型本來就沒有的字（只列出，不擋）。")]
        public string reportLanguage;

        public string PostScriptName => string.IsNullOrWhiteSpace(postScriptName)
            ? (familyName ?? "").Replace(" ", "") + "-Regular"
            : postScriptName.Trim();
    }
}
