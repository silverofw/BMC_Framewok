# BMC.Build

## 1.13.0

- Requires Unity 6.6 or newer. BuildProfile stores the CDN platform folders in a natively serialized Dictionary<BuildTarget, string> (platformFolderNames) instead of a list.
- The old platformFolders list is kept as a hidden field. OnValidate merges it into platformFolderNames and clears it, and GetPlatformFolder still reads it for an asset that has not been migrated yet. The field is now private.

## 1.12.0

- Add the Build Variants asset (Assets > Create > BMC > Build Variants). Each variant names a Unity Build Profile, the defines it must have and must not have, the full-version groups flag, and its bat file and log folder. BMC/Build > 產生各版本的 build bat writes one bat per variant and checks every variant's defines first.
- CI accepts -bmcVariant <id>: it switches to that variant's Build Profile, checks its defines and applies its full-version flag before Generate, BuildAll and BuildCodePatch. -bmcRequiredDefine now accepts a comma-separated list.
- Without a Build Variants asset nothing changes: the build_demo and build_full menus and the existing arguments keep working.
- Add the YooAsset filter rule CollectUnlessProjectOverride: skip a package sample asset when the project folder (collector UserData, default Assets/yoo/DefaultPackage/UIT) has a file with the same name.
- Player builds always turn off EditorUserBuildSettings.buildScriptsOnly, which HybridCLR's AOT strip step can leave on after a domain reload (the build then fails with "Cached scene list differs from what is being built").
- The dynamic font cleaner treats a font as clean only when both its glyph table and character table are empty.

## 1.11.0

- Share player build flags, offline publishing configuration, Edit Mode batch tests, and the shared CDN/version and resource fallback policies.

## 1.10.0

- Clear opted-in dynamic TMP fonts before building resource packages and after leaving Play Mode.
- Add a manual cleanup menu. Projects without uGUI 2.x can use BMC.Build without the TextMeshPro editor assembly.
