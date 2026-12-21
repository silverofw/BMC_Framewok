#if HYBRIDCLR_9_OR_NEWER
using HybridCLR;
using HybridCLR.Commands;
using HybridCLR.Settings;
#else
using HybridCLR.Editor;
using HybridCLR.Editor.Commands;
using HybridCLR.Editor.Settings;
#endif
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using YooAsset;
using YooAsset.Editor;

namespace BMC.Build.Editor
{
    public class BuildScript
    {
        // 移除未使用的 public static IReadOnlyList<string> PatchedAOTAssemblyList; 避免與參數混淆

        private static string[] GetEnabledScenes()
        {
            // 優化：使用 LINQ 簡化獲取啟用場景的路徑
            return EditorBuildSettings.scenes
                .Where(scene => scene.enabled)
                .Select(scene => scene.path)
                .ToArray();
        }

        // --- 獲取當前 Build Profile 名稱 ---
        internal static string GetActiveProfileName()
        {
            var active = UnityEditor.Build.Profile.BuildProfile.GetActiveBuildProfile();
            if (active != null && !string.IsNullOrEmpty(active.name))
                return active.name;
            return "DefaultProfile";
        }

        private static string ResolveBuildFolder(UnityEditor.Build.Profile.BuildProfile activeProfile, BuildTarget target, string profileName)
        {
#if UNITY_6000_7_OR_NEWER
            if (activeProfile != null)
            {
                var dest = activeProfile.GetComponent<UnityEditor.Build.Profile.BuildDestinationSettings>();
                if (dest != null && !string.IsNullOrWhiteSpace(dest.buildPath))
                {
                    string custom = dest.buildPath.Trim();
                    string verSeg = $"v{Application.version}";
                    if (custom.EndsWith(verSeg, StringComparison.OrdinalIgnoreCase))
                        return custom;
                    return Path.Combine(custom, verSeg);
                }
            }
#endif
            return Path.Combine("Builds", target.ToString(), profileName, $"v{Application.version}");
        }

        // 修改 BuildForTarget：優先透過 BuildPlayerWithProfileOptions 建置，讓 Unity 6.7 per-profile
        // 的 PlayerSettings／GraphicsSettings（Shader 除錯符號）／最佳化等級與 BuildDestinationSettings 完整生效。
        internal static UnityEditor.Build.Reporting.BuildReport BuildForTarget(BuildTarget target, string fileExtension)
        {
            // 防呆機制：如果不是透過 "Build Active Platform" 呼叫，確保目前編輯器平台與目標平台一致
            if (EditorUserBuildSettings.activeBuildTarget != target)
            {
                Debug.LogError($"[打包失敗] 嘗試打包的目標是 {target}，但目前編輯器處於 {EditorUserBuildSettings.activeBuildTarget} 平台！請先切換平台。");
                return null;
            }

            // 【HybridCLR 會偷改這個旗標，而且可能還原不回來】
            // StripAOTDllCommand 為了產生 stripped AOT dll，會把 createSolution 暫時設成 true，
            // 正常情況在 finally 還原。但 GenerateAll 會改寫 Assets/ 底下的 link.xml 與
            // AOTGenericReferences.cs，那會觸發 domain reload —— 一旦在 finally 之前重載，
            // 旗標就永久卡在 true。之後 Unity 會拒絕建置到已存在的輸出目錄，錯誤訊息是
            // "Build path contains a project previously built without the
            //  'Create Visual Studio Solution' option."，而且看不出跟 HybridCLR 有關。
            // 這裡要的一律是純 player build，所以每次都明確關掉。
            // buildScriptsOnly 同理：StripAOTDllCommand 也會暫時設成 true，卡住的話 player build 會跳過
            // 資料、丟 "Cached scene list differs from what is being built" 失敗。
            EditorUserBuildSettings.buildScriptsOnly = false;
#if UNITY_EDITOR_WIN
            if (target == BuildTarget.StandaloneWindows || target == BuildTarget.StandaloneWindows64)
                UnityEditor.WindowsStandalone.UserBuildSettings.createSolution = false;
#endif

            var activeProfile = UnityEditor.Build.Profile.BuildProfile.GetActiveBuildProfile();
            string profileName = (activeProfile != null && !string.IsNullOrEmpty(activeProfile.name))
                ? activeProfile.name
                : "DefaultProfile";

            // 路徑格式：有設 BuildDestinationSettings.buildPath 時用 <buildPath>/v<版本號>，否則 Builds/<平台>/<BuildProfile>/v<版本號>
            string buildPath = ResolveBuildFolder(activeProfile, target, profileName);
            if (!Directory.Exists(buildPath)) { Directory.CreateDirectory(buildPath); }

            // exe 固定叫 <productName>.exe（Unity 會跟著產生 <productName>_Data），版本只放在上面的資料夾名稱。
            // Steam 的啟動選項要固定檔名，檔名帶版本號的話每次上傳都得手動改名。
            string locationPathName = Path.Combine(buildPath, $"{Application.productName}{fileExtension}");

            UnityEditor.Build.Reporting.BuildReport report;
            if (activeProfile != null)
            {
                var profileOptions = new BuildPlayerWithProfileOptions
                {
                    buildProfile = activeProfile,
                    locationPathName = locationPathName,
                    options = BuildOptions.None,
                };
                Debug.Log($"Starting build for {target} using BuildProfile '{profileName}' (BuildPlayerWithProfileOptions) to {locationPathName}...");
                report = BuildPipeline.BuildPlayer(profileOptions);
            }
            else
            {
                var buildPlayerOptions = new BuildPlayerOptions
                {
                    scenes = GetEnabledScenes(),
                    locationPathName = locationPathName,
                    target = target,
                    options = EditorUserBuildSettings.development ? BuildOptions.Development : BuildOptions.None,
                };
                Debug.Log($"Starting build for {target} using default platform settings to {locationPathName}...");
                report = BuildPipeline.BuildPlayer(buildPlayerOptions);
            }

            var summary = report.summary;

            if (summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded)
            {
                Debug.Log($"Build for {target} Succeeded! Path: {summary.outputPath}");
            }
            else
            {
                Debug.Log($"Build for {target} Failed with result: {summary.result}");
            }

            return report;
        }

