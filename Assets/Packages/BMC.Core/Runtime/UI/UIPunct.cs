using UnityEngine;

namespace BMC.Core
{
    /// <summary>
    /// 程式拼接介面文字時用的標點：中日文全形，英文半形。
    /// </summary>
    public static class UIPunct
    {
        public static bool Wide
        {
            get
            {
                var lang = LocalMgr.Instance.CrtLang;
                return lang == SystemLanguage.ChineseTraditional || lang == SystemLanguage.ChineseSimplified
                    || lang == SystemLanguage.Chinese || lang == SystemLanguage.Japanese;
            }
        }

        public static string Gap => Wide ? "　" : "  ";
        public static string Slash => Wide ? "／" : "/";
        public static string ListSep => Wide ? "、" : ", ";
        public static string Paren(string text) => Wide ? "（" + text + "）" : " (" + text + ")";
    }
}
