# BMC.InfiniteMap Tools~

從 Game001 搬入（wx-t742）。

- `ruletile_sim.py`：照 Unity RuleTile 規則在 Python 挑圖。預設讀 `D:/BMC/Game001/Assets/yoo/DefaultPackage/`，可用 `set_package_root` 或環境變數 `BMC_TILE_PACKAGE` 覆寫。
- 專案端 `ArtProject~/Aseprite/GROUND/ruletile_sim.py` 為薄轉呼叫。
