using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
#if UNITY_6000_7_OR_NEWER
using HybridCLR;
#else
using HybridCLR.Editor;
#endif
using UnityEditor;
using UnityEngine;

namespace BMC.Build.Editor
{
    /// <summary>
    /// 凍結母包：出母包時把「之後只出熱更也必須沿用的東西」封存起來，只出熱更時拿回來用並檢查相容性。
    ///
    /// 【為什麼要封存】母包(exe + GameAssembly)發出去之後就不再重打，熱更只換 DLL 與資源。
    /// 但補充元資料用的 AOT dll 是從 HybridCLR 的裁剪輸出目錄複製的，那個目錄每出一次母包
    /// (不管哪個版本、哪個 Build Profile)就被覆寫一次。之後出熱更若直接拿目錄裡的檔案，
    /// 補充元資料就可能跟玩家手上那份母包對不上，而且不會有任何錯誤訊息。
    /// 所以母包一出完就把它們封存，熱更一律用封存的那份。
    ///
    /// 【封存內容】放在 專案根目錄/BuildBaseline/&lt;Build Profile 名稱&gt;/&lt;Application.version&gt;/
    ///   - AOT/*.dll：補充元資料用的裁剪後 AOT dll
    ///   - StrippedAOT.bin.gz：其餘裁剪後 AOT dll(與 AOT/ 合起來是母包完整的裁剪集合)
    ///   - MethodBridgeSignatures.txt：母包 MethodBridge.cpp 的橋接簽名
    ///   - versions.txt：Unity、HybridCLR 套件版本與 libil2cpp 指紋
    ///   - AOTGenericReferences.cs：AOT 組件清單(只比程式碼行)
    ///   - hashes.txt：上述檔案與 exe、GameAssembly.dll 的 SHA-256
    /// 這個資料夾要進版控，換電腦也能出熱更。
    ///
    /// 【出熱更的硬性檢查】(RestoreForPatch，任何一項不過就中止，沒有略過的選項，只能出新母包)
    ///   1. 基準必須是完整格式；BMC.Build 1.7 以前的基準(只有 AOT/)一律拒絕
    ///   2. Unity／HybridCLR 版本與 libil2cpp 指紋相同
    ///   3. AOTGenericReferences.cs 程式碼行(AOT 組件清單)相同
    ///   4. 熱更碼需要的 MethodBridge 簽名母包都有
    ///   5. 官方 MissingMetadataChecker 以母包完整裁剪集合檢查熱更 dll，沒有缺少的類型／方法／欄位／組件
    /// 15 個 AOT dll 跟目前裁剪輸出的逐位元組比對只記錄(warning)，不擋。
    /// </summary>
    public static class BaseFreeze
    {
        /// <summary>跟 BuildScript.CopyHotUpdateAssemblies 的目的地一致。</summary>
        const string DllDestinationDir = "Assets/yoo/DefaultPackage/DLL";

        const string CheckDir = "Temp/BMC_BaseFreezeCheck";

        public static string BaselineDirectory()
        {
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            return Path.Combine(projectRoot, "BuildBaseline", BuildScript.GetActiveProfileName(), Application.version);
        }

        static string StrippedDir() =>
            SettingsUtil.GetAssembliesPostIl2CppStripDir(EditorUserBuildSettings.activeBuildTarget);

