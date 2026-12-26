# Changelog

## 2.3.3

- `SaveMgr.EditorRoot`（只有編輯器有）：設了就把存檔改放那個資料夾，讓專案在沒進 Play 時導到暫存資料夾，Edit Mode 測試不會寫進玩家的存檔。不設就跟以前一樣；打包後的行為與存檔格式不變。

## 2.3.2

- `LogService` 寫檔不再為每則 log 配置字串：整行在共用緩衝組好再一次寫出，檔案內容格式不變。
- `AIPathHelper` 尋路、`Rand.NextInt64` 不再配置暫存陣列；`Vec2`、`TimeUtil` 轉字串不裝箱。結果與舊版相同。
- 純除錯用的訊息改走 `Log.Verbose`：編輯器與 Development Build 照舊看得到，正式版連字串都不組。警告與錯誤不變。

## 2.3.1

- 修正 `PoolMgr` 借出的物件越借越小：1.5.0 起回收時不再換算縮放、借出時卻保持世界大小，掛在 2 倍節點下的物件每借一次就縮小一半。現在建立時記下本地縮放（`PoolGobj.OriginScale`），每次借出都還原。借用期間改過的縮放不會帶到下一次。

## 2.3.0

- `AudioMgr` 快取載入過的 AudioClip：以前每播一次就向 YooAsset 開一個新的資源 handle 而且從不釋放，播越久累積越多；現在同一個名字只載一次。音源物件改名只在 Editor 做，正式版不再產生字串。
- `ResMgr` 的 `LoadSprite`／`LoadAsset`／`LoadAssetAsync`／`LoadUIAssetAsync` 註解寫明「handle 不會釋放」，常用資源請自行快取。
- **破壞性**：行為樹命名空間 `Core.BT` 改為 `BMC.Core.BT`，和框架其他程式一致；有用到的專案把 `using Core.BT;` 改成 `using BMC.Core.BT;`。
- `Singleton<T>` 拿掉執行緒鎖：管理器只在主執行緒使用，每次取 `Instance` 不再進 lock。

## 2.2.0

- **破壞性**：移除 `TimeMgr`、`TimerHandler`、`Timer`（框架內外都沒有呼叫，幀計時請改用 UniTask.DelayFrame 或協程）。時間工具統一到 `TimeUtil`（改成 static class）：`TimeMgr.UtcNowTicks()`→`TimeUtil.UtcNowTicks`、`getTime`→`Format`、`GetTimeDifference`→`FormatDifference`、`FormatTimeDifference`→`FormatSpan`、`GetDeltaTimeRatio`→`ElapsedRatio`、`IsTimeElapsed`→`IsElapsed`、`TargetTicks`→`AddSec`；`TICK_TO_SEC` 改為 `const long`。

## 2.1.2

- 有靜態欄位的型別都標上 Unity 6.7 的靜態生命週期屬性：會在執行中改變的狀態用 `[AutoStaticsCleanup]`（型別改為 `partial`），常數表與反射快取用 `[NoAutoStaticsCleanup]`，Project Auditor 不再報 UAL0010／UAL0013。目前專案仍開著 Domain Reload，執行行為不變；之後關掉 Domain Reload 時，進 Play 會自動清掉這些狀態。

## 2.1.1

- `TimeMgr.timeHandler` 標成 `[NonSerialized]`（本來就不會被序列化），`MemorySnapshotCmd` 找記憶體分析器時的 `AppDomain.GetAssemblies` 加上說明並關掉 UAC0005 警告，Unity 6.7 編譯不再有這兩個警告。

## 2.1.0

- 正式版（非編輯器、非 Development Build）啟動時關掉一般 Log 的堆疊擷取，警告、錯誤、例外照常保留。`Log.SetInfoStackTrace(bool)` 可在執行中切換。
- 新增 `Log.Verbose`：只在編輯器與 Development Build 編譯，正式版連呼叫都會移除。
- `EventHandler.Send` 的 ProfilerMarker 只在定義 `ENABLE_PROFILER` 時上鎖查表（新增 `EventProfiler.Begin`），正式版不再有額外成本。
- `SQLMgr.RecreateTableAsync` 改回傳 `UniTask`，可以 await，例外不再從 async void 漏出。
- `SaveMgr.Get`／`Set` 對 int、long、float、double、bool、string、DateTime、enum 走不裝箱的快速路徑（新增 `SaveValueCodec`），存檔字串格式不變。

