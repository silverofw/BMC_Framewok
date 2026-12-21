# BMC.Steam

Add Steamworks.NET 2025.163.0 to the consumer's Unity manifest using the upstream Git dependency:

    https://github.com/rlabrecque/Steamworks.NET.git?path=/com.rlabrecque.steamworks.net#2025.163.0

Add BMC.Steam to an AOT assembly's references. Remove the consumer's embedded copy of Steamworks.NET when switching to the Unity package. Author Steam Settings assets with the App IDs for that project. In Steam player builds call SteamManager.TryInitialize with the selected settings asset before looking up the player or language. Let the consumer choose the build flags and assets for Demo and Full. When the App ID depends on build flags, SteamSettings.Create(appId, ...) builds the settings in code instead of an asset.

In the Editor, TryInitialize returns false unless the settings enable Initialize In Editor. With it enabled the Editor talks to the running Steam client (no restart through Steam and no quit on a missing library), which lets a project test Steam features without a player build.

Keep game-specific data such as achievement IDs, DLC content mounting and login payloads in the project. Replace Steam calls using SteamAchievements, SteamEntitlements and SteamClientInfo. Check TryGetOwnership before interpreting the result so a missing Steam session does not read as an unowned game.

SteamPipe uses Tools~/upload_steam.ps1. Supply -ProjectRoot and a local configuration file under the project, using the provided example. When building first, pass a project-owned PowerShell entry point with -BuildScript and optional arguments in -BuildArguments. Relative config, build and output paths resolve under ProjectRoot. Use -Preview to generate and inspect the VDF files locally.
