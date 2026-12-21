# Changelog

## 1.3.0

- 需要 Unity 6.6 以上。UIImage 的語系圖改用 Unity 原生序列化的 Dictionary（sprites），查詢不用再逐筆比對。
- 舊的 localizedSprites 清單保留為隱藏欄位，還沒轉換的物件執行期照樣讀得到。Inspector 會提示並提供「轉換成新格式」，選單 BMC/UI/轉換 UIImage 語系圖 可一次轉完專案裡的 prefab 與開著的場景。
- Basic Controls 範例的 PreviewPanel 已轉成新格式。

## 1.2.0

- 合併 wx-t745（1.1.0）與 wx-t734／wx-t732（1.0.20～1.0.21）兩條線，內容如下兩段。

## 1.1.0

- Localization inspectors use explicit language preview and a project-supplied text lookup. Remove project copies of the inspectors before enabling the package versions.

## 1.0.43

- wx-t734 退回修改：PointerBtn／SliderControl／UIPanelAnima 改回 Game001 原 GUID；補 SafeAreaHelper（原 GUID `6131462f…`，Patch.unity 自動接上）。UIPointer／ErrorPanel 查證無引用，不搬。

## 1.0.42

- 收錄 Game001 uGUI 工具（wx-t734）：PointerBtn、SliderControl、UIPanelAnima。命名空間 BMC.UI。
