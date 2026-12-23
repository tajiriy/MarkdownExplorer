#Requires -Version 5.1
<#
.SYNOPSIS
    起動の流れの確かめ: 診断のコマンドは単一インスタンスの判定を通さず、ふつうの 2 つ目の起動は今までどおり渡る（04 §10。M4-378・M4-379）。

.DESCRIPTION
    エクスプローラを確かめのモニターに起動したまま、次を確かめる。本物のマウス・キーは使わない。
      LAUNCH-01  診断のコマンド（--diag-memory）が、そのプロセスで測って結果を出し、起動中のアプリへ引数が渡らない
      LAUNCH-02  ふつうの 2 つ目の起動（フォルダを渡す）は、今までどおり起動中のアプリへ渡る
      LAUNCH-03  知らない診断のコマンド（--diag-xyz）は、すぐ終わり、窓を出さず、起動中のアプリへ渡らない
      LAUNCH-04  診断のコマンドの起動でも、OnInitialize の時点で Core を読んでいない（Run が Core を読まない）
    アプリを終えた後に、次を確かめる。
      LAUNCH-05  アプリが起動していないときの知らない診断のコマンドも、すぐ終わり、確認用の保存先を変えない（ふつうのアプリとして動かない）
    起動の流れ（ApplicationEvents.vb・UpdateMark.vb・起動の引数）を変えたら走らせる。

.EXAMPLE
    pwsh -NoProfile -File .\tools\appcheck\Check-Launch.ps1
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
# 起動中のアプリのログの、「2 つ目の起動を受け取った」の行
function Get-NextInstanceLines($Session) { return @(Get-AppLog -Session $Session | Where-Object { $_ -match '2 つ目の起動を受け取った' }) }
# 保存先のファイルの一覧（名前・大きさ・更新日時）
function Get-DataListing([string]$Dir) {
    return @(Get-ChildItem -LiteralPath $Dir -Recurse -File -Force -ErrorAction SilentlyContinue | Sort-Object FullName |
             ForEach-Object { '{0}|{1}|{2}' -f $_.FullName.Substring($Dir.Length), $_.Length, $_.LastWriteTimeUtc.Ticks })
}

$launch = @{}
if ($ExePath) { $launch.ExePath = $ExePath }

$ws = New-AppCheckWorkspace -WithSampleFiles
Set-WorkspaceSetting -Workspace $ws -Name General -Value @{ LogLevel = 'Debug' }

