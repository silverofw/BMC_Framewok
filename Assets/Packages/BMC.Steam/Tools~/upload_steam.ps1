[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string]$ProjectRoot,
    [string]$ConfigPath = 'Tools~/steam/steam_upload.local.json',
    [string]$BuildScript,
    [string[]]$BuildArguments = @(),
    [ValidatePattern('^[a-zA-Z0-9_-]+$')]
    [string]$Target = 'demo',
    [string]$Version = '',
    [string]$Account = '',
    [string]$DepotId = '',
    [string]$SetLive = '',
    [string]$Desc = '',
    [switch]$BuildFirst,
    [switch]$Preview,
    [switch]$InstallSteamCmd
)

$ErrorActionPreference = 'Stop'
$ProjectRoot = (Resolve-Path -LiteralPath $ProjectRoot).Path
function Convert-ProjectPath([string]$Path) {
    if ([IO.Path]::IsPathRooted($Path)) { return $Path }
    return Join-Path $ProjectRoot $Path
}
$ExampleCfg = Join-Path $PSScriptRoot 'steam_upload.config.example.json'
$LocalCfg = Convert-ProjectPath $ConfigPath
$SteamDir = Split-Path -Parent $LocalCfg
$OutputDir = Join-Path $SteamDir 'output'
$LocalSteamCmdDir = Join-Path $SteamDir 'steamcmd'

function Write-Info([string]$msg) { Write-Host "[SteamUpload] $msg" -ForegroundColor Cyan }
function Write-Ok([string]$msg)   { Write-Host "[SteamUpload] $msg" -ForegroundColor Green }
function Write-Warn([string]$msg) { Write-Host "[SteamUpload] $msg" -ForegroundColor Yellow }
function Write-Err([string]$msg)  { Write-Host "[SteamUpload] $msg" -ForegroundColor Red }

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
        if ($p -and (Test-Path $p)) { return (Resolve-Path $p).Path }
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
    Write-Info "正在解壓至 $LocalSteamCmdDir ..."
    Expand-Archive -Path $zipPath -DestinationPath $LocalSteamCmdDir -Force
    Remove-Item $zipPath -Force -ErrorAction SilentlyContinue
    $exe = Join-Path $LocalSteamCmdDir 'steamcmd.exe'
    if (-not (Test-Path $exe)) { throw "SteamCMD 解壓失敗，找不到 $exe" }
    Write-Ok "SteamCMD 已安裝至 $exe"
    return $exe
}

function Save-LocalConfig($cfg) {
    $json = $cfg | ConvertTo-Json -Depth 6
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($LocalCfg, $json + "`r`n", $utf8NoBom)
}

# 1. 載入或建立本機設定檔（不進版控）
if (-not (Test-Path $LocalCfg)) {
    if (-not (Test-Path $ExampleCfg)) {
        throw "找不到設定範本：$ExampleCfg"
    }
    New-Item -ItemType Directory -Path $SteamDir -Force | Out-Null
    Copy-Item -LiteralPath $ExampleCfg -Destination $LocalCfg
    Write-Info "已建立本機設定檔：$LocalCfg（已加入 .gitignore，不會進版控）"
}
$cfg = Get-Content $LocalCfg -Raw -Encoding UTF8 | ConvertFrom-Json
$targetCfg = $cfg.targets.$Target
if ($cfg.steamcmd_path) { $cfg.steamcmd_path = Convert-ProjectPath $cfg.steamcmd_path }
if (-not $targetCfg) { throw "設定檔中找不到 targets.$Target" }

# 2. 若指定 -InstallSteamCmd，先安裝
if ($InstallSteamCmd) {
    $installed = Install-SteamCmdLocal
    $cfg.steamcmd_path = $installed
    Save-LocalConfig $cfg
}

