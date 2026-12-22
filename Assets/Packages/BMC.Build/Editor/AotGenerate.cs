using System;
using System.Linq;
using System.Reflection;
#if HYBRIDCLR_10_OR_NEWER && !TUANJIE_2022_3_OR_NEWER
using HybridCLR.Commands;
using HybridCLR.Installer;
using HybridCLR.Utils;
#else
#if HYBRIDCLR_9_OR_NEWER
using HybridCLR.Commands;
#else
using HybridCLR.Editor.Commands;
#endif
#endif
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace BMC.Build.Editor
{
    /// <summary>
    /// 與 HybridCLR 的 PrebuildCommand.GenerateAll() 做同樣的事、同樣的順序，
    /// 差別只有「產生剝離後 AOT dll」那次暫時打包不帶 BuildOptions.CleanBuildCache。
    ///
    /// 【為什麼】HybridCLR 的 StripAOTDllCommand 在 Unity 2021.2 以上固定加 CleanBuildCache。
    /// 這會清掉 Library/Bee 裡母包的增量快取，緊接著的正式母包因此把所有 IL2CPP 產生的
    /// C++ 從頭編一次（實測約 1,000 個檔、16 執行緒滿載兩分多鐘），快取重用率 0%。
    /// Unity 的建置系統用內容雜湊判斷要不要重做，不清快取一樣拿得到正確的剝離結果。
    ///
    /// 要退回原本行為：命令列加 -bmcCleanBuildCache，或把 <see cref="KeepBuildCache"/> 設成 false。
    /// HybridCLR 10 以前的版本、團結引擎一律走原本的 GenerateAll。
    /// </summary>
    public static class AotGenerate
    {
        /// <summary>暫時打包是否保留建置快取。預設 true。</summary>
        public static bool KeepBuildCache = true;

        private const string CleanArg = "-bmcCleanBuildCache";

        public static void GenerateAll()
        {
            bool keep = KeepBuildCache
                && !Environment.GetCommandLineArgs().Any(a => string.Equals(a, CleanArg, StringComparison.OrdinalIgnoreCase));
#if HYBRIDCLR_10_OR_NEWER && !TUANJIE_2022_3_OR_NEWER
            if (keep)
            {
                GenerateAllKeepBuildCache();
                return;
            }
#endif
            if (!keep)
                Debug.Log("[AotGenerate] 走 HybridCLR 原本的 GenerateAll（會清建置快取）。");
            PrebuildCommand.GenerateAll();
        }

#if HYBRIDCLR_10_OR_NEWER && !TUANJIE_2022_3_OR_NEWER
        private static void GenerateAllKeepBuildCache()
        {
            var installer = new InstallerController();
            if (!installer.HasInstalledHybridCLR())
                throw new BuildFailedException("You have not initialized HybridCLR, please install it via menu 'HybridCLR/Installer'");

            BuildTarget target = EditorUserBuildSettings.activeBuildTarget;
            CompileDllCommand.CompileDll(target, EditorUserBuildSettings.development);
            Il2CppDefGeneratorCommand.GenerateIl2CppDef();
            LinkGeneratorCommand.GenerateLinkXml(target);
            MethodBridgeGeneratorCommand.GenerateEmptyMethodBridgeAndReversePInvokeWrapper(target);

            GenerateStrippedAotDlls(target);

            MethodBridgeGeneratorCommand.GenerateMethodBridgeAndReversePInvokeWrapper(target);
            AOTReferenceGeneratorCommand.GenerateAOTGenericReference(target);
        }

        /// <summary>StripAOTDllCommand.GenerateStripedAOTDlls 的複本，只拿掉 CleanBuildCache。輸出路徑相同。</summary>
        private static void GenerateStrippedAotDlls(BuildTarget target)
        {
            string outputPath = $"Temp/HybridCLR/StrippedAOTDllsTempProj/{target}";
            DirectoryUtil.RemoveDir(outputPath);

            BuildOptions options = BuildOptions.None;
            bool development = EditorUserBuildSettings.development;
            if (development)
                options |= BuildOptions.Development;
            if (EditorUserBuildSettings.allowDebugging && development)
                options |= BuildOptions.AllowDebugging;
            if (EditorUserBuildSettings.connectProfiler && (development || target == BuildTarget.WSAPlayer))
                options |= BuildOptions.ConnectWithProfiler;
            if (EditorUserBuildSettings.buildWithDeepProfilingSupport && development)
                options |= BuildOptions.EnableDeepProfilingSupport;

            bool oldExportAndroidProj = EditorUserBuildSettings.exportAsGoogleAndroidProject;
#if UNITY_EDITOR_OSX
            bool oldCreateSolution = UnityEditor.OSXStandalone.UserBuildSettings.createXcodeProject;
#elif UNITY_EDITOR_WIN
            bool oldCreateSolution = UnityEditor.WindowsStandalone.UserBuildSettings.createSolution;
#endif
            bool oldBuildScriptsOnly = EditorUserBuildSettings.buildScriptsOnly;
            string oldBuildLocation = EditorUserBuildSettings.GetBuildLocation(target);
            try
            {
                SetMethodBridgeFlagCheckDisabled(true);
                EditorUserBuildSettings.buildScriptsOnly = true;

                string location = GetLocationPathName(outputPath, target);
                EditorUserBuildSettings.SetBuildLocation(target, location);
                SetExportProject(target, true, true);

                Debug.Log($"[AotGenerate] 剝離 AOT dll 暫時打包（保留建置快取）build option:{options}");
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                    locationPathName = location,
                    options = options,
                    target = target,
                    targetGroup = BuildPipeline.GetBuildTargetGroup(target),
#if UNITY_SERVER
                    subtarget = (int)StandaloneBuildSubtarget.Server,
#endif
                });
                if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                    throw new Exception("GenerateStripedAOTDlls failed");
            }
            finally
            {
                SetMethodBridgeFlagCheckDisabled(false);
                EditorUserBuildSettings.buildScriptsOnly = oldBuildScriptsOnly;
                EditorUserBuildSettings.SetBuildLocation(target, oldBuildLocation);
#if UNITY_EDITOR_OSX || UNITY_EDITOR_WIN
                SetExportProject(target, oldCreateSolution, oldExportAndroidProj);
#else
                SetExportProject(target, false, oldExportAndroidProj);
#endif
            }
            Debug.Log($"GenerateStripedAOTDlls target:{target} path:{outputPath}");
        }

        /// <summary>
        /// 暫時關掉 HybridCLR 打包前的 MethodBridge development 旗標檢查（此時 MethodBridge 還是空的，檢查一定不過）。
        /// CheckSettings 在 HybridCLR 是 internal，其他組件不能直接引用，所以用反射設定。
        /// </summary>
        private static void SetMethodBridgeFlagCheckDisabled(bool disabled)
        {
            var property = typeof(PrebuildCommand).Assembly
                .GetType("HybridCLR.BuildProcessors.CheckSettings")
                ?.GetProperty("DisableMethodBridgeDevelopmentFlagChecking", BindingFlags.Public | BindingFlags.Static);
            if (property == null)
                throw new BuildFailedException("[AotGenerate] 找不到 HybridCLR 的 CheckSettings.DisableMethodBridgeDevelopmentFlagChecking，"
                    + $"這版 HybridCLR 可能改了名稱；請先加 {CleanArg} 走原本的 GenerateAll。");
            property.SetValue(null, disabled);
        }

        private static void SetExportProject(BuildTarget target, bool createSolution, bool exportAndroid)
        {
            switch (target)
            {
                case BuildTarget.StandaloneWindows:
                case BuildTarget.StandaloneWindows64:
#if UNITY_EDITOR_WIN
                    UnityEditor.WindowsStandalone.UserBuildSettings.createSolution = createSolution;
#endif
                    break;
                case BuildTarget.StandaloneOSX:
#if UNITY_EDITOR_OSX
                    UnityEditor.OSXStandalone.UserBuildSettings.createXcodeProject = createSolution;
#endif
                    break;
                case BuildTarget.Android:
                    EditorUserBuildSettings.exportAsGoogleAndroidProject = exportAndroid;
                    break;
            }
        }

        private static string GetLocationPathName(string buildDir, BuildTarget target)
        {
            switch (target)
            {
                case BuildTarget.StandaloneWindows:
                case BuildTarget.StandaloneWindows64:
                    return $"{buildDir}/{PlayerSettings.productName}.exe";
                case BuildTarget.StandaloneLinux64:
                    return $"{buildDir}/{PlayerSettings.productName}";
                default:
                    return buildDir;
            }
        }
#endif
    }
}