$run = Invoke-AppCheck -Workspace $ws -Arguments @($ws.FilesDir) @launch -Body {
    param($s)
    [void](Wait-AppWindow -Session $s -Title '* - MarkdownExplorer*')
    Start-Sleep -Milliseconds 2000

    # LAUNCH-01: 診断のコマンドは、そのプロセスで測る
    $before = @(Get-NextInstanceLines $s).Count
    $result = Join-Path $ws.WorkDir 'diag-result.txt'
    $diag = Invoke-DiagnosticsLaunch -Session $s -Arguments @('--diag-memory', 'folders', '--count', '20000', '--out', $result) -TimeoutSec 90
    Start-Sleep -Milliseconds 800
    $lines = @(if (Test-Path -LiteralPath $result) { Get-Content -LiteralPath $result -Encoding UTF8 })
    $after = @(Get-NextInstanceLines $s).Count
    Add-Result 'LAUNCH-01' ($diag.Exited -and $lines.Count -gt 0 -and $after -eq $before) (
        "診断のプロセス: 終わった {0}（{1} 秒）、結果のファイル {2} 行。起動中のアプリが受け取った 2 つ目の起動: {3} 行（増えないはず）" -f $diag.Exited, $diag.Seconds, $lines.Count, ($after - $before))

    # LAUNCH-02: ふつうの 2 つ目の起動は、起動中のアプリへ渡る
    $before = @(Get-NextInstanceLines $s).Count
    $code = Invoke-SecondLaunch -Session $s -Arguments @((Join-Path $ws.FilesDir 'docs'))
    $deadline = (Get-Date).AddSeconds(8)
    do { Start-Sleep -Milliseconds 300; $after = @(Get-NextInstanceLines $s).Count } while ($after -eq $before -and (Get-Date) -lt $deadline)
    Add-Result 'LAUNCH-02' ($code -eq 0 -and $after -eq $before + 1) ("2 つ目のプロセスの終了コード {0}。起動中のアプリが受け取った 2 つ目の起動: {1} 行（1 行のはず）" -f $code, ($after - $before))
    Start-Sleep -Milliseconds 1500

    # LAUNCH-03: 知らない診断のコマンドは、すぐ終わり、窓を出さず、起動中のアプリへ渡らない
    $before = @(Get-NextInstanceLines $s).Count
    $windows = @(Get-AppWindow -Session $s).Count
    $unknown = Invoke-DiagnosticsLaunch -Session $s -Arguments @('--diag-xyz', 'abc') -TimeoutSec 20
    Start-Sleep -Milliseconds 800
    $after = @(Get-NextInstanceLines $s).Count
    $windowsAfter = @(Get-AppWindow -Session $s).Count
    Add-Result 'LAUNCH-03' ($unknown.Exited -and $unknown.Seconds -lt 10 -and $after -eq $before -and $windowsAfter -eq $windows) (
        "知らないコマンド: 終わった {0}（{1} 秒）。受け取った 2 つ目の起動 {2} 行、窓 {3} → {4} 個（どちらも変わらないはず）" -f $unknown.Exited, $unknown.Seconds, ($after - $before), $windows, $windowsAfter)

    # LAUNCH-04: 診断のコマンドの起動でも、OnInitialize の時点で Core を読んでいない
    $initial = Join-Path $ws.WorkDir 'init-assemblies.txt'
    $result4 = Join-Path $ws.WorkDir 'diag-result-4.txt'
    $diag4 = Invoke-DiagnosticsLaunch -Session $s -Arguments @('--diag-memory', 'folders', '--count', '1000', '--out', $result4) -Environment @{ MDEXPLORER_DEBUG_INIT_ASSEMBLIES = $initial } -TimeoutSec 60
    $names = @(if (Test-Path -LiteralPath $initial) { Get-Content -LiteralPath $initial -Encoding UTF8 })
    $core = @($names | Where-Object { $_ -eq 'MarkdownExplorer.Core' }).Count
    Add-Result 'LAUNCH-04' ($diag4.Exited -and $names.Count -gt 0 -and $core -eq 0) (
        "OnInitialize の時点のアセンブリ {0} 個（MarkdownExplorer.Core は {1} 個。0 のはず。一覧が空なら、OnInitialize まで来ていない）" -f $names.Count, $core)

    $errors = @(Get-AppLog -Session $s | Where-Object { $_ -match '\[ERROR' })
    Add-Result 'LAUNCH-LOG' ($errors.Count -eq 0) ("起動中のアプリのログの ERROR {0} 行" -f $errors.Count)
}

# LAUNCH-05: アプリが起動していないときの知らない診断のコマンド（ふつうのアプリとして動けば、確認用の保存先が変わる）
# 終えたアプリ（と WebView2）の後始末の書き込みが落ち着くまで待つ（一覧が 2 回続けて同じになるまで。長くても 15 秒）
$listing = Get-DataListing $ws.DataDir
for ($i = 0; $i -lt 15; $i++) {
    Start-Sleep -Milliseconds 1000
    $again = Get-DataListing $ws.DataDir
    $settled = (($listing -join "`n") -eq ($again -join "`n"))
    $listing = $again
    if ($settled) { break }
}
$alone = Invoke-DiagnosticsLaunch -Workspace $ws @launch -Arguments @('--diag-xyz', 'abc') -TimeoutSec 20
Start-Sleep -Milliseconds 800
$listingAfter = Get-DataListing $ws.DataDir
$same = (($listing -join "`n") -eq ($listingAfter -join "`n"))
Add-Result 'LAUNCH-05' ($alone.Exited -and $alone.Seconds -lt 10 -and $same) (
    "アプリなしの知らないコマンド: 終わった {0}（{1} 秒）。確認用の保存先のファイル {2} → {3} 個、変わっていない {4}" -f $alone.Exited, $alone.Seconds, $listing.Count, $listingAfter.Count, $same)

$results | Format-Table -AutoSize -Wrap | Out-String -Width 220 | Write-Host
$failed = @($results | Where-Object { $_.Result -ne 'Pass' }).Count
Write-Host ("通った {0} 件、落ちた {1} 件" -f ($results.Count - $failed), $failed)
# True: 変わっていない。False: 変わった（ユーザーに報告する）。空: 利用者のアプリが起動していて比べられない
$realChanged = ($run.Stop.RealDataUnchanged -eq $false)
Write-Host ("本物の保存先は変わっていない: {0}" -f $run.Stop.RealDataUnchanged)
if ($realChanged) { Write-Host '本物の保存先が変わった（RealDataUnchanged = False）。ユーザーに報告する' -ForegroundColor Red }

# 落ちたときは、調べられるように確認用のフォルダ（ログ・結果のファイル）を残す
if ($KeepWorkDir -or $failed -gt 0 -or $realChanged) {
    Write-Host "確認用のフォルダを残した: $($ws.WorkDir)"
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
