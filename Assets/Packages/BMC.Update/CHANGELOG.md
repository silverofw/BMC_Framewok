# Changelog

## 1.2.0

- 自檢（`-bmcCheckHotMethods`）一律用安裝包內建的檔案啟動，不連 CDN，線上版的包也查得到自己帶的熱更檔。啟動途中就失敗時會寫報告並以代碼 2 結束，不再停住。沒帶參數時啟動流程不變。

## 1.1.1

- `HotMethodCheck` 不再把沒有內容的抽象、介面方法，以及還沒指定型別的泛型方法誤報成失敗；泛型型別改成逐一方法檢查（以前碰到第一個失敗就跳過整個型別），並往下查欄位裡用到的泛型。

## 1.1.0

- 新增出包自檢 `HotMethodCheck`：啟動參數帶 `-bmcCheckHotMethods <報告路徑>` 時，載入熱更 DLL 之後把每個方法先轉換一遍（不執行），列出母包缺泛型而無法執行的方法，寫完報告就關程式（結束代碼 0 全過、1 有失敗、2 檢查跑不起來）。沒帶參數時啟動流程不變。

## 1.0.5

- 離線包（`OfflinePlayMode`）在資源包初始化之後、進第一個場景之前讀不到檔案（例如少了某個資源包），改成跳出 `PATCH_INSTALL_INCOMPLETE` 訊息與結束按鈕；以前只在紀錄檔留例外，畫面停住沒有任何說明。其他模式不變。

## 1.0.4

- 啟動時 CDN 卡住不回應，不再每個步驟各等一次逾時：AppVersion 檢查遇到逾時、DNS 或連線失敗（404 不算），或資源包版本請求等滿逾時才失敗，就記下「這次連不上」，後面的資源包不再請求版本，直接用上次成功的版本或安裝包內建資源。版本請求逾時統一為 10 秒（AppVersion 原本 15 秒，資源包維持 10 秒）；連不上時讀快取清單的逾時從 60 秒降到 8 秒（快取在就不連網）。兩個資源包時，最壞等待由約 35 秒降到約 10 秒。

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
