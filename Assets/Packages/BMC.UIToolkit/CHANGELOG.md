# Changelog

## 1.14.1

- `PatchLocal` 改看 `LoadingLanguage.Current`：開機更新畫面用玩家上次選的語言，沒有記錄才看系統語言。以前只看系統語言。
- `LoadingLanguage.Startup(remembered, system)`：語系表載入前的語言判斷，不碰 PlayerPrefs，可以直接測。系統只回報「中文」時當繁中（`PatchLocal` 原本就這樣，`LoadPanel` 起始提示以前會變英文）。
- 新增 `PatchLocal.Get(key, language)` 與 `PatchLocal.Keys`。

## 1.14.0

- `ScrollFold.Scale`：開關動畫的長度乘幾倍，專案接玩家的快慢設定；給 0 就當場開完、關掉。沒接時跟以前一樣。

## 1.13.0

- `JoypadPanel.BeforeInput`：每一次按鍵送到面板之前叫一次，面板的動畫可以先跳到演完，那一下按鍵照常作用。

## 1.12.1

- `LoadPanel` 進度條跟遮罩一起淡入，從 0% 開始；以前淡入那半秒是空框。

## 1.12.0

- `Toast` 新增 `Dress` 掛鉤：每一則顯示前把面板根節點、文字鍵值與參數交給專案，可以補圖示或換位置。沒設定時跟以前一樣是純文字。
- `Toast.Show(string, object, float)`：已經決定好的文字也能帶一個物件給 `Dress`。

## 1.11.0

- **行為改變**：`JoypadPanel` 格線往下按時，下一排不夠長、正下方沒有格子，改成停到最後一格（以前按了沒反應）。已經在最後一排照舊不動，往上不變。自己覆寫 `OnInputDown` 的面板不受影響。

## 1.10.1

- `LoadPanel` 進度數字有變才重組文字。
- `FrameAnimElement`、`PatchView` 逐格動畫的 class 名稱只組一次；`UIToggle` 切換時不再新建委派。
- `UITMgr.ShowPanel(Type)` 的反射結果依型別快取。
- 純除錯用的訊息改走 `Log.Verbose`：編輯器與 Development Build 照舊看得到，正式版連字串都不組。警告與錯誤不變。

## 1.10.0

- `MsgPanel` 有開關動畫：像卷軸從中間往上下展開 0.25 秒、內容再出現，收起 0.15 秒，走真實時間。
  - 確認與取消的委派仍在按下的當下執行；`hideCallback` 與 `ClosePanel(callback)` 改為收完才叫（晚約 0.15 秒）。
  - 開的途中按確認、取消或點滑鼠只會直接開完，再按一次才算選擇；選擇只送出一次。
  - `Show` 新增選用參數 `dimMs`：先把畫面轉暗再展開。
- 新增 `ScrollFold`：上面那套動畫，其他面板實作 `IUIPanelAnimator` 時可以直接用。
- `UIPanel`：關閉動畫播到一半又被 `UITMgr` 直接關掉時，`hideCallback` 與 `OnClose` 不再執行兩次，也不再對已釋放的 CancellationTokenSource 呼叫 Cancel。

## 1.9.2

- `UIToggle` 切換時改用 `Query().ForEach`，不再每次建立暫存 List。

## 1.9.1

- 有靜態欄位的型別都標上 Unity 6.7 的靜態生命週期屬性：會在執行中改變的狀態用 `[AutoStaticsCleanup]`（型別改為 `partial`），常數表與反射快取用 `[NoAutoStaticsCleanup]`，Project Auditor 不再報 UAL0010／UAL0013。目前專案仍開著 Domain Reload，執行行為不變；之後關掉 Domain Reload 時，進 Play 會自動清掉這些狀態。

## 1.9.0