        /// <summary>母包出完後呼叫。playerPath 是 BuildReport.summary.outputPath(exe 路徑)。</summary>
        public static bool Archive(string playerPath)
        {
            string dir = BaselineDirectory();
            string aotDir = Path.Combine(dir, "AOT");
            if (Directory.Exists(dir))
                Directory.Delete(dir, true);
            Directory.CreateDirectory(aotDir);

            var hashes = new StringBuilder();

            string strippedDir = StrippedDir();
            var aotNames = AotReferences.Resolve();
            foreach (var dllName in aotNames)
            {
                string source = Path.Combine(strippedDir, dllName);
                if (!File.Exists(source))
                {
                    Debug.LogError($"[BaseFreeze] 找不到裁剪後的 AOT dll：{source}，封存失敗。");
                    return false;
                }
                string dest = Path.Combine(aotDir, dllName);
                File.Copy(source, dest, true);
                hashes.AppendLine($"AOT/{dllName}\t{Sha256(dest)}");
            }

            string aotRefs = AotReferences.GeneratedFilePath();
            if (string.IsNullOrEmpty(aotRefs) || !File.Exists(aotRefs))
            {
                Debug.LogError("[BaseFreeze] 找不到 AOTGenericReferences.cs，封存失敗。");
                return false;
            }
            File.Copy(aotRefs, Path.Combine(dir, "AOTGenericReferences.cs"), true);

            string strippedArchive = Path.Combine(dir, BaselineArtifacts.StrippedArchiveFile);
            int strippedCount = BaselineArtifacts.WriteStrippedArchive(strippedDir, aotNames, strippedArchive);
            hashes.AppendLine($"{BaselineArtifacts.StrippedArchiveFile}\t{Sha256(strippedArchive)}");

            string methodBridge = BaselineArtifacts.CurrentMethodBridgePath();
            if (!File.Exists(methodBridge))
            {
                Debug.LogError($"[BaseFreeze] 找不到 MethodBridge.cpp：{methodBridge}，封存失敗。");
                return false;
            }
            var signatures = BaselineArtifacts.ParseMethodBridgeSignatures(methodBridge);
            if (signatures.Count == 0)
            {
                Debug.LogError($"[BaseFreeze] MethodBridge.cpp 解析不到任何橋接簽名：{methodBridge}，封存失敗。");
                return false;
            }
            string signatureFile = Path.Combine(dir, BaselineArtifacts.MethodBridgeFile);
            File.WriteAllLines(signatureFile, signatures);
            hashes.AppendLine($"{BaselineArtifacts.MethodBridgeFile}\t{Sha256(signatureFile)}");

            string versionsFile = Path.Combine(dir, BaselineArtifacts.VersionsFile);
            BaselineArtifacts.WriteVersions(versionsFile, BaselineArtifacts.CurrentVersions());
            hashes.AppendLine($"{BaselineArtifacts.VersionsFile}\t{Sha256(versionsFile)}");

            if (!string.IsNullOrEmpty(playerPath) && File.Exists(playerPath))
            {
                hashes.AppendLine($"{Path.GetFileName(playerPath)}\t{Sha256(playerPath)}");
                string gameAssembly = Path.Combine(Path.GetDirectoryName(playerPath), "GameAssembly.dll");
                if (File.Exists(gameAssembly))
                    hashes.AppendLine($"GameAssembly.dll\t{Sha256(gameAssembly)}");
            }

            File.WriteAllText(Path.Combine(dir, "hashes.txt"), hashes.ToString());
            long size = Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
            Debug.Log($"[BaseFreeze] 已封存母包基準 -> {dir}"
                      + $"(AOT {aotNames.Count} 個 + 裁剪集合 {strippedCount} 個、橋接簽名 {signatures.Count} 筆，共 {size / 1024.0 / 1024.0:F1} MB)");
            return true;
        }

        /// <summary>
        /// 只出熱更時呼叫，在 CopyHotUpdateAssemblies 之後：檢查熱更跟母包相容，再把資源目錄裡的 AOT dll 換回封存的那份。
        /// 任何硬性檢查不過都回傳 false，呼叫端必須中止；沒有略過的選項。
        /// </summary>
        public static bool RestoreForPatch()
        {
            string dir = BaselineDirectory();
            string aotDir = Path.Combine(dir, "AOT");
            if (!Directory.Exists(aotDir))
            {
                Debug.LogError($"[BaseFreeze] 找不到母包基準 {dir}。"
                               + "請確認 Active Build Profile 與版本號跟發出去的母包相同，或先出一次母包。");
                return false;
            }

            if (!CheckBaselineComplete(dir))
                return false;

            var target = EditorUserBuildSettings.activeBuildTarget;
            string hotUpdateDir = SettingsUtil.GetHotUpdateDllsOutputDirByTarget(target);
            var hotUpdateDlls = SettingsUtil.HotUpdateAssemblyFilesExcludePreserved
                                            .Select(f => Path.Combine(hotUpdateDir, f)).ToList();

            bool ok = CheckVersions(dir);
            ok &= CheckAotGenericReferences(dir);
            ok &= CheckMethodBridge(dir);
            ok &= CheckMissingMetadata(dir, hotUpdateDlls);
            LogStrippedAotDllDiff(aotDir);
            if (!ok)
            {
                Debug.LogError($"[BaseFreeze] 熱更跟母包基準 {dir} 不相容(原因見上方)，已中止。"
                               + "沒有略過的選項：必須出新母包(並升版本號)。");
                return false;
            }

            var expected = new HashSet<string>(AotReferences.Resolve());
            var archived = Directory.GetFiles(aotDir, "*.dll").Select(Path.GetFileName).ToList();
            foreach (var missing in expected.Where(n => !archived.Contains(n)))
            {
                Debug.LogError($"[BaseFreeze] 封存裡沒有 {missing}，跟目前的 AOT 清單對不上，已中止。");
                return false;
            }

            foreach (var file in archived)
                File.Copy(Path.Combine(aotDir, file), Path.Combine(DllDestinationDir, file + ".bytes"), true);

            AssetDatabase.Refresh();
            Debug.Log($"[BaseFreeze] 相容性檢查通過，已換回母包基準的 {archived.Count} 個 AOT dll <- {dir}");
            return true;
        }