        // --- 智慧副檔名判斷 ---
        internal static string GetExtensionForTarget(BuildTarget target)
        {
            switch (target)
            {
                case BuildTarget.StandaloneWindows:
                case BuildTarget.StandaloneWindows64:
                    return ".exe";
                case BuildTarget.Android:
                    // 自動判斷目前設定是打 APK 還是 AAB
                    return EditorUserBuildSettings.buildAppBundle ? ".aab" : ".apk";
                case BuildTarget.StandaloneOSX:
                    return ".app";
                case BuildTarget.iOS:
                    return ""; // iOS 輸出的是資料夾 (Xcode專案)
                default:
                    return "";
            }
        }

        // --- MenuItem 列表 ---

        // ★ 終極整合按鈕：自動打包當前啟用的平台與 Profile ★
        [MenuItem("BMC/Build/Build Active Platform (自動打包當前平台)", false, 1)]
        public static void BuildActivePlatform()
        {
            BuildTarget activeTarget = EditorUserBuildSettings.activeBuildTarget;
            string extension = GetExtensionForTarget(activeTarget);
            BuildForTarget(activeTarget, extension);
        }

        // --- 特殊工具：建置並打包 iOS IPA (需要 Mac 環境) ---
        [MenuItem("BMC/Build/iOS Tools/Build and Package IPA", false, 50)]
        public static void BuildAndPackageIOS()
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.iOS)
            {
                Debug.LogError("請先將 Unity 平台切換至 iOS 才能執行此打包腳本。");
                return;
            }

            // 僅能在 Mac 上執行此打包流程
            if (Application.platform != RuntimePlatform.OSXEditor)
            {
                Debug.LogError("iOS packaging can only be performed on a Mac Editor.");
                return;
            }

            // 步驟 1: 執行 Unity Build 以產生 Xcode 專案
            var report = BuildForTarget(BuildTarget.iOS, "");

            // 如果 Unity Build 失敗，則停止後續流程
            if (report == null || report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            {
                Debug.LogError("Unity build failed. Aborting Xcode packaging process.");
                return;
            }

            Debug.Log("Unity build successful. Starting Xcode packaging process...");

            // 步驟 2: 執行外部 Shell 腳本來打包 .ipa

            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string xcodeProjectPath = report.summary.outputPath;

            string ipaOutputPath = Path.Combine(projectRoot, "Builds", "iOS_IPA");
            if (!Directory.Exists(ipaOutputPath)) { Directory.CreateDirectory(ipaOutputPath); }

            string shellScriptPath = Path.Combine(projectRoot, "build_ipa.sh");
            string exportOptionsPath = Path.Combine(projectRoot, "ExportOptions.plist");

            if (!File.Exists(shellScriptPath) || !File.Exists(exportOptionsPath))
            {
                Debug.LogError($"Missing required files! Ensure 'build_ipa.sh' and 'ExportOptions.plist' exist in your project root: {projectRoot}");
                return;
            }

            System.Diagnostics.ProcessStartInfo processInfo = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "/bin/bash",
                Arguments = $"\"{shellScriptPath}\" \"{xcodeProjectPath}\" \"{ipaOutputPath}\" \"{exportOptionsPath}\"",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            using (System.Diagnostics.Process process = System.Diagnostics.Process.Start(processInfo))
            {
                string output = process.StandardOutput.ReadToEnd();
                string error = process.StandardError.ReadToEnd();
                process.WaitForExit();

                Debug.Log("Shell Script Output:\n" + output);
                if (!string.IsNullOrEmpty(error))
                {
                    Debug.LogError("Shell Script Error:\n" + error);
                }
            }

            Debug.Log("Xcode packaging process finished.");
        }

