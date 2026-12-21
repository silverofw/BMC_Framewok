using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityBuildProfile = UnityEditor.Build.Profile.BuildProfile;

namespace BMC.Build.Editor
{
    /// <summary>
    /// 一個專案要出的所有發行版本（通路 × 試玩／完全版之類），以及每個版本該有的建置旗標。
    ///
    /// 【為什麼要這份資產】以前框架只認兩條寫死的約定路徑（WindowsDemo／WindowsFull），
    /// 專案要多一種版本只能自己寫一支產 bat 的程式。版本與旗標其實是專案設定，應該進版控、
    /// 在 Inspector 看得到、而且打包前會被檢查：
    /// <list type="bullet">
    /// <item>每個版本指定一份 Unity Build Profile（決定 scripting define 與輸出資料夾）。</item>
    /// <item>「必須有」與「必須沒有」的符號：產 bat 時和 CI 打包前都會拿 Build Profile 實際的
    /// scripting define 比對，不合就停，不會打出旗標錯的包。</item>
    /// <item>產生的 bat 只帶 <c>-bmcVariant &lt;id&gt;</c>，CI 打包時才讀這份資產取 Build Profile 與旗標。
    /// 改了這份資產不用重產 bat。</item>
    /// </list>
    ///
    /// 專案裡沒有這份資產時一切照舊：BMC/Build 選單裡的 build_demo／build_full 與舊的命令列參數都還能用。
    /// 專案只能有一份（跟 BMC.Build.Editor.BuildProfile 一樣，用 Find 找）。
    /// </summary>
    [CreateAssetMenu(fileName = "BMCBuildVariants", menuName = "BMC/Build Variants", order = 1)]
    public sealed class BuildVariants : ScriptableObject
    {
        [Serializable]
        public sealed class Variant
        {
            [Tooltip("版本代號，CI 用 -bmcVariant 指定。只用英數與底線，例如 store_demo。")]
            public string id;

            [Tooltip("這個版本用的 Unity Build Profile。")]
            public UnityBuildProfile buildProfile;

            [Tooltip("Build Profile 的 scripting define 必須包含的符號。")]
            public string[] requiredDefines = Array.Empty<string>();

            [Tooltip("Build Profile 的 scripting define 不可以出現的符號（例如完全版不可帶試玩旗標）。")]
            public string[] forbiddenDefines = Array.Empty<string>();

            [Tooltip("打開 YooAsset 裡標成完全版限定的收集分組（等同 -bmcFullVersion）。")]
            public bool fullVersion;

            [Tooltip("產生的 bat 檔名。空白時用 build_<id>.bat。")]
            public string batFile;

            [Tooltip("log 資料夾名。空白時用 BuildLogs_<id>。")]
            public string logDir;

            [Tooltip("兩趟 executeMethod 都會多帶的命令列參數，例如 -bmcOffline。可空白。")]
            public string extraArgs;

            [Tooltip("bat 成功訊息後面接的一句話，可空白。")]
            public string doneNote;

            public string BatFile => string.IsNullOrWhiteSpace(batFile) ? $"build_{id}.bat" : batFile.Trim();
            public string LogDir => string.IsNullOrWhiteSpace(logDir) ? $"BuildLogs_{id}" : logDir.Trim();
            public string BuildProfilePath => buildProfile != null ? AssetDatabase.GetAssetPath(buildProfile) : null;
        }

        public List<Variant> variants = new List<Variant>();

        public Variant Get(string id) =>
            variants.FirstOrDefault(v => v != null && string.Equals(v.id, id, StringComparison.OrdinalIgnoreCase));

        /// <summary>專案裡的那一份；沒有傳回 null（不報錯，代表專案還在用舊做法）。有兩份以上報錯並傳回 null。</summary>
        public static BuildVariants Find()
        {
            var found = AssetDatabase.FindAssets($"t:{nameof(BuildVariants)}")
                .Select(AssetDatabase.GUIDToAssetPath)
                .Select(AssetDatabase.LoadAssetAtPath<BuildVariants>)
                .Where(v => v != null)
                .ToArray();
            if (found.Length > 1)
            {
                Debug.LogError($"[BuildVariants] 找到 {found.Length} 份，無法判斷要用哪一份：\n  "
                               + string.Join("\n  ", found.Select(AssetDatabase.GetAssetPath)));
                return null;
            }
            return found.Length == 1 ? found[0] : null;
        }

