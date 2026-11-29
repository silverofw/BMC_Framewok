# BMC Sprite Stack (`com.bmc.spritestack`)

BMC Studio 通用的 **Sprite Stacking（層疊體素）** 與 **像素光線追蹤（3D Voxel DDA）** 底層套件，無任何第三方套件依賴，可直接安裝於任何 Unity 6 專案的 UGUI / 片頭演出 / 像素建模展示場景。

## 安裝方式（`Packages/manifest.json`）

```json
"com.bmc.spritestack": "https://github.com/silverofw/BMC_Framewok.git?path=/Assets/Packages/BMC.SpriteStack"
```

本機共同開發時也可暫時指向相對路徑：

```json
"com.bmc.spritestack": "file:../../BMC_Framewok/Assets/Packages/BMC.SpriteStack"
```

使用 `.asmdef` 的專案請於 `references` 加入 `"BMC.SpriteStack"`。

## 核心模組（`namespace BMC.SpriteStack`）

| 類別 | 用途 |
| :--- | :--- |
| `PixelCanvas` | 固定邏輯解析度 `FrameW × FrameH`＋整數倍 `SubScale` 的零 GC `Color32[]` 畫布，內建 `FilterMode.Point` 貼圖、UI `Sprite` 生成與釋放、`PutBlock`、`DrawStar`、`Hex` 等基礎繪圖工具。 |
| `VoxelGrid` | 3D 體素容器（`Width × Depth × Height`），支援由四向正交輪廓（Visual Hull）自動雕刻實體，亦支援直接寫入每個體素顏色並依任意原點排序放射展開點。 |
| `VoxelDdaRenderer` | 零 GC 正交 3D Voxel DDA 光線追蹤器，在任意 `(pitchDeg, yawDeg)` 視角下將 `VoxelGrid` 繪製到 `PixelCanvas`，並支援 `BevelRim` 斜邊修色與方向亮度遮罩。 |
| `SliceStackBuilder` | 在傳統橫向 `slices.png`（左→右為底層→頂層）與 `VoxelGrid` 之間雙向轉換，並支援從無 Read/Write 權限的貼圖讀取。 |
| `SpriteStackTurntable` | 掛載在 UI `Image` 上即可使用的開箱即用元件，輸入 `slices.png` 與切片數即可在遊戲中即時旋轉傾斜 3D 體素。 |

## 快速範例

```csharp
using BMC.SpriteStack;
using UnityEngine;

// 1. 建立畫布與體素模型
var canvas = new PixelCanvas(47, 33, subScale: 4);
var grid = new VoxelGrid(31, 21, 11);
// ... 填入 grid.Top/Front/Back/Side 與遮罩，呼叫 grid.CarveVisualHull();

// 2. 任一幀執行 3D 正交光線追蹤
canvas.Clear();
VoxelDdaRenderer.Render(grid, canvas, pitchDeg: 35f, yawDeg: -28f);
canvas.Apply();
```