        // [Bug 修復]: 移除了靜態 BuildTarget 緩存。靜態變數在切換平台時不會自動更新，會導致打包出錯。
        // 現在改為即時讀取 EditorUserBuildSettings.activeBuildTarget。

        /// <summary>
        /// 建置單一資源包。管線的分派集中在這裡，BuildPatch 與 BuildRunner 共用。
        /// 不支援的管線回傳 null(呼叫端要當成失敗處理)。
        /// </summary>
        public static BuildResult ExecutePackageBuild(string packageName, EBuildPipeline pipeline)
        {
            switch (pipeline)
            {
                case EBuildPipeline.LegacyBuildPipeline:
                    return ExecuteLegacyBuild(packageName);
                case EBuildPipeline.RawFileBuildPipeline:
                    return ExecuteRawFileBuild(packageName);
                default:
                    Debug.LogError($"Unsupported build pipeline: {pipeline}");
                    return null;
            }
        }

        /// <summary>
        /// 建置 Patch 資源包
        /// </summary>
        /// <param name="fastMode">是否開啟快速模式（僅編譯熱更DLL，不重新生成AOT）</param>
        public static void BuildPatch(IReadOnlyList<string> patchedAOTAssemblyList, List<(string, EBuildPipeline)> list, bool fastMode = false)
        {
            // 1. HybridCLR 編譯程序集
            if (fastMode)
            {
                // Fast Mode: 僅編譯業務邏輯的熱更新 DLL，速度極快 (日常開發使用)
                CompileDllCommand.CompileDllActiveBuildTarget();
                Debug.Log("HybridCLR hot-update dll compile completed (Fast Mode).");
            }
            else
            {
                // Full Mode: 重新生成橋接代碼、AOT與熱更 DLL (大保養使用)
                PrebuildCommand.GenerateAll();
                Debug.Log("HybridCLR aot dll and hot-update dll build completed (Full Mode).");
            }

            // 2. 複製熱更Assembly到YooAssets資料夾
            CopyHotUpdateAssemblies(patchedAOTAssemblyList);

            // 3. YooAssets 打包資源
            foreach (var (packageName, pipeline) in list)
            {
                BuildResult buildResult = ExecutePackageBuild(packageName, pipeline);
                if (buildResult == null)
                    continue;

                if (buildResult != null && buildResult.Success)
                {
                    Debug.Log($"YooAssets {packageName} build successful.");
                }
                else if (buildResult != null)
                {
                    Debug.LogError($"YooAssets build failed: {buildResult.ErrorInfo}");
                }
            }
        }

        /// <summary>
        /// 搬運 YooAsset.Editor.ScriptableBuildPipelineViewer 內容
        /// </summary>
        protected static BuildResult ExecuteLegacyBuild(string PackageName)
        {
            var PipelineName = EBuildPipeline.LegacyBuildPipeline.ToString();

            LegacyBuildParameters buildParameters = new LegacyBuildParameters
            {
                BuildOutputRoot = BundleBuilderHelper.GetDefaultBuildOutputRoot(),
                BundledFileRoot = BundleBuilderHelper.GetStreamingAssetsRoot(),
                BuildPipeline = PipelineName,
                BuildBundleType = (int)EBundleType.AssetBundle,
                // 即時讀取當前平台，避免快取 Bug
                BuildTarget = EditorUserBuildSettings.activeBuildTarget,
                PackageName = PackageName,
                PackageVersion = GetDefaultPackageVersion(),
                EnableSharePackRule = true,
                VerifyBuildingResult = true,
                FileNameStyle = BundleBuilderSetting.GetPackageFileNameStyle(PackageName, PipelineName),
                BundledCopyOption = BundleBuilderSetting.GetPackageBundledCopyOption(PackageName, PipelineName),
                BundledCopyParams = BundleBuilderSetting.GetPackageBundledCopyParams(PackageName, PipelineName),
                CompressOption = BundleBuilderSetting.GetPackageCompressOption(PackageName, PipelineName),
                ClearBuildCacheFiles = BundleBuilderSetting.GetPackageClearBuildCache(PackageName, PipelineName),
                UseAssetDependencyDB = BundleBuilderSetting.GetPackageUseAssetDependencyDB(PackageName, PipelineName),
                BundleEncryptor = CreateBundleEncryptorInstance(PackageName, PipelineName),
                ManifestEncryptor = CreateManifestEncryptorInstance(PackageName, PipelineName),
                ManifestDecryptor = CreateManifestDecryptorInstance(PackageName, PipelineName)
            };

            Debug.Log($"BundledCopyOption: {buildParameters.BundledCopyOption}");

            LegacyBuildPipeline pipeline = new LegacyBuildPipeline();
            var buildResult = pipeline.Run(buildParameters, true);
            if (buildResult.Success && !Application.isBatchMode)
                EditorUtility.RevealInFinder(buildResult.OutputPackageDirectory);
            return buildResult;
        }

