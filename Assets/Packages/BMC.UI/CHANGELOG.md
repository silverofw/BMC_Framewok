# Changelog

## 1.3.1

- `UIPanel.ClosePanel` 改由 `UniTaskVoid` 執行關閉流程，簽名不變；例外改走 UniTask 的統一處理。

## 1.3.0

- 需要 Unity 6.6 以上。UIImage 的語系圖改用 Unity 原生序列化的 Dictionary（sprites），查詢不用再逐筆比對。
- 舊的 localizedSprites 清單保留為隱藏欄位，還沒轉換的物件執行期照樣讀得到。Inspector 會提示並提供「轉換成新格式」，選單 BMC/UI/轉換 UIImage 語系圖 可一次轉完專案裡的 prefab 與開著的場景。
- Basic Controls 範例的 PreviewPanel 已轉成新格式。

## 1.2.0

- 合併 1.1.0 與 1.0.20～1.0.21 兩條線，內容如下兩段。

## 1.1.0

- Localization inspectors use explicit language preview and a project-supplied text lookup. Remove project copies of the inspectors before enabling the package versions.

## 1.0.43

- 退回修改：PointerBtn／SliderControl／UIPanelAnima 改回來源專案的原 GUID；補 SafeAreaHelper（原 GUID `6131462f…`，Patch.unity 自動接上）。UIPointer／ErrorPanel 查證無引用，不搬。

## 1.0.42

- 收錄遊戲專案的 uGUI 工具：PointerBtn、SliderControl、UIPanelAnima。命名空間 BMC.UI。
