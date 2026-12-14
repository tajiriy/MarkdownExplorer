#Requires -Version 5.1
<#
.SYNOPSIS
    AppCheck.psm1 の使い方の見本。道具が動くことの確かめにも使う（docs/08-app-checks.md）。

.DESCRIPTION
    1. 見本の Markdown を置いた一時フォルダを、エクスプローラで開く。画像を撮り、サイドバーのツリーを読み、
       Ctrl+B でサイドバーを隠して出し直し、ログと app.db を読む。
    2. 同じ保存先で README.md をビューワで開き、画像を撮り、本文（WebView2）の窓を探す。
    どちらも Invoke-AppCheck の中で行うので、失敗してもアプリは閉じる。画像は一時フォルダの shots に残る。

.EXAMPLE
    pwsh -NoProfile -File .\tools\appcheck\Sample-Check.ps1
#>
[CmdletBinding()]
param(
    [switch]$RemoveWorkDir
)

$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'AppCheck.psm1') -Force

$ws = New-AppCheckWorkspace -WithSampleFiles
Write-Host "確認用のフォルダ: $($ws.WorkDir)"

# 1. エクスプローラ
$explorer = Invoke-AppCheck -Workspace $ws -Arguments @($ws.FilesDir) -Body {
    param($s)
    $main = Get-AppWindow -Session $s -Title '*MarkdownExplorer*' | Select-Object -First 1
    Write-Host "窓: $($main.Title)（$($main.Width)×$($main.Height)）"
    [void](Wait-AppLog -Session $s -Pattern 'プレビューの WebView2 を用意した')
    $shot1 = Save-WindowImage -Handle $s.MainWindow -Path (Join-Path $s.ShotsDir '1-explorer.png')

    $trees = @(Find-ChildWindow -Parent $s.MainWindow -Class '*SysTreeView32*' -VisibleOnly)
    $tree = Get-TreeViewInfo -Handle $trees[0].Handle
    Write-Host "サイドバー: 行の高さ $($tree.ItemHeight)、項目 $($tree.Count)、スクロール $($tree.Scrolled)"

    Set-AppForeground -Session $s
    Send-Keys -Session $s -Keys 'Ctrl+B'
    Start-Sleep -Milliseconds 300
    $hidden = @(Find-ChildWindow -Parent $s.MainWindow -Class '*SysTreeView32*' -VisibleOnly).Count -eq 0
    $shot2 = Save-WindowImage -Handle $s.MainWindow -Path (Join-Path $s.ShotsDir '2-sidebar-hidden.png')
    Send-Keys -Session $s -Keys 'Ctrl+B'
    Start-Sleep -Milliseconds 300
    $shown = @(Find-ChildWindow -Parent $s.MainWindow -Class '*SysTreeView32*' -VisibleOnly).Count -gt 0
    Write-Host "Ctrl+B: 隠れた $hidden、戻った $shown"

    $tables = @(Invoke-AppDbQuery -Session $s -Query "select name from sqlite_master where type = 'table' order by name")
    Write-Host ('app.db の表: ' + (($tables | ForEach-Object { $_.name }) -join ', '))
    [pscustomobject]@{ Shots = @($shot1, $shot2); SidebarToggled = ($hidden -and $shown) }
}

# 2. ビューワ（同じ保存先で、.md を引数に起動する）
$readme = Join-Path $ws.FilesDir 'README.md'
$viewer = Invoke-AppCheck -Workspace $ws -Arguments @($readme) -RemoveWorkDir:$RemoveWorkDir -Body {
    param($s)
    $win = Wait-AppWindow -Session $s -Title 'README.md - *'
    [void](Wait-AppLog -Session $s -Pattern 'WebView2' -TimeoutSec 20)
    Start-Sleep -Milliseconds 1000
    $shot = Save-WindowImage -Handle $win.Handle -Path (Join-Path $s.ShotsDir '3-viewer.png')
    $web = @(Find-ChildWindow -Parent $win.Handle -Class 'Chrome_WidgetWin_1')
    Write-Host "ビューワ: $($win.Title)、WebView2 の窓 $($web.Count) 個"
    [pscustomobject]@{ Shots = @($shot); WebViewWindows = $web.Count }
}

[pscustomobject]@{
    WorkDir           = $ws.WorkDir
    Shots             = @($explorer.Output.Shots) + @($viewer.Output.Shots)
    SidebarToggled    = $explorer.Output.SidebarToggled
    WebViewWindows    = $viewer.Output.WebViewWindows
    # True: 変わっていない。False: 変わった（ユーザーに報告する）。$null: 利用者のアプリが起動していて比べられない
    RealDataUnchanged = $(if ($explorer.Stop.RealDataUnchanged -eq $false -or $viewer.Stop.RealDataUnchanged -eq $false) { $false } elseif ($null -eq $explorer.Stop.RealDataUnchanged -or $null -eq $viewer.Stop.RealDataUnchanged) { $null } else { $true })
}
