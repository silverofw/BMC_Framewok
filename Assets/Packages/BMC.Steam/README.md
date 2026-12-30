# BMC.Steam

Add Steamworks.NET 2025.163.0 to the consumer's Unity manifest using the upstream Git dependency:

    https://github.com/rlabrecque/Steamworks.NET.git?path=/com.rlabrecque.steamworks.net#2025.163.0

Add BMC.Steam to an AOT assembly's references. Remove the consumer's embedded copy of Steamworks.NET when switching to the Unity package. Author Steam Settings assets with the App IDs for that project. In Steam player builds call SteamManager.TryInitialize with the selected settings asset before looking up the player or language. Let the consumer choose the build flags and assets for Demo and Full. When the App ID depends on build flags, SteamSettings.Create(appId, ...) builds the settings in code instead of an asset.

In the Editor, TryInitialize returns false unless the settings enable Initialize In Editor. With it enabled the Editor talks to the running Steam client (no restart through Steam and no quit on a missing library), which lets a project test Steam features without a player build.

Keep game-specific data such as achievement IDs, DLC content mounting and login payloads in the project. Replace Steam calls using SteamAchievements, SteamEntitlements and SteamClientInfo. Check TryGetOwnership before interpreting the result so a missing Steam session does not read as an unowned game.

SteamPipe uses Tools~/upload_steam.ps1. It only uploads: the generated app build always has an empty SetLive, so setting a build live stays a manual step in Steamworks. Supply -ProjectRoot and a configuration file under the project (-ConfigPath, relative to ProjectRoot), using the provided example. Each target names app_id, depot_id, content_root (with {version}), and optionally exe_name, desc_prefix and exclusions (default steam_appid.txt, *.pdb, *DoNotShip*, *DontShip*; steam_appid.txt is always excluded). Command-line -AppId, -DepotId, -ContentRoot, -ExeName, -Desc and -Exclude override the file. The account comes from -Account, the STEAM_USER environment variable or steam_account; steamcmd from -SteamCmd, the STEAMCMD environment variable, steamcmd_path or common locations. The script never prompts: missing values stop it with an error, and steamcmd itself asks for a password only when it has no cached login. It checks that the content folder exists and holds the main executable (exe_name, or exactly one .exe). Use -Preview (alias -DryRun) to write and print the VDF files without calling steamcmd. When building first, pass a project-owned PowerShell entry point with -BuildScript and optional arguments in -BuildArguments.
