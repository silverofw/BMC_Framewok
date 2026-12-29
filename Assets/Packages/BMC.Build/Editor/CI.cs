using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BMC.Build.Editor
{
    /// <summary>
    /// 不開 Unity 介面時的進入點，給 -batchmode -executeMethod 用。
    ///
    /// 【為什麼不做成一個方法就好】見 <see cref="BuildRunner"/> 的說明：GenerateAll 產出的
    /// AOTGenericReferences.cs 必須被 Unity 重新編譯之後才算數，而那個編譯不會在同一次
    /// executeMethod 之內完成。所以外部必須分兩次啟動 Unity，先 Generate 再 BuildAll。
    ///
    /// 【為什麼自己呼叫 EditorApplication.Exit】batchmode 只靠 -quit 的話，中途丟例外的
    /// 結束碼不一定可靠，外層腳本會誤判成功。這裡明確用 0/1 收尾，build.bat 才擋得住。
    ///
    /// 支援的參數(接在 Unity 命令列後面)：
    ///   -bmcProfile &lt;資產路徑&gt;   指定要用哪一份 BuildProfile(專案有多份時)
    ///   -bmcNoPlayer             只出資源與 CDN 資料夾，不出母包
    ///   -bmcOffline              資源全部內建，停用 CDN 整理與部署
    ///   -bmcRequiredDefine       要求啟用的 Unity Build Profile 包含指定符號（可用逗號列多個）
    ///   -bmcVariant &lt;id&gt;        用專案 Build Variants 資產裡的一個版本：切到它的 Build Profile、
    ///                            檢查必須有／不可有的符號、照它決定完全版分組。其他參數照常可以一起帶。
    ///   -bmcFullGenerate         BuildAll 時連 AOT 一起重生(等同不分兩趟，通常不需要)
    ///   -bmcFullVersion          這趟是完全版建置——BuildRunner 會把消費端專案標記為
    ///                            「完全版限定」的收集群組切成啟用再打包(見 BuildRunner.BuildAll)。
    ///                            消費端沒有這種群組的話這個旗標什麼都不做，可以放心一直帶著。
    ///   -bmcReplaceShipped       BuildProfile 開了 protectShippedVersions 時，仍要用已發出的版本號重打
    ///   -bmcSkipHotCheck         略過出母包後的熱更方法自檢（同環境變數 BMC_SKIP_HOTCHECK=1，見 HotMethodGate）
    ///   -bmcSkipFontCheck        略過打包前的字型缺字檢查（同環境變數 BMC_SKIP_FONTCHECK=1，見 FontSubsetGate）
    ///   -bmcActiveBuildProfile &lt;資產路徑&gt;
    ///       出手前先把 Unity 6 的 Active Build Profile(UnityEditor.Build.Profile.BuildProfile，
    ///       決定 scripting define/輸出子資料夾名稱那個，跟上面的 BMC.Build.Editor.BuildProfile
    ///       是兩回事)切成指定的那份。Demo 版靠這個切到帶 DEMO_BUILD define 的 Build Profile，
    ///       其餘 Generate／BuildAll 流程完全共用，不用另外寫一套。兩趟(Generate/BuildAll)都要帶，
    ///       因為是兩個各自獨立的 Unity 行程。
    /// </summary>
    public static class CI
    {
        /// <summary>第 1 趟。</summary>
        public static void Generate()
        {
            Run("Generate", () =>
            {
                if (!ApplyVariantFromArgs(out _)) return false;
                ApplyActiveBuildProfileFromArgs();
                BuildRunner.Generate();
                return true;
            });
        }

        /// <summary>第 2 趟：熱更 DLL + 資源包 + CDN 資料夾 + 母包。</summary>
        public static void BuildAll()
        {
            Run("BuildAll", () =>
            {
                if (!ApplyVariantFromArgs(out var variant)) return false;
                ApplyActiveBuildProfileFromArgs();
                var profile = ResolveProfile();
                if (profile == null) return false;
                if (!CheckRequiredDefines()) return false;

                bool offline = profile.offlineBuild || HasFlag("-bmcOffline");
                bool fast = !HasFlag("-bmcFullGenerate");
                bool player = !HasFlag("-bmcNoPlayer");
                bool full = HasFlag("-bmcFullVersion") || (variant != null && variant.fullVersion);
                bool ok = offline ? BuildRunner.BuildOffline(profile, fast, player, full)
                    : BuildRunner.BuildAll(profile, fast, player, full);

                // 上傳要明確指定，理由見 BuildRunner.MenuDeployCdn（deployment 配額）
                if (ok && !offline && HasFlag("-bmcDeploy")) CdnSync.Deploy(profile);
                return ok;
            });
        }

        /// <summary>
        /// 只出熱更，沿用已發出的母包。前一趟要先用同一個 Build Profile 跑 Generate：
        /// BaseFreeze 會拿這次 Generate 出的 MethodBridge.cpp、AOTGenericReferences.cs 跟母包基準比對，
        /// 沒重生的話比到的是上次出包留下的舊檔。
        /// </summary>
        public static void BuildCodePatch()
        {
            Run("BuildCodePatch", () =>
            {
                if (!ApplyVariantFromArgs(out var variant)) return false;
                ApplyActiveBuildProfileFromArgs();
                var profile = ResolveProfile();
                if (profile == null) return false;
                if (!CheckRequiredDefines()) return false;

                bool full = HasFlag("-bmcFullVersion") || (variant != null && variant.fullVersion);
                bool ok = BuildRunner.BuildCodePatch(profile, fullVersion: full);

                if (ok && HasFlag("-bmcDeploy")) CdnSync.Deploy(profile);
                return ok;
            });
        }

        /// <summary>
        /// 批次執行 Unity Project Auditor（需 Unity 6.7+），輸出 .projectauditor、JSON 與 Markdown 到指定資料夾。
        /// 支援參數：
        ///   -bmcAuditOut &lt;資料夾&gt;    輸出目錄（預設 Logs/audit-&lt;時間&gt;）
        ///   -bmcAuditFlags &lt;flags&gt;   CodeAnalysisFlags（預設 All，含 Player／Editor／Packages／Tests）
        ///   -bmcAuditGate &lt;檔案&gt;     關卡設定 JSON（預設 ProjectSettings/BMCAuditGate.json）；有給才比對基準線
        ///   -bmcAuditBaseline &lt;檔案&gt; 基準線 JSON（預設 ProjectSettings/BMCAuditBaseline.json）
        ///   -bmcAuditWriteBaseline    把這次結果寫成新的基準線（不判定）
        /// 結束碼：0 通過、1 執行失敗、2 關卡不通過（比基準線多出新問題）。
        /// </summary>
        public static void RunAudit()
        {
            RunCode("RunAudit", () =>
            {
                string outDir = GetArg("-bmcAuditOut");
                string flags = GetArg("-bmcAuditFlags");
                string gate = GetArg("-bmcAuditGate");
                string baseline = GetArg("-bmcAuditBaseline");
                bool write = HasFlag("-bmcAuditWriteBaseline");
                if (write && gate == null) gate = AuditGate.DefaultConfigPath;
                return ProjectAuditorRunner.RunGate(outDir, flags, gate, baseline, write);
            });
        }

        /// <summary>
        /// 字型缺字檢查（見 <see cref="FontSubsetGate"/>）。結束碼：0 通過（或專案沒有 FontSubsetSettings、或已設跳過），
        /// 1 沒跑完（設定有誤、讀檔失敗），2 子集缺字。報告在 Library/BMCFontSubset/check.json。
        /// </summary>
        public static void RunFontCheck()
        {
            RunCode("RunFontCheck", () =>
            {
                if (FontSubsetGate.SkipRequested())
                {
                    Debug.LogWarning($"[CI] 已設 {FontSubsetGate.SkipEnvironmentVariable}=1 或 {FontSubsetGate.SkipArgument}，略過字型缺字檢查。");
                    return FontSubsetGate.ExitOk;
                }
                if (!FontSubsetSettings.Exists())
                {
                    Debug.Log("[CI] 專案沒有 FontSubsetSettings，不做字型缺字檢查。");
                    return FontSubsetGate.ExitOk;
                }
                return FontSubsetGate.Run(withoutPlayer: false, out _);
            });
        }

        // =========================================================

        private static void RunCode(string name, Func<int> body)
        {
            int code = 1;
            try
            {
                Debug.Log($"[CI] === {name} 開始 ===");
                code = body();
                Debug.Log($"[CI] === {name} 結束，結束碼 {code} ===");
            }
            catch (Exception e)
            {
                Debug.LogError($"[CI] {name} 丟出例外：{e}");
                code = 1;
            }
            finally
            {
                EditorApplication.Exit(code);
            }
        }

        private static void Run(string name, Func<bool> body)
        {
            int code = 1;
            try
            {
                Debug.Log($"[CI] === {name} 開始 ===");
                code = body() ? 0 : 1;
                Debug.Log($"[CI] === {name} 結束，結束碼 {code} ===");
            }
            catch (Exception e)
            {
                // 這裡一定要自己印出來：batchmode 的例外訊息有時只會出現在 Editor.log 深處，
                // 外層腳本看到的只有一個結束碼。
                Debug.LogError($"[CI] {name} 丟出例外：{e}");
            }
            finally
            {
                EditorApplication.Exit(code);
            }
        }

        /// <summary>
        /// 有 -bmcVariant 時：找 Build Variants 資產裡的版本、切到它的 Build Profile、檢查符號。
        /// 沒帶這個參數傳回 true、variant 為 null（照舊做法）。
        /// </summary>
        private static bool ApplyVariantFromArgs(out BuildVariants.Variant variant)
        {
            variant = null;
            string id = GetArg("-bmcVariant");
            if (string.IsNullOrEmpty(id)) return true;

            var asset = BuildVariants.Find();
            if (asset == null)
            {
                Debug.LogError($"[CI] 帶了 -bmcVariant {id}，但專案裡沒有（唯一一份）Build Variants 資產。");
                return false;
            }
            variant = asset.Get(id);
            if (variant == null)
            {
                Debug.LogError($"[CI] Build Variants 裡沒有版本 {id}。");
                return false;
            }
            if (variant.buildProfile == null)
            {
                Debug.LogError($"[CI] 版本 {id} 沒有指定 Build Profile。");
                return false;
            }

            UnityEditor.Build.Profile.BuildProfile.SetActiveBuildProfile(variant.buildProfile);
            var active = UnityEditor.Build.Profile.BuildProfile.GetActiveBuildProfile();
            if (!BuildVariants.Validate(variant, active?.scriptingDefines ?? Array.Empty<string>(), out var error))
            {
                Debug.LogError($"[CI] 版本旗標不符：{error}");
                return false;
            }
            Debug.Log($"[CI] Variant {variant.id} -> Build Profile '{variant.buildProfile.name}'，"
                      + $"符號 [{string.Join(";", active?.scriptingDefines ?? Array.Empty<string>())}]"
                      + (variant.fullVersion ? "，完全版分組" : ""));
            return true;
        }

        private static bool CheckRequiredDefines()
        {
            string arg = GetArg("-bmcRequiredDefine");
            if (string.IsNullOrEmpty(arg)) return true;
            var missing = arg.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(d => d.Trim())
                .Where(d => d.Length > 0 && !global::BMC.Build.PlayerBuildFlags.IsEnabled(d, false))
                .ToArray();
            if (missing.Length == 0) return true;
            Debug.LogError($"[CI] Active Build Profile 缺少編譯符號 {string.Join(", ", missing)}。");
            return false;
        }

        private static void ApplyActiveBuildProfileFromArgs()
        {
            string path = GetArg("-bmcActiveBuildProfile");
            if (string.IsNullOrEmpty(path))
                return;

            var profile = AssetDatabase.LoadAssetAtPath<UnityEditor.Build.Profile.BuildProfile>(path);
            if (profile == null)
            {
                Debug.LogError($"[CI] -bmcActiveBuildProfile 指定的路徑載不到 Build Profile: {path}");
                return;
            }

            UnityEditor.Build.Profile.BuildProfile.SetActiveBuildProfile(profile);
            Debug.Log($"[CI] Active Build Profile -> '{profile.name}'");
        }

        private static BuildProfile ResolveProfile()
        {
            string path = GetArg("-bmcProfile");
            if (string.IsNullOrEmpty(path))
                return BuildProfile.Find();

            var profile = AssetDatabase.LoadAssetAtPath<BuildProfile>(path);
            if (profile == null)
                Debug.LogError($"[CI] -bmcProfile 指定的路徑載不到 BuildProfile: {path}");
            return profile;
        }

        private static string GetArg(string key)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.FindIndex(args, a => string.Equals(a, key, StringComparison.OrdinalIgnoreCase));
            return (i >= 0 && i + 1 < args.Length) ? args[i + 1] : null;
        }

        private static bool HasFlag(string key)
        {
            return Environment.GetCommandLineArgs()
                              .Any(a => string.Equals(a, key, StringComparison.OrdinalIgnoreCase));
        }
    }
}
