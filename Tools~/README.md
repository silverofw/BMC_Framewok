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
| `ASEPRITE` | 可選；`png2ase.py` 的 Aseprite.exe |

## 遊戲端

專案保留原路徑的一層轉呼叫（參數與 Skill 寫法不變），例如 Game001 的 `Tools~/unity.ps1`、`ArtProject~/Aseprite/png2ase.py`。

設計依據：Game001 wiki `eng/note_unity_cli_eval`、`eng/plan_framework_extraction`。