# 3. 若指定 -BuildFirst，先呼叫 Tools~\unity.ps1 打包
if ($BuildFirst) {
    if (-not $BuildScript) { throw '-BuildFirst requires -BuildScript.' }
    $resolvedScript = (Resolve-Path -LiteralPath (Convert-ProjectPath $BuildScript)).Path
    $shell = (Get-Process -Id $PID).Path
    Push-Location -LiteralPath $ProjectRoot
    try {
        & $shell -NoProfile -File $resolvedScript @BuildArguments
    } finally {
        Pop-Location
    }
    if ($LASTEXITCODE -ne 0) {
        Write-Err "Unity 打包失敗（結束碼 $LASTEXITCODE），中止上傳。"
        exit $LASTEXITCODE
    }
}

# 4. 決定版本號（未傳入則從 ProjectSettings.asset 讀取）
if (-not $Version) {
    $psPath = Join-Path $ProjectRoot 'ProjectSettings\ProjectSettings.asset'
    $psRaw = Get-Content $psPath -Raw -Encoding UTF8
    $m = [regex]::Match($psRaw, 'bundleVersion:\s*(\S+)')
    if (-not $m.Success) { throw "無法從 $psPath 讀取 bundleVersion" }
    $Version = $m.Groups[1].Value
}

if (-not $targetCfg.content_root) { throw "Missing targets.$Target.content_root." }
$contentRoot = Convert-ProjectPath ($targetCfg.content_root.Replace('{version}', $Version))

if (-not (Test-Path $contentRoot)) {
    Write-Err "找不到打包目錄：$contentRoot"
    Write-Host "請先執行打包（build_demo.bat / build_steam.bat），或加上 -BuildFirst 參數。"
    exit 1
}

# 5. Pre-flight 安全檢查
$exeFiles = Get-ChildItem $contentRoot -Filter *.exe -File | Where-Object { $_.Name -notlike 'UnityCrashHandler*' }
if (-not $exeFiles) {
    Write-Err "打包目錄內找不到主程式 .exe：$contentRoot"
    exit 1
}
$mainExe = $exeFiles | Select-Object -First 1
$dataDir = Join-Path $contentRoot ($mainExe.BaseName + '_Data')
$steamDll = Join-Path $dataDir 'Plugins\x86_64\steam_api64.dll'
if (-not (Test-Path $steamDll)) {
    Write-Warn "未偵測到 $steamDll（若非 Windows x64 包請忽略）"
}
if (Test-Path (Join-Path $contentRoot 'steam_appid.txt')) {
    Write-Warn "偵測到 steam_appid.txt，VDF 已設定自動排除，不會上傳至 Steam。"
}

# 6. 確認 AppID、DepotID、Account、SetLive
$appId = [string]$targetCfg.app_id
if ($appId -notmatch '^\d+$' -or $appId -eq '0') { throw 'Configure a positive Steam App ID.' }
$resolvedDepotId = if ($DepotId) { $DepotId } else { [string]$targetCfg.depot_id }
$resolvedAccount = if ($Account) { $Account } else { [string]$cfg.steam_account }
$resolvedSetLive = if ($SetLive) { $SetLive } else { [string]$targetCfg.set_live }

$cfgChanged = $false
if (-not $resolvedDepotId) {
    if ($Preview) {
        $resolvedDepotId = '0000000'
        Write-Warn "Preview 模式：depot_id 尚未設定，暫以佔位值 $resolvedDepotId 產生 VDF。"
    } else {
        Write-Host ""
        Write-Host "請輸入 [$Target] (AppID: $appId) 的 Depot ID（可在 Steamworks > SteamPipe > Depots 查詢）："
        $resolvedDepotId = (Read-Host "Depot ID").Trim()
        if (-not $resolvedDepotId) { throw "未提供 Depot ID，無法上傳。" }
        $targetCfg.depot_id = $resolvedDepotId
        $cfgChanged = $true
    }
}

if (-not $resolvedAccount -and -not $Preview) {
    Write-Host ""
    Write-Host "請輸入 Steamworks 登入帳號（只需存帳號名稱，密碼與 Steam Guard 由 SteamCMD 互動輸入）："
    $resolvedAccount = (Read-Host "Steam 帳號").Trim()
    if (-not $resolvedAccount) { throw "未提供 Steam 帳號，無法上傳。" }
    $cfg.steam_account = $resolvedAccount
    $cfgChanged = $true
}

