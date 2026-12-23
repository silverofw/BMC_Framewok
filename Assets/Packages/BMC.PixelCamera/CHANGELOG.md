# Changelog

## 1.0.1 - 2026-12-23

- 有靜態欄位的型別標上 Unity 6.7 的靜態生命週期屬性：會在執行中改變的狀態用 `[AutoStaticsCleanup]`（型別改為 `partial`），固定不變的用 `[NoAutoStaticsCleanup]`，Project Auditor 不再報 UAL0010／UAL0013。開著 Domain Reload 時執行行為不變。

## 1.0.0 - 2026-12-18

### Added
- `PixelCameraMath`（世界相機整數縮放／離屏解析度／格數），基準格共用 `BMC.Core.PixelGrid`。