- `UIPanel.ClosePanel` 改由 `UniTaskVoid` 執行關閉流程，簽名不變；例外改走 UniTask 的統一處理。
- **破壞性**：`UitRootBootstrap` 改為預設關閉。要用的專案在 AOT 程式（SubsystemRegistration／AfterAssembliesLoaded）設 `UitRootBootstrap.Enabled = true`；開了卻沒有 PanelSettings 資產只印 Warning，不再 LogError。
- 新增 `UitRootBootstrap.PixelScale`（預設 false），要整數倍縮放 `UitPixelScale` 的專案自己開。

## 1.8.0

- `ClickEffectPanel.PanelPointerInput`（預設 true，行為不變）。新的 `ClickEffectGlobalInput`（BMC.UIToolkit.Joypad 組件）改讀 Input System，點在沒有 UI Toolkit 元素的地方也會出效果。
- `PatchLocal` 預設表加 `PATCH_INSTALL_INCOMPLETE`、`PATCH_BTN_QUIT`（四語），給啟動更新流程在安裝檔不完整時用。

## 1.7.1

- 合併原 1.6.2（見下）到 1.7.0 之上。

## 1.7.0 - 2026-12-18

### Added
- `UitRootBootstrap`／`UitPixelScale`／`UiLayers`／`UITInputLock`（遮罩改回呼）／Editor `CreateUitPanelSettings`。基準格用 `BMC.Core.PixelGrid`。

## 1.6.2

- Add the opt-in UIT_Common_Unity67.uss sample stylesheet for native message-row spacing. Unity 6.5 consumers continue loading UIT_Common.uss. For Unity 6.7 add the optional stylesheet after UIT_Common.uss in UIT_MsgPanel.uxml.

## 1.6.1

- 合併量測點（原 1.5.1，見下）到 1.6.0 之上。

## 1.6.0

- Add USS frame animations, mouse drag scrolling and UI Toolkit click effects. Existing callers and UXML must use the BMC.UIToolkit namespace.

