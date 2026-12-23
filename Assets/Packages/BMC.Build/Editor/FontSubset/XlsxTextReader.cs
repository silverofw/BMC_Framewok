using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace BMC.Build.Editor
{
    /// <summary>
    /// 只為了收字而讀 xlsx：每張工作表逐列回傳「每格是不是字串、字串內容」。
    /// 規則照 openpyxl 的 load_workbook(read_only=True, data_only=True) + iter_rows(values_only=True)：
    /// <list type="bullet">
    /// <item>&lt;dimension ref&gt; 決定最大欄與最大列（超過的列不讀、超過的欄丟掉）；沒有 dimension 時每列寬度＝最後一格的欄。</item>
    /// <item>從第 1 列開始補空列，所以回傳的第 0 列一定是第 1 列。</item>
    /// <item>格的欄號看 r 屬性，沒有就接著前一格往後數（每列重數）。</item>
    /// <item>字串：t="s"（共用字串）、"str"、"e"、"inlineStr" 與其他不認得的型別；數字、布林、日期不算字串；&lt;v&gt; 空白算沒有值。</item>
    /// <item>共用字串＝&lt;t&gt;＋各 &lt;r&gt;/&lt;t&gt;（不含注音 rPh），再去掉 "x005F_"；內嵌字串不做這一步。</item>
    /// <item>只讀一般工作表，圖表工作表略過。公式不算，用存檔時的結果。</item>
    /// </list>
    /// 只用 System.IO.Compression 與 XmlReader，不碰 Unity API。
    /// </summary>
    internal static class XlsxTextReader
    {
        private static readonly XmlReaderSettings ReaderSettings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Ignore,
            IgnoreWhitespace = false,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            CloseInput = false,
        };

        /// <summary>每張工作表一份列清單；每列是字串陣列，非字串的格是 null。</summary>
        public static List<List<string[]>> ReadSheets(string path)
        {
            var sheets = new List<List<string[]>>();
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                string workbookPath = FindWorkbookPart(zip);
                if (workbookPath == null) throw new InvalidDataException("找不到 workbook：" + path);

                Dictionary<string, Rel> wbRels = ReadRels(zip, RelsPathFor(workbookPath), DirectoryOf(workbookPath));

                string sharedPath = null;
                foreach (var rel in wbRels.Values)
                {
                    if (rel.Type.EndsWith("/sharedStrings", StringComparison.Ordinal)) { sharedPath = rel.Target; break; }
                }
                if (sharedPath == null && GetEntry(zip, "xl/sharedStrings.xml") != null) sharedPath = "xl/sharedStrings.xml";
                List<string> shared = sharedPath != null ? ReadSharedStrings(zip, sharedPath) : new List<string>();

                foreach (string relId in ReadSheetRelIds(zip, workbookPath))
                {
                    if (relId == null || !wbRels.TryGetValue(relId, out Rel rel)) continue;
                    if (rel.Type.IndexOf("chartsheet", StringComparison.Ordinal) >= 0) continue;
                    ZipArchiveEntry entry = GetEntry(zip, rel.Target);
                    if (entry == null) continue;
                    sheets.Add(ReadSheet(entry, shared));
                }
            }
            return sheets;
        }

        // ---------------- 套件結構 ----------------

        private struct Rel
        {
            public string Type;
            public string Target;
        }

        private static ZipArchiveEntry GetEntry(ZipArchive zip, string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            ZipArchiveEntry e = zip.GetEntry(name);
            if (e != null) return e;
            foreach (ZipArchiveEntry x in zip.Entries)
            {
                if (string.Equals(x.FullName, name, StringComparison.OrdinalIgnoreCase)) return x;
            }
            return null;
        }

        private static string DirectoryOf(string part)
        {
            int i = part.LastIndexOf('/');
            return i < 0 ? "" : part.Substring(0, i);
        }

        private static string RelsPathFor(string part)
        {
            string dir = DirectoryOf(part);
            string file = part.Substring(dir.Length == 0 ? 0 : dir.Length + 1);
            return (dir.Length == 0 ? "" : dir + "/") + "_rels/" + file + ".rels";
        }

        private static string ResolveTarget(string baseDir, string target)
        {
            if (string.IsNullOrEmpty(target)) return null;
            target = target.Replace('\\', '/');
            string combined = target.StartsWith("/", StringComparison.Ordinal)
                ? target.Substring(1)
                : (baseDir.Length == 0 ? target : baseDir + "/" + target);
            var parts = new List<string>();
            foreach (string p in combined.Split('/'))
            {
                if (p.Length == 0 || p == ".") continue;
                if (p == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); continue; }
                parts.Add(p);
            }
            return string.Join("/", parts);
        }

        private static string FindWorkbookPart(ZipArchive zip)
        {
            foreach (var rel in ReadRels(zip, "_rels/.rels", "").Values)
            {
                if (rel.Type.EndsWith("/officeDocument", StringComparison.Ordinal)) return rel.Target;
            }
            return GetEntry(zip, "xl/workbook.xml") != null ? "xl/workbook.xml" : null;
        }

        private static Dictionary<string, Rel> ReadRels(ZipArchive zip, string relsPath, string baseDir)
        {
            var rels = new Dictionary<string, Rel>(StringComparer.Ordinal);
            ZipArchiveEntry entry = GetEntry(zip, relsPath);
            if (entry == null) return rels;
            using (Stream s = entry.Open())
            using (XmlReader r = XmlReader.Create(s, ReaderSettings))
            {
                while (r.Read())
                {
                    if (r.NodeType != XmlNodeType.Element || r.LocalName != "Relationship") continue;
                    string id = r.GetAttribute("Id");
                    if (id == null) continue;
                    string mode = r.GetAttribute("TargetMode");
                    string target = r.GetAttribute("Target");
                    rels[id] = new Rel
                    {
                        Type = r.GetAttribute("Type") ?? "",
                        Target = string.Equals(mode, "External", StringComparison.OrdinalIgnoreCase)
                            ? null
                            : ResolveTarget(baseDir, target),
                    };
                }
            }
            return rels;
        }

        private static List<string> ReadSheetRelIds(ZipArchive zip, string workbookPath)
        {
            var ids = new List<string>();
            ZipArchiveEntry entry = GetEntry(zip, workbookPath);
            if (entry == null) return ids;
            using (Stream s = entry.Open())
            using (XmlReader r = XmlReader.Create(s, ReaderSettings))
            {
                while (r.Read())
                {
                    if (r.NodeType != XmlNodeType.Element || r.LocalName != "sheet") continue;
                    string id = null;
                    if (r.MoveToFirstAttribute())
                    {
                        do
                        {
                            if (r.LocalName == "id" && r.NamespaceURI.EndsWith("/relationships", StringComparison.Ordinal))
                                id = r.Value;
                        } while (r.MoveToNextAttribute());
                        r.MoveToElement();
                    }
                    ids.Add(string.IsNullOrEmpty(id) ? null : id);
                }
            }
            return ids;
        }

        // ---------------- 文字 ----------------

        /// <summary>
        /// 讀 si／is 元素的內容（Text.content）：直屬 &lt;t&gt;（多個時最後一個算）＋每個直屬 &lt;r&gt; 裡的 &lt;t&gt;。
        /// 呼叫時 reader 停在 si／is 的開始標籤上，回來時停在它的結束標籤上。
        /// </summary>
        private static string ReadRichText(XmlReader r)
        {
            if (r.IsEmptyElement) return "";
            int depth = r.Depth;
            string plain = null;
            var runs = new StringBuilder();
            while (r.Read())
            {
                if (r.NodeType == XmlNodeType.EndElement && r.Depth == depth) break;
                if (r.NodeType != XmlNodeType.Element) continue;
                if (r.Depth == depth + 1 && r.LocalName == "t")
                {
                    plain = ReadElementText(r);
                }
                else if (r.Depth == depth + 1 && r.LocalName == "r")
                {
                    if (r.IsEmptyElement) continue;
                    int rDepth = r.Depth;
                    string runText = null;
                    while (r.Read())
                    {
                        if (r.NodeType == XmlNodeType.EndElement && r.Depth == rDepth) break;
                        if (r.NodeType == XmlNodeType.Element && r.Depth == rDepth + 1 && r.LocalName == "t")
                            runText = ReadElementText(r);
                        else if (r.NodeType == XmlNodeType.Element && !r.IsEmptyElement)
                            SkipToEnd(r);
                    }
                    if (runText != null) runs.Append(runText);
                }
                else if (!r.IsEmptyElement)
                {
                    SkipToEnd(r); // rPh、phoneticPr 之類
                }
            }
            return (plain ?? "") + runs;
        }

        /// <summary>元素直屬的文字（ElementTree 的 .text 只到第一個子元素為止；t、v 本來就沒有子元素）。空元素回傳 null。</summary>
        private static string ReadElementText(XmlReader r)
        {
            if (r.IsEmptyElement) return null;
            int depth = r.Depth;
            StringBuilder sb = null;
            bool sawChild = false;
            while (r.Read())
            {
                if (r.NodeType == XmlNodeType.EndElement && r.Depth == depth) break;
                switch (r.NodeType)
                {
                    case XmlNodeType.Text:
                    case XmlNodeType.CDATA:
                    case XmlNodeType.Whitespace:
                    case XmlNodeType.SignificantWhitespace:
                        if (!sawChild) (sb ?? (sb = new StringBuilder())).Append(r.Value);
                        break;
                    case XmlNodeType.Element:
                        sawChild = true;
                        if (!r.IsEmptyElement) SkipToEnd(r);
                        break;
                }
            }
            return sb?.ToString();
        }

        private static void SkipToEnd(XmlReader r)
        {
            int depth = r.Depth;
            while (r.Read())
            {
                if (r.NodeType == XmlNodeType.EndElement && r.Depth == depth) return;
            }
        }

        private static List<string> ReadSharedStrings(ZipArchive zip, string path)
        {
            var list = new List<string>();
            ZipArchiveEntry entry = GetEntry(zip, path);
            if (entry == null) return list;
            using (Stream s = entry.Open())
            using (XmlReader r = XmlReader.Create(s, ReaderSettings))
            {
                while (r.Read())
                {
                    if (r.NodeType == XmlNodeType.Element && r.LocalName == "si")
                        list.Add(ReadRichText(r).Replace("x005F_", ""));
                }
            }
            return list;
        }

        // ---------------- 工作表 ----------------

        private static readonly Regex RangeRe = new Regex(
            @"^\$?([A-Za-z]{1,3})?\$?(\d+)?(?::\$?([A-Za-z]{1,3})?\$?(\d+)?)?$",
            RegexOptions.CultureInvariant);

        private static int ColumnIndex(string letters)
        {
            int col = 0;
            foreach (char ch in letters.ToUpperInvariant()) col = col * 26 + (ch - 'A' + 1);
            return col;
        }

        /// <summary>openpyxl range_boundaries 的最大欄、最大列（沒有的部分回傳 null）。</summary>
        private static bool TryParseDimension(string dim, out int? maxCol, out int? maxRow)
        {
            maxCol = null;
            maxRow = null;
            if (string.IsNullOrEmpty(dim)) return false;
            Match m = RangeRe.Match(dim);
            if (!m.Success) return false;
            string c1 = m.Groups[1].Success ? m.Groups[1].Value : null;
            string r1 = m.Groups[2].Success ? m.Groups[2].Value : null;
            string c2 = m.Groups[3].Success ? m.Groups[3].Value : null;
            string r2 = m.Groups[4].Success ? m.Groups[4].Value : null;
            if (c1 == null && r1 == null) return false;
            string mc = c2 ?? c1;
            string mr = r2 ?? r1;
            if (mc != null) maxCol = ColumnIndex(mc);
            if (mr != null) maxRow = int.Parse(mr, CultureInfo.InvariantCulture);
            return true;
        }

        private static int ParseRowNumber(string s)
        {
            if (int.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v)) return v;
            double d = double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
            if (Math.Abs(d - Math.Round(d)) > 0) throw new InvalidDataException(s + " 不是合法的列號");
            return (int)d;
        }

        private static readonly Regex CoordRe = new Regex(@"^\$?([A-Za-z]{1,3})\$?(\d+)$", RegexOptions.CultureInvariant);

        private struct CellValue
        {
            public int Column;
            public string Text; // 不是字串時為 null
        }

        private static List<string[]> ReadSheet(ZipArchiveEntry entry, List<string> shared)
        {
            int? maxCol = null, maxRow = null;
            using (Stream s = entry.Open())
            using (XmlReader r = XmlReader.Create(s, ReaderSettings))
            {
                while (r.Read())
                {
                    if (r.NodeType != XmlNodeType.Element) continue;
                    if (r.LocalName == "dimension")
                    {
                        TryParseDimension(r.GetAttribute("ref"), out maxCol, out maxRow);
                        break;
                    }
                    if (r.LocalName == "sheetData") break;
                }
            }

            var rows = new List<string[]>();
            string[] emptyRow = maxCol.HasValue ? new string[maxCol.Value] : Array.Empty<string>();
            int counter = 1;
            int idx = 1;
            bool broke = false;

            using (Stream s = entry.Open())
            using (XmlReader r = XmlReader.Create(s, ReaderSettings))
            {
                int rowCounter = 0;
                while (r.Read())
                {
                    if (r.NodeType != XmlNodeType.Element || r.LocalName != "row") continue;

                    string rAttr = r.GetAttribute("r");
                    rowCounter = rAttr != null ? ParseRowNumber(rAttr) : rowCounter + 1;
                    List<CellValue> cells = ReadRowCells(r, shared);
                    idx = rowCounter;

                    if (maxRow.HasValue && idx > maxRow.Value) { broke = true; break; }
                    for (; counter < idx; counter++) rows.Add(emptyRow);
                    if (counter <= idx)
                    {
                        rows.Add(BuildRow(cells, maxCol));
                        counter++;
                    }
                }
            }

            if (broke && maxRow.HasValue && maxRow.Value < idx)
            {
                for (; counter <= maxRow.Value; counter++) rows.Add(emptyRow);
            }
            return rows;
        }

        private static string[] BuildRow(List<CellValue> cells, int? maxCol)
        {
            if (cells.Count == 0 && !maxCol.HasValue) return Array.Empty<string>();
            int width = maxCol ?? cells[cells.Count - 1].Column;
            if (width <= 0) return Array.Empty<string>();
            var row = new string[width];
            foreach (CellValue c in cells)
            {
                if (c.Column >= 1 && c.Column <= width) row[c.Column - 1] = c.Text;
            }
            return row;
        }

        /// <summary>reader 停在 row 開始標籤上；讀完停在 row 結束標籤上。row 底下每個子元素都當一格（openpyxl 也是）。</summary>
        private static List<CellValue> ReadRowCells(XmlReader r, List<string> shared)
        {
            var cells = new List<CellValue>();
            if (r.IsEmptyElement) return cells;
            int depth = r.Depth;
            int colCounter = 0;
            while (r.Read())
            {
                if (r.NodeType == XmlNodeType.EndElement && r.Depth == depth) break;
                if (r.NodeType != XmlNodeType.Element || r.Depth != depth + 1) continue;

                string type = r.GetAttribute("t") ?? "n";
                string coord = r.GetAttribute("r");
                if (!string.IsNullOrEmpty(coord))
                {
                    Match m = CoordRe.Match(coord);
                    if (!m.Success) throw new InvalidDataException("無法解析儲存格位置：" + coord);
                    colCounter = ColumnIndex(m.Groups[1].Value);
                }
                else
                {
                    colCounter++;
                }

                string v = null;
                string inline = null;
                bool hasInline = false;
                if (!r.IsEmptyElement)
                {
                    int cDepth = r.Depth;
                    bool gotV = false;
                    while (r.Read())
                    {
                        if (r.NodeType == XmlNodeType.EndElement && r.Depth == cDepth) break;
                        if (r.NodeType != XmlNodeType.Element) continue;
                        if (r.Depth == cDepth + 1 && r.LocalName == "v" && !gotV)
                        {
                            gotV = true;
                            v = ReadElementText(r) ?? "";
                        }
                        else if (r.Depth == cDepth + 1 && r.LocalName == "is" && !hasInline)
                        {
                            hasInline = true;
                            inline = ReadRichText(r);
                        }
                        else if (!r.IsEmptyElement)
                        {
                            SkipToEnd(r);
                        }
                    }
                }

                string text = null;
                if (type == "inlineStr")
                {
                    if (hasInline) text = inline;
                }
                else if (!string.IsNullOrEmpty(v))
                {
                    switch (type)
                    {
                        case "n":
                        case "b":
                        case "d":
                            break;
                        case "s":
                            int i = int.Parse(v.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture);
                            if (i < 0 || i >= shared.Count) throw new InvalidDataException("共用字串索引超出範圍：" + v);
                            text = shared[i];
                            break;
                        default: // str、e、其他不認得的型別：照原字串
                            text = v;
                            break;
                    }
                }

                cells.Add(new CellValue { Column = colCounter, Text = text });
            }
            return cells;
        }
    }
}
