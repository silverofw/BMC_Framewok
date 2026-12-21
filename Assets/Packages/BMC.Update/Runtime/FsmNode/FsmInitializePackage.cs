using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using BMC.Update.Machine;
using YooAsset;

namespace BMC.Update
{
    internal sealed class FsmInitializePackage : IStateNode
    {
        private StateMachine _machine;

        void IStateNode.OnCreate(StateMachine machine)
        {
            _machine = machine;
        }
        void IStateNode.OnEnter()
        {
            PatchEventDefine.PatchStepsChange.SendEventMessage("PATCH_STEP_INIT");
            PatchCoroutineHost.Run(InitPackage());
        }
        void IStateNode.OnUpdate()
        {
        }
        void IStateNode.OnExit()
        {
        }

        private IEnumerator InitPackage()
        {
            var playMode = (EPlayMode)_machine.GetBlackboardValue("PlayMode");
            var packageName = (string)_machine.GetBlackboardValue("PackageName");

            // 创建资源包裹类
            if (YooAssets.TryGetPackage(packageName, out var package) == false)
                package = YooAssets.CreatePackage(packageName);

            // 编辑器下的模拟模式
            InitializePackageOperation initializationOperation = null;
            if (playMode == EPlayMode.EditorSimulateMode)
            {
                var buildResult = EditorSimulateBuildInvoker.Build(packageName, (int)EBundleType.VirtualAssetBundle);
                var packageRoot = buildResult.PackageRootDirectory;
                var initOptions = new EditorSimulateModeOptions();
                initOptions.EditorFileSystemParameters = FileSystemParameters.CreateDefaultEditorFileSystemParameters(packageRoot);
                initializationOperation = package.InitializePackageAsync(initOptions);
            }

            // 单机运行模式
            if (playMode == EPlayMode.OfflinePlayMode)
            {
                var initOptions = new OfflinePlayModeOptions();
                initOptions.BuiltinFileSystemParameters = FileSystemParameters.CreateDefaultBuiltinFileSystemParameters();
                initializationOperation = package.InitializePackageAsync(initOptions);
            }

            // 联机运行模式
            if (playMode == EPlayMode.HostPlayMode)
            {
                string defaultHostServer = GetHostServerURL();
                string fallbackHostServer = GetHostServerURL();
                Debug.Log($"[GetHostServerURL] {defaultHostServer}");
                IRemoteService remoteService = new RemoteServices(defaultHostServer, fallbackHostServer);
                var initOptions = new HostPlayModeOptions();
                initOptions.BuiltinFileSystemParameters = FileSystemParameters.CreateDefaultBuiltinFileSystemParameters();
                initOptions.CacheFileSystemParameters = FileSystemParameters.CreateDefaultSandboxFileSystemParameters(remoteService);
                // v3 的下載看門狗預設為 0（不啟用），連線卡住時會永遠停在更新畫面且不會跳重試視窗
                initOptions.CacheFileSystemParameters.AddParameter(EFileSystemParameter.DownloadWatchdogTimeout, 10);
                initializationOperation = package.InitializePackageAsync(initOptions);
            }

            // WebGL运行模式
            if (playMode == EPlayMode.WebPlayMode)
            {
    #if UNITY_WEBGL && (WEIXINMINIGAME || UNITY_WECHATMINIGAME) && !UNITY_EDITOR
                var initOptions = new WebPlayModeOptions();
    			string defaultHostServer = GetHostServerURL();
                string fallbackHostServer = GetHostServerURL();
                string packageRoot = $"{WeChatWASM.WX.env.USER_DATA_PATH}/__GAME_FILE_CACHE"; //注意：如果有子目录，请修改此处！
                IRemoteService remoteService = new RemoteServices(defaultHostServer, fallbackHostServer);
                initOptions.WebNetworkFileSystemParameters = WechatFileSystemCreater.CreateFileSystemParameters(packageRoot, remoteService);
                initializationOperation = package.InitializePackageAsync(initOptions);
    #else
                var initOptions = new WebPlayModeOptions();
                initOptions.WebServerFileSystemParameters = FileSystemParameters.CreateDefaultWebServerFileSystemParameters();
                initializationOperation = package.InitializePackageAsync(initOptions);
    #endif
            }

            yield return initializationOperation;

            // 如果初始化失败弹出提示界面
            if (initializationOperation.Status != EOperationStatus.Succeeded)
            {
                Debug.LogWarning($"{initializationOperation.Error}");
                if (IsBuiltinCatalogMissing(packageName))
                {
                    // 安裝包本身缺檔時，斷網退路也一樣會失敗，直接請玩家重新解壓
                    Debug.LogError($"[{packageName}] 安裝包缺少內建資源清單，請重新解壓安裝包");
                    PatchEventDefine.InstallIncomplete.SendEventMessage();
                }
                else if (playMode == EPlayMode.HostPlayMode)
                    yield return PatchOfflineFallback.SwitchToOfflinePlayMode(_machine);
                else
                    PatchEventDefine.InitializeFailed.SendEventMessage();
            }
            else
            {
                _machine.ChangeState<FsmRequestPackageVersion>();
            }
        }

        /// <summary>
        /// 安裝包內建清單（StreamingAssets/yoo/包名/BuiltinCatalog.bytes）是否不見。
        /// 只有桌機的 StreamingAssets 是一般資料夾能直接查，其他平台一律當作沒缺。
        /// </summary>
        private static bool IsBuiltinCatalogMissing(string packageName)
        {
    #if UNITY_STANDALONE && !UNITY_EDITOR
            string path = Path.Combine(Application.streamingAssetsPath, "yoo", packageName, "BuiltinCatalog.bytes");
            return File.Exists(path) == false;
    #else
            return false;
    #endif
        }

        /// <summary>
        /// 获取资源服务器地址
        /// </summary>
        private string GetHostServerURL()
        {
            // 平台、通道(各版本分開)與版本號的組法集中在 PatchCdn，跟 BMC.Build 的 CdnSync 對齊
            return PatchCdn.PackageRoot(PatchLauncher.CdnUrl);
        }

        /// <summary>
        /// 远端资源地址查询服务类
        /// </summary>
        private class RemoteServices : IRemoteService
        {
            private readonly string _defaultHostServer;
            private readonly string _fallbackHostServer;

            public RemoteServices(string defaultHostServer, string fallbackHostServer)
            {
                _defaultHostServer = defaultHostServer;
                _fallbackHostServer = fallbackHostServer;
            }

            /// <summary>
            /// v3 改為一次回傳所有候選地址，依優先度排序（主地址在前，備援在後）。
            /// 注意：呼叫端會把回傳的清單快取起來持續使用，且多個下載同時進行，
            /// 因此每次都必須回傳全新的清單，不可共用同一份實例。
            /// </summary>
            IReadOnlyList<string> IRemoteService.GetRemoteUrls(string fileName)
            {
                return new List<string>
                {
                    $"{_defaultHostServer}/{fileName}",
                    $"{_fallbackHostServer}/{fileName}",
                };
            }
        }
    }
}
