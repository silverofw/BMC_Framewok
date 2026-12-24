# Changelog

## 1.2.0

- `SettingListPanel.SelectGlyph`：「↑↓ 選擇」提示的圖名可以由專案換成只畫上下的圖。不設定就照舊顯示整顆十字鍵。
- **行為改變**：`SettingListPanel` 分頁清單的換頁鍵從 LB／RB 與右搖桿左右，改成只有 LT／RT。底部提示的 LT、RT 併成一組，前一顆掛 `bmc-keyhint--lead`。專案有注入 `TryPageHint` 的，要改成認 `TriggerL`／`TriggerR`。

## 1.1.3

- gen_dark_theme.py: rules already scoped to `.bmc-theme--dark` are handwritten. They are no longer converted, and generated rules leave out the properties they set.

## 1.1.2

- `UiIconAtlas` 找切片改用載入時建好的名稱表，不再每次逐張讀 `Object.name`（每讀一次就配置一個字串）。

## 1.1.1

- 有靜態欄位的型別標上 Unity 6.7 的靜態生命週期屬性：會在執行中改變的狀態用 `[AutoStaticsCleanup]`（型別改為 `partial`），固定不變的用 `[NoAutoStaticsCleanup]`，Project Auditor 不再報 UAL0010／UAL0013。開著 Domain Reload 時執行行為不變。

## 1.1.0

- SettingListPanel base (frame / localize / pager inject).
- KeyHint (icon apply + pulse interval inject).
- QtyPicker generic core (item cell inject).
- JoypadHintShell (pad layout + remap; action text inject). Depends on BMC.Input 1.3.0.

## 1.0.0

- Shared atlas loading, focus corners, page controls, compact layout and pixel outlines.
