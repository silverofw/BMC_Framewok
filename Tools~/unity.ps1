<#
.SYNOPSIS
  不開 Unity 介面時驅動 Unity 的統一入口。

.DESCRIPTION
  用法（在專案根目錄）：

    powershell -File "Tools~\unity.ps1" import
        只讓 Unity 重新匯入資產。加了新美術／新 .meta 之後要跑這個，
        它們才會真的進到 Library，遊戲才載得到。

    powershell -File "Tools~\unity.ps1" method BMC.Build.Editor.CI.Generate
        跑任何一個 public static 方法（-executeMethod）。

    powershell -File "Tools~\unity.ps1" bundles
        只出資源包與 CDN 資料夾，不出母包（等同選單 2b）。
        新資產要在遊戲裡載得到，除了 import 還要這一步。

    powershell -File "Tools~\unity.ps1" audit [輸出資料夾]
        批次 Project Auditor，輸出 .projectauditor、JSON 和 Markdown。

    powershell -File "Tools~\unity.ps1" publish
        完整出版：先 CI.Generate，等它結束，再 CI.BuildAll（帶 -bmcFullVersion）。

    powershell -File "Tools~\unity.ps1" patch
        只出熱更（等同選單 2c，呼叫 CI.BuildCodePatch，沿用已封存的母包基準 AOT DLL）。

    powershell -File "Tools~\unity.ps1" demo
        出試玩版（離線包）：兩趟都用 Unity Build Profile「Demo」，第二趟走 BMC.Build.Editor.CI.BuildAll -bmcOffline -bmcRequiredDefine BMC_DEMO
        （資源整套進母包、不碰 CDN）。母包在 Builds\<平台>\Demo\v<版本>\。根目錄的 build_demo.bat 就是它。

    powershell -File "Tools~\unity.ps1" steam
        出 Steam 正式版：流程跟 publish 完全一樣（資源走 CDN），只是兩趟都用 Build Profile「Steam」
        （編譯符號 BMC_STEAM），母包落在 Builds\<平台>\Steam\v<版本>\。根目錄的 build_steam.bat 就是它。

  ---- 以下要 Unity **開著**（走 Unity CLI + com.unity.pipeline）----

    ... unity.ps1 status     Editor 狀態（是否在 Play、是否在編譯）
    ... unity.ps1 play       進 Play mode
    ... unity.ps1 stop       離開 Play mode
    ... unity.ps1 log [--tail N] [--level warn|error|log] [--raw]   讀 console
                             預設 --level error；先印 console status 錯誤數，再印訊息。
                             --raw 才給完整 JSON（含堆疊）
    ... unity.ps1 shot [camera|screen]
                             截遊戲畫面存到 Logs/shot-<時間>.png。
                             預設：Play 中用 screen（含 UI），沒在 Play 用 camera（只有場景）。
    ... unity.ps1 cmd <group> <name> [--參數 值 ...]   任意 pipeline 指令（清單：unity command）

  共用開關：
    -Wait <秒>   最長等多久（預設 1800）
    -Quiet       只印結論，不印 log 摘要

