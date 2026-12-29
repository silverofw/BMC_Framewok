# BMC.Tools（不進 Unity）

通用 CLI／Python 工具，從各遊戲專案抽出。Unity 不會匯入 `Tools~`。

## 環境變數

| 變數 | 用途 |
| --- | --- |
| `BMC_PROJECT` | 遊戲專案根（`unity.ps1`／`guid.ps1`／`check_sprite_meta.py` 必填） |
| `BMC_LOG_DIR` | 可選；預設 `$BMC_PROJECT/Logs` |
| `BMC_FRAMEWORK` | 本框架庫根；遊戲端轉呼叫腳本用來找這裡 |
| `BMC_WIKI` | `wiki_lint.py` 的 wiki 目錄 |
| `BMC_WIKI_DEPTS_JSON` | 可選；部門清單 JSON（見 `wiki_depts.json`） |
| `BMC_WIKI_WE` | 可選；`wiki_refcheck.py` CLI 用的遊戲 `WebEditor~` |
| `ASEPRITE` | 可選；`png2ase.py` 的 Aseprite.exe |

## Wiki 頁面引擎

| 檔 | 用途 |
| --- | --- |
| `wiki_engine.py` | md 索引、`page`／`block`／`refcheck` 殼層；遊戲注入 generators／check_ref／wiring |
| `wiki_refcheck.py` | 全站產生區塊／引用檢查引擎；遊戲 wrapper 提供 `data_keys` |
| `wiki.html` | 瀏覽器頁面引擎（CSS／md 渲染／API 客戶端）；部門首頁是分類卡，左欄可找頁。部門、tag 與同義詞（`TAGS`）、分類卡（`TOPICS`，照 `tags` 篩選；沒給 `TAGS` 時照頁的 `topic` 分組，只排入口的部門用 `DEPTS.*.groups`）、舊頁轉址（`MOVED`）與參考庫由遊戲 `/wiki_site.js` 注入 |

## 遊戲端

專案保留原路徑的一層轉呼叫（參數與 Skill 寫法不變），例如遊戲專案的 `Tools~/unity.ps1`、`ArtProject~/Aseprite/png2ase.py`。

設計依據：遊戲專案 wiki `eng/note_unity_cli_eval`、`eng/plan_framework_extraction`。

## Unity CLI 出版設定

需要專案專用的出版設定時，傳 `-BuildSettingsPath` 的 JSON。依動作 `publish`、`steam`、`demo` 提供 `profile`、`method`、`arguments`、`output`、`requireCompletion`。未設定的欄位沿用框架預設。`output` 相對專案根，支援 `{version}`，設定時會檢查本輪的 exe 或 GameAssembly.dll。

The default Demo action targets BMC.Build 1.11.0: Generate, then CI.BuildAll with -bmcOffline -bmcRequiredDefine BMC_DEMO.

## Local editor HTTP

Use editor_http.Router to register exact routes, prefix routes, static files, redirects, and browser bridge callbacks. Subclass EditorHandler with the configured router. Each consumer owns its URL table, input validation and storage policies.
