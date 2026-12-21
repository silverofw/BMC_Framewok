# Changelog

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
- wx-t736：`PixelGrid`（640×360 基準格與整數倍率），供 UIToolkit／PixelCamera 共用。

## 1.2.0

- 合併 wx-t745（1.1.0）、wx-t734（1.0.20～1.0.21）與 wx-t732 量測點三條線，內容如下。

## 1.1.0

- Opt-in Windows player aspect locking and project-supplied save migrations. Save resets and migration policies remain the caller’s responsibility.

## 1.0.21

- wx-t732：PoolMgr.Get／Recycle 接 BMC.Core.Pool.Get／Recycle ProfilerMarker。
- wx-t734 退回修改：Pool／擴充／AIPathHelper／UIPunct／LogService／MaterialModifier 改回 Game001 原 GUID。TimeMgr 維持新 GUID（遊戲端 GameTimeBootstrap 仍佔用原 GUID）。

## 1.0.20

- 收錄 Game001 通用工具（wx-t734）：PoolMgr／PoolGobj、TimeMgr（Scale／Frame 注入）、MaterialModifier、Transform／RectTransform 擴充、AIPathHelper、UIPunct、LogService（上傳網址可設）。新型別在 BMC.Core 命名空間。

### wx-t732 量測點
- wx-t732：EventHandler.Send 加 ProfilerMarker（名稱帶 event id，每 id 只配置一次）；新增 PoolProfiler（供 PoolMgr 接線）、MemorySnapshotCmd（開發包／Editor 記憶體快照，正式包空實作）。