.NOTES
  這支存在的理由是三個踩過的坑，每一個都會讓人誤判成功：

  1. **Unity 開著就不能跑 batchmode**。它會卡在搶 Temp/UnityLockfile，
     或直接開一個第二實例把專案弄壞。所以先擋。
     （Temp/UnityLockfile 這個檔案關掉 Unity 之後還會留著，
     光看它存不存在會誤判，一定要看行程。）

  2. **PowerShell 的 `& $unity` 會提早返回**。Unity 在 domain reload 之後會重啟
     自己，`&` 等到的是先結束的那個父行程 —— 於是「跑完了」的時候工作其實還在跑，
     接著發動下一趟就會撞上還被佔用的 lockfile。要用 Start-Process -PassThru
     再等到**所有** Unity.exe 都消失。

  3. **exit code 0 不代表成功**。實測過兩種假成功：Unity crash 了仍回 0；
     以及 -executeMethod 根本沒被執行（腳本需要重編時會被跳過）也回 0。
     所以一律回頭讀 log 找 Crash!!! / 例外 / 編譯錯誤，並由呼叫端檢查產出物。
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true, Position = 0)]
    [ValidateSet('import', 'method', 'bundles', 'patch', 'publish', 'demo', 'steam', 'audit',
                 'status', 'play', 'stop', 'log', 'shot', 'cmd')]
    [string]$Action,

    [Parameter(Position = 1)]
    [string]$Method,

    [int]$Wait = 1800,
    [switch]$Quiet,

    # 框架版：專案路徑／log 目錄由呼叫端或環境變數給（不寫死專案路徑）
    [string]$ProjectPath = $env:BMC_PROJECT,
    [string]$LogDirPath = $env:BMC_LOG_DIR,
    [string]$BuildSettingsPath,

    # cmd / log 會把後面沒認得的參數原封不動轉給 unity CLI
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$Rest = @()
)

$ErrorActionPreference = 'Stop'
if (-not $ProjectPath) {
    Write-Output "BMC.Tools unity.ps1 需要 -ProjectPath 或環境變數 BMC_PROJECT（框架腳本不推斷專案根）。"
    exit 2
}
$Project = (Resolve-Path $ProjectPath).Path
$LogDir = if ($LogDirPath) { $LogDirPath } else { Join-Path $Project 'Logs' }

# 這個函式下面兩段都要用，所以定義擺在最前面 —— PowerShell 由上往下執行，
# 定義在使用之後會直接 CommandNotFoundException。
function Test-UnityRunning {
    $null -ne (Get-Process -Name 'Unity' -ErrorAction SilentlyContinue |
                 Where-Object { $_.Path -notlike '*\Unity Hub\*' })
}

# ====== Unity 開著時走這條：Unity CLI + com.unity.pipeline（預設 port 7800）======
#
# 【跟下面的 batchmode 是互補的，不是二選一】
#   batchmode : Unity 必須**關著**，起來 -> 跑一個方法 -> 結束
#   pipeline  : Unity 必須**開著**，對正在跑的 Editor 下指令（HTTP + JSON）
# 平常 Unity 都開著，所以「看畫面／進 Play／讀 console」都走這一條。
$UnityCli = Join-Path $env:LOCALAPPDATA ('Unity' + [IO.Path]::DirectorySeparatorChar + 'bin' + [IO.Path]::DirectorySeparatorChar + 'unity.exe')

function Invoke-Cli([string[]]$cliArgs) {
    if (-not (Test-Path $UnityCli)) {
        Write-Output "找不到 Unity CLI：$UnityCli（安裝方式見 build-publish-flow 記憶）"
        exit 2
    }
    if (-not (Test-UnityRunning)) {
        Write-Output "Unity 沒開 —— 這個動作是對「正在跑的 Editor」下指令，請先開專案。"
        exit 2
    }
    & $UnityCli @cliArgs
}

