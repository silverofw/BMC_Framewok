using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
#if UNITY_6000_7_OR_NEWER
using HybridCLR;
using HybridCLR.Utils;
#else
using HybridCLR.Editor;
using HybridCLR.Editor.Meta;
#endif
using UnityEngine;

namespace BMC.Build.Editor
{
    /// <summary>
    /// 母包基準(BuildBaseline/&lt;profile&gt;/&lt;version&gt;/)裡 AOT/ 以外的檔案：
    ///   - StrippedAOT.bin.gz：母包的完整 HybridCLR 裁剪 AOT 集合中、不在 AOT/ 的那些 dll(兩者合起來＝完整集合)。
    ///     官方 MissingMetadataChecker 要拿完整集合才能檢查熱更碼有沒有用到母包被裁掉的類型／方法。
    ///   - MethodBridgeSignatures.txt：母包 MethodBridge.cpp 的橋接簽名(struct 別名 sN 已展開成型別全名，
    ///     因為別名編號每次 Generate 都可能不同)。熱更碼需要母包沒有的簽名會在執行期崩潰。
    ///   - versions.txt：Unity 版本、HybridCLR 套件版本、libil2cpp 原始碼指紋。任何一個不同，
    ///     現在的 Generate 結果就不能拿來判斷母包，熱更也不保證能跑。
    /// </summary>
    public static class BaselineArtifacts
    {
        public const string StrippedArchiveFile = "StrippedAOT.bin.gz";
        public const string MethodBridgeFile = "MethodBridgeSignatures.txt";
        public const string VersionsFile = "versions.txt";

        public static readonly string[] RequiredFiles = { StrippedArchiveFile, MethodBridgeFile, VersionsFile };

        public static List<string> MissingFiles(string baselineDir) =>
            RequiredFiles.Where(f => !File.Exists(Path.Combine(baselineDir, f))).ToList();

        public static string CurrentMethodBridgePath()
        {
            string inc = Path.Combine(SettingsUtil.GeneratedCppDir, "MethodBridge.inc");
            return File.Exists(inc) ? inc : Path.Combine(SettingsUtil.GeneratedCppDir, "MethodBridge.cpp");
        }

        static string HybridClrPackageDir() =>
            UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(SettingsUtil).Assembly)?.resolvedPath;

        // ---------------------------------------------------------------- 裁剪 AOT 集合

        // 格式：gzip(重複 [BinaryWriter 字串 檔名][int32 長度][內容])。不用 zip：BMC.Build 沒有 csc.rsp，
        // Unity 預設不參考 System.IO.Compression(.FileSystem)；GZipStream 在 System.dll，一定有。

        /// <summary>把 strippedDir 裡不在 archivedNames 的 dll 打包，回傳收進去的檔數。</summary>
        public static int WriteStrippedArchive(string strippedDir, IEnumerable<string> archivedNames, string archivePath)
        {
            var skip = new HashSet<string>(archivedNames, StringComparer.OrdinalIgnoreCase);
            int count = 0;
            using (var gz = new GZipStream(File.Create(archivePath), System.IO.Compression.CompressionLevel.Optimal))
            using (var writer = new BinaryWriter(gz, Encoding.UTF8))
            {
                foreach (var file in Directory.GetFiles(strippedDir, "*.dll").OrderBy(f => f, StringComparer.Ordinal))
                {
                    string name = Path.GetFileName(file);
                    if (skip.Contains(name)) continue;
                    byte[] bytes = File.ReadAllBytes(file);
                    writer.Write(name);
                    writer.Write(bytes.Length);
                    writer.Write(bytes);
                    count++;
                }
            }
            return count;
        }

        public static List<string> ReadStrippedArchiveNames(string archivePath) =>
            ReadStrippedArchive(archivePath).Select(e => e.Key).ToList();

