# BMC.Build

## 1.19.0

- After every Windows player build, BuildAll starts the new player once with BMC.Update's HotMethodCheck and stops if a hot-update method cannot run in it. A missing report, a timeout (5 minutes) or a checker error also stops the build, before the baseline is archived. Generic methods that fail are listed but do not stop the build.
- When the project does not use BMC.Update 1.1.0 or newer, or the target cannot run on this machine, the log says the build was not checked and it continues. Skip with BMC_SKIP_HOTCHECK=1 or -bmcSkipHotCheck.
- The report and the player log are written to Library/BMCHotCheck.
- Use BMC.Update 1.2.0 and BMC.Steam 1.1.2 or newer for online and Steam builds; earlier versions may contact the CDN or restart through Steam during the check.

## 1.18.0

- Add LibIl2CppFix, which runs before every player build and corrects a mistake in HybridCLR 10.0.0 on Unity 6000.7. IsValidVirtualMethodPointer does not exclude the "entry point not found" stub, so generic methods missing from the player (for example Dictionary<string, (int, int)>.set_Item) throw "AOT generic method not instantiated in aot" even though their supplementary metadata loaded. With the fix they fall back to the interpreter. The installed libil2cpp lives under Library, so the file is checked on every build; an already corrected file is left alone, and unrecognised content stops the build.
- Player builds made before this fix must be rebuilt: it changes native code and cannot be delivered as a hot update.

## 1.17.1

- The missing-character message for builds without a player no longer assumes the fonts live only in the player. It now says to regenerate the subset and ship the fonts with the same update: fonts packed into asset bundles change with the rebuilt bundles, and a copy inside the player (for example through Resources or a built-in scene) still needs a new player build.

## 1.17.0

- Add font subsetting (Editor/FontSubset). A FontSubsetSettings asset (Assets > Create > BMC > Font Subset Settings, one per project) lists where the game's text lives (xlsx columns or whole sheets, plain text, JSON strings, UXML attributes, USS content, C# string literals, SRT subtitles by file name), the base characters and the fonts to subset (full source font, output font, languages, new family and PostScript names). Without the asset the feature is off.
- BMC/Build/字型 menus: export the charsets, check for missing characters, and regenerate the subset fonts. Collecting and checking run in C#; regenerating calls Tools~/font_subset.py and needs Python 3 with fontTools (py -m pip install fonttools). Subset fonts are renamed (name IDs 1, 3, 4, 6, 16 and the CFF names) because licences such as the SIL OFL reserve the original name; the copyright and licence entries (name IDs 0, 13, 14) are kept.
- BuildRunner checks the subset fonts before it touches any file, both for full builds and BuildCodePatch. A character that the full font has but the subset lacks stops the build and is listed; characters the full font does not have are only listed. When the build does not make a player the message says the fonts only change with a new player build. Skip with BMC_SKIP_FONTCHECK=1 or -bmcSkipFontCheck.
- Add CI.RunFontCheck (exit 0 pass, 1 could not run, 2 missing characters). Generated build bat files run it before Generate when the project has the settings asset, and the failure log tail also picks up [FontSubset] lines.
- Results are written only to Library/BMCFontSubset (charset_<font>.txt, summary.json, check.json).

## 1.16.0

- Add BuildProfile.protectShippedVersions (off by default). When it is on, BuildAll stops before touching any file if the current version has already shipped, meaning its BuildBaseline/<Build Profile>/<version> folder is tracked in git. Rebuilding such a version would overwrite the CDN resources and the frozen baseline that players' installed builds rely on. If git cannot be used, an existing baseline folder counts as shipped.
- BuildCodePatch is not affected. Pass -bmcReplaceShipped to replace a shipped build on purpose.

## 1.15.1

- Fix compile errors with HybridCLR 10: AotGenerate referenced HybridCLR's internal CheckSettings class directly (CS0122). It is now set through reflection, and generation stops with a clear message if a future HybridCLR version renames it.

## 1.15.0

- Generate no longer clears the build cache. HybridCLR's stripped-AOT step builds a temporary player with BuildOptions.CleanBuildCache, which wiped the incremental IL2CPP cache, so the player build right after it recompiled every generated C++ file. AotGenerate.GenerateAll runs the same steps in the same order without that option; BuildRunner.Generate, the full-mode BuildAll and BuildScript.BuildPatch use it.
- To get the old behaviour pass -bmcCleanBuildCache or set AotGenerate.KeepBuildCache to false. HybridCLR older than 10 and Tuanjie always use PrebuildCommand.GenerateAll.

## 1.14.0

- CI.RunAudit can act as a build gate. -bmcAuditGate <json> picks which issues count (rule ids, categories, minimum severity, include and exclude path prefixes; default ProjectSettings/BMCAuditGate.json), -bmcAuditBaseline <json> is the accepted list (default ProjectSettings/BMCAuditBaseline.json) and -bmcAuditWriteBaseline rewrites it. The run exits 2 when an issue is not in the baseline and writes audit_diff.json and audit_diff.md next to the report. Issues are matched by rule id, category, path and description, not by line, so moving code does not count as new.
- Without a gate or baseline argument RunAudit only writes the report, as before.
- Add two Project Auditor rules: BMC0001 (video clip import has transcoding on, with a fixer) and BMC0002 (texture larger than the size limit, default 1024x1024, is uncompressed).
- Add BMC/Build/Project Auditor menus: compare with the baseline, update the baseline and create the gate file. They are disabled in Play Mode.
- Generated build bat files run the audit gate before Generate when the project has ProjectSettings/BMCAuditGate.json (Player code only).
- AotReferences no longer raises the UAC0005 warning on Unity 6.7 (the one-off AppDomain.GetAssemblies call is documented and suppressed).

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
