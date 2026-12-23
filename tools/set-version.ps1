<#
.SYNOPSIS
  アプリの版（3 つのファイル・7 行）をまとめて書き換える。

.DESCRIPTION
  版の正は MarkdownExplorer\My Project\AssemblyInfo.vb。次の 7 行を同じ版にそろえる。
    - AssemblyInfo.vb          : AssemblyVersion, AssemblyFileVersion      （X.Y.Z.0）
    - MarkdownExplorer.Core    : Version（X.Y.Z）, AssemblyVersion, FileVersion（X.Y.Z.0）
    - MarkdownExplorer.Updater : Version（X.Y.Z）, AssemblyVersion, FileVersion（X.Y.Z.0）
  -Version を省くと、今の値を並べるだけで何も変えない。-WhatIf を付けると、書き換えずに、変える予定の行を並べる。
  書き換えた後も、各ファイルの BOM・改行はそのまま保つ。
  本体のビルドの仕組みは変えない（Visual Studio のプロジェクトのプロパティが AssemblyInfo.vb を書き直すため）。

.PARAMETER Version
  新しい版（X.Y.Z）。

.PARAMETER Root
  リポジトリの根。試すときに、一時フォルダへ写した 3 つのファイルを指す。既定はこのスクリプトの親フォルダ。

.EXAMPLE
  .\tools\set-version.ps1                  # 今の値を並べる
  .\tools\set-version.ps1 -Version 0.9.23 -WhatIf
  .\tools\set-version.ps1 -Version 0.9.23
#>
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [string]$Version,
    [string]$Root
)

$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrEmpty($Root)) { $Root = Split-Path -Parent $PSScriptRoot }

# 対象のファイルと、書き換える行（正規表現。1 つ目の群が前、2 つ目の群が値、3 つ目の群が後ろ）。$short は X.Y.Z、$full は X.Y.Z.0
$targets = @(
    @{ Path = 'MarkdownExplorer\My Project\AssemblyInfo.vb'; Items = @(
        @{ Name = 'AssemblyVersion';     Pattern = '(?m)^(\s*<Assembly:\s*AssemblyVersion\(")([^"]*)("\)>)';     Kind = 'full' },
        @{ Name = 'AssemblyFileVersion'; Pattern = '(?m)^(\s*<Assembly:\s*AssemblyFileVersion\(")([^"]*)("\)>)'; Kind = 'full' }
    ) },
    @{ Path = 'MarkdownExplorer.Core\MarkdownExplorer.Core.vbproj'; Items = @(
        @{ Name = 'Version';         Pattern = '(<Version>)([^<]*)(</Version>)';                 Kind = 'short' },
        @{ Name = 'AssemblyVersion'; Pattern = '(<AssemblyVersion>)([^<]*)(</AssemblyVersion>)'; Kind = 'full' },
        @{ Name = 'FileVersion';     Pattern = '(<FileVersion>)([^<]*)(</FileVersion>)';         Kind = 'full' }
    ) },
    @{ Path = 'MarkdownExplorer.Updater\MarkdownExplorer.Updater.vbproj'; Items = @(
        @{ Name = 'Version';         Pattern = '(<Version>)([^<]*)(</Version>)';                 Kind = 'short' },
        @{ Name = 'AssemblyVersion'; Pattern = '(<AssemblyVersion>)([^<]*)(</AssemblyVersion>)'; Kind = 'full' },
        @{ Name = 'FileVersion';     Pattern = '(<FileVersion>)([^<]*)(</FileVersion>)';         Kind = 'full' }
    ) }
)

$short = $null
$full = $null
if (-not [string]::IsNullOrEmpty($Version)) {
    if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "版は X.Y.Z の形で指定してください: $Version" }
    $short = $Version
    $full = "$Version.0"
}

$utf8 = New-Object System.Text.UTF8Encoding($false)
$bom = [byte[]](0xEF, 0xBB, 0xBF)

foreach ($t in $targets) {
    $path = Join-Path $Root $t.Path
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "ファイルが見つかりません: $path" }
    $bytes = [System.IO.File]::ReadAllBytes($path)
    $hasBom = ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF)
    $offset = if ($hasBom) { 3 } else { 0 }
    $text = $utf8.GetString($bytes, $offset, $bytes.Length - $offset)
    $changed = $false

    foreach ($item in $t.Items) {
        $m = [regex]::Matches($text, $item.Pattern)
        if ($m.Count -ne 1) { throw "$($t.Path) に $($item.Name) の行が 1 つではありません（$($m.Count) 個）" }
        $current = $m[0].Groups[2].Value
        if ($null -eq $short) {
            Write-Host ("{0,-62} {1,-20} {2}" -f $t.Path, $item.Name, $current)
            continue
        }
        $new = if ($item.Kind -eq 'short') { $short } else { $full }
        if ($current -eq $new) {
            Write-Host ("{0,-62} {1,-20} {2}（変更なし）" -f $t.Path, $item.Name, $current)
            continue
        }
        Write-Host ("{0,-62} {1,-20} {2} -> {3}" -f $t.Path, $item.Name, $current, $new)
        $text = [regex]::Replace($text, $item.Pattern, { param($x) $x.Groups[1].Value + $new + $x.Groups[3].Value })
        $changed = $true
    }

    if ($changed -and $PSCmdlet.ShouldProcess($path, "版を $short に書き換える")) {
        $body = $utf8.GetBytes($text)
        if ($hasBom) { $out = $bom + $body } else { $out = $body }
        [System.IO.File]::WriteAllBytes($path, $out)
    }
}

if ($null -eq $short) { Write-Host '（版を渡していないので、何も変えていない）' }