        /// <summary>
        /// 檢查一個版本的 Build Profile 與旗標。
        /// <paramref name="activeDefines"/> 給 null 時拿版本指定的 Build Profile 資產來比（產 bat 時）；
        /// CI 打包前則傳入切換後 Active Build Profile 的實際符號。
        /// </summary>
        public static bool Validate(Variant variant, string[] activeDefines, out string error)
        {
            error = null;
            if (variant == null) { error = "版本是空的。"; return false; }
            if (string.IsNullOrWhiteSpace(variant.id)) { error = "有版本沒填 id。"; return false; }
            if (variant.buildProfile == null) { error = $"{variant.id}：沒有指定 Build Profile。"; return false; }

            var defines = activeDefines ?? variant.buildProfile.scriptingDefines ?? Array.Empty<string>();
            var missing = (variant.requiredDefines ?? Array.Empty<string>())
                .Where(d => !string.IsNullOrWhiteSpace(d) && Array.IndexOf(defines, d.Trim()) < 0).ToArray();
            var extra = (variant.forbiddenDefines ?? Array.Empty<string>())
                .Where(d => !string.IsNullOrWhiteSpace(d) && Array.IndexOf(defines, d.Trim()) >= 0).ToArray();

            if (missing.Length == 0 && extra.Length == 0) return true;
            error = $"{variant.id}（{variant.buildProfile.name}）"
                    + (missing.Length > 0 ? $" 缺少 {string.Join(", ", missing)}" : "")
                    + (extra.Length > 0 ? $" 不該有 {string.Join(", ", extra)}" : "")
                    + $"。目前符號：{string.Join(";", defines)}";
            return false;
        }

        /// <summary>每個版本一行：id、Build Profile、實際符號、完全版分組。給人對照旗標用。</summary>
        public string Describe()
        {
            return string.Join("\n", variants.Where(v => v != null).Select(v =>
                $"{v.id,-14} {(v.buildProfile != null ? v.buildProfile.name : "(無 Build Profile)"),-20} "
                + $"[{string.Join(";", v.buildProfile?.scriptingDefines ?? Array.Empty<string>())}]"
                + (v.fullVersion ? " +FullOnly 分組" : "")
                + $" -> {v.BatFile}"));
        }

        // =========================================================

        [MenuItem("BMC/Build/產生各版本的 build bat (依 Build Variants)", false, 299)]
        public static void MenuWriteAll()
        {
            var asset = Find();
            if (asset == null)
            {
                Debug.LogError("[BuildVariants] 專案裡沒有 Build Variants 資產。用 Assets > Create > BMC > Build Variants 建一份，"
                               + "或繼續用下面的 build_demo／build_full 選單。");
                return;
            }

            var paths = WriteAll(asset, out var errors);
            if (errors.Count > 0)
                Debug.LogError("[BuildVariants] 以下版本沒有產生 bat：\n  " + string.Join("\n  ", errors));
            Debug.Log("[BuildVariants] 版本與旗標：\n" + asset.Describe());
            if (paths.Count > 0) EditorUtility.RevealInFinder(paths[paths.Count - 1]);
        }

        /// <summary>給 batchmode 用：產生全部 bat，有任何版本不合格時結束碼 1。</summary>
        public static void WriteAllBatch()
        {
            int code = 1;
            try
            {
                var asset = Find();
                if (asset == null) { Debug.LogError("[BuildVariants] 專案裡沒有 Build Variants 資產。"); return; }
                WriteAll(asset, out var errors);
                foreach (var e in errors) Debug.LogError("[BuildVariants] " + e);
                Debug.Log("[BuildVariants] 版本與旗標：\n" + asset.Describe());
                code = errors.Count == 0 ? 0 : 1;
            }
            finally
            {
                EditorApplication.Exit(code);
            }
        }

        public static List<string> WriteAll(BuildVariants asset, out List<string> errors)
        {
            errors = new List<string>();
            var paths = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var v in asset.variants)
            {
                if (!Validate(v, null, out var error)) { errors.Add(error); continue; }
                if (!seen.Add(v.id)) { errors.Add($"{v.id}：id 重複。"); continue; }

                string extra = $"-bmcVariant {v.id}";
                if (!string.IsNullOrWhiteSpace(v.extraArgs)) extra += " " + v.extraArgs.Trim();
                paths.Add(BatchFileWriter.WriteCustom(v.BatFile, v.LogDir, extra,
                    string.IsNullOrWhiteSpace(v.doneNote) ? null : v.doneNote));
            }
            return paths;
        }
    }
}
