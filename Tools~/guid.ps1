<#
.SYNOPSIS
  查一個 Unity 資產被誰引用 —— 刪東西之前的安全檢查。

.DESCRIPTION
  用法（在專案根目錄）：

    powershell -File "Tools~\guid.ps1" Assets\CodePatch\...\CosplayItem.cs
        給檔案路徑，自己去讀它的 .meta 拿 GUID。

    powershell -File "Tools~\guid.ps1" 273db35e32367e943a7d5e3700d98f27
        直接給 GUID，順便告訴你那是哪個檔。

  開關：
    -NoName            不做第二趟名字查詢（只看資產層的 GUID 引用）
    -Name <字串>       另外指定要查的資源名（預設用檔名去掉副檔名）
    -FrameworkRoot <路徑>
                       framework repo 位置（預設 d:\BMC\BMC_Framewok），
                       不存在就自動跳過
    -Quiet             只印結論那一行

.NOTES
  這支存在的理由是兩件 code graph 類工具看不到的事：

  1. Unity 的引用有一半不在程式碼裡，在 .prefab / .unity / .asset 的 GUID 欄位裡。
     刪掉一個 MonoBehaviour，指著它的 prefab **不會編譯失敗**，只會在執行時變成
     missing script —— 靜默到進遊戲才發現。

  2. **GUID 沒人引用不等於可以刪。** YooAsset 跟 Resources 是用「名字」載的，
     那條線在資產層完全查不到。所以預設會再跑第二趟，去 .cs 裡找檔名字串。
     兩趟都空，才是真的沒人用。

  還有一條這支也查不到，要自己看：Luban 設定表裡填的 atom id 與資源名
  （LubanTool\Config\Datas）。那是資料不是引用。

  第二趟對 .cs 是純文字比對，**註解裡提到類別名也會算一筆**，所以數字偏高。
  這個方向是安全的（寧可叫你別刪），但要判斷「真的有沒有人呼叫」還是得看清單本身。

  結束碼：0 = 沒人用（可以刪）、1 = 有人用、2 = 參數或檔案有問題。

  搜尋範圍刻意不含 Library / Temp / obj / Logs / Build —— 那些是衍生產物，
  Library\PackageCache 裡的套件副本也一樣，改它沒有意義。
#>

[CmdletBinding()]
param(
    [Parameter(Mandatory = $true, Position = 0)]
    [string]$Target,

    [switch]$NoName,
    [string]$Name,
    [string]$FrameworkRoot = $(if ($env:BMC_FRAMEWORK) { $env:BMC_FRAMEWORK } else { 'd:\BMC\BMC_Framewok' }),
    [string]$ProjectRoot = $(if ($env:BMC_PROJECT) { $env:BMC_PROJECT } else { '' }),
    [switch]$Quiet
)

$ErrorActionPreference = 'Stop'
if (-not $ProjectRoot) {
    Write-Output "BMC.Tools guid.ps1 需要 -ProjectRoot 或環境變數 BMC_PROJECT。"
    exit 2
}
$ProjectRoot = (Resolve-Path $ProjectRoot).Path

function Say([string]$msg) { if (-not $Quiet) { Write-Host $msg } }

# ---------------------------------------------------------------- 解析目標

$guid = $null
$ownerPath = $null

if ($Target -match '^[0-9a-fA-F]{32}$') {
    $guid = $Target.ToLower()
}
else {
    $p = $Target
    if (-not (Test-Path $p)) {
        $try = Join-Path $ProjectRoot $Target
        if (Test-Path $try) { $p = $try }
    }
    if (-not (Test-Path $p)) {
        Write-Host "找不到檔案：$Target" -ForegroundColor Red
        exit 2
    }
    $ownerPath = (Resolve-Path $p).Path
    $metaPath = "$ownerPath.meta"
    if (-not (Test-Path $metaPath)) {
        Write-Host "沒有 .meta：$ownerPath" -ForegroundColor Red
        Write-Host "（資料夾的 meta 是「資料夾名.meta」，放在上一層）"
        exit 2
    }
    $m = Select-String -Path $metaPath -Pattern '^guid:\s*([0-9a-fA-F]{32})' | Select-Object -First 1
    if ($null -eq $m) {
        Write-Host "meta 裡讀不到 guid：$metaPath" -ForegroundColor Red
        exit 2
    }
    $guid = $m.Matches[0].Groups[1].Value.ToLower()
}

# ---------------------------------------------------------------- 搜尋範圍

$roots = @()
foreach ($sub in @('Assets', 'ProjectSettings', 'Packages')) {
    $d = Join-Path $ProjectRoot $sub
    if (Test-Path $d) { $roots += $d }
}
if ($FrameworkRoot -and (Test-Path $FrameworkRoot)) {
    $fa = Join-Path $FrameworkRoot 'Assets'
    if (Test-Path $fa) { $roots += $fa }
}

# GUID 只會出現在 Unity 的 YAML／JSON 資產裡，白名單掃比全掃快一個數量級
$assetExt = @(
    '.meta', '.prefab', '.unity', '.asset', '.mat', '.controller', '.overridecontroller',
    '.anim', '.playable', '.signal', '.spriteatlas', '.spriteatlasv2', '.shadergraph',
    '.shadersubgraph', '.terrainlayer', '.lighting', '.rendertexture', '.guiskin',
    '.fontsettings', '.mixer', '.brush', '.preset', '.uxml', '.uss', '.tss', '.inputactions'
)
$skipDir = '\\(Library|Temp|obj|bin|Logs|Build|\.git|node_modules|bmc-meow-siege-cdn)\\'

