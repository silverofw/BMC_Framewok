# BMC.Build

BMC 的出版流程：HybridCLR 熱更 DLL、YooAsset 資源包、CDN 部署資料夾與母包。專案專屬的設定集中在 BuildProfile 資產裡，`CI` 類別提供 batchmode 進入點，`BMC/Build/產生 build.bat` 可以做出不開 Unity 介面的打包腳本。各版改了什麼見 [CHANGELOG.md](CHANGELOG.md)。

## 出母包後的熱更方法自檢（1.19.0 起）

出完 Windows 母包會自動開一次那份包，把每個熱更方法先轉換一遍（不執行），有跑不起來的就算出包失敗。這類錯在編輯器裡看不到。

- 專案要用 BMC.Update 1.1.0 以上的 `PatchLauncher` 啟動；線上版與 Steam 版請用 BMC.Update 1.2.0、BMC.Steam 1.1.2 以上。沒有用的專案會寫明「沒有檢查」並照常出包。
- 報告在 `Library/BMCHotCheck/report.txt`，那次啟動的紀錄在同資料夾的 `player.log`。
- 「熱更方法失敗」會擋；「泛型方法失敗」只列出，裡面可能有遊戲不會呼叫的方法，請看過再決定。
- 暫時略過：環境變數 `BMC_SKIP_HOTCHECK=1`，或 Unity 命令列加 `-bmcSkipHotCheck`。
- 它只查程式能不能執行，畫面與數值仍要實際玩過。

## 字型子集化（1.17.0 起）

完整的中日文字型動輒 6–12 MB。只留遊戲實際會顯示的字可以把字型縮到 1 MB 左右，但之後只要文案多了一個字，那個字就會變成方框，或掉到系統字型。這個工具負責三件事：收字、產生子集、打包前檢查缺字。

### 開啟

1. 用 `Assets > Create > BMC > Font Subset Settings` 建立一份設定。整個專案只能有一份。**沒有這份資產，整個功能就是關閉的**，打包不受影響。
2. 填 `languages`（例如 `tc`、`sc`、`jp`、`en`）。`common`（共用）不用填，一定會有。
3. 填 `sources`：遊戲的字從哪些檔案來。路徑都相對專案根目錄、斜線用 `/`。`*`、`?` 是萬用字元，`**` 代表任意層資料夾。萬用字元不比對 `.` 開頭的名稱。`excludes` 填的字樣只要出現在「`/`＋相對路徑」裡，那個檔案就不收。

   | 種類 | 收哪些字 |
   |---|---|
   | `XlsxColumns` | 第 1 列是標題列，不收。標題符合 `columns` 的欄：整格文字收進該欄的語言。其他欄：非 ASCII 字收進 `language` |
   | `XlsxAll` | 第 1 列是標題列，不收。所有字串格的非 ASCII 字收進 `language` |
   | `TextFile` | 以 UTF-8 解讀（解不開的位元組略過），收非 ASCII 的可列印字 |
   | `JsonStrings` | 每一個 JSON 字串（鍵與值）解開跳脫後整段收進 |
   | `Uxml` | `text`、`label`、`tooltip`、`value` 屬性的值 |
   | `UssContent` | `content: "…"` 的值 |
   | `CSharpStrings` | 去掉註解後，字串常值裡的非 ASCII 字 |
   | `Srt` | 去掉序號、時間碼與 `<…>` 標籤後的字幕文字。語言看 `srtLanguages`：路徑含某段字樣就算某個語言，第一個符合的算；都不符合時用 `language` |

   所有語言收完都只留可列印字（控制字元、格式字元、空白類分隔字元、私用區、未指派的碼位都會濾掉，一般空白例外）。
4. `includeAscii` 與 `baseCharacters` 是每套字型都收的基本字元，預設是 ASCII 可列印字加上常用全形標點、全形英數與符號。
5. 填 `fonts`，每套字型一筆：
   - `name`：代號，只能用英數、底線、減號。
   - `sourceFont`：完整字型的原檔，建議放在 `Assets` 外面，才不會被打進包。
   - `outputFont`：遊戲實際使用的子集字型。
   - `languages`、`includeCommon`：這套字型要收哪些語言的字。
   - `familyName`（必填）、`postScriptName`、`uniqueIdSuffix`：子集字型的新名字。很多字型的授權（例如 SIL OFL）保留了原字型名稱，修改版（含子集）不能沿用原名。nameID 1、4、16 換成家族名，6 換成 PostScript 名，3 換成「PostScript 名＋後綴」。CFF 裡的名稱一併改掉。版權（nameID 0）與授權文字（nameID 13、14）原樣保留。
   - `reportLanguage`（選填）：額外列出這個語言裡、完整字型本來就沒有的字。只列出，不擋打包。

### 選單：BMC/Build/字型

- **匯出字集**：收字，寫出 `Library/BMCFontSubset/charset_<代號>.txt`（依碼位排序、UTF-8、不換行）與 `summary.json`（各來源的檔案數、各語言字數、各字型字數）。
- **檢查缺字**：重新收字，比對每套子集字型，結果寫在 `Library/BMCFontSubset/check.json`：
  - `missing_in_build`：完整字型有、子集沒有。一定要重新產生子集。
  - `not_in_full_font`：完整字型本來就沒有，交給系統字型備援。只列出。
- **重新產生子集**：先收字，再呼叫套件裡的 `Tools~/font_subset.py`（Python 3 + fontTools）切出子集、改名，覆蓋 `outputFont`，最後再檢查一次。
  - 依序找 `py -3`、`python`、`python3`。找不到裝有 fontTools 的 Python 時會提示安裝：

    ```
    py -m pip install fonttools
    ```

  - 同樣的完整字型配同樣的字集，產生出來的檔案每次都一模一樣（不更新 `head.modified`）。

收字和檢查都在 C# 裡做，只有產生子集要用 Python。

### 打包前檢查

`BuildRunner` 出母包（`BuildAll`、`BuildOffline`）與只出熱更（`BuildCodePatch`）時，都會在動到任何檔案之前跑一次缺字檢查：

- 有 `missing_in_build`：中止打包，並在 Console 列出缺的字。
  - 這趟不出母包（只出熱更或只出資源）時，訊息會另外提醒：補完子集後字型要跟著這次更新一起送出。字型打進資源包的，重新打資源包就會帶上新字；母包裡也有一份的（例如 Resources 或內建場景引用到），那一份要重新出母包才會換。
- 只有 `not_in_full_font`：只記警告。
- 暫時要跳過：設環境變數 `BMC_SKIP_FONTCHECK=1`，或在 Unity 命令列加 `-bmcSkipFontCheck`。

不開 Unity 介面時用 `CI.RunFontCheck`：

```
Unity.exe -batchmode -nographics -projectPath <專案> -executeMethod BMC.Build.Editor.CI.RunFontCheck
```

結束碼：0 通過（沒有設定或已設跳過也算），1 沒跑完（設定有誤、讀檔失敗），2 子集缺字。

專案有設定時，`BMC/Build/產生 build.bat` 產生的腳本會在 Generate 之前先跑這一趟。

檢查只會寫到 `Library/BMCFontSubset/`，不會動到任何受版控的檔案。