        /// <summary>
        /// BMC.Build 1.7 以前的基準只有 AOT/ 那 15 個 dll，沒有完整裁剪集合、橋接簽名與版本，
        /// 無法判斷熱更碼是否用到母包沒有的東西。不猜、不部分檢查：一律拒絕，只能出新母包。
        /// </summary>
        internal static bool CheckBaselineComplete(string baselineDir)
        {
            var missing = BaselineArtifacts.MissingFiles(baselineDir);
            if (!File.Exists(Path.Combine(baselineDir, "AOTGenericReferences.cs")))
                missing.Add("AOTGenericReferences.cs");
            if (missing.Count == 0)
                return true;

            Debug.LogError($"[BaseFreeze] 母包基準不完整：{baselineDir} 缺 {string.Join("、", missing)}。"
                           + "這是 BMC.Build 1.7 以前的格式(或重建的基準)，無法確認熱更跟母包相容，已中止。"
                           + "只能出新母包(用 BMC.Build 1.7 以後打，並升版本號)，之後才能對它出熱更。");
            return false;
        }

        internal static bool CheckVersions(string baselineDir)
        {
            var diffs = BaselineArtifacts.VersionDiffs(
                BaselineArtifacts.ReadVersions(Path.Combine(baselineDir, BaselineArtifacts.VersionsFile)),
                BaselineArtifacts.CurrentVersions());
            if (diffs.Count == 0)
                return true;

            var msg = new StringBuilder();
            msg.AppendLine("[BaseFreeze] Unity／HybridCLR 版本跟母包不同：熱更 dll 與補充元資料不保證能在那份母包上跑。");
            foreach (var d in diffs) msg.AppendLine($"  * {d}");
            Debug.LogError(msg.ToString());
            return false;
        }

        /// <summary>
        /// 只比 AOTGenericReferences.cs 的程式碼行(去掉 // 註解行與空行)。
        /// 註解列的是熱更碼用到的泛型實例，裡面有編譯器產生的 async 狀態機名稱(&lt;Foo&gt;d__12)，
        /// 熱更碼幾乎每改一次就變，跟母包 AOT 無關；程式碼行才是 PatchedAOTAssemblyList 本身。
        /// </summary>
        internal static bool CheckAotGenericReferences(string baselineDir)
        {
            string archivedRefs = Path.Combine(baselineDir, "AOTGenericReferences.cs");
            string currentRefs = AotReferences.GeneratedFilePath();
            if (!File.Exists(archivedRefs))
            {
                Debug.LogError($"[BaseFreeze] 母包基準缺 AOTGenericReferences.cs：{archivedRefs}。");
                return false;
            }
            if (string.IsNullOrEmpty(currentRefs) || !File.Exists(currentRefs))
            {
                Debug.LogError("[BaseFreeze] 找不到專案的 AOTGenericReferences.cs，請先跑 HybridCLR Generate。");
                return false;
            }

            var archived = CodeLines(archivedRefs);
            var current = CodeLines(currentRefs);
            if (archived.SequenceEqual(current))
                return true;

            var onlyArchived = archived.Except(current).ToList();
            var onlyCurrent = current.Except(archived).ToList();
            var msg = new StringBuilder();
            msg.AppendLine("[BaseFreeze] AOTGenericReferences.cs 的程式碼行(AOT 組件清單)跟母包封存的不一致：AOT 端改過。");
            msg.AppendLine($"  母包基準：{archivedRefs}");
            msg.AppendLine($"  目前：{currentRefs}");
            foreach (var line in onlyArchived) msg.AppendLine($"  - 只在母包：{line}");
            foreach (var line in onlyCurrent) msg.AppendLine($"  + 只在目前：{line}");
            if (onlyArchived.Count == 0 && onlyCurrent.Count == 0)
                msg.AppendLine("  (內容相同但順序或重複次數不同)");
            Debug.LogError(msg.ToString());
            return false;
        }

        internal static List<string> CodeLines(string path)
        {
            return File.ReadAllLines(path)
                       .Select(l => l.Trim())
                       .Where(l => l.Length > 0 && !l.StartsWith("//", StringComparison.Ordinal))
                       .ToList();
        }