# 【一定要回傳 FileInfo 不是路徑字串】Select-String 從管線收到字串時，會把那個字串
# 本身當成要搜尋的「內容」而不是檔案 —— 結果是永遠掃出 0 筆，而且跑得飛快，
# 看起來像「真的沒人引用」。這個誤判正好會讓人把還有人用的東西刪掉。
$codeExt = @('.cs', '.json', '.csv')

# 遞迴走訪整個 Assets 很貴，所以只走一次，兩趟共用同一份清單
$allFiles = New-Object System.Collections.Generic.List[System.IO.FileInfo]
foreach ($r in $roots) {
    Get-ChildItem -Path $r -Recurse -File -ErrorAction SilentlyContinue |
        Where-Object {
            ($assetExt -contains $_.Extension.ToLower() -or $codeExt -contains $_.Extension.ToLower()) -and
            $_.FullName -notmatch $skipDir
        } |
        ForEach-Object { $allFiles.Add($_) }
}

function Collect([string[]]$exts) {
    return , ($allFiles | Where-Object { $exts -contains $_.Extension.ToLower() })
}

function Rel([string]$full) {
    if ($full.StartsWith($ProjectRoot, 'OrdinalIgnoreCase')) {
        return $full.Substring($ProjectRoot.Length).TrimStart('\')
    }
    if ($FrameworkRoot -and $full.StartsWith($FrameworkRoot, 'OrdinalIgnoreCase')) {
        return '[framework] ' + $full.Substring($FrameworkRoot.Length).TrimStart('\')
    }
    return $full
}

function Report($hits) {
    if ($null -eq $hits -or @($hits).Count -eq 0) {
        Say '(沒有)'
        return
    }
    $hits | Group-Object Path | ForEach-Object {
        Say ('  ' + (Rel $_.Name) + '  x' + $_.Count)
        $_.Group | Select-Object -First 3 | ForEach-Object {
            Say ('      ' + $_.LineNumber + ': ' + $_.Line.Trim())
        }
    }
}

# ---------------------------------------------------------------- 第一趟：GUID

Say ''
Say "GUID  $guid"

$assetFiles = Collect $assetExt

# 沒給路徑時，回頭找這個 guid 是誰的
if ($null -eq $ownerPath) {
    $ownerMeta = $assetFiles |
        Where-Object { $_.Extension -eq '.meta' } |
        Select-String -Pattern ('^guid:\s*' + $guid) |
        Select-Object -First 1
    if ($null -ne $ownerMeta) {
        $ownerPath = $ownerMeta.Path -replace '\.meta$', ''
    }
}
if ($null -ne $ownerPath) {
    Say ('資產  ' + (Rel $ownerPath))
}
else {
    Say '資產  (查不到擁有者，可能已經被刪了)'
}

# 排除定義處本身：自己的 .meta 是宣告，不是引用
$selfMeta = $null
if ($null -ne $ownerPath) { $selfMeta = "$ownerPath.meta" }

$hits = $assetFiles |
    Select-String -Pattern $guid -SimpleMatch |
    Where-Object { ($null -eq $selfMeta) -or (-not $_.Path.Equals($selfMeta, 'OrdinalIgnoreCase')) }

Say ''
Say '---- GUID 引用（資產層）----'
Report $hits
$guidCount = @($hits).Count

# ---------------------------------------------------------------- 第二趟：名字

$nameCount = 0
if (-not $NoName) {
    $key = $Name
    if (-not $key) {
        if ($null -ne $ownerPath) {
            $key = [System.IO.Path]::GetFileNameWithoutExtension($ownerPath)
        }
    }

    Say ''
    if (-not $key) {
        Say '---- 名字（程式層）---- (沒有可用的名字，略過)'
    }
    else {
        # 【.cs 跟資源檔要用不同的樣式】
        # 一個 C# 類別是被「符號」用的（UIHelper 直接寫 PixelOutline.BuildOutlined），
        # 不會加引號 —— 用加引號的樣式去找會全數落空，然後報「可以刪」。
        # 資源檔（prefab／png／uxml…）剛好相反：它們是被 YooAsset／Resources 用
        # **名字字串**載的，所以要找 "Foo" 這種寫法，不然到處都是誤中。
        $isScript = ($null -ne $ownerPath) -and
                    ([System.IO.Path]::GetExtension($ownerPath).ToLower() -eq '.cs')
        if ($isScript) {
            $pattern = '\b' + [regex]::Escape($key) + '\b'
            Say "---- 符號（程式層）：$key ----"
        }
        else {
            $pattern = '"' + [regex]::Escape($key) + '"'
            Say "---- 名字字串（程式層）：$key（含引號）----"
        }

        $codeFiles = Collect $codeExt
        $nameHits = $codeFiles |
            Select-String -Pattern $pattern |
            Where-Object { ($null -eq $ownerPath) -or (-not $_.Path.Equals($ownerPath, 'OrdinalIgnoreCase')) }
        Report $nameHits
        $nameCount = @($nameHits).Count
    }
}

# ---------------------------------------------------------------- 結論

Say ''
if ($guidCount -eq 0 -and $nameCount -eq 0) {
    if ($NoName) {
        Write-Host '沒有 GUID 引用。但**還沒查名字** —— YooAsset／Resources 是用名字載的，拿掉 -NoName 再跑一次才算數。' -ForegroundColor Yellow
    }
    else {
        Write-Host '兩趟都沒有引用 —— 可以刪。' -ForegroundColor Green
    }
    exit 0
}

Write-Host ('有人在用：GUID ' + $guidCount + ' 處、名字 ' + $nameCount + ' 處 —— 不要直接刪。') -ForegroundColor Yellow
exit 1
