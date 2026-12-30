# Changelog

## 1.2.0

- `upload_steam.ps1` only uploads: the app build VDF always carries an empty `SetLive`, and the `-SetLive` parameter and the `set_live` setting are gone (a leftover `set_live` is ignored with a warning).
- Targets can set `exe_name` (checked before upload) and `exclusions` (default `steam_appid.txt`, `*.pdb`, `*DoNotShip*`, `*DontShip*`); `-AppId`, `-DepotId`, `-ContentRoot`, `-ExeName`, `-Desc` and `-Exclude` override the file, and the config can set `output_dir`.
- The account and steamcmd path also come from the `STEAM_USER` and `STEAMCMD` environment variables. The script no longer prompts; missing values stop it with an error, so it can run unattended with a cached steamcmd login.
- VDF files are named after the App and Depot IDs; `-DryRun` is an alias of `-Preview` and prints the generated VDF.
- The script is saved with a UTF-8 BOM so Windows PowerShell 5.1 reads its messages correctly.

## 1.1.2

- Skip Steam initialisation, including the restart through Steam, when the player is started with `-bmcCheckHotMethods` for the post-build check. Normal launches are unchanged.

## 1.1.1

- Mark `SteamManager` with Unity 6.7 `[AutoStaticsCleanup]` (type is now `partial`) so Project Auditor stops reporting UAL0010/UAL0013. No behaviour change while Domain Reload stays on; with it off, the Steam state resets on entering Play Mode.

## 1.1.0

- Add SteamSettings.Create for settings chosen in code, for example an App ID that depends on build flags.
- Add the opt-in Initialize In Editor setting. Off by default, so existing projects keep the current Editor behaviour. When on, the Editor initializes Steam without restarting through Steam or quitting.

## 1.0.0

- Add a configurable Steam client lifecycle, language and player lookup, storefront, achievements, DLC and ownership queries.
- Add a SteamPipe helper that uses the consumer project's output folder and optional build script.
