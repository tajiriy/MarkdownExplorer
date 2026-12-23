#Requires -Version 5.1
<#
.SYNOPSIS
    拡大率（DPI）の変わり目で崩れやすい所の確かめ（docs/08-app-checks.md §6。04 §1。M4-370）。

.DESCRIPTION
    確かめのモニターに開いた窓で、最初は隠れている部品と、フォームの子でないメニューが、そのモニターの DPI の大きさで出るかを、窓の大きさで確かめる
    （最初の画面を撮っただけでは分からない所）。主のモニターと拡大率の違うモニターで動かして、はじめて意味がある（同じなら、どれも通る）。
      DPIH-01  ビューワの検索のバー（最初は隠れているツールバーと、その入力欄）の高さ
      DPIH-02  エクスプローラのサイドバーの右クリックのメニュー（ContextMenuStrip）の行の高さ
    ID は、Check-Explorer.ps1 の DPI-01（窓を移したときの列の幅）と重ならないように DPIH（隠れている部品）にしてある。
    大きさは、既定の画面のフォント（Meiryo UI の 9pt）での値を、窓の DPI で割って比べる。本物のマウス・キーは使わない。

.EXAMPLE
    pwsh -NoProfile -File .\tools\appcheck\Check-Dpi.ps1
#>
[CmdletBinding()]
param(
    [string]$ExePath,
    [switch]$KeepWorkDir
)

$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'AppCheck.psm1') -Force

$results = New-Object 'System.Collections.Generic.List[object]'
function Add-Result([string]$Id, [bool]$Ok, [string]$Detail) {
    $results.Add([pscustomobject]@{ Id = $Id; Result = $(if ($Ok) { 'Pass' } else { 'FAIL' }); Detail = $Detail })
}
# 96 DPI での大きさに直す
function ConvertTo-Logical([int]$Pixels, [int]$Dpi) { return [Math]::Round($Pixels * 96.0 / $Dpi, 1) }

$launch = @{}
if ($ExePath) { $launch.ExePath = $ExePath }

# DPIH-01: ビューワの検索のバー（F3 で出す。出すまで窓がない）
$ws = New-AppCheckWorkspace -WithSampleFiles
$readme = Join-Path $ws.FilesDir 'README.md'
$viewer = Invoke-AppCheck -Workspace $ws -Arguments @($readme) @launch -Body {
    param($s)
    $win = Wait-AppWindow -Session $s -Title 'README.md - *'
    [void](Wait-AppLog -Session $s -Pattern 'WebView2' -TimeoutSec 25)
    Start-Sleep -Milliseconds 2000
    $dpi = Get-WindowDpi -Handle $win.Handle
    $before = @(Find-ChildWindow -Parent $win.Handle -Class '*EDIT*' -VisibleOnly | ForEach-Object { $_.Handle })
    Send-PostedKey -Handle $win.Handle -Key 'F3'
    Start-Sleep -Milliseconds 1200
    [void](Save-WindowImage -Handle $win.Handle -Path (Join-Path $s.ShotsDir 'dpih-01-find.png'))
    $box = @(Find-ChildWindow -Parent $win.Handle -Class '*EDIT*' -VisibleOnly | Where-Object { $before -notcontains $_.Handle }) | Select-Object -First 1
    if ($null -eq $box) { Add-Result 'DPIH-01' $false '検索のバーの入力欄が出ない'; return }
    # 入力欄の高さは、9pt で 96 DPI なら 23 px 前後（文字の高さ + 枠）。拡大率の違う DPI のままなら、その比だけ大きい（150% → 100% で 30 px）
    $height = ConvertTo-Logical $box.Height $dpi
    Add-Result 'DPIH-01' ($height -ge 19 -and $height -le 26) ("検索のバーの入力欄の高さ {0} px（窓の DPI {1}。96 DPI に直して {2}。19〜26 のはず）" -f $box.Height, $dpi, $height)
}