## 2.0.0

### Breaking
- `ValueBag` 改成直接存 `Dictionary<int, long>`，不再為每個值建 `ValueInst` 物件。公開欄位 `Dic` 移除，改用唯讀的 `Values`、`Count`、`Has`，或直接 `foreach (var kv in bag)`（不配置記憶體）。
- 值為 0 一律視同不存在：`Add` 加完是 0 也會移除該筆（以前會留下一筆 0）。

### Added
- `ValueBag` 的 enum 泛型多載（`GetV`／`GetB`／`Has`／`SetV`／`SetB`／`Add`）不裝箱。舊的 `GetV(ValueType)`／`SetV(ValueType, long)` 其實是 `System.ValueType`，每次呼叫都會裝箱，已標為過時。
- `ValueBag.SetB`。
- `ValueBag.Changed`（index、舊值、新值）、`Reloaded` 事件與 `Version` 版本號，UI 可以不用每幀輪詢，存檔可以只在有變動時存。
- `ValueBag.SaveTo(IDictionary<int, long>)`／`Load(IEnumerable<KeyValuePair<int, long>>)`，可以直接對 protobuf 的 `map<int32, int64>`。舊的 `getValues`／`loadValues` 保留但標為過時，舊存檔可先用 `loadValues` 讀入再用 `SaveTo` 存成新格式。
- enum 轉 int 的工具抽成內部的 `EnumId<TEnum>`，`EventHandler` 與 `ValueBag` 共用。
## 1.5.0

### Changed
- `EventHandler`：新增具體 enum 型別的泛型多載（`Register`／`UnRegister`／`Send`，0～5 個參數），傳 enum 不再裝箱，發事件不產生 GC 配置。呼叫端寫法不變；變數型別是 `System.Enum` 或明確寫了型別參數（例 `Send<int>(id, 1)`）時仍走原本的多載。
- `EventHandler`：同一個 id 用不同參數簽名註冊或發送時，編輯器與開發版會印警告（以前完全靜默）。正式版行為不變。
- `PoolMgr`：重複回收同一個物件會被擋下並警告，不再讓同一個物件被借給兩個呼叫端；取物件改從清單尾端拿；回收時用 `SetParent(parent, false)`。
- `PoolGobj`：新增執行期欄位 `InPool`（不序列化）。
- `GameFSM`：狀態與資料查找改用 `TryGetValue`／索引器，少一次字典查找。
- `ValueBag.loadValues`：同一個 index 重複時以後者為準，不再丟例外；傳入 null 視為空。`getValues` 不再經過 LINQ。

## 1.4.0

### Added
- `AudioMgr.PlayLoop`／`StopLoop`／`StopAllLoops`／`IsLoopPlaying`：循環音效（搖骰、計時、環境音），音量與靜音跟 SFX 設定同步。原有 API 行為不變。

## 1.3.0 - 2026-12-18

### Added
- `PixelGrid`（640×360 基準格與整數倍率），供 UIToolkit／PixelCamera 共用。

## 1.2.0

- 合併 1.1.0、1.0.20～1.0.21 與量測點三條線，內容如下。

## 1.1.0

- Opt-in Windows player aspect locking and project-supplied save migrations. Save resets and migration policies remain the caller’s responsibility.

## 1.0.21

- PoolMgr.Get／Recycle 接 BMC.Core.Pool.Get／Recycle ProfilerMarker。
- 退回修改：Pool／擴充／AIPathHelper／UIPunct／LogService／MaterialModifier 改回來源專案的原 GUID。TimeMgr 維持新 GUID（遊戲端 GameTimeBootstrap 仍佔用原 GUID）。

## 1.0.20

- 收錄遊戲專案的通用工具：PoolMgr／PoolGobj、TimeMgr（Scale／Frame 注入）、MaterialModifier、Transform／RectTransform 擴充、AIPathHelper、UIPunct、LogService（上傳網址可設）。新型別在 BMC.Core 命名空間。

### 量測點
- EventHandler.Send 加 ProfilerMarker（名稱帶 event id，每 id 只配置一次）；新增 PoolProfiler（供 PoolMgr 接線）、MemorySnapshotCmd（開發包／Editor 記憶體快照，正式包空實作）。
