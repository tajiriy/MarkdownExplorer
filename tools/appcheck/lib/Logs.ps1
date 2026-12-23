# AppCheck.psm1 から読み込まれる（M4-362b。AppCheck.psm1 の分割）。アプリのログ・保存データ（SQLite）・偽の外部エディタ。

function Get-AppLog {
    <#
    .SYNOPSIS
        確認用の保存先のログ（logs\yyyy-MM-dd.log）の行。-Pattern は部分一致（「表示した」はフォルダとプレビューの両方に当たるので、
        「プレビュー: 表示した」のように具体的に書く）。
    #>
    param([Parameter(Mandatory)]$Session, [string]$Pattern)
    if (-not (Test-Path -LiteralPath $Session.LogsDir)) { return @() }
    $lines = foreach ($file in (Get-ChildItem -LiteralPath $Session.LogsDir -Filter '????-??-??.log' | Sort-Object Name)) {
        $stream = [IO.File]::Open($file.FullName, 'Open', 'Read', 'ReadWrite, Delete')
        try {
            $reader = New-Object IO.StreamReader($stream, [Text.Encoding]::UTF8)
            while ($null -ne ($line = $reader.ReadLine())) { $line }
        } finally { $stream.Dispose() }
    }
    if ($Pattern) { return @($lines | Where-Object { $_.Contains($Pattern) }) }
    return @($lines)
}

function Wait-AppLog {
    <# .SYNOPSIS ログに Pattern を含む行が、Skip 行目より後に出るまで待つ（Skip は前に数えた行の数）。 #>
    param([Parameter(Mandatory)]$Session, [Parameter(Mandatory)][string]$Pattern, [int]$Skip = 0, [int]$TimeoutSec = 15)
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    while ((Get-Date) -lt $deadline) {
        $found = @(Get-AppLog -Session $Session -Pattern $Pattern)
        if ($found.Count -gt $Skip) { return $found[$Skip..($found.Count - 1)] }
        Start-Sleep -Milliseconds 200
    }
    throw "ログに '$Pattern' が $TimeoutSec 秒で出なかった"
}

$script:SqliteReader = @'
import json, pathlib, sqlite3, sys
con = sqlite3.connect(pathlib.Path(sys.argv[1]).as_uri() + '?mode=ro', uri=True)
con.row_factory = sqlite3.Row
print(json.dumps([dict(r) for r in con.execute(sys.argv[2])], ensure_ascii=False, default=str))
'@

function Invoke-AppDbQuery {
    <#
    .SYNOPSIS
        確認用の保存先の SQLite（既定は app.db）を読み取り専用で引く（Python の sqlite3）。
        主な表: pin（alias）、pin_group（name）、recent（path, used_at）、usage（path, use_count）。
    #>
    param([Parameter(Mandatory)]$Session, [Parameter(Mandatory)][string]$Query, [string]$Database = 'app.db')
    $db = Join-Path $Session.DataDir $Database
    if (-not (Test-Path -LiteralPath $db)) { throw "データベースがない: $db" }
    $saved = [Console]::OutputEncoding
    try {
        [Console]::OutputEncoding = New-Object Text.UTF8Encoding($false)
        $json = & python -I -X utf8 -c $script:SqliteReader $db $Query
        if ($LASTEXITCODE -ne 0) { throw "python が失敗した（終了コード $LASTEXITCODE）" }
    } finally { [Console]::OutputEncoding = $saved }
    # Windows PowerShell 5.1 の ConvertFrom-Json は JSON の配列を展開しないので、変数に受けてから 1 行ずつ出す
    # 受けるときは @(Invoke-AppDbQuery ...) で包む（0 行・1 行でも配列になる）
    $parsed = ConvertFrom-Json -InputObject ($json -join "`n")
    foreach ($row in $parsed) { $row }
}

function New-FakeEditor {
    <#
    .SYNOPSIS
        渡された引数をログに足すだけの exe を作る（外部エディタ・VS Code の代わり。ユーザーのアプリを開かない）。
        設定に入れるには: Set-WorkspaceSetting -Workspace $ws -Name ExternalApps -Value @{ EditorPath = $editor.Exe }
    #>
    param([Parameter(Mandatory)]$Workspace, [string]$Name = 'fake-editor')
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (-not (Test-Path -LiteralPath $csc)) { throw "csc.exe がない: $csc" }
    $dir = Join-Path $Workspace.WorkDir 'tools'
    [void][IO.Directory]::CreateDirectory($dir)
    $source = Join-Path $dir "$Name.cs"
    $exe = Join-Path $dir "$Name.exe"
    $code = @'
using System;
using System.IO;
static class FakeEditor
{
    static void Main(string[] args)
    {
        string log = Path.ChangeExtension(typeof(FakeEditor).Assembly.Location, ".log");
        File.AppendAllText(log, DateTime.Now.ToString("HH:mm:ss.fff") + "\t" + string.Join("\t", args) + Environment.NewLine);
    }
}
'@
    [IO.File]::WriteAllText($source, $code, (New-Object Text.UTF8Encoding($false)))
    $result = & $csc /nologo /target:winexe "/out:$exe" $source 2>&1
    if ($LASTEXITCODE -ne 0) { throw "偽の外部エディタを作れなかった: $result" }
    return [pscustomobject]@{ Exe = $exe; Log = [IO.Path]::ChangeExtension($exe, '.log') }
}