# DPIH-02: サイドバーの右クリックのメニュー（選んだ行で、キーボード式に出す）
$explorer = Invoke-AppCheck -Workspace $ws -Arguments @($ws.FilesDir) @launch -Body {
    param($s)
    $win = Wait-AppWindow -Session $s -Title '* - MarkdownExplorer*'
    Start-Sleep -Milliseconds 2500
    $tree = @(Find-ChildWindow -Parent $win.Handle -Class '*SysTreeView32*' -VisibleOnly) | Select-Object -First 1
    if ($null -eq $tree) { Add-Result 'DPIH-02' $false 'サイドバーのツリーが見つからない'; return }
    Send-PostedKey -Handle $tree.Handle -Key Home
    Start-Sleep -Milliseconds 300
    Send-PostedKey -Handle $tree.Handle -Key Down
    Start-Sleep -Milliseconds 400
    # WM_CONTEXTMENU（lParam = -1 はキーボードから）。座標を付けると、マウスの位置を見る実装では出ないことがある
    [void][MdxAppCheck.Win32]::PostMessageW([IntPtr]$tree.Handle, 0x007B, [IntPtr]$tree.Handle, [IntPtr](-1))
    $menu = $null
    for ($i = 0; $i -lt 20 -and $null -eq $menu; $i++) {
        Start-Sleep -Milliseconds 150
        $menu = @(Get-AppWindow -Session $s -Class '*Window.20808*' | Where-Object { $_.Title -eq '' -and $_.Handle -ne $win.Handle }) | Select-Object -First 1
    }
    if ($null -eq $menu) { Add-Result 'DPIH-02' $false '右クリックのメニューが出ない'; return }
    try {
        [void](Save-WindowImage -Handle $menu.Handle -Path (Join-Path $s.ShotsDir 'dpih-02-menu.png'))
        $dpi = Get-WindowDpi -Handle $menu.Handle
        $items = @(Get-MsaaChildren -Handle $menu.Handle -Max 40 | Where-Object { $_.Name -and $_.Height -gt 0 })
        if ($items.Count -eq 0) { Add-Result 'DPIH-02' $false 'メニューの項目を読めない'; return }
        # 項目の高さは、9pt で 96 DPI なら 22 px（拡大率の違う DPI のままなら、その比だけ大きい。150% → 100% で 32 px 前後）
        $height = ConvertTo-Logical ([int](($items | Measure-Object -Property Height -Maximum).Maximum)) $dpi
        Add-Result 'DPIH-02' ($height -ge 18 -and $height -le 25) ("メニューの項目の高さ {0} px（{1} 項目。メニューの窓 {2}x{3}、DPI {4}。96 DPI に直して {5}。18〜25 のはず）" -f
            (($items | Measure-Object -Property Height -Maximum).Maximum), $items.Count, $menu.Width, $menu.Height, $dpi, $height)
    } finally {
        Send-PostedKey -Handle $menu.Handle -Key Esc
        Start-Sleep -Milliseconds 300
    }
}

$results | Format-Table -AutoSize -Wrap | Out-String -Width 200 | Write-Host
$failed = @($results | Where-Object { $_.Result -ne 'Pass' }).Count
Write-Host ("通った {0} 件、落ちた {1} 件" -f ($results.Count - $failed), $failed)
# True: 変わっていない。False: 変わった（ユーザーに報告する）。空: 利用者のアプリが起動していて比べられない
$realChanged = ($viewer.Stop.RealDataUnchanged -eq $false) -or ($explorer.Stop.RealDataUnchanged -eq $false)
Write-Host ("本物の保存先は変わっていない: ビューワ {0}、エクスプローラ {1}" -f $viewer.Stop.RealDataUnchanged, $explorer.Stop.RealDataUnchanged)
if ($realChanged) { Write-Host '本物の保存先が変わった（RealDataUnchanged = False）。ユーザーに報告する' -ForegroundColor Red }

# 落ちたときは、調べられるように確認用のフォルダ（画像・ログ）を残す
if ($KeepWorkDir -or $failed -gt 0 -or $realChanged) {
    Write-Host "確認用のフォルダを残した（画像は shots）: $($ws.WorkDir)"
} else {
    # 一時フォルダの直下の mdx-check-* で、New-AppCheckWorkspace の印があるものだけを消す（WebView2 が少し遅れて手放すので、何度か試す。Check-Explorer.ps1 と同じ）
    $full = [IO.Path]::GetFullPath($ws.WorkDir).TrimEnd('\')
    $temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
    if ((Split-Path $full) -ne $temp -or -not (Split-Path $full -Leaf).StartsWith('mdx-check-') -or -not (Test-Path -LiteralPath (Join-Path $full '.appcheck-workspace'))) {
        Write-Warning "確認用のフォルダではないので消さない: $full"
    } else {
        for ($i = 0; $i -lt 20 -and (Test-Path -LiteralPath $full); $i++) {
            Remove-Item -LiteralPath $full -Recurse -Force -ErrorAction SilentlyContinue
            if (Test-Path -LiteralPath $full) { Start-Sleep -Milliseconds 500 }
        }
        if (Test-Path -LiteralPath $full) { Write-Warning "確認用のフォルダを消せなかった: $full" }
    }
}
if ($failed -gt 0 -or $realChanged) { exit 1 }