        protected static BuildResult ExecuteRawFileBuild(string PackageName)
        {
            var PipelineName = EBuildPipeline.RawFileBuildPipeline.ToString();

            RawFileBuildParameters buildParameters = new RawFileBuildParameters
            {
                BuildOutputRoot = BundleBuilderHelper.GetDefaultBuildOutputRoot(),
                BundledFileRoot = BundleBuilderHelper.GetStreamingAssetsRoot(),
                BuildPipeline = PipelineName,
                BuildBundleType = (int)EBundleType.RawBundle,
                // 即時讀取當前平台，避免快取 Bug
                BuildTarget = EditorUserBuildSettings.activeBuildTarget,
                PackageName = PackageName,
                PackageVersion = GetDefaultPackageVersion(),
                VerifyBuildingResult = true,
                FileNameStyle = BundleBuilderSetting.GetPackageFileNameStyle(PackageName, PipelineName),
                BundledCopyOption = BundleBuilderSetting.GetPackageBundledCopyOption(PackageName, PipelineName),
                BundledCopyParams = BundleBuilderSetting.GetPackageBundledCopyParams(PackageName, PipelineName),
                ClearBuildCacheFiles = BundleBuilderSetting.GetPackageClearBuildCache(PackageName, PipelineName),
                UseAssetDependencyDB = BundleBuilderSetting.GetPackageUseAssetDependencyDB(PackageName, PipelineName),
                BundleEncryptor = CreateBundleEncryptorInstance(PackageName, PipelineName),
                ManifestEncryptor = CreateManifestEncryptorInstance(PackageName, PipelineName),
                ManifestDecryptor = CreateManifestDecryptorInstance(PackageName, PipelineName)
            };

            Debug.Log($"BundledCopyOption: {buildParameters.BundledCopyOption}");

            RawFileBuildPipeline pipeline = new RawFileBuildPipeline();
            var buildResult = pipeline.Run(buildParameters, true);
            if (buildResult.Success && !Application.isBatchMode)
                EditorUtility.RevealInFinder(buildResult.OutputPackageDirectory);
            return buildResult;
        }

        private static string GetDefaultPackageVersion()
        {
            int totalMinutes = DateTime.Now.Hour * 60 + DateTime.Now.Minute;
            return DateTime.Now.ToString("yyyy-MM-dd") + "-" + totalMinutes;
        }

        /// <summary>
        /// 创建资源包加密器实例
        /// </summary>
        protected static IBundleEncryptor CreateBundleEncryptorInstance(string PackageName, string PipelineName)
        {
            var className = BundleBuilderSetting.GetPackageBundleEncryptorClassName(PackageName, PipelineName);
            return CreateServicesInstance<IBundleEncryptor>(className);
        }

        /// <summary>
        /// 创建资源清单加密器实例
        /// </summary>
        protected static IManifestEncryptor CreateManifestEncryptorInstance(string PackageName, string PipelineName)
        {
            var className = BundleBuilderSetting.GetPackageManifestEncryptorClassName(PackageName, PipelineName);
            return CreateServicesInstance<IManifestEncryptor>(className);
        }

        /// <summary>
        /// 创建资源清单解密器实例
        /// </summary>
        protected static IManifestDecryptor CreateManifestDecryptorInstance(string PackageName, string PipelineName)
        {
            var className = BundleBuilderSetting.GetPackageManifestDecryptorClassName(PackageName, PipelineName);
            return CreateServicesInstance<IManifestDecryptor>(className);
        }

