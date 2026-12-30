[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string]$ProjectRoot,
    # 設定檔（相對 ProjectRoot）。內容見 steam_upload.config.example.json。
    [string]$ConfigPath = 'Tools~/steam/steam_upload.local.json',
    [ValidatePattern('^[a-zA-Z0-9_-]+$')]
    [string]$Target = 'demo',
    # 下列參數有給就蓋過設定檔裡同名的值。
    [string]$Version = '',
    [string]$AppId = '',
    [string]$DepotId = '',
    [string]$ContentRoot = '',
    [string]$ExeName = '',
    [string]$Desc = '',
    [string[]]$Exclude = @(),
    # 帳號：參數 > 環境變數 STEAM_USER > 設定檔 steam_account。密碼不經過這支腳本。
    [string]$Account = '',
    # steamcmd：參數 > 環境變數 STEAMCMD > 設定檔 steamcmd_path > 常見位置。
    [string]$SteamCmd = '',
    [string]$BuildScript,
    [string[]]$BuildArguments = @(),
    [switch]$BuildFirst,
    # 只產生並印出 VDF、做完所有檢查，不呼叫 steamcmd。
    [Alias('DryRun')]
    [switch]$Preview,
    [switch]$InstallSteamCmd
)

# SteamPipe 上傳。只上傳，不設定分支：VDF 的 SetLive 一律留空，
# 要上線請到 Steamworks 後台手動把 build 設到分支。

$ErrorActionPreference = 'Stop'
$ProjectRoot = (Resolve-Path -LiteralPath $ProjectRoot).Path
function Convert-ProjectPath([string]$Path) {
    if ([IO.Path]::IsPathRooted($Path)) { return $Path }
    return Join-Path $ProjectRoot $Path
}
$ExampleCfg = Join-Path $PSScriptRoot 'steam_upload.config.example.json'
$LocalCfg = Convert-ProjectPath $ConfigPath
$SteamDir = Split-Path -Parent $LocalCfg
$LocalSteamCmdDir = Join-Path $SteamDir 'steamcmd'
$DefaultExclusions = @('steam_appid.txt', '*.pdb', '*DoNotShip*', '*DontShip*')

function Write-Info([string]$msg) { Write-Host "[SteamUpload] $msg" -ForegroundColor Cyan }
function Write-Ok([string]$msg)   { Write-Host "[SteamUpload] $msg" -ForegroundColor Green }
function Write-Warn([string]$msg) { Write-Host "[SteamUpload] $msg" -ForegroundColor Yellow }
function Write-Err([string]$msg)  { Write-Host "[SteamUpload] $msg" -ForegroundColor Red }

function Get-Value($obj, [string]$name) {
    if ($null -eq $obj) { return '' }
    $p = $obj.PSObject.Properties[$name]
    if ($null -eq $p -or $null -eq $p.Value) { return '' }
    return $p.Value
}

function First-NonEmpty([object[]]$values) {
    foreach ($v in $values) { if ($v -and ([string]$v).Trim()) { return ([string]$v).Trim() } }
    return ''
}

function Find-SteamCmd([string]$configuredPath) {
    $candidates = @()
    if ($configuredPath) { $candidates += $configuredPath }
    $candidates += @(
        (Join-Path $LocalSteamCmdDir 'steamcmd.exe'),
        'C:\steamcmd\steamcmd.exe',
        'D:\steamcmd\steamcmd.exe',
        (Join-Path $env:LOCALAPPDATA 'steamcmd\steamcmd.exe')
    )
    foreach ($p in $candidates) {
        if ($p -and (Test-Path -LiteralPath $p)) { return (Resolve-Path -LiteralPath $p).Path }
    }
    $cmd = Get-Command 'steamcmd' -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    return $null
}

function Install-SteamCmdLocal {
    $zipUrl = 'https://steamcdn-a.akamaihd.net/client/installer/steamcmd.zip'
    if (-not (Test-Path $LocalSteamCmdDir)) { New-Item -ItemType Directory -Path $LocalSteamCmdDir | Out-Null }
    $zipPath = Join-Path $LocalSteamCmdDir 'steamcmd.zip'
    Write-Info "正在從 Valve 官方下載 SteamCMD..."
    Invoke-WebRequest -Uri $zipUrl -OutFile $zipPath
    Expand-Archive -Path $zipPath -DestinationPath $LocalSteamCmdDir -Force
    Remove-Item $zipPath -Force -ErrorAction SilentlyContinue
    $exe = Join-Path $LocalSteamCmdDir 'steamcmd.exe'
    if (-not (Test-Path $exe)) { throw "SteamCMD 解壓失敗，找不到 $exe" }
    Write-Ok "SteamCMD 已安裝至 $exe"
    return $exe
}