# 這幾個動作要在 batchmode 的「Unity 開著就擋」檢查之前處理掉，
# 因為它們要的正好相反：Unity 一定要開著。
if ($Action -in @('status', 'play', 'stop', 'log', 'shot', 'cmd')) {
    # Unity CLI 1.0.1 / com.unity.pipeline 1.0.1：指令改成「group name」兩段
    # （舊名 editor_status／editor_play／capture_game_view／console 單段已失效）
    switch ($Action) {
        'status' { Invoke-Cli @('command', 'editor', 'status'); exit $LASTEXITCODE }
        'play'   { Invoke-Cli @('command', 'editor.playmode', 'start'); exit $LASTEXITCODE }
        'stop'   { Invoke-Cli @('command', 'editor.playmode', 'stop');  exit $LASTEXITCODE }
        'log' {
            # 先印 console status（含 compilationFailed、consoleErrors 實際數），再取 entries。
            # 預設 --level error；console get 沒有「不要堆疊」的參數，每一筆都夾原生堆疊，
            # 所以預設只印訊息，--raw 才給完整 JSON。
            $raw = $Rest -contains '--raw'
            $pass = @($Rest | Where-Object { $_ -ne '--raw' })
            if ($pass -notcontains '--level') {
                $pass = @('--level', 'error') + $pass
            }

            $stOut = Invoke-Cli @('command', 'console', 'status', '--result-only') | Out-String
            try {
                $st = $stOut | ConvertFrom-Json
                $gt = $st.groundTruth
                Write-Output ("console status: compilationFailed={0} consoleErrors={1} consoleWarnings={2} (buffer error={3} warn={4} log={5})" -f `
                    $gt.compilationFailed, $gt.consoleErrors, $gt.consoleWarnings, `
                    $st.counts.error, $st.counts.warn, $st.counts.log)
            } catch {
                Write-Output $stOut.TrimEnd()
            }

            $out = Invoke-Cli (@('command', 'console', 'get', '--result-only') + $pass) | Out-String
            $code = $LASTEXITCODE
            if ($code -ne 0) { Write-Output $out; exit $code }
            if ($raw) { Write-Output $out; exit 0 }
            # PowerShell 會把 JSON 空陣列 [] 轉成 $null，要用屬性存在與否判斷，再用 @() 包成陣列。
            try {
                $j = $out | ConvertFrom-Json
                if ($j.PSObject.Properties.Name -contains 'entries') {
                    $entries = @($j.entries)
                } elseif ($j.data -and $j.data.result -and ($j.data.result.PSObject.Properties.Name -contains 'entries')) {
                    $entries = @($j.data.result.entries)
                } else {
                    $entries = $null
                }
            } catch { $entries = $null }
            if ($null -eq $entries) { Write-Output $out; exit 1 }
            if ($entries.Count -eq 0) {
                Write-Output "(no entries)"
                exit 0
            }
            foreach ($e in $entries) {
                # 去掉 Log.Info 包的 <color=...> 標籤，那是給 Console 視窗上色用的
                $msg = ($e.message -replace '</?color[^>]*>', '')
                Write-Output ("{0,6}  {1,-5}  {2}" -f $e.seq, $e.level, $msg)
            }
            exit 0
        }
        'cmd'    {
            if (-not $Method) { Write-Output "cmd 要給 group／name。全部清單：unity command"; exit 2 }
            # 例：cmd editor status；cmd capture game_view --source camera
            Invoke-Cli (@('command', $Method) + $Rest); exit $LASTEXITCODE
        }
        'shot' {
            # 優先收 base64 寫到 Logs/（gitignore），避免舊版把圖寫進 Assets/。
            # 1.0.1 的 --output-path 已可相對專案根、不產 .meta，但 LogDir 可能被改指向專案外，
            # 所以仍自己寫檔以尊重 $LogDir。
            if (-not (Test-Path $LogDir)) { New-Item -ItemType Directory -Path $LogDir | Out-Null }
            # source=screen 抓 Game 視窗合成結果（含 Overlay／UIT）；Edit Mode 仍建議 camera。
            # 沒指定時：Play → screen，否則 camera。要自己指定：unity.ps1 shot camera|screen
            $source = $Method
            if ($source) {
                if ($source -notin @('camera', 'screen')) {
                    Write-Output "來源只能是 camera 或 screen，收到：$source"; exit 2
                }
            }
            else {
                $st = Invoke-Cli @('command', 'editor', 'status', '--result-only') | Out-String
                $source = if ($st -match '"playMode"\s*:\s*"playing"') { 'screen' } else { 'camera' }
            }

            $png = Join-Path $LogDir ("shot-{0}.png" -f (Get-Date -Format 'MMdd-HHmmss'))
            $raw = Invoke-Cli @('command', 'capture', 'game_view', '--source', $source, '--result-only') | Out-String
            $b64 = $null
            # 欄位名是 base64（不是 image）—— 猜錯的話會靜默拿到 null 然後說截圖失敗
            try {
                $j = $raw | ConvertFrom-Json
                $b64 = if ($j.base64) { $j.base64 } else { $j.data.result.base64 }
            } catch { }
            if (-not $b64) {
                Write-Output "截圖失敗，原始回應："
                Write-Output $raw
                exit 1
            }
            [IO.File]::WriteAllBytes($png, [Convert]::FromBase64String($b64))
            Write-Output "  $png  (source=$source)"
            exit 0
        }
    }
}

