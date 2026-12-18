# Changelog

## 1.2.0

- 合併 wx-t745（1.1.0）與 wx-t734／wx-t732（1.0.20～1.0.21）兩條線，內容如下兩段。

## 1.1.0

- Opt-in Windows player aspect locking and project-supplied save migrations. Save resets and migration policies remain the caller’s responsibility.

## 1.0.21

- wx-t732：PoolMgr.Get／Recycle 接 BMC.Core.Pool.Get／Recycle ProfilerMarker。
- wx-t734 退回修改：Pool／擴充／AIPathHelper／UIPunct／LogService／MaterialModifier 改回 Game001 原 GUID。TimeMgr 維持新 GUID（遊戲端 GameTimeBootstrap 仍佔用原 GUID）。

## 1.0.20

- 收錄 Game001 通用工具（wx-t734）：PoolMgr／PoolGobj、TimeMgr（Scale／Frame 注入）、MaterialModifier、Transform／RectTransform 擴充、AIPathHelper、UIPunct、LogService（上傳網址可設）。新型別在 BMC.Core 命名空間。
