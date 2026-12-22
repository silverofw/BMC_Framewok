# Changelog

## 1.1.0

- 更新流程改用 Core 的 `EventHandler` 與 `GameFSM`，移除從 YooAsset 範例帶進來的第二套事件系統（`UniEvent`、`EventGroup`）與狀態機（`StateMachine`、`IStateNode`）。流程資料改成 `PatchFsm` 的具名欄位，不再用字串黑板轉型。重試時會重新進入目前步驟，行為和以前相同。
- **破壞性**：`BMC.Update.Event`、`BMC.Update.Machine` 命名空間移除；`IEventMessage` 移到 `BMC.Update`。`PatchEventDefine`／`UserEventDefine` 的 `SendEventMessage` 用法不變。這段在 AOT 母包裡，需要重出母包。

## 1.0.3

- 有靜態欄位的型別都標上 Unity 6.7 的靜態生命週期屬性：會在執行中改變的狀態用 `[AutoStaticsCleanup]`（型別改為 `partial`），常數表與反射快取用 `[NoAutoStaticsCleanup]`，Project Auditor 不再報 UAL0010／UAL0013。目前專案仍開著 Domain Reload，執行行為不變；之後關掉 Domain Reload 時，進 Play 會自動清掉這些狀態。

## 1.0.2

- `PatchLauncher` 載入熱更 DLL 的 `Assembly.Load(byte[])`（HybridCLR 規定的做法）與找 `AOTGenericReferences` 的 `AppDomain.GetAssemblies` 加上說明並關掉 UAC0020／UAC0005 警告，Unity 6.7 編譯不再有這兩個警告。

## 1.0.1

- `PatchLauncher` 新增公開靜態設定 `ForceOffline`（打包後強制 `OfflinePlayMode`，例如試玩版離線包）與 `PlayModeOverride`，以及階段進度回報與 `CompleteLoadingAsync` 鉤子，取代反射覆寫。
- 新增 `IPatchView` 介面，`PatchWindow` 移除 `[RequireComponent(typeof(PatchView))]` 並新增可選 `customView` 欄位（支援同物件或手動指派實作 `IPatchView` 的專案自訂載入畫面，未指定時維持預設 `PatchView`）。

## 1.0.0

- 把啟動更新流程收成套件：PatchLauncher（版本檢查、逐包更新、補 AOT 元資料、載入熱更 DLL、進入第一個場景）、PatchWindow（接 BMC.UIToolkit 的 PatchView）、YooAsset 更新狀態機與事件。
- `AppVersionCheck`：遊戲內讀 AppVersion.json，有比安裝包新的 latestAppVersion 就回傳（顯示「有新版本」提示用），網址組法同 PatchLauncher。
- 保留 CDN 通道、最低 App 版本、斷網退回安裝包內建資源、更新提示。CDN 網址、AppVersion 規則與「上次成功版本」的 PlayerPrefs key 沿用 BMC.Build.Runtime。