# Unity 版本以 ProjectVersion.txt 為準 —— 這台機器裝了三個版本，
# 寫死路徑的話換版就會靜默用錯的那個開專案（Unity 會「幫你」升級專案，很難救）。
$verLine = Get-Content (Join-Path $Project 'ProjectSettings\ProjectVersion.txt') |
           Where-Object { $_ -match '^m_EditorVersion:' }
$version = ($verLine -split ':\s*')[1].Trim()
$Unity = "C:\Program Files\Unity\Hub\Editor\$version\Editor\Unity.exe"
if (-not (Test-Path $Unity)) {
    Write-Output "找不到 Unity $version：$Unity"
    Write-Output "（專案要的版本寫在 ProjectSettings/ProjectVersion.txt，用 Hub 裝起來）"
    exit 2
}

if (Test-UnityRunning) {
    Write-Output "Unity 正開著 —— batchmode 會搶不到 Temp/UnityLockfile。請先關掉編輯器。"
    exit 2
}

# 每一趟一個 log，不要覆蓋上一趟 —— 出問題時常常要比對前後兩趟
function New-LogPath([string]$tag) {
    if (-not (Test-Path $LogDir)) { New-Item -ItemType Directory -Path $LogDir | Out-Null }
    Join-Path $LogDir ("cli-{0}-{1}.log" -f $tag, (Get-Date -Format 'MMdd-HHmmss'))
}

function Invoke-Unity([string]$tag, [string[]]$extra) {
    $log = New-LogPath $tag
    $argv = @('-batchmode', '-quit', '-nographics', '-projectPath', $Project, '-logFile', $log) + $extra
    # Start-Process 會把 ArgumentList 字串直接用空白串接，含空白的路徑（如 Build Profiles/Demo.asset）須加雙引號
    $quoted = $argv | ForEach-Object { if ($_ -match '\s' -and $_ -notmatch '^".*"$') { '"' + $_ + '"' } else { $_ } }
    Write-Host "  Unity $version  $tag ..."
    $p = Start-Process $Unity -ArgumentList $quoted -PassThru -WindowStyle Hidden
    $deadline = (Get-Date).AddSeconds($Wait)

    # 等到「所有」Unity.exe 都不見了，不是只等 $p —— 見上面第 2 點
    do {
        Start-Sleep -Seconds 5
        if ((Get-Date) -gt $deadline) {
            Write-Host "  逾時（$Wait 秒）。log: $log"
            return @{ ok = $false; log = $log; code = -1 }
        }
    } while (Test-UnityRunning)

    $code = try { $p.ExitCode } catch { -1 }
    @{ ok = $true; log = $log; code = $code }
}