        /// <summary>
        /// 依照設定的類別名稱建立服務實例，未設定或找不到類別時回傳 null
        /// </summary>
        private static T CreateServicesInstance<T>(string className) where T : class
        {
            if (string.IsNullOrEmpty(className))
                return null;

            var classType = EditorAssemblyUtility.GetAssignableTypes(typeof(T)).Find(x => className.Equals(x.FullName));
            if (classType == null)
            {
                Debug.LogWarning($"[BuildScript] 找不到 {typeof(T).Name} 的類別: '{className}'。");
                return null;
            }

            return (T)Activator.CreateInstance(classType);
        }

        public static void CopyHotUpdateAssemblies(IReadOnlyList<string> PatchedAOTAssemblyList)
        {
            // 取得所有需要熱更新的 DLL 檔案名稱 (已去重)
            var hotUpdateAssemblies = GetHotUpdateAssemblies();

            // HybridCLR 熱更新 DLL 的輸出目錄
            string hotUpdateDllsDir = SettingsUtil.GetHotUpdateDllsOutputDirByTarget(EditorUserBuildSettings.activeBuildTarget);

            // 您的 YooAssets 資源目標目錄
            string destinationDir = "Assets/yoo/DefaultPackage/DLL";

            // 確保目標資料夾存在
            if (!Directory.Exists(destinationDir))
            {
                Directory.CreateDirectory(destinationDir);
            }

            // 搬運熱更新 DLL
            foreach (var dll in hotUpdateAssemblies)
            {
                string dllName = dll + ".dll";
                string sourceFile = Path.Combine(hotUpdateDllsDir, dllName);

                if (File.Exists(sourceFile))
                {
                    string destFile = Path.Combine(destinationDir, dllName + ".bytes");
                    File.Copy(sourceFile, destFile, true);
                    Debug.Log($"[HotUpdate] Copied '{dllName}' to '{destFile}'");
                }
                else
                {
                    Debug.LogError($"[HotUpdate] DLL not found: {sourceFile}");
                }
            }

            // 搬運 AOT 補充元數據 DLL
            if (PatchedAOTAssemblyList != null)
            {
                foreach (var dllName in PatchedAOTAssemblyList)
                {
                    string aotDllsDir = SettingsUtil.GetAssembliesPostIl2CppStripDir(EditorUserBuildSettings.activeBuildTarget);
                    string sourceFile = Path.Combine(aotDllsDir, dllName);

                    if (File.Exists(sourceFile))
                    {
                        string destFile = Path.Combine(destinationDir, dllName + ".bytes");
                        File.Copy(sourceFile, destFile, true);
                        Debug.Log($"[AOT] Copied '{dllName}' to '{destFile}'");
                    }
                    else
                    {
                        // 提示優化：標註這是 AOT DLL 丟失，提醒可能需要 Generate All
                        Debug.LogWarning($"[AOT] DLL not found: {sourceFile}. 若有修改 AOT 代碼，請先執行 'Generate -> All' 或是 Build 一次 Player。");
                    }
                }
            }

            AssetDatabase.Refresh();
            Debug.Log("AssetDatabase refreshed. Assemblies copy complete.");
        }

        /// <summary>
        /// 從 HybridCLRSettings 中獲取所有熱更新程序集列表 (會自動去重)
        /// </summary>
        private static IEnumerable<string> GetHotUpdateAssemblies()
        {
#if HYBRIDCLR_9_OR_NEWER
            var settings = HybridCLRSettings.instance;
#else
            var settings = HybridCLRSettings.Instance;
#endif

            // 使用 HashSet 自動處理重複的名稱
            var hotUpdateAssemblies = new HashSet<string>();

            // 1. 從 hotUpdateAssemblyDefinitions (asmdef) 添加
            if (settings.hotUpdateAssemblyDefinitions != null)
            {
                foreach (var asmdef in settings.hotUpdateAssemblyDefinitions.Where(a => a != null))
                {
                    hotUpdateAssemblies.Add(asmdef.name);
                }
            }

            // 2. 從 hotUpdateAssemblies (手動列表) 添加
            if (settings.hotUpdateAssemblies != null)
            {
                foreach (var assembly in settings.hotUpdateAssemblies)
                {
                    hotUpdateAssemblies.Add(assembly);
                }
            }

            // 3. 從 preserveHotUpdateAssemblies (隨主包發布的熱更列表) 添加
            if (settings.preserveHotUpdateAssemblies != null)
            {
                foreach (var assembly in settings.preserveHotUpdateAssemblies)
                {
                    hotUpdateAssemblies.Add(assembly);
                }
            }

            return hotUpdateAssemblies;
        }
    }
}