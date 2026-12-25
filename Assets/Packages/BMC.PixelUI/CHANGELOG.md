# Changelog

## 1.6.0

- `UiMotionPlayer.After(秒, 做什麼)`：過幾秒做一件事，把好幾個動作排成一段；跟著玩家的快慢走，減少時當場做。
- `UiMotionPlayer.Burst(從哪裡, 場景)`：不蓋印也能晃一下、散碎片。`Stamp` 多一個參數 `bits`，給 false 只晃不散碎片。
- `Skip` 會把演完才接著演的也一起跳完。
- 建構子多一個 `skipOnPointer`：「還在演的第一下只跳到演完」的畫面給 false、也不給面板，自己看 `Skip` 的回傳。

## 1.5.0

- `SettingListPanel` 自己播動效：開窗、按下、換頁，`CanApply` 回 false 時那一列左右晃。子類別要加別的動作用 `Motion`，不用另外建。覆寫 `OnClose` 的要叫 `base.OnClose()`。
- 新增 `UiMotion.Swing`：停著的圖輪流加上、拿掉一個 class，跟著玩家的快慢走，元素離開畫面就停。

## 1.4.0

- `QtyPicker` 換版面：左邊道具圖，右邊加減、進度條與兩格資料，底下一列「1 個、全部、確定」；加減與取消的按鍵寫在按鍵列，拿掉獨立的提示行與取消鈕（點黑幕照樣取消）。
- 新增 `QtyExtra`，經 `Open` 最後一個參數傳入：左格（留下、買完有）、右格（得到、要付）、不能確定的原因、「全部」選幾個。沒傳的格子不顯示，原本的呼叫不用改。
- 新增 `QtyPicker.BindMoneyIcon`（右格的圖）與 `Denied`（不能確定時按了確定）。
- **樣式要跟著補**：新增 `bmc-qty__body`、`__side`、`__gauge`、`__gauge-fill`、`__extra`、`__cell`、`__cell--remain`、`__cell--money`、`__cell--short`、`__cell-caption`、`__cell-line`、`__cell-icon`、`__cell-value`、`__action--ok`、`__action--blocked`；`bmc-qty__hint` 不再使用。

## 1.3.0

- 新增 `UiMotionPlayer`：一張面板的動效（開窗、依序打開、按下、換頁、不能按、停著換圖、停著的角色、數字跑動、拿到東西、蓋印）。給了 `JoypadPanel` 就會在每次按鍵之前先跳到演完。
- 新增 `UiMotion`：每個動作的長度與每一格的樣子集中在這裡；`UiMotion.Source` 接玩家選的標準、慢一點、減少，沒接就是標準。
- 新增 `UiTimeline`：走真實時間的小時間軸，`Skip` 直接跳到演完。
- 選取角標與換頁箭頭跟著 `UiMotion` 的快慢走；減少時箭頭不跳，角標照播。
- 需要 BMC.UIToolkit 1.13.0（`JoypadPanel.BeforeInput`）。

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