        static IEnumerable<KeyValuePair<string, byte[]>> ReadStrippedArchive(string archivePath)
        {
            using (var gz = new GZipStream(File.OpenRead(archivePath), CompressionMode.Decompress))
            using (var reader = new BinaryReader(gz, Encoding.UTF8))
            {
                while (true)
                {
                    string name;
                    try { name = reader.ReadString(); }
                    catch (EndOfStreamException) { yield break; }
                    int length = reader.ReadInt32();
                    byte[] bytes = reader.ReadBytes(length);
                    if (bytes.Length != length) throw new InvalidDataException($"{archivePath} 損毀：{name} 長度不足");
                    yield return new KeyValuePair<string, byte[]>(name, bytes);
                }
            }
        }

        /// <summary>
        /// 把基準的 AOT/ 與裁剪集合還原到 destDir，再放進 HybridCLR 附的 netstandard facade。
        /// 熱更碼是對 .NET Standard 編譯的，mscorlib／System 的類型大多經由 netstandard 參考；
        /// 沒有 facade 時官方 MissingMetadataChecker 會報 Missing AOT Assembly: netstandard，
        /// 有了它，檢查器會沿著 type forwarder 查到裁剪後的 mscorlib 等組件，這些參考才真的被檢查到。
        /// </summary>
        public static void PrepareCheckDir(string baselineDir, string destDir)
        {
            if (Directory.Exists(destDir)) Directory.Delete(destDir, true);
            Directory.CreateDirectory(destDir);
            foreach (var file in Directory.GetFiles(Path.Combine(baselineDir, "AOT"), "*.dll"))
                File.Copy(file, Path.Combine(destDir, Path.GetFileName(file)), true);
            foreach (var entry in ReadStrippedArchive(Path.Combine(baselineDir, StrippedArchiveFile)))
                File.WriteAllBytes(Path.Combine(destDir, Path.GetFileName(entry.Key)), entry.Value);

            string facade = NetStandardFacadePath();
            if (!File.Exists(facade))
                throw new FileNotFoundException("找不到 HybridCLR 附的 netstandard facade", facade);
            File.Copy(facade, Path.Combine(destDir, "netstandard.dll"), true);
        }

        static string NetStandardFacadePath()
        {
            string packageDir = HybridClrPackageDir();
            return packageDir != null
                ? Path.Combine(packageDir, "Data~", "NetStandard", "netstandard2.1.dll")
                : MetaUtil.ResolveNetStandardAssemblyPath("netstandard2.1");
        }

        // ---------------------------------------------------------------- MethodBridge 簽名

        static readonly Regex TableHeader = new Regex(@"hybridclr::(?:interpreter|interp)::g_(\w+)Stub\[\]", RegexOptions.Compiled);
        static readonly Regex Entry = new Regex("^\\s*\\{\\s*\"([^\"]*)\"\\s*,\\s*(?:\"([^\"]*)\"|.*)\\}", RegexOptions.Compiled);
        static readonly Regex StructAlias = new Regex(@"s(\d+)", RegexOptions.Compiled);

        /// <summary>
        /// 回傳「表名\t簽名」的排序清單(保留重複：反向 P/Invoke 每個簽名預先產生的 wrapper 數量也要夠)。
        /// 簽名裡的 struct 別名 sN 會展開成 {型別全名}。
        /// </summary>
        public static List<string> ParseMethodBridgeSignatures(string methodBridgeCppPath)
        {
            var aliases = new Dictionary<string, string>();
            var entries = new List<KeyValuePair<string, string>>();
            string table = null;
            foreach (var line in File.ReadLines(methodBridgeCppPath))
            {
                var header = TableHeader.Match(line);
                if (header.Success) { table = header.Groups[1].Value; continue; }
                if (table == null) continue;
                if (line.Contains("{nullptr")) { table = null; continue; }
                var m = Entry.Match(line);
                if (!m.Success) continue;
                if (table == "fullName2Signature")
                    aliases[m.Groups[2].Value] = m.Groups[1].Value;
                else
                    entries.Add(new KeyValuePair<string, string>(table, m.Groups[1].Value));
            }

            string Expand(string sig, int depth) => depth > 8 ? sig : StructAlias.Replace(sig, a =>
                aliases.TryGetValue(a.Value, out var full) ? "{" + Expand(full, depth + 1) + "}" : a.Value);

            return entries.Select(e => e.Key + "\t" + Expand(e.Value, 0)).OrderBy(s => s, StringComparer.Ordinal).ToList();
        }

