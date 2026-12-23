# AppCheck.psm1 から読み込まれる（M4-362b。AppCheck.psm1 の分割）。確認用の一時フォルダ（作成・設定・消してよいかの確かめ・古いものの掃除・動いているアプリの止め方）。

function New-AppCheckWorkspace {
    <#
    .SYNOPSIS
        確認用の一時フォルダ（保存先 data・確かめるファイル files・画像 shots）を作り、初回セットアップを済ませた設定を置く。
        設定には、エクスプローラ・ビューワの窓の位置（確かめのモニターの作業領域の左上）も書く（アプリは最初からそこに開く。M4-252）。
    .PARAMETER Settings
        settings.json に足す値（最上位の項目ごと。例: @{ ExternalApps = @{ EditorPath = '...' } }）。
    .PARAMETER WithSampleFiles
        files に、Markdown の見本（README.md・docs\guide.md）と空のフォルダを作る。Markdown 以外のファイルは作らない。
    .PARAMETER Screen
        確かめの窓を置くモニター（Get-CheckScreen の Name）。既定は環境変数 MDX_APPCHECK_SCREEN、なければ 'DISPLAY1'。'None' で OS に任せる。
    #>
    [CmdletBinding()]
    param(
        [string]$Path,
        [hashtable]$Settings,
        [switch]$WithSampleFiles,
        [string]$Screen = $script:DefaultScreen
    )
    if (-not $Path) {
        $Path = Join-Path ([IO.Path]::GetTempPath()) ('mdx-check-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
    }
    $root = [IO.Path]::GetFullPath($Path).TrimEnd('\')
    # 後で丸ごと消すフォルダなので、名前を決め、まだないか空のフォルダだけを使い、印を置く（Test-WorkspaceRemovable）
    if (-not (Split-Path $root -Leaf).StartsWith('mdx-check-', [StringComparison]::OrdinalIgnoreCase)) {
        throw "確認用のフォルダの名前は mdx-check- で始める: $root"
    }
    if (($root + '\').StartsWith($script:RealDataDir.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw "確認用のフォルダを本物の保存先の中に作らない: $root"
    }
    if ((Test-Path -LiteralPath $root) -and @(Get-ChildItem -LiteralPath $root -Force).Count -gt 0) {
        throw "確認用のフォルダは、まだないか空のフォルダにする: $root"
    }
    $ws = [pscustomobject]@{
        WorkDir      = $root
        DataDir      = Join-Path $root 'data'
        FilesDir     = Join-Path $root 'files'
        ShotsDir     = Join-Path $root 'shots'
        SettingsPath = Join-Path $root 'data\settings.json'
        Settings     = @{ Version = 1; Indexing = @{ SetupCompleted = $true } }
        Screen       = Get-CheckScreen -Name $Screen
    }
    foreach ($dir in @($ws.WorkDir, $ws.DataDir, $ws.FilesDir, $ws.ShotsDir)) {
        [void][IO.Directory]::CreateDirectory($dir)
    }
    [IO.File]::WriteAllText((Join-Path $root $script:WorkspaceMarker), 'AppCheck.psm1 が作った確認用のフォルダ（Stop-AppCheck -RemoveWorkDir で消してよい）')
    if ($null -ne $ws.Screen) {
        # アプリは、設定の窓の位置がどれかの画面に見えていれば、そこに開く（WindowPlacement.IsUsable）。読めないフォームは OS に任せ、
        # 出た後で Move-NewWindowOntoScreen が移す
        foreach ($form in $script:PlacedForms) {
            $size = Get-DesignerClientSize $form.Designer
            if ($null -eq $size) {
                Write-Warning "$($form.Designer) の ClientSize を読めないので、$($form.Section) の窓の位置は書かない"
                continue
            }
            $ws.Settings[$form.Section] = @{ Window = New-CheckWindowPlacement -Screen $ws.Screen -ClientSize $size -Offset $form.Offset }
        }
    }
    if ($Settings) {
        foreach ($key in $Settings.Keys) { Merge-SettingValue -Target $ws.Settings -Name $key -Value $Settings[$key] }
    }
    Save-WorkspaceSettings -Workspace $ws
    if ($WithSampleFiles) {
        $utf8 = New-Object Text.UTF8Encoding($false)
        [void][IO.Directory]::CreateDirectory((Join-Path $ws.FilesDir 'docs'))
        [void][IO.Directory]::CreateDirectory((Join-Path $ws.FilesDir 'empty'))
        $readme = @'
# 確認用の見本

段落の 1 行目。
段落の 2 行目。

- 項目 1
- 項目 2

| 列 A | 列 B |
|---|--:|
| a | 1 |
| b | 2 |

```vb
Dim n As Integer = 1
```
'@
        $readme = ($readme -replace "`r?`n", "`r`n") + "`r`n"
        [IO.File]::WriteAllText((Join-Path $ws.FilesDir 'README.md'), $readme, $utf8)
        [IO.File]::WriteAllText((Join-Path $ws.FilesDir 'docs\guide.md'), "# ガイド`r`n`r`n本文。`r`n", $utf8)
    }
    return $ws
}

function Merge-SettingValue([hashtable]$Target, [string]$Name, $Value) {
    # 最上位の項目どうしがハッシュテーブルなら、中の項目を足す（Indexing を渡しても SetupCompleted が消えないように）
    if ($Target.ContainsKey($Name) -and $Target[$Name] -is [hashtable] -and $Value -is [hashtable]) {
        foreach ($key in $Value.Keys) { $Target[$Name][$key] = $Value[$key] }
    } else {
        $Target[$Name] = $Value
    }
}

function Save-WorkspaceSettings {
    param([Parameter(Mandatory)]$Workspace)
    $json = $Workspace.Settings | ConvertTo-Json -Depth 10
    [IO.File]::WriteAllText($Workspace.SettingsPath, $json, (New-Object Text.UTF8Encoding($false)))
}

function Set-WorkspaceSetting {
    <#
    .SYNOPSIS
        起動する前に、settings.json の最上位の項目を 1 つ書き換える（例: -Name ExternalApps -Value @{ EditorPath = $editor.Exe }）。
    #>
    param([Parameter(Mandatory)]$Workspace, [Parameter(Mandatory)][string]$Name, [Parameter(Mandatory)]$Value)
    Merge-SettingValue -Target $Workspace.Settings -Name $Name -Value $Value
    Save-WorkspaceSettings -Workspace $Workspace
}

function Test-InsideWorkspace([string]$Path, [string]$WorkDir) {
    $full = [IO.Path]::GetFullPath($Path)
    return $full.StartsWith($WorkDir.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)
}

function Assert-AppHandle([IntPtr]$Handle) {
    # Start-AppCheck で起動したアプリの窓にだけ送る（ほかのアプリに送らない）
    if ($Handle -eq [IntPtr]::Zero -or -not $script:AppPids.Contains([MdxAppCheck.Win32]::ProcessOf($Handle))) {
        throw "窓 $Handle は、Start-AppCheck で起動したアプリのものではない（Get-AppWindow・Find-ChildWindow で得たハンドルを渡す）"
    }
}

function Test-WorkspaceRemovable([string]$Path) {
    # 消してよいのは、一時フォルダの直下より深く、名前が mdx-check- で始まり、New-AppCheckWorkspace の印があるフォルダだけ
    $full = [IO.Path]::GetFullPath($Path).TrimEnd('\')
    $temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if (-not ($full + '\').StartsWith($temp, [StringComparison]::OrdinalIgnoreCase)) { return $false }
    if ($full.Length -le $temp.Length) { return $false }
    if (-not (Split-Path $full -Leaf).StartsWith('mdx-check-', [StringComparison]::OrdinalIgnoreCase)) { return $false }
    return (Test-Path -LiteralPath (Join-Path $full $script:WorkspaceMarker) -PathType Leaf)
}

function Get-WorkspaceAppProcess {
    <#
    .SYNOPSIS
        確認用のフォルダの中の exe から動いている MarkdownExplorer（と更新用の exe）のプロセス。-CopyBuild で写した exe が、自動更新で再起動したとき
        （更新用の exe が新しい版を起動する）、この道具が起動したのとは別のプロセスになる。パスが確認用のフォルダの中のものだけを返す。
    #>
    param([Parameter(Mandatory)][string]$WorkDir, [uint32[]]$ExceptPid = @())
    $prefix = [IO.Path]::GetFullPath($WorkDir).TrimEnd('\') + '\'
    $found = foreach ($process in @(Get-Process -Name 'MarkdownExplorer', 'MarkdownExplorer.Updater' -ErrorAction SilentlyContinue)) {
        if ($ExceptPid -contains [uint32]$process.Id) { continue }
        $path = $null
        try { $path = $process.Path } catch { $path = $null }
        if ($path -and ([IO.Path]::GetFullPath($path)).StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) { $process }
    }
    return @($found)
}

function Stop-WorkspaceApp {
    <#
    .SYNOPSIS
        確認用のフォルダの中の exe から動いているアプリ（更新で再起動したもの）を閉じる。窓に WM_CLOSE を送り、終わらなければそのプロセスだけを止める。
        更新用の exe が新しい版を起動するまでに少し間があるので、見つからない状態が続くまで見張る。止めた数を返す。
    #>
    param([Parameter(Mandatory)][string]$WorkDir, [uint32[]]$ExceptPid = @(), [int]$TimeoutSec = 15)
    $stopped = 0
    $quiet = 0
    $deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSec * 3)
    while ($quiet -lt 3 -and [DateTime]::UtcNow -lt $deadline) {
        $found = @(Get-WorkspaceAppProcess -WorkDir $WorkDir -ExceptPid $ExceptPid)
        if ($found.Count -eq 0) { $quiet++; Start-Sleep -Milliseconds 500; continue }
        $quiet = 0
        foreach ($process in $found) {
            [void]$script:AppPids.Add([uint32]$process.Id)
            if (-not $process.HasExited) {
                foreach ($hwnd in [MdxAppCheck.Win32]::TopLevelWindows([uint32]$process.Id)) {
                    if ([MdxAppCheck.Win32]::IsWindowVisible($hwnd)) { [void][MdxAppCheck.Win32]::PostMessageW($hwnd, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) }
                }
                if (-not $process.WaitForExit($TimeoutSec * 1000)) {
                    Write-Warning "更新で再起動したアプリ（PID $($process.Id)）が $TimeoutSec 秒で終わらなかったので止めた"
                    try { $process.Kill(); [void]$process.WaitForExit(5000) } catch { }
                }
            }
            [void]$script:AppPids.Remove([uint32]$process.Id)
            $stopped++
        }
    }
    return $stopped
}

function Remove-StaleAppCheckWorkspace {
    <#
    .SYNOPSIS
        一時フォルダに残った古い確認用のフォルダ（mdx-check-* のうち、New-AppCheckWorkspace の印があるもの）を、更新日時が -OlderThanDays より前のものだけ消す。
        確認用のフォルダの中の exe が動いているもの・今のセッションのものは消さない。-WhatIf で消すものの一覧だけを見られる。消したフォルダの数を返す。
    #>
    [CmdletBinding(SupportsShouldProcess)]
    param([int]$OlderThanDays = 1)
    $temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
    $limit = (Get-Date).AddDays(-$OlderThanDays)
    $removed = 0
    foreach ($dir in @(Get-ChildItem -LiteralPath $temp -Directory -Filter 'mdx-check-*' -Force -ErrorAction SilentlyContinue)) {
        if (-not (Test-WorkspaceRemovable $dir.FullName)) { continue }
        if ($dir.LastWriteTime -ge $limit) { continue }
        # ジャンクション・シンボリックリンクは、リンクの先を消さないために飛ばす（フォルダ自体が再解析ポイント、または中にある）
        if ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint) { Write-Warning "飛ばした（再解析ポイント）: $($dir.FullName)"; continue }
        $links = @(Get-ChildItem -LiteralPath $dir.FullName -Recurse -Force -Attributes ReparsePoint -ErrorAction SilentlyContinue | Select-Object -First 1)
        if ($links.Count -gt 0) { Write-Warning "飛ばした（中に再解析ポイントがある: $($links[0].FullName)）: $($dir.FullName)"; continue }
        if (@(Get-WorkspaceAppProcess -WorkDir $dir.FullName).Count -gt 0) { Write-Warning "動いているアプリがあるので消さない: $($dir.FullName)"; continue }
        if (-not $PSCmdlet.ShouldProcess($dir.FullName, '古い確認用のフォルダを消す')) { continue }
        Remove-Item -LiteralPath $dir.FullName -Recurse -Force -ErrorAction SilentlyContinue
        if (Test-Path -LiteralPath $dir.FullName) { Write-Warning "消せなかった: $($dir.FullName)" } else { $removed++ }
    }
    return $removed
}