# exit code 會騙人，所以真正的判斷在這裡：回頭讀 log
function Test-Log([string]$log) {
    if (-not (Test-Path $log)) { return @{ ok = $false; why = 'log 沒產生，Unity 根本沒起來' } }
    $text = Get-Content $log -Raw -Encoding UTF8 -ErrorAction SilentlyContinue
    if (-not $text) { return @{ ok = $false; why = 'log 是空的' } }

    if ($text -match 'Crash!!!') { return @{ ok = $false; why = 'log 裡有 Crash!!!' } }

    $cs = [regex]::Matches($text, '(?m)^.*\berror CS\d+.*$')
    if ($cs.Count -gt 0) {
        return @{ ok = $false; why = "編譯錯誤 $($cs.Count) 筆"; detail = ($cs | Select-Object -First 5 | ForEach-Object { $_.Value.Trim() }) }
    }
    $ex = [regex]::Matches($text, '(?m)^\w+(\.\w+)*Exception:.*$')
    if ($ex.Count -gt 0) {
        return @{ ok = $false; why = "例外 $($ex.Count) 筆"; detail = ($ex | Select-Object -First 5 | ForEach-Object { $_.Value.Trim() }) }
    }
    # BMC.Build 的 CI.Run 會接住例外再用 LogError 印出來，前面有「[CI] …」，上面那條比對不到
    $ci = [regex]::Matches($text, '(?m)^\[CI\] .*丟出例外.*$')
    if ($ci.Count -gt 0) {
        return @{ ok = $false; why = "CI 例外 $($ci.Count) 筆"; detail = ($ci | Select-Object -First 5 | ForEach-Object { $_.Value.Trim() }) }
    }
    @{ ok = $true }
}

function Show-Result($run, [string]$name) {
    $v = Test-Log $run.log
    if ($v.ok) {
        Write-Host "  [OK] $name 完成（exit $($run.code)）  log: $(Split-Path -Leaf $run.log)"
    } else {
        Write-Host "  [失敗] $name 失敗：$($v.why)（exit $($run.code) —— 這個數字不可信，看 log）"
        if ($v.detail -and -not $Quiet) { $v.detail | ForEach-Object { Write-Host "      $_" } }
        Write-Host "  log: $($run.log)"
    }
    $v.ok
}