        /// <summary>current 有但 baseline 沒有(或數量不足)的簽名。</summary>
        public static List<string> MissingSignatures(IEnumerable<string> baseline, IEnumerable<string> current)
        {
            var have = baseline.GroupBy(s => s).ToDictionary(g => g.Key, g => g.Count());
            var missing = new List<string>();
            foreach (var g in current.GroupBy(s => s))
            {
                have.TryGetValue(g.Key, out int n);
                if (g.Count() > n)
                    missing.Add(n == 0 ? g.Key : $"{g.Key}  (需要 {g.Count()} 個，母包只有 {n} 個)");
            }
            return missing;
        }

        // ---------------------------------------------------------------- 版本

        public static SortedDictionary<string, string> CurrentVersions()
        {
            string installedVersionFile = Path.Combine(SettingsUtil.GeneratedCppDir, "libil2cpp-version.txt");
            return new SortedDictionary<string, string>(StringComparer.Ordinal)
            {
                ["unity"] = Application.unityVersion,
                ["hybridclr_package"] = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(SettingsUtil).Assembly)?.version ?? "unknown",
                ["hybridclr_installed"] = File.Exists(installedVersionFile) ? File.ReadAllText(installedVersionFile).Trim() : "not installed",
                ["libil2cpp_sha256"] = Libil2cppFingerprint(Path.Combine(SettingsUtil.LocalIl2CppDir, "libil2cpp")),
            };
        }

        /// <summary>
        /// libil2cpp 原始碼(含 HybridCLR runtime)的指紋，不含每次 Generate 都會重寫的 hybridclr/generated。
        /// 去掉 \r，換行設定不同的機器裝出來的同一版也會相同。
        /// </summary>
        public static string Libil2cppFingerprint(string libil2cppDir)
        {
            if (!Directory.Exists(libil2cppDir)) return "missing";
            var files = Directory.GetFiles(libil2cppDir, "*", SearchOption.AllDirectories)
                                 .Select(f => f.Substring(libil2cppDir.Length).TrimStart('\\', '/').Replace('\\', '/'))
                                 .Where(r => !r.StartsWith("hybridclr/generated/", StringComparison.OrdinalIgnoreCase))
                                 .OrderBy(r => r, StringComparer.Ordinal)
                                 .ToList();
            using (var sha = SHA256.Create())
            {
                foreach (var rel in files)
                {
                    byte[] name = Encoding.UTF8.GetBytes(rel + "\0");
                    sha.TransformBlock(name, 0, name.Length, null, 0);
                    byte[] content = File.ReadAllBytes(Path.Combine(libil2cppDir, rel)).Where(b => b != (byte)'\r').ToArray();
                    sha.TransformBlock(content, 0, content.Length, null, 0);
                }
                sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                return BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
            }
        }

        public static void WriteVersions(string path, IDictionary<string, string> versions) =>
            File.WriteAllLines(path, versions.Select(kv => $"{kv.Key}={kv.Value}"));

        public static Dictionary<string, string> ReadVersions(string path) =>
            File.ReadAllLines(path).Where(l => l.Contains("="))
                .Select(l => l.Split(new[] { '=' }, 2))
                .ToDictionary(p => p[0].Trim(), p => p[1].Trim());

        /// <summary>每個不一致的版本欄位一行；全部相同時回傳空清單。</summary>
        public static List<string> VersionDiffs(IDictionary<string, string> baseline, IDictionary<string, string> current)
        {
            var diffs = new List<string>();
            foreach (var key in baseline.Keys.Union(current.Keys).OrderBy(k => k, StringComparer.Ordinal))
            {
                baseline.TryGetValue(key, out var b);
                current.TryGetValue(key, out var c);
                if (b != c) diffs.Add($"{key}：母包 {b ?? "(無)"} ≠ 目前 {c ?? "(無)"}");
            }
            return diffs;
        }
    }
}
