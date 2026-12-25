# BMC.PixelUI

Reference BMC.PixelUI from the game hot-update assembly. Register BMC.PixelUI with HybridCLR and load BMC.PixelUI.dll before the game assembly. The base player and base framework packages should not reference it.

Create the atlas with the consumer's sprite loader and complete each request on the UI thread. Pass null when a load fails. Focus and pager components accept a USS class-name mapping, and the pager accepts a predicate for scopes that manage their own navigation. Inject layout thresholds, frame theme identifiers and world-to-panel projection from the consumer.

FrameSkin applies classes without reading game settings. TutorialImage creates and sizes the image; the consumer supplies loading, localization and input. The Editor assembly provides PixelTextureImport.ConfigureFrame and ConfigureIcon; asset paths and menu commands belong to the consuming project.

## 1.1 panels and hints

SettingListPanel, KeyHint, QtyPicker and JoypadHintShell need BMC.Input 1.3.0. Wire localize, frame bind, icon apply, save keys and action-description callbacks from the consumer before first use. KeyboardPanel / named settings pages that open with UniTask stay in the game assembly; they subclass SettingListPanel when shared.

## 1.3 motion

Create one UiMotionPlayer per panel and call Stop from OnClose. Pass the JoypadPanel so any button first jumps to the finished state and then acts normally. Lengths and per-frame shapes live in UiMotion; panels do not write their own seconds. Wire UiMotion.Source to the player setting (Standard, Slow, Reduced). Play is the entry for a custom one-off step; it respects the same setting. After chains several steps into one sequence. For a screen where the first press only finishes the animation, pass no panel, set skipOnPointer to false and check the result of Skip.

## Quantity picker

QtyPicker owns the layout, keys and clamping. Pass a QtyExtra as the last argument of Open to show the remaining count and the money cell, to block confirming with a reason, or to change what "all" selects. Cells without a function stay hidden. Wire CreateItemCell, BindItemCell and BindMoneyIcon before creating the first picker, and style the bmc-qty classes in the consumer's USS.

## Generators

All Python entry points support --help. The glyph and key generators use Pillow. Aseprite is required for glyph and frame export; key export can also fall back to Pillow.

- gen_frame_uss.py takes the target USS, palette IDs and optional relative sprite directory.
- gen_frame_set.lua takes Aseprite script parameters source-dir, sprites-dir, light-palettes and dark-palettes. Each palette file returns a table of entries with id, line, fill, light, dark, shadow and corner.
- gen_dark_theme.py takes a JSON configuration: styles entries contain sources, output and optional extraRules. Optional lightPalettes and darkPalettes configure frame palette conversion. messageStyle selects a message-window stylesheet. Paths are relative to the calling working directory unless absolute.
- gen_glyph_icons.py takes source and sprite directories, a catalog path, Aseprite and font paths, and the catalog sprite URL prefix. Keep existing PNG meta templates in the sprite directory.
- gen_key_icons.py takes source and sprite directories and a palette JSON file mapping character keys to RGBA arrays (the background key maps to null). Existing KEYS.png.meta is preserved; new atlases use ICON.png.meta as a template.
