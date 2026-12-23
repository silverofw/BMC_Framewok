using System;
using System.Collections.Generic;
using System.IO;

namespace BMC.Build.Editor
{
    /// <summary>
    /// 讀字型（.otf／.ttf）的 cmap，回傳「這套字型有哪些碼位」。挑表的順序與解碼規則照 fontTools 的 getBestCmap：
    /// (3,10) (0,6) (0,4) (3,1) (0,3) (0,2) (0,1) (0,0)，每一組取第一個符合的子表；對到字形 0（.notdef）的碼位不算。
    /// 支援格式 0、4、6、10、12、13；字型集合（.ttc）不支援。只讀檔頭與 cmap 表，不會把整個字型讀進記憶體。
    /// </summary>
    internal static class FontCmapReader
    {
        private static readonly int[][] Preferences =
        {
            new[] { 3, 10 }, new[] { 0, 6 }, new[] { 0, 4 }, new[] { 3, 1 },
            new[] { 0, 3 }, new[] { 0, 2 }, new[] { 0, 1 }, new[] { 0, 0 },
        };

        public static HashSet<int> ReadCodePoints(string path)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                byte[] head = ReadAt(fs, 0, 12);
                uint version = U32(head, 0);
                if (version == 0x74746366) throw new InvalidDataException("不支援字型集合（.ttc）：" + path);
                if (version != 0x00010000 && version != 0x4F54544F && version != 0x74727565 && version != 0x74797031)
                    throw new InvalidDataException("看不懂的字型檔：" + path);

                int numTables = U16(head, 4);
                byte[] dir = ReadAt(fs, 12, numTables * 16);
                long cmapOffset = -1, cmapLength = 0;
                for (int i = 0; i < numTables; i++)
                {
                    int p = i * 16;
                    if (dir[p] == 'c' && dir[p + 1] == 'm' && dir[p + 2] == 'a' && dir[p + 3] == 'p')
                    {
                        cmapOffset = U32(dir, p + 8);
                        cmapLength = U32(dir, p + 12);
                        break;
                    }
                }
                if (cmapOffset < 0) throw new InvalidDataException("字型沒有 cmap 表：" + path);

                long available = Math.Max(0, Math.Min(cmapLength, fs.Length - cmapOffset));
                byte[] cmap = ReadAt(fs, cmapOffset, (int)available);
                return ParseCmap(cmap, path);
            }
        }

        private static HashSet<int> ParseCmap(byte[] data, string path)
        {
            int numSub = U16(data, 2);
            var subs = new List<(int plat, int enc, int offset, int length, int format)>();
            for (int i = 0; i < numSub; i++)
            {
                int p = 4 + i * 8;
                int plat = U16(data, p);
                int enc = U16(data, p + 2);
                int offset = checked((int)U32(data, p + 4));
                int format = U16(data, offset);
                long length;
                if (format == 8 || format == 10 || format == 12 || format == 13) length = U32(data, offset + 4);
                else if (format == 14) length = U32(data, offset + 2);
                else length = U16(data, offset + 2);
                if (length == 0) continue; // fontTools 也是略過
                subs.Add((plat, enc, offset, (int)Math.Min(length, data.Length - offset), format));
            }

            foreach (int[] pref in Preferences)
            {
                foreach (var s in subs)
                {
                    if (s.plat != pref[0] || s.enc != pref[1]) continue;
                    return Decode(data, s.offset, s.length, s.format, path);
                }
            }
            throw new InvalidDataException("字型沒有 Unicode cmap 子表：" + path);
        }

        private static HashSet<int> Decode(byte[] d, int o, int length, int format, string path)
        {
            var set = new HashSet<int>();
            int end = o + length;
            switch (format)
            {
                case 0:
                    for (int c = 0; c < 256 && o + 6 + c < end; c++)
                        if (d[o + 6 + c] != 0) set.Add(c);
                    return set;

                case 4:
                {
                    int segCount = U16(d, o + 6) / 2;
                    int endCodes = o + 14;
                    int startCodes = endCodes + segCount * 2 + 2;
                    int deltas = startCodes + segCount * 2;
                    int rangeOffsets = deltas + segCount * 2;
                    int glyphArray = rangeOffsets + segCount * 2;
                    int glyphArrayLen = Math.Max(0, (end - glyphArray) / 2);
                    for (int i = 0; i < segCount - 1; i++) // 最後一段（0xFFFF）不算，fontTools 也是
                    {
                        int endCode = U16(d, endCodes + i * 2);
                        int start = U16(d, startCodes + i * 2);
                        int delta = U16(d, deltas + i * 2);
                        int rangeOffset = U16(d, rangeOffsets + i * 2);
                        int partial = rangeOffset / 2 - start + i - segCount;
                        for (int c = start; c <= endCode; c++)
                        {
                            int gid;
                            if (rangeOffset == 0)
                            {
                                gid = (c + delta) & 0xFFFF;
                            }
                            else
                            {
                                int index = c + partial;
                                if (index < 0 || index >= glyphArrayLen)
                                    throw new InvalidDataException("cmap 格式 4 的字形索引超出範圍：" + path);
                                int g = U16(d, glyphArray + index * 2);
                                gid = g != 0 ? (g + delta) & 0xFFFF : 0;
                            }
                            if (gid != 0) set.Add(c);
                        }
                    }
                    return set;
                }

                case 6:
                case 10:
                {
                    bool wide = format == 10;
                    long first = wide ? U32(d, o + 12) : U16(d, o + 6);
                    long count = wide ? U32(d, o + 16) : U16(d, o + 8);
                    int arr = o + (wide ? 20 : 10);
                    long avail = Math.Max(0, (end - arr) / 2);
                    count = Math.Min(count, avail);
                    for (long k = 0; k < count; k++)
                        if (U16(d, arr + (int)k * 2) != 0) set.Add((int)(first + k));
                    return set;
                }

                case 12:
                case 13:
                {
                    long nGroups = U32(d, o + 12);
                    if (o + 16 + nGroups * 12 > end) throw new InvalidDataException("cmap 格式 " + format + " 被截斷：" + path);
                    long lastEnd = 0;
                    for (long gi = 0; gi < nGroups; gi++)
                    {
                        int p = o + 16 + (int)gi * 12;
                        long start = U32(d, p);
                        long endCode = U32(d, p + 4);
                        long glyph = U32(d, p + 8);
                        if (endCode > 0x10FFFF) endCode = 0x10FFFF;
                        if (start > endCode || start < lastEnd) continue;
                        lastEnd = endCode;
                        if (glyph == 0)
                        {
                            if (format == 13) continue; // 整組都對到 .notdef
                            start++;                    // 格式 12 只有第一個碼位對到 .notdef
                        }
                        for (long c = start; c <= endCode; c++) set.Add((int)c);
                    }
                    return set;
                }

                default:
                    throw new InvalidDataException("不支援的 cmap 子表格式 " + format + "：" + path);
            }
        }

        private static byte[] ReadAt(FileStream fs, long offset, int count)
        {
            var buf = new byte[count];
            fs.Seek(offset, SeekOrigin.Begin);
            int read = 0;
            while (read < count)
            {
                int n = fs.Read(buf, read, count - read);
                if (n <= 0) throw new EndOfStreamException("字型檔被截斷：" + fs.Name);
                read += n;
            }
            return buf;
        }

        private static int U16(byte[] b, int p) => (b[p] << 8) | b[p + 1];

        private static uint U32(byte[] b, int p) =>
            ((uint)b[p] << 24) | ((uint)b[p + 1] << 16) | ((uint)b[p + 2] << 8) | b[p + 3];
    }
}