if ($cfgChanged) {
    Save-LocalConfig $cfg
    Write-Ok "已將設定儲存至 $LocalCfg"
}

# 7. 產生 VDF（UTF-8 無 BOM）
if (-not (Test-Path $OutputDir)) { New-Item -ItemType Directory -Path $OutputDir | Out-Null }
$timestamp = Get-Date -Format 'yyyy-MM-dd HH:mm'
$buildDesc = if ($Desc) { $Desc } else { "$($targetCfg.desc_prefix) v$Version ($timestamp)" }

$depotVdfPath = Join-Path $OutputDir "depot_build_$Target.vdf"
$appVdfPath   = Join-Path $OutputDir "app_build_$Target.vdf"

$depotVdfContent = @"
"DepotBuildConfig"
{
	"DepotID" "$resolvedDepotId"
	"ContentRoot" "$contentRoot"
	"FileMapping"
	{
		"LocalPath" "*"
		"DepotPath" "."
		"recursive" "1"
	}
	"FileExclusion" "*_BackUpThisFolder_ButDontShipItWithYourGame\*"
	"FileExclusion" "*_BurstDebugInformation_DoNotShip\*"
	"FileExclusion" "*.pdb"
	"FileExclusion" "steam_appid.txt"
}
"@

$previewVal = if ($Preview) { '1' } else { '0' }
$setLiveLine = if ($resolvedSetLive -and -not $Preview) { "`t`"SetLive`" `"$resolvedSetLive`"`r`n" } else { '' }

$appVdfContent = @"
"appbuild"
{
	"appid" "$appId"
	"desc" "$buildDesc"
	"buildoutput" "$OutputDir"
	"contentroot" "$contentRoot"
	"preview" "$previewVal"
$setLiveLine	"depots"
	{
		"$resolvedDepotId" "$depotVdfPath"
	}
}
"@

$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
[System.IO.File]::WriteAllText($depotVdfPath, $depotVdfContent, $utf8NoBom)
[System.IO.File]::WriteAllText($appVdfPath, $appVdfContent, $utf8NoBom)

Write-Info "目標：$Target  |  AppID：$appId  |  DepotID：$resolvedDepotId  |  版本：v$Version"
Write-Info "內容目錄：$contentRoot"
Write-Info "VDF 已產生：$appVdfPath"

if ($Preview) {
    Write-Ok "Preview 模式完成：未實際上傳至 Steam。可檢查上方 VDF 與目錄內容。"
    exit 0
}

# 8. 尋找或安裝 SteamCMD
$steamCmd = Find-SteamCmd $cfg.steamcmd_path
if (-not $steamCmd) {
    Write-Warn "找不到 steamcmd.exe。"
    $ans = Read-Host "是否要自動從 Valve 官方下載 SteamCMD 到 Tools~\steam\steamcmd\？(Y/n)"
    if ($ans -eq '' -or $ans -match '^[Yy]') {
        $steamCmd = Install-SteamCmdLocal
        $cfg.steamcmd_path = $steamCmd
        Save-LocalConfig $cfg
    } else {
        Write-Err "請安裝 SteamCMD 並在 $LocalCfg 填入 steamcmd_path 後再重試。"
        exit 2
    }
}

# 9. 執行 SteamCMD 上傳
Write-Info "啟動 SteamCMD 上傳（若首次登入或 Token 過期，請依提示輸入密碼與 Steam Guard 驗證碼）..."
& $steamCmd +login $resolvedAccount +run_app_build $appVdfPath +quit
$code = $LASTEXITCODE
if ($code -eq 0) {
    Write-Ok "Steam 上傳完成！請至 Steamworks 後台 App $appId > Builds 確認版本與設定分支。"
} else {
    Write-Err "SteamCMD 結束碼：$code，請檢查 $OutputDir 內的 log。"
}
exit $code
