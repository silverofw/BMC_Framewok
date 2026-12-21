# Changelog

## 1.0.0

- 把啟動更新流程收成套件：PatchLauncher（版本檢查、逐包更新、補 AOT 元資料、載入熱更 DLL、進入第一個場景）、PatchWindow（接 BMC.UIToolkit 的 PatchView）、YooAsset 更新狀態機與事件。
- `AppVersionCheck`：遊戲內讀 AppVersion.json，有比安裝包新的 latestAppVersion 就回傳（顯示「有新版本」提示用），網址組法同 PatchLauncher。
- 保留 CDN 通道、最低 App 版本、斷網退回安裝包內建資源、更新提示。CDN 網址、AppVersion 規則與「上次成功版本」的 PlayerPrefs key 沿用 BMC.Build.Runtime。
