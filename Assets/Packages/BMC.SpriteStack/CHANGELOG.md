# Changelog

## [1.0.0] - 2026-11-29
### Added
- 初版從 Game001 抽離並通用化為獨立 UPM 套件 `com.bmc.spritestack`（無額外第三方套件依賴）。
- `PixelCanvas`：零 GC 邏輯像素格畫布，支援整數倍 `SubScale`、`FilterMode.Point` 貼圖與 `Sprite` 生命週期、像素方塊與星芒繪製輔助。
- `VoxelGrid`：通用 3D 體素模型容器，支援四向正交視覺殼體（Top / Front / Back / Side Visual Hull）雕刻、Bevel 邊緣快取與中心放射展開點排序。
- `VoxelDdaRenderer`：零 GC 3D 正交 Voxel DDA 光線追蹤繪製器，支援任意 `pitch` / `yaw` 視角與四向貼面／直接體素色彩投影。
- `SliceStackBuilder`：支援從橫向 `slices.png` 條帶匯入體素模型（含非 Read/Write 貼圖回退讀取），亦可將 `VoxelGrid` 烘焙為水平 `slices.png`。
- `SpriteStackTurntable`：可掛載於 UGUI `Image` 的通用 3D 旋轉展示元件。
