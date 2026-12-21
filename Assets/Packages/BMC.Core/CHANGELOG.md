# Changelog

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
