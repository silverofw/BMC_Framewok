# Changelog

## 1.1.2

- 看過紀錄的預設位置在編輯器裡跟著 `SaveMgr.EditorRoot`（需要 BMC.Core 2.3.3 以上），Edit Mode 測試不會寫進玩家的紀錄。打包後不變。

## 1.1.1

- 有靜態欄位的型別標上 Unity 6.7 的靜態生命週期屬性：會在執行中改變的狀態用 `[AutoStaticsCleanup]`（型別改為 `partial`），固定不變的用 `[NoAutoStaticsCleanup]`，Project Auditor 不再報 UAL0010／UAL0013。開著 Domain Reload 時執行行為不變。

## 1.1.0

### Added
- 播放器可由專案提供美術像素的 UI 點數。畫面尺寸與雙倍退路使用同一設定，既有呼叫保留原預設。

## 1.0.0 - 2026-12-18

### Added
- `CutsceneManifest`／`CutsceneRoute`／`CutsceneClip`／`CutsceneTimeline`／`CutsceneView`／`CutsceneUnlockStore`；片名註冊與 TbCutscene 查表留遊戲（`IsKnownClip`／`GetRng`）。
- Tools~：`build_cutscene.py` 與 `/cutscene` 時間軸（從遊戲專案搬入）。
