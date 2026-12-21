# BMC.EditorTools

## 1.1.2

- Pixel art texture setup uses spriteGenerateFallbackPhysicsOutline on Unity 6.7 and newer (the old spriteGenerateFallbackPhysicsShape name is kept for older editors).

## 1.1.1

- OpenAPI generator: when two operations produce the same inline model name, keep the last definition and log a warning instead of failing (matches the previous generator's output).

## 1.1.0

- Move the project OpenAPI C# client generator into BMC.EditorTools. It uses the .NET JSON reader and preserves hand-written files in its output directories.

## 1.0.1

- wx-t734 退回修改：PageDebugTool／Page 工具／PixelArtTextureSetup／TextureArrayCreator 改回 Game001 原 GUID。

## 1.0.0

- 初版：PageDebugTool、Page 預覽工具、PixelArtTextureSetup、TextureArrayCreator（wx-t734）。組件名 BMC.EditorTools。CustomEntryGates／CustomPageEditorWindow 留遊戲。