        /// <summary>目前 Generate 出的 MethodBridge.cpp(反映目前熱更碼的需求)裡每個簽名，母包都要有。</summary>
        internal static bool CheckMethodBridge(string baselineDir)
        {
            string current = BaselineArtifacts.CurrentMethodBridgePath();
            if (!File.Exists(current))
            {
                Debug.LogError($"[BaseFreeze] 找不到 MethodBridge.cpp：{current}，請先對同一個 Build Profile 跑 Generate。");
                return false;
            }
            var missing = BaselineArtifacts.MissingSignatures(
                File.ReadAllLines(Path.Combine(baselineDir, BaselineArtifacts.MethodBridgeFile)),
                BaselineArtifacts.ParseMethodBridgeSignatures(current));
            if (missing.Count == 0)
                return true;

            var msg = new StringBuilder();
            msg.AppendLine($"[BaseFreeze] 熱更碼需要 {missing.Count} 個母包沒有的 MethodBridge 簽名(執行期會崩潰)：");
            foreach (var m in missing.Take(50)) msg.AppendLine($"  * {m}");
            if (missing.Count > 50) msg.AppendLine($"  …另有 {missing.Count - 50} 個");
            Debug.LogError(msg.ToString());
            return false;
        }

        /// <summary>官方 MissingMetadataChecker：熱更 dll 對母包完整裁剪集合(加 netstandard facade)。</summary>
        internal static bool CheckMissingMetadata(string baselineDir, IList<string> hotUpdateDllPaths)
        {
            var notFound = hotUpdateDllPaths.Where(p => !File.Exists(p)).ToList();
            if (notFound.Count > 0)
            {
                Debug.LogError($"[BaseFreeze] 找不到熱更 dll：{string.Join("、", notFound)}，請先編譯熱更 dll。");
                return false;
            }

            try
            {
                BaselineArtifacts.PrepareCheckDir(baselineDir, CheckDir);
#if UNITY_6000_7_OR_NEWER
                var checker = new HybridCLR.HotUpdate.MissingMetadataChecker(
                    CheckDir, SettingsUtil.HotUpdateAssemblyNamesIncludePreserved);
#else
                var checker = new HybridCLR.Editor.HotUpdate.MissingMetadataChecker(
                    CheckDir, SettingsUtil.HotUpdateAssemblyNamesIncludePreserved);
#endif
                var failed = hotUpdateDllPaths.Where(p => !checker.Check(p)).Select(Path.GetFileName).ToList();
                if (failed.Count == 0)
                    return true;
                Debug.LogError($"[BaseFreeze] MissingMetadataChecker：{string.Join("、", failed)} 用到母包裁剪掉的"
                               + "類型／方法／欄位／組件(明細見上方 Missing … 訊息)。");
                return false;
            }
            catch (Exception e)
            {
                Debug.LogError($"[BaseFreeze] MissingMetadataChecker 無法完成檢查，視同不通過：{e}");
                return false;
            }
        }

        /// <summary>
        /// 15 個 AOT dll 跟目前裁剪輸出逐位元組比，只記錄不擋：裁剪輸出會隨熱更碼用到的泛型等因素變動，
        /// 不一定代表不相容；真正的相容性由上面的硬性檢查判斷。
        /// </summary>
        internal static void LogStrippedAotDllDiff(string baselineAotDir)
        {
            string strippedDir = StrippedDir();
            var diffs = CompareAotDlls(baselineAotDir, strippedDir, AotReferences.Resolve());
            if (diffs.Count == 0)
            {
                Debug.Log("[BaseFreeze] 裁剪後的 AOT dll 跟母包封存的完全相同。");
                return;
            }

            var msg = new StringBuilder();
            msg.AppendLine($"[BaseFreeze] (僅記錄) 裁剪後的 AOT dll 跟母包封存的有 {diffs.Count} 個不同；熱更仍使用母包封存的那份。");
            msg.AppendLine($"  母包基準：{baselineAotDir}");
            msg.AppendLine($"  目前裁剪輸出：{strippedDir}");
            foreach (var d in diffs) msg.AppendLine($"  * {d}");
            Debug.LogWarning(msg.ToString());
        }

        /// <summary>回傳每個不一致的 dll 的說明；全部相同時回傳空清單。</summary>
        internal static List<string> CompareAotDlls(string baselineAotDir, string strippedDir, IEnumerable<string> dllNames)
        {
            var diffs = new List<string>();
            foreach (var dllName in dllNames)
            {
                string archived = Path.Combine(baselineAotDir, dllName);
                string current = Path.Combine(strippedDir, dllName);
                if (!File.Exists(archived))
                    diffs.Add($"{dllName}：母包基準裡沒有");
                else if (!File.Exists(current))
                    diffs.Add($"{dllName}：裁剪輸出裡沒有(先跑 Generate)");
                else
                {
                    long archivedSize = new FileInfo(archived).Length;
                    long currentSize = new FileInfo(current).Length;
                    string archivedHash = Sha256(archived);
                    string currentHash = Sha256(current);
                    if (archivedHash != currentHash)
                        diffs.Add($"{dllName}：母包 {archivedSize} bytes {archivedHash.Substring(0, 12)}"
                                  + $" ≠ 目前 {currentSize} bytes {currentHash.Substring(0, 12)}");
                }
            }
            return diffs;
        }

        internal static string Sha256(string path)
        {
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }
    }
}