本套件的重要變更皆記錄於此。
格式依循 [Keep a Changelog](https://keepachangelog.com/zh-TW/1.1.0/)，版本號採用[語意化版本](https://semver.org/lang/zh-TW/)。

## [1.5.1] - 2026-12-18

### Added
- 面板開／關／換頁 ProfilerMarker（`BMC.UIToolkit.Open|Close|Switch.<PanelType>`），每個面板型別只配置一次名稱。

## [1.5.0] - 2026-12-06

### Added
- `LoadingLanguage`：讀取畫面在語系表與存檔載入前就要用的語言。語系表已載入用 `LocalMgr.CrtLang`；
  之前讀 PlayerPrefs 記的上次語言（`Remember` 只在確定選擇後寫），沒有或壞值退回支援的系統語言、再退英文。

### Changed
- `LoadPanel` 起始提示改用 `LoadingLanguage.StartTip`（四語），不再固定寫英文 Loading START。

## [1.4.5] - 2026-11-17

### Changed
- 合併兩條分支的變更：F4 除錯熱鍵開關 `HotkeyEnabled`（給玩家的包可以關掉），
  以及 `Toast` 同時觸發多則改成排隊依序出現、不再疊在一起。

## [1.4.3] - 2026-11-05

### Fixed
- `Toast` 第二則之後不播進場動畫、直接跳到終點：原本只用 `ExecuteLater(0)` 延一幀加進場 class，
  但 UXML 已快取時，排程會在新面板第一次算樣式之前就跑，transition 沒有起點。
  改成等第一次 `GeometryChangedEvent`（樣式與排版都已算過）後才開始進場與停留計時。

## [1.4.2] - 2026-10-30

### Fixed
- 確認框（`MsgPanel`）按 A／J 會執行「取消」，跟按鍵提示「J 確定、K 取消」相反。游標清單是先取消、再確定，
  起始游標停在第一顆（取消），而 A 鍵按的是游標選到的那一顆。改成有確定鈕時起始游標停在確定；
  清單順序不動、方向鍵照樣能移到取消，B 照舊是取消。

## [1.4.1] - 2026-10-29

### Fixed
- 同一張面板還在載入時再呼叫一次 `ShowPanel<T>`（例如連按兩下開始鍵），不再丟
  「Already continuation registered」。原本兩個呼叫端共用 `UniTask.Preserve()` 過的 task，
  但 Preserve 只在完成後才能重複 await，載入中同時等待會撞上只收一個接續的底層來源。
  改成載入中的重複請求等同一個 `UniTaskCompletionSource`，兩邊都拿到同一個面板實例
  （載入失敗則同樣收到例外）。公開 API 不變。

## [1.4.0] - 2026-10-28

### Added
- 熱更新畫面（Patch 場景）的 UI Toolkit 版本：`PatchView` 元件＋`Runtime/Patch/` 的
  `UIT_PatchView.uxml`、`UIT_PatchViewStyle.uss`、自己的 `PatchPanelSettings`／`PatchTheme`。
  Patch 場景執行時熱更 DLL 與 YooAsset 資源都還沒載入，所以不走 `UITMgr`，直接掛在場景物件的
  `UIDocument` 上。提供標題、逐格動畫、進度條、步驟提示、版號與可疊加的訊息框。
- 套件版面只有素色外觀、不含圖片也不指定字型；專案美術寫在自己的換膚 USS 拖進
  `PatchView.skin`，選擇器前面加 `.patch-skin` 就一定蓋得過預設。
- `PatchLocal`：熱更新畫面專用的內建四語表（繁中／英／日／簡中），只看系統語言，
  不支援的語言一律顯示英文。專案可用 `PatchLocal.Set` 換字或加字（例如換掉預設標題 `PATCH_TITLE`）。

## [1.3.0] - 2026-09-09

### Changed
- `LoadPanel`（讀取畫面）視覺整體重做：版面改貼底置中、跑條長度加倍並加上跟隨進度的
  圓角方型圖示、跑滿時由藍轉綠做漸變色過渡、轉圈動畫改成乾淨的細圓環（拿掉容易糊成
  實心球的柔光暈）。
- `LoadPanel.SetProgress`／`SetMaxProgress` 的 `tip` 參數改為選填，留空時提示文字列
  會直接隱藏，不再佔版面。

## [1.1.2] - 2026-08-25

### Fixed
- `ResetSceneRoot` 現在會對場景層的面板走完整的關閉流程，而不只是把它們從 `panels`
  移除。原本手把面板會永遠留在 `joypadPanels` 裡，`OnClose` 也不會被呼叫，於是接管
  出去的外部狀態（例如 uGUI 的 `UIMgr.UIMaskControl`）跟著殘留。
  症狀：從遊戲選單登出回主畫面、再進遊戲，按手把時登出確認視窗又跳一次 ——
  按鍵打到了殘留在堆疊最上層的舊面板。滑鼠不會重現，因為滑鼠事件走視覺樹，
  而那棵樹已經隨場景根節點一起移除了。

## [1.1.1] - 2026-08-25

### Fixed
- 手把面板在「建立的那一幀」不再接受輸入。按鍵可能同時走兩條互不相通的路：一條讓遊戲
  邏輯把面板開起來，另一條是本套件 `JoypadInput` 每幀輪詢 `wasPressedThisFrame` 送進來的
  UI 事件。兩者沒有「事件已被消耗」的協調，同一次按壓會被剛開好的面板再吃一次 ——
  等同玩家一打開就立刻確認了游標所在的項目。實際案例：按 A 叫出環形互動選單，
  第一項是對話，結果一叫出來就直接進對話。
  `UIPanel` 新增 `OpenFrame`，`UITMgr.IsJoypadInputBlocked` 據此擋掉那一幀。

## [1.1.0] - 2026-04-09

### Changed
- 將 `BMC.UIToolkit.UIMgr` 更名為 `UITMgr`，避免與 uGUI 版 `BMC.UI.UIMgr` 在同一個檔案裡撞名。
  呼叫端改寫 `UITMgr.Instance`；uGUI 仍用 `UIMgr.Instance`。這是 breaking change。

## [1.0.1]

- 初版 UI Toolkit 介面系統。
