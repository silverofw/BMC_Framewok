# BMC.Update

啟動場景的更新流程。依賴 BMC.Core、BMC.UI、BMC.UIToolkit、BMC.Build（Runtime），以及 YooAsset、UniTask、HybridCLR。

## 使用

1. 啟動場景放一個掛 `PatchWindow` 的物件：
   - 使用框架預設畫面：同物件掛 `PatchView`（BMC.UIToolkit）。
   - 使用專案自訂畫面（自訂 UXML／像素圖示／亮暗主題／淡出動畫）：實作 `BMC.Update.IPatchView` 的 MonoBehaviour 指派到 `PatchWindow.customView`（或掛在同一物件上）。
2. 另一個物件掛 `PatchLauncher`，指定 `patchWindow`、`cdnUrl`、資源包清單 `packages`、熱更 DLL 清單 `patchDlls`（順序要跟 HybridCLR 的熱更組件一致），以及第一個場景 `entryScene`。
3. 遊戲自己的標題字：在 `PatchView.Start` 之前呼叫 `PatchLocal.Set("PATCH_TITLE", 繁, 英, 日, 簡)`，例如在 AOT 組件裡用 `RuntimeInitializeOnLoadMethod(BeforeSceneLoad)`。
4. 離線母包（例如 Demo）：在 `BeforeSceneLoad` 設定 `PatchLauncher.ForceOffline = () => BuildFlags.IsDemo;`（或用 `PatchLauncher.PlayModeOverride` 自訂）。
5. 建議在 AOT 組件裡指定 `PatchLauncher.AotMetadataAssemblies = () => AOTGenericReferences.PatchedAOTAssemblyList;`。沒指定時套件用反射找這個類別；開了程式碼裁剪、而專案又沒有別處用到它時，可能被裁掉。

## 從專案自帶的更新流程換過來

- 舊的 Patch／PatchWindow／FsmNode／UniFramework 副本要同一步刪掉，場景上的元件改指到本套件（欄位名稱相同：playMode、buildPlayMode、patchWindow、cdnUrl、packages、patchDlls）。
- 斷網退回用的 PlayerPrefs key 跟舊版相同（`YooLastGoodVersion_{包名}_{App 版本}`），換過來不會讓已記住的版本失效。
- 這段程式在 AOT 基底裡，換套件後第一版必須出母包。
