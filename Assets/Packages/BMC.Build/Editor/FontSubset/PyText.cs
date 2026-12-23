using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace BMC.Build.Editor
{
    /// <summary>
    /// 字集收集用的文字工具。規則刻意照 Python 3 的行為寫（逐碼位、isprintable、UTF-8 的 errors='ignore'、
    /// 文字模式換行、json 字串解碼、glob），同一批檔案用 Python 腳本收出來的字集與這裡收的要一字不差。
    /// 全部是純 C#，不碰 Unity API。
    /// </summary>
    internal static class PyText
    {
        // ---------------- 碼位 ----------------

        /// <summary>逐碼位走訪。成對的代理字元合成一個碼位；落單的代理字元照原值回傳（Python 也是這樣）。</summary>
        public static IEnumerable<int> CodePoints(string s)
        {
            if (string.IsNullOrEmpty(s)) yield break;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
                {
                    yield return char.ConvertToUtf32(c, s[i + 1]);
                    i++;
                }
                else
                {
                    yield return c;
                }
            }
        }

        public static string FromCodePoint(int cp)
        {
            if (cp >= 0xD800 && cp <= 0xDFFF) return ((char)cp).ToString();
            return char.ConvertFromUtf32(cp);
        }

        public static string Join(IEnumerable<int> codePoints)
        {
            var sb = new StringBuilder();
            foreach (int cp in codePoints)
            {
                if (cp >= 0xD800 && cp <= 0xDFFF) sb.Append((char)cp);
                else if (cp >= 0x10000) sb.Append(char.ConvertFromUtf32(cp));
                else sb.Append((char)cp);
            }
            return sb.ToString();
        }

        public static UnicodeCategory Category(int cp)
        {
            if (cp >= 0xD800 && cp <= 0xDFFF) return UnicodeCategory.Surrogate;
            if (cp < 0x10000) return CharUnicodeInfo.GetUnicodeCategory((char)cp);
            return CharUnicodeInfo.GetUnicodeCategory(char.ConvertFromUtf32(cp), 0);
        }

        /// <summary>Python str.isprintable()：控制、格式、代理、私用、未指派、各種分隔字元都不算，只有一般空白例外。</summary>
        public static bool IsPrintable(int cp)
        {
            if (cp == 0x20) return true;
            switch (Category(cp))
            {
                case UnicodeCategory.Control:
                case UnicodeCategory.Format:
                case UnicodeCategory.Surrogate:
                case UnicodeCategory.PrivateUse:
                case UnicodeCategory.OtherNotAssigned:
                case UnicodeCategory.LineSeparator:
                case UnicodeCategory.ParagraphSeparator:
                case UnicodeCategory.SpaceSeparator:
                    return false;
                default:
                    return true;
            }
        }

        /// <summary>Python str.isspace()（也就是 str.strip() 會去掉的字）。</summary>
        public static bool IsSpace(int cp)
        {
            if (cp >= 0x09 && cp <= 0x0D) return true;
            if (cp >= 0x1C && cp <= 0x20) return true;
            if (cp == 0x85) return true;
            switch (Category(cp))
            {
                case UnicodeCategory.SpaceSeparator:
                case UnicodeCategory.LineSeparator:
                case UnicodeCategory.ParagraphSeparator:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Python 正規式的 \s 比 .NET 的多了 U+001C–U+001F。寫正規式時用這個代替 \s。</summary>
        public const string RegexSpace = @"[\s\x1C-\x1F]";

        // ---------------- 讀檔 ----------------

        /// <summary>
        /// bytes.decode('utf-8', 'ignore')：解不開的位元組略過，其餘照解。
        /// 不去 BOM（BOM 會解成 U+FEFF，後面的 isprintable 會把它濾掉）。
        /// </summary>
        public static string DecodeUtf8Ignore(byte[] b, int start, out bool hadErrors)
        {
            hadErrors = false;
            var sb = new StringBuilder(b.Length);
            int i = start;
            int n = b.Length;
            while (i < n)
            {
                int b0 = b[i];
                if (b0 < 0x80)
                {
                    sb.Append((char)b0);
                    i++;
                    continue;
                }

                int need;
                int cp;
                int lo = 0x80, hi = 0xBF; // 第二個位元組的合法範圍
                if (b0 >= 0xC2 && b0 <= 0xDF) { need = 1; cp = b0 & 0x1F; }
                else if (b0 >= 0xE0 && b0 <= 0xEF)
                {
                    need = 2; cp = b0 & 0x0F;
                    if (b0 == 0xE0) lo = 0xA0;
                    else if (b0 == 0xED) hi = 0x9F;
                }
                else if (b0 >= 0xF0 && b0 <= 0xF4)
                {
                    need = 3; cp = b0 & 0x07;
                    if (b0 == 0xF0) lo = 0x90;
                    else if (b0 == 0xF4) hi = 0x8F;
                }
                else
                {
                    // 80–C1、F5–FF 不能當開頭
                    hadErrors = true;
                    i++;
                    continue;
                }

                bool ok = true;
                for (int k = 1; k <= need; k++)
                {
                    if (i + k >= n) { ok = false; break; }
                    int bk = b[i + k];
                    int min = k == 1 ? lo : 0x80;
                    int max = k == 1 ? hi : 0xBF;
                    if (bk < min || bk > max) { ok = false; break; }
                    cp = (cp << 6) | (bk & 0x3F);
                }

                if (!ok)
                {
                    // Python 只丟掉「最長合法前綴」，後面那個打斷序列的位元組要重新當開頭看。
                    // 前綴裡的延續位元組本來就不能當開頭，所以只跳過開頭這一個，結果相同。
                    hadErrors = true;
                    i++;
                    continue;
                }

                if (cp >= 0x10000) sb.Append(char.ConvertFromUtf32(cp));
                else sb.Append((char)cp);
                i += need + 1;
            }
            return sb.ToString();
        }

        /// <summary>
        /// open(path, encoding='utf-8-sig', errors='ignore').read()：去掉開頭的 BOM、解不開的位元組略過，
        /// 再照文字模式把 \r\n 與單獨的 \r 換成 \n。
        /// </summary>
        public static string ReadTextFile(string path, out bool hadErrors)
        {
            byte[] b = File.ReadAllBytes(path);
            int start = b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF ? 3 : 0;
            string s = DecodeUtf8Ignore(b, start, out hadErrors);
            return TranslateNewlines(s);
        }

        public static string TranslateNewlines(string s)
        {
            if (s.IndexOf('\r') < 0) return s;
            return s.Replace("\r\n", "\n").Replace('\r', '\n');
        }

        // ---------------- JSON 字串 ----------------

        /// <summary>
        /// json.loads('"' + body + '"')（預設 strict）。成功回傳解出來的碼位；body 含控制字元或跳脫寫錯時回傳 null，
        /// 呼叫端照 Python 的寫法改用原字串。
        /// </summary>
        public static List<int> TryJsonString(string body)
        {
            // 跟 Python 一樣把引號包回去，邊界條件（例如代理字元對後面至少還要有一個字）才會一致
            string s = "\"" + body + "\"";
            int len = s.Length;
            int end = 1;
            var result = new List<int>(body.Length);

            while (true)
            {
                if (end >= len) return null; // 沒有結尾引號
                char c = s[end];
                if (c == '"') { end++; break; }
                if (c < 0x20) return null; // strict：字串裡不能有控制字元
                if (c != '\\')
                {
                    if (char.IsHighSurrogate(c) && end + 1 < len && char.IsLowSurrogate(s[end + 1]))
                    {
                        result.Add(char.ConvertToUtf32(c, s[end + 1]));
                        end += 2;
                    }
                    else
                    {
                        result.Add(c);
                        end++;
                    }
                    continue;
                }

                end++;
                if (end >= len) return null;
                c = s[end];
                if (c != 'u')
                {
                    int ch;
                    switch (c)
                    {
                        case '"': ch = '"'; break;
                        case '\\': ch = '\\'; break;
                        case '/': ch = '/'; break;
                        case 'b': ch = '\b'; break;
                        case 'f': ch = '\f'; break;
                        case 'n': ch = '\n'; break;
                        case 'r': ch = '\r'; break;
                        case 't': ch = '\t'; break;
                        default: return null;
                    }
                    result.Add(ch);
                    end++;
                    continue;
                }

                // \uXXXX
                end++;
                int next = end;
                end = next + 4;
                if (end >= len) return null;
                int uni = 0;
                for (; next < end; next++)
                {
                    int d = HexValue(s[next]);
                    if (d < 0) return null;
                    uni = (uni << 4) | d;
                }

                if (uni >= 0xD800 && uni <= 0xDBFF && end + 6 < len && s[end] == '\\' && s[end + 1] == 'u')
                {
                    int uni2 = 0;
                    for (int k = end + 2; k < end + 6; k++)
                    {
                        int d = HexValue(s[k]);
                        if (d < 0) return null;
                        uni2 = (uni2 << 4) | d;
                    }
                    if (uni2 >= 0xDC00 && uni2 <= 0xDFFF)
                    {
                        uni = 0x10000 + ((uni - 0xD800) << 10) + (uni2 - 0xDC00);
                        end += 6;
                    }
                }
                result.Add(uni);
            }

            // body 裡不會有沒跳脫的引號（呼叫端的正規式保證），結尾引號後面不應該還有東西
            return end == len ? result : null;
        }

        private static int HexValue(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            return -1;
        }

        // ---------------- glob ----------------

        private static bool CaseInsensitiveFs => Path.DirectorySeparatorChar == '\\';

        /// <summary>
        /// glob.glob(root/pattern, recursive=True)，回傳相對 root、斜線用 / 的路徑（順序不保證）。
        /// * ? [..] 是萬用字元；** 代表零到多層資料夾。萬用字元不比對 . 開頭的名稱（除非樣式本身以 . 開頭），
        /// ** 也不會走進 . 開頭的資料夾。Windows 上不分大小寫。
        /// </summary>
        public static List<string> Glob(string root, string pattern)
        {
            var results = new List<string>();
            if (string.IsNullOrWhiteSpace(pattern)) return results;
            string[] parts = pattern.Replace('\\', '/').Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return results;
            GlobStep(root, "", parts, 0, results);
            return results;
        }

        private static bool HasMagic(string s) => s.IndexOfAny(new[] { '*', '?', '[' }) >= 0;

        private static void GlobStep(string root, string rel, string[] parts, int index, List<string> results)
        {
            string dirAbs = rel.Length == 0 ? root : Path.Combine(root, rel);
            string part = parts[index];
            bool last = index == parts.Length - 1;

            if (part == "**")
            {
                if (last)
                {
                    // 結尾的 **：這個資料夾底下所有東西
                    foreach (string sub in WalkRecursive(root, rel, includeFiles: true))
                        results.Add(sub);
                    return;
                }
                // 零層
                GlobStep(root, rel, parts, index + 1, results);
                foreach (string sub in WalkRecursive(root, rel, includeFiles: false))
                    GlobStep(root, sub, parts, index + 1, results);
                return;
            }

            if (!HasMagic(part))
            {
                string childRel = rel.Length == 0 ? part : rel + "/" + part;
                string childAbs = Path.Combine(root, childRel);
                if (last)
                {
                    if (File.Exists(childAbs) || Directory.Exists(childAbs)) results.Add(ActualCase(root, rel, part));
                }
                else if (Directory.Exists(childAbs))
                {
                    GlobStep(root, ActualCase(root, rel, part), parts, index + 1, results);
                }
                return;
            }

            if (!Directory.Exists(dirAbs)) return;
            Regex re = FnmatchRegex(part);
            bool allowHidden = part.StartsWith(".", StringComparison.Ordinal);
            IEnumerable<string> entries;
            try
            {
                entries = last ? Directory.EnumerateFileSystemEntries(dirAbs) : Directory.EnumerateDirectories(dirAbs);
            }
            catch (IOException) { return; }
            catch (UnauthorizedAccessException) { return; }

            foreach (string entry in entries)
            {
                string name = Path.GetFileName(entry);
                if (!allowHidden && name.StartsWith(".", StringComparison.Ordinal)) continue;
                if (!re.IsMatch(name)) continue;
                string childRel = rel.Length == 0 ? name : rel + "/" + name;
                if (last) results.Add(childRel);
                else GlobStep(root, childRel, parts, index + 1, results);
            }
        }

        private static IEnumerable<string> WalkRecursive(string root, string rel, bool includeFiles)
        {
            var stack = new Stack<string>();
            stack.Push(rel);
            while (stack.Count > 0)
            {
                string cur = stack.Pop();
                string abs = cur.Length == 0 ? root : Path.Combine(root, cur);
                string[] dirs, files;
                try
                {
                    dirs = Directory.GetDirectories(abs);
                    files = includeFiles ? Directory.GetFiles(abs) : Array.Empty<string>();
                }
                catch (IOException) { continue; }
                catch (UnauthorizedAccessException) { continue; }

                foreach (string f in files)
                {
                    string name = Path.GetFileName(f);
                    if (name.StartsWith(".", StringComparison.Ordinal)) continue;
                    yield return cur.Length == 0 ? name : cur + "/" + name;
                }
                foreach (string d in dirs)
                {
                    string name = Path.GetFileName(d);
                    if (name.StartsWith(".", StringComparison.Ordinal)) continue;
                    string sub = cur.Length == 0 ? name : cur + "/" + name;
                    yield return sub;
                    stack.Push(sub);
                }
            }
        }

        /// <summary>樣式裡寫死的名稱，換成磁碟上實際的大小寫（Windows 不分大小寫，但回報與排除比對要用實際名稱）。</summary>
        private static string ActualCase(string root, string rel, string name)
        {
            string dirAbs = rel.Length == 0 ? root : Path.Combine(root, rel);
            string actual = name;
            try
            {
                foreach (string e in Directory.EnumerateFileSystemEntries(dirAbs, name))
                {
                    actual = Path.GetFileName(e);
                    break;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return rel.Length == 0 ? actual : rel + "/" + actual;
        }

        /// <summary>fnmatch.translate：* ? [seq] [!seq]。</summary>
        public static Regex FnmatchRegex(string pat)
        {
            var sb = new StringBuilder("^");
            int i = 0, n = pat.Length;
            while (i < n)
            {
                char c = pat[i++];
                if (c == '*')
                {
                    while (i < n && pat[i] == '*') i++;
                    sb.Append(".*");
                }
                else if (c == '?')
                {
                    sb.Append('.');
                }
                else if (c == '[')
                {
                    int j = i;
                    if (j < n && pat[j] == '!') j++;
                    if (j < n && pat[j] == ']') j++;
                    while (j < n && pat[j] != ']') j++;
                    if (j >= n)
                    {
                        sb.Append("\\[");
                    }
                    else
                    {
                        string stuff = pat.Substring(i, j - i).Replace("\\", "\\\\");
                        i = j + 1;
                        if (stuff.StartsWith("!", StringComparison.Ordinal)) stuff = "^" + stuff.Substring(1);
                        else if (stuff.StartsWith("^", StringComparison.Ordinal)) stuff = "\\" + stuff;
                        sb.Append('[').Append(stuff).Append(']');
                    }
                }
                else
                {
                    sb.Append(Regex.Escape(c.ToString()));
                }
            }
            sb.Append("$");
            var opts = RegexOptions.Singleline | RegexOptions.CultureInvariant;
            if (CaseInsensitiveFs) opts |= RegexOptions.IgnoreCase;
            return new Regex(sb.ToString(), opts);
        }

        /// <summary>依碼位排序（Python 的字串比較），不是 UTF-16 順序。</summary>
        public static int CompareCodePoints(string a, string b)
        {
            using (var ea = CodePoints(a).GetEnumerator())
            using (var eb = CodePoints(b).GetEnumerator())
            {
                while (true)
                {
                    bool ha = ea.MoveNext(), hb = eb.MoveNext();
                    if (!ha || !hb) return ha == hb ? 0 : (ha ? 1 : -1);
                    int d = ea.Current.CompareTo(eb.Current);
                    if (d != 0) return d;
                }
            }
        }

        // ---------------- JSON 輸出 ----------------

        /// <summary>
        /// json.dump(obj, f, ensure_ascii=False, indent=1) 的輸出格式；f 以文字模式開，換行是 Environment.NewLine。
        /// 支援 string、int、long、bool、null、有序字典（List&lt;KeyValuePair&lt;string, object&gt;&gt;）。
        /// </summary>
        public static string ToPyJson(object value)
        {
            var sb = new StringBuilder();
            WriteJson(sb, value, 0);
            return sb.ToString().Replace("\n", Environment.NewLine);
        }

        private static void WriteJson(StringBuilder sb, object value, int depth)
        {
            switch (value)
            {
                case null: sb.Append("null"); return;
                case bool b: sb.Append(b ? "true" : "false"); return;
                case int i: sb.Append(i.ToString(CultureInfo.InvariantCulture)); return;
                case long l: sb.Append(l.ToString(CultureInfo.InvariantCulture)); return;
                case string s: WriteJsonString(sb, s); return;
                case List<KeyValuePair<string, object>> dict:
                    if (dict.Count == 0) { sb.Append("{}"); return; }
                    sb.Append('{');
                    for (int k = 0; k < dict.Count; k++)
                    {
                        if (k > 0) sb.Append(',');
                        sb.Append('\n').Append(' ', depth + 1);
                        WriteJsonString(sb, dict[k].Key);
                        sb.Append(": ");
                        WriteJson(sb, dict[k].Value, depth + 1);
                    }
                    sb.Append('\n').Append(' ', depth).Append('}');
                    return;
                default:
                    throw new ArgumentException("不支援的 JSON 型別：" + value.GetType());
            }
        }

        private static void WriteJsonString(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }
    }
}