switch ($Action) {
    'import' {
        # 沒有 -executeMethod：Unity 啟動時本來就會做一次資產庫 refresh，
        # 那正好就是「把新檔案匯進來」這件事。
        $r = Invoke-Unity 'import' @()
        if (-not $r.ok) { exit 1 }
        if (Show-Result $r '匯入資產') { exit 0 } else { exit 1 }
    }
    'method' {
        if (-not $Method) { Write-Output "method 要給方法全名，例如 BMC.Build.Editor.CI.Generate"; exit 2 }
        $tag = 'method-' + ($Method -replace '[^A-Za-z0-9]', '_')
        $r = Invoke-Unity $tag @('-executeMethod', $Method)
        if (-not $r.ok) { exit 1 }
        if (Show-Result $r $Method) { exit 0 } else { exit 1 }
    }
    'bundles' {
        $r = Invoke-Unity 'bundles' @('-executeMethod', 'BMC.Build.Editor.CI.BuildAll', '-bmcNoPlayer')
        if (-not $r.ok) { exit 1 }
        if (Show-Result $r '資源包') { exit 0 } else { exit 1 }
    }
    'patch' {
        $r = Invoke-Unity 'patch' @('-executeMethod', 'BMC.Build.Editor.CI.BuildCodePatch')
        if (-not $r.ok) { exit 1 }
        if (Show-Result $r 'CI.BuildCodePatch') { exit 0 } else { exit 1 }
    }
    'audit' {
        $outDir = if ($Method) {
            if ([IO.Path]::IsPathRooted($Method)) { $Method } else { Join-Path $Project $Method }
        } else { Join-Path $LogDir ("audit-{0}" -f (Get-Date -Format 'MMdd-HHmmss')) }
        $r = Invoke-Unity 'audit' (@('-executeMethod', 'BMC.Build.Editor.CI.RunAudit', '-bmcAuditOut', $outDir) + $Rest)
        if (-not $r.ok -or -not (Show-Result $r 'CI.RunAudit')) { exit 1 }
        foreach ($name in @('audit_report.json', 'audit_report.md')) {
            if (-not (Test-Path -LiteralPath (Join-Path $outDir $name))) {
                Write-Output "  [失敗] 找不到報告檔 ${name}。log: $($r.log)"
                exit 1
            }
        }
        Write-Output "  Project Auditor：$outDir"
        exit 0
    }
    { $_ -in @('publish', 'steam', 'demo') } {
        $profileDirectory = 'Assets/Settings/Build Profiles'
        $publish = @{
            publish = @{ method = 'BMC.Build.Editor.CI.BuildAll'; arguments = @('-bmcFullVersion') }
            steam = @{ profile = "$profileDirectory/Steam.asset"; method = 'BMC.Build.Editor.CI.BuildAll'; arguments = @('-bmcFullVersion'); requireCompletion = $true }
            demo = @{ profile = "$profileDirectory/Demo.asset"; method = 'BMC.Build.Editor.CI.BuildAll'; arguments = @('-bmcOffline', '-bmcRequiredDefine', 'BMC_DEMO'); output = 'Builds/StandaloneWindows64/Demo/v{version}'; requireCompletion = $true }
        }
        $selected = $publish[$Action]
        if ($BuildSettingsPath) {
            $settings = Get-Content -LiteralPath $BuildSettingsPath -Raw -Encoding UTF8 | ConvertFrom-Json
            $override = $settings.PSObject.Properties[$Action]
            if ($override) {
                foreach ($property in $override.Value.PSObject.Properties) {
                    $selected[$property.Name] = $property.Value
                }
            }
        }

        $profile = $selected.profile
        $profileArgs = @()
        if ($profile) {
            if (-not (Test-Path -LiteralPath (Join-Path $Project $profile))) {
                Write-Output "找不到 Unity Build Profile：$profile"
                exit 2
            }
            $profileArgs = @('-activeBuildProfile', $profile, '-bmcActiveBuildProfile', $profile)
        }
        $started = Get-Date
        $r1 = Invoke-Unity "$Action-gen" ($profileArgs + @('-executeMethod', 'BMC.Build.Editor.CI.Generate'))
        if (-not $r1.ok -or -not (Show-Result $r1 'CI.Generate')) { exit 1 }
        $buildArgs = $profileArgs + @('-executeMethod', $selected.method) + @($selected.arguments | Where-Object { $_ })
        $r2 = Invoke-Unity "$Action-all" $buildArgs
        if (-not $r2.ok -or -not (Show-Result $r2 $selected.method)) { exit 1 }

        if ($selected.requireCompletion -and ((Get-Content -LiteralPath $r2.log -Raw -Encoding UTF8) -notmatch '\[BuildRunner\] 全部完成')) {
            Write-Output "  [失敗] log 沒有完整建置回報。log: $($r2.log)"
            exit 1
        }
        if ($selected.output) {
            $projectSettings = Get-Content -LiteralPath (Join-Path $Project 'ProjectSettings/ProjectSettings.asset') -Raw
            $bundleVersion = ([regex]::Match($projectSettings, 'bundleVersion:\s*(\S+)')).Groups[1].Value
            if (-not $bundleVersion) { Write-Output '找不到 bundleVersion'; exit 1 }
            $outDir = Join-Path $Project $selected.output.Replace('{version}', $bundleVersion)
            $fresh = Get-ChildItem -LiteralPath $outDir -File -Recurse -Depth 1 -ErrorAction SilentlyContinue |
                Where-Object { ($_.Extension -eq '.exe' -or $_.Name -eq 'GameAssembly.dll') -and $_.LastWriteTime -ge $started } |
                Select-Object -First 1
            if (-not $fresh) {
                Write-Output "  [失敗] $outDir 沒有本次產出的 exe 或 GameAssembly.dll。log: $($r2.log)"
                exit 1
            }
            Write-Output "  母包：$outDir"
        }
        exit 0
    }
}