# steamcmd 讀 VDF 時反斜線照字面用（Windows 路徑直接寫），只需擋掉雙引號。
function Escape-Vdf([string]$s) {
    if ($s.Contains('"')) { throw "VDF 值不能含雙引號：$s" }
    return $s
}

# 1. 設定檔：不存在就從範本建立一份，請使用者填好再跑（不在這裡互動詢問）。
if (-not (Test-Path -LiteralPath $LocalCfg)) {
    if (-not (Test-Path $ExampleCfg)) { throw "找不到設定範本：$ExampleCfg" }
    New-Item -ItemType Directory -Path $SteamDir -Force | Out-Null
    Copy-Item -LiteralPath $ExampleCfg -Destination $LocalCfg
    Write-Warn "已從範本建立設定檔：$LocalCfg。填好 targets.$Target 的 app_id、depot_id、content_root 後再執行。"
    exit 2
}
$cfg = Get-Content -LiteralPath $LocalCfg -Raw -Encoding UTF8 | ConvertFrom-Json
$targetCfg = Get-Value $cfg.targets $Target
if (-not $targetCfg -and -not ($AppId -and $DepotId -and $ContentRoot)) {
    throw "設定檔中找不到 targets.$Target（或用 -AppId -DepotId -ContentRoot 直接指定）。"
}
if (Get-Value $targetCfg 'set_live') {
    Write-Warn "targets.$Target.set_live 已不再支援，忽略：上傳後請到 Steamworks 後台手動設定分支。"
}

# 2. 視需要安裝 steamcmd、先打包。
$steamCmdPath = First-NonEmpty @($SteamCmd, $env:STEAMCMD, (Get-Value $cfg 'steamcmd_path'))
if ($steamCmdPath) { $steamCmdPath = Convert-ProjectPath $steamCmdPath }
if ($InstallSteamCmd) { $steamCmdPath = Install-SteamCmdLocal }

if ($BuildFirst) {
    if (-not $BuildScript) { throw '-BuildFirst 需要 -BuildScript。' }
    $resolvedScript = (Resolve-Path -LiteralPath (Convert-ProjectPath $BuildScript)).Path
    $shell = (Get-Process -Id $PID).Path
    Push-Location -LiteralPath $ProjectRoot
    try { & $shell -NoProfile -File $resolvedScript @BuildArguments } finally { Pop-Location }
    if ($LASTEXITCODE -ne 0) {
        Write-Err "打包失敗（結束碼 $LASTEXITCODE），中止上傳。"
        exit $LASTEXITCODE
    }
}

# 3. 版本號：沒給就讀 ProjectSettings 的 bundleVersion。
if (-not $Version) {
    $psPath = Join-Path $ProjectRoot 'ProjectSettings\ProjectSettings.asset'
    $m = [regex]::Match((Get-Content $psPath -Raw -Encoding UTF8), 'bundleVersion:\s*(\S+)')
    if (-not $m.Success) { throw "無法從 $psPath 讀取 bundleVersion" }
    $Version = $m.Groups[1].Value
}

# 4. 組出這次的值。
$resolvedAppId   = First-NonEmpty @($AppId, (Get-Value $targetCfg 'app_id'))
$resolvedDepotId = First-NonEmpty @($DepotId, (Get-Value $targetCfg 'depot_id'))
$rootTemplate    = First-NonEmpty @($ContentRoot, (Get-Value $targetCfg 'content_root'))
$resolvedExe     = First-NonEmpty @($ExeName, (Get-Value $targetCfg 'exe_name'))
$resolvedAccount = First-NonEmpty @($Account, $env:STEAM_USER, (Get-Value $cfg 'steam_account'))
$descPrefix      = First-NonEmpty @((Get-Value $targetCfg 'desc_prefix'), $Target)
$buildDesc       = First-NonEmpty @($Desc, "$descPrefix v$Version")

$exclusions = @(Get-Value $targetCfg 'exclusions' | Where-Object { $_ })
if ($exclusions.Count -eq 0) { $exclusions = $DefaultExclusions }
$exclusions = @(@($exclusions) + @($Exclude) | Where-Object { $_ } | Select-Object -Unique)
if ($exclusions -notcontains 'steam_appid.txt') { $exclusions = @('steam_appid.txt') + $exclusions }

if ($resolvedAppId -notmatch '^\d+$' -or $resolvedAppId -eq '0') { throw "targets.$Target.app_id 要是正整數。" }
if ($resolvedDepotId -notmatch '^\d+$' -or $resolvedDepotId -eq '0') { throw "targets.$Target.depot_id 要是正整數。" }
if (-not $rootTemplate) { throw "缺少 targets.$Target.content_root。" }
$contentRootPath = Convert-ProjectPath ($rootTemplate.Replace('{version}', $Version))

