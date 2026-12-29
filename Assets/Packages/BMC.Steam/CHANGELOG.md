# Changelog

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