# 5. 內容檢查。
if (-not (Test-Path -LiteralPath $contentRootPath)) {
    Write-Err "找不到打包目錄：$contentRootPath"
    exit 1
}
$contentRootPath = (Resolve-Path -LiteralPath $contentRootPath).Path
if ($resolvedExe) {
    if (-not (Test-Path -LiteralPath (Join-Path $contentRootPath $resolvedExe))) {
        Write-Err "打包目錄內找不到指定的主程式 ${resolvedExe}：$contentRootPath"
        exit 1
    }
    $mainExeName = $resolvedExe
} else {
    $exeFiles = @(Get-ChildItem -LiteralPath $contentRootPath -Filter *.exe -File | Where-Object { $_.Name -notlike 'UnityCrashHandler*' })
    if ($exeFiles.Count -eq 0) { Write-Err "打包目錄內找不到主程式 .exe：$contentRootPath"; exit 1 }
    if ($exeFiles.Count -gt 1) {
        Write-Err "打包目錄內有多個 .exe（$($exeFiles.Name -join ', ')），請用 exe_name 指定主程式。"
        exit 1
    }
    $mainExeName = $exeFiles[0].Name
}
$dataDir = Join-Path $contentRootPath ([IO.Path]::GetFileNameWithoutExtension($mainExeName) + '_Data')
if (-not (Test-Path -LiteralPath (Join-Path $dataDir 'Plugins\x86_64\steam_api64.dll'))) {
    Write-Warn "沒有 $dataDir\Plugins\x86_64\steam_api64.dll（不是 Windows x64 包可忽略）。"
}
if (Test-Path -LiteralPath (Join-Path $contentRootPath 'steam_appid.txt')) {
    Write-Warn "打包目錄有 steam_appid.txt；VDF 已排除，不會上傳。"
}

# 6. 產生 VDF（UTF-8 無 BOM）。SetLive 固定空字串。
$outputDir = Convert-ProjectPath (First-NonEmpty @((Get-Value $cfg 'output_dir'), (Join-Path $SteamDir 'output')))
if (-not (Test-Path $outputDir)) { New-Item -ItemType Directory -Path $outputDir -Force | Out-Null }
$appVdfPath   = Join-Path $outputDir "app_build_$resolvedAppId.vdf"
$depotVdfPath = Join-Path $outputDir "depot_build_$resolvedDepotId.vdf"

$exclusionLines = ($exclusions | ForEach-Object { "`t`"FileExclusion`" `"$(Escape-Vdf $_)`"" }) -join "`r`n"
$depotVdf = @"
"DepotBuildConfig"
{
	"DepotID" "$resolvedDepotId"
	"ContentRoot" "$(Escape-Vdf $contentRootPath)"
	"FileMapping"
	{
		"LocalPath" "*"
		"DepotPath" "."
		"recursive" "1"
	}
$exclusionLines
}
"@
$appVdf = @"
"AppBuild"
{
	"AppID" "$resolvedAppId"
	"Desc" "$(Escape-Vdf $buildDesc)"
	"BuildOutput" "$(Escape-Vdf $outputDir)"
	"ContentRoot" "$(Escape-Vdf $contentRootPath)"
	"SetLive" ""
	"Depots"
	{
		"$resolvedDepotId" "$(Escape-Vdf $depotVdfPath)"
	}
}
"@
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
[IO.File]::WriteAllText($depotVdfPath, $depotVdf + "`r`n", $utf8NoBom)
[IO.File]::WriteAllText($appVdfPath, $appVdf + "`r`n", $utf8NoBom)

Write-Info "目標 $Target  AppID $resolvedAppId  Depot $resolvedDepotId  版本 v$Version  主程式 $mainExeName"
Write-Info "內容目錄：$contentRootPath"
Write-Info "VDF：$appVdfPath"

if ($Preview) {
    Write-Host $appVdf
    Write-Host $depotVdf
    Write-Ok "Dry-run 完成：沒有呼叫 steamcmd。"
    exit 0
}

# 7. 上傳。
if (-not $resolvedAccount) { throw '沒有 Steam 帳號：用 -Account、環境變數 STEAM_USER 或設定檔 steam_account 提供。' }
$steamCmdExe = Find-SteamCmd $steamCmdPath
if (-not $steamCmdExe) {
    Write-Err "找不到 steamcmd.exe：用 -SteamCmd、環境變數 STEAMCMD 或設定檔 steamcmd_path 指定，或加 -InstallSteamCmd。"
    exit 2
}
Write-Info "steamcmd：$steamCmdExe（沒有登入快取時會要求密碼與 Steam Guard，請自己輸入）"
& $steamCmdExe +login $resolvedAccount +run_app_build $appVdfPath +quit
$code = $LASTEXITCODE
if ($code -eq 0) {
    Write-Ok "上傳完成。BuildID 見 $outputDir 的 app_build_$resolvedAppId.log；到 Steamworks 後台把 build 設到分支。"
} else {
    Write-Err "steamcmd 結束碼 $code，log 在 $outputDir。"
}
exit $code
