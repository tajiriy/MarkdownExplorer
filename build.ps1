# MarkdownExplorer ビルドスクリプト (PowerShell)
# vswhere で環境内の最新の MSBuild を検出し、ソリューション（MarkdownExplorer.slnx）をビルドする。
# 本体は旧形式の vbproj（.NET Framework 4.8）のため、dotnet build ではなく Visual Studio の MSBuild を使う。
# テストプロジェクト（MarkdownExplorer.Tests）があれば、続けて vstest.console.exe で単体テストを実行する。
# Windows PowerShell 5.1 と PowerShell 7 のどちらでも動く。
#
# 使い方:
#   .\build.ps1               # Debug でビルドし、単体テストを実行
#   .\build.ps1 Release       # Release でビルドし、単体テストを実行
#   .\build.ps1 -SkipTests    # 単体テストを省略
#   .\build.ps1 -Detailed     # 単体テストの出力を詳しくする（性能テストが測った値を表示する）
#   .\build.ps1 -SkipPerformanceTests   # 性能テスト（TestCategory が Performance）だけを省略する（PC の状態で時間の目標を測れないとき）
#   .\build.ps1 Release -LockedRestore   # NuGet の復元を、packages.lock.json のとおりに行う（版が違えば失敗する。release.ps1 が付ける）
#
# 終わりに、ビルドの警告の件数と、テストのスキップの件数（人向けの「スキップ n 件」と、機械向けの MDX-SKIPPED=n の行。release.ps1 が後者を読む）を出す。

param(
    [ValidateSet("Debug", "Release")]
    [string]$Config = "Debug",
    [switch]$SkipTests,
    [switch]$SkipPerformanceTests,
    [switch]$Detailed,
    [switch]$LockedRestore
)

$ErrorActionPreference = "Stop"

$appName = "MarkdownExplorer"
$solution = Join-Path $PSScriptRoot "$appName.slnx"
$testProject = Join-Path $PSScriptRoot "$appName.Tests\$appName.Tests.vbproj"

function Fail($msg) { Write-Host "エラー: $msg" -ForegroundColor Red; exit 1 }

if (-not (Test-Path $solution)) { Fail "ソリューションが見つかりません: $solution" }

# --- MSBuild の検出（環境内の最新を使う） ---
# vswhere は Visual Studio インストーラーに同梱され、固定のパスにある。
#   -latest      : 最も新しいインストールを選ぶ
#   -prerelease  : Preview 版も対象に含める（正式版が見つからないときだけ）
#   -products *  : Build Tools 単体のインストールも対象に含める
#   -find        : MSBuild.exe のパスを直接返す
$vswhere = Join-Path ${env:ProgramFiles(x86)} "Microsoft Visual Studio\Installer\vswhere.exe"
if (-not (Test-Path $vswhere)) {
    Fail "vswhere.exe が見つかりません。Visual Studio または Build Tools がインストールされているか確認してください: $vswhere"
}

# 正式版を先に探し、なければプレビュー版も対象にする（プレビュー版の MSBuild は、正式版がある環境では選ばない）
$msbuild = & $vswhere -latest -products * -requires Microsoft.Component.MSBuild `
    -find "MSBuild\**\Bin\MSBuild.exe" | Select-Object -First 1
if (-not $msbuild -or -not (Test-Path $msbuild)) {
    $msbuild = & $vswhere -latest -prerelease -products * -requires Microsoft.Component.MSBuild `
        -find "MSBuild\**\Bin\MSBuild.exe" | Select-Object -First 1
}
if (-not $msbuild -or -not (Test-Path $msbuild)) {
    Fail "MSBuild.exe が見つかりません。Visual Studio の「MSBuild」コンポーネントがインストールされているか確認してください。"
}

# 起動中のアプリが bin の exe をロックしていると、ビルドの最後のコピーで失敗する（MSB3027 / MSB3021）。
# 終了はさせず、知らせるだけにする（デバッグ中のこともあるため）。
$repoRoot = $PSScriptRoot.TrimEnd('\') + '\'
$running = Get-CimInstance Win32_Process -Filter "Name = '$appName.exe'" -ErrorAction SilentlyContinue |
    Where-Object { $_.ExecutablePath -and $_.ExecutablePath.StartsWith($repoRoot, [System.StringComparison]::OrdinalIgnoreCase) }
if ($running) {
    Write-Host "警告: このリポジトリの $appName.exe が起動中です。MSB3027 で失敗したら、終了してから再実行してください。" -ForegroundColor Yellow
}

Write-Host ""
Write-Host "=== ビルド ($Config) ===" -ForegroundColor Cyan
Write-Host "MSBuild: $msbuild"
Write-Host "対象:    $solution"
Write-Host ""

# -restore : NuGet パッケージ（PackageReference）を復元してからビルドする
# -m       : 複数のプロジェクトを並列にビルドする
# -flp     : 警告だけのログを一時フォルダへ書き、最後に件数を出す（増えたら原因を調べる。CLAUDE.md）
$warnLog = Join-Path ([IO.Path]::GetTempPath()) ("mdx-msbuild-warn-" + [Guid]::NewGuid().ToString('N') + ".log")
try {
    $restoreArgs = @()
    # -LockedRestore: packages.lock.json と違う版・内容になるなら復元を失敗させる（M4-336。09 の S-26）
    if ($LockedRestore) { $restoreArgs += '-p:RestoreLockedMode=true' }
    & $msbuild $solution -restore @restoreArgs "-p:Configuration=$Config" -m -verbosity:minimal -nologo "-flp:LogFile=$warnLog;WarningsOnly;Verbosity=minimal"
    $buildExit = $LASTEXITCODE
    # 同じ警告が複数のプロジェクト・復元とビルドの両方に出ることがあるので、同じ行は 1 件に数える
    $warningLines = @()
    if (Test-Path $warnLog) {
        $warningLines = @(Get-Content $warnLog -Encoding UTF8 | Where-Object { $_ -match 'warning\s+[A-Za-z]+\d+\s*:' } | Sort-Object -Unique)
    }
} finally {
    if (Test-Path $warnLog) { Remove-Item $warnLog -Force -ErrorAction SilentlyContinue }
}
if ($buildExit -ne 0) { Fail "ビルドに失敗しました（終了コード $buildExit）" }
if ($warningLines.Count -gt 0) {
    Write-Host ""
    Write-Host "警告: ビルドの警告が $($warningLines.Count) 件あります。" -ForegroundColor Yellow
    $warningLines | Select-Object -First 20 | ForEach-Object { Write-Host "  $_" }
    if ($warningLines.Count -gt 20) { Write-Host "  ...（ほか $($warningLines.Count - 20) 件）" }
} else {
    Write-Host "ビルドの警告: 0 件"
}

# --- 単体テスト ---
if ($SkipTests) {
    Write-Host ""
    Write-Host "単体テストは省略しました（-SkipTests）。" -ForegroundColor Yellow
    exit 0
}
if (-not (Test-Path $testProject)) {
    Write-Host ""
    Write-Host "単体テスト: テストプロジェクト（$appName.Tests）がまだないため省略しました。" -ForegroundColor Yellow
    exit 0
}

# SDK 形式（bin\<構成>\net48\）と旧形式（bin\<構成>\）のどちらの出力先にも対応する
$testDll = @(
    (Join-Path $PSScriptRoot "$appName.Tests\bin\$Config\net48\$appName.Tests.dll"),
    (Join-Path $PSScriptRoot "$appName.Tests\bin\$Config\$appName.Tests.dll")
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $testDll) {
    Fail "テストの DLL が見つかりません。テストプロジェクトがソリューション（$appName.slnx）に入っているか確認してください。"
}

# vstest.console.exe は Visual Studio に同梱されている
$vstest = & $vswhere -latest -prerelease -products * -find "**\TestPlatform\vstest.console.exe" | Select-Object -First 1
if (-not $vstest -or -not (Test-Path $vstest)) {
    Fail "vstest.console.exe が見つかりません。Visual Studio の「テスト ツール」がインストールされているか確認してください。"
}

Write-Host ""
Write-Host "=== 単体テスト ($Config) ===" -ForegroundColor Cyan
Write-Host "対象: $testDll"

# /Platform:x64 : アプリは 64bit で動かすため、テストも 64bit のプロセスで実行する（大量データの性能テストを含む）
# 出力は画面に出しながら受け取り、テストが 1 件も実行されなかったとき（アダプターが読み込めないなど）も失敗にする。
# vstest は、テストが見つからなくても終了コード 0 を返すため
# -Detailed: 各テストの出力（性能テストが TestContext に書いた測定値など）も表示する
# 実行した件数は、画面の出力（言語と文字コードが環境で変わる。出力をリダイレクトすると文字化けする）ではなく、TRX の集計から読む
$resultsDir = Join-Path ([IO.Path]::GetTempPath()) ("mdx-vstest-" + [Guid]::NewGuid().ToString('N'))
$vstestArgs = @($testDll, '/Platform:x64', '/logger:trx;LogFileName=results.trx', "/ResultsDirectory:$resultsDir")
if ($Detailed) { $vstestArgs += '/logger:console;verbosity=detailed' }
# -SkipPerformanceTests: 性能テスト（<TestCategory("Performance")>）だけを除く。機能のテストはすべて実行する
if ($SkipPerformanceTests) {
    $vstestArgs += '/TestCaseFilter:TestCategory!=Performance'
    Write-Host "警告: 性能テスト（TestCategory が Performance）を省略します。時間とメモリの目標は確かめていません。" -ForegroundColor Yellow
}
try {
    & $vstest @vstestArgs | Tee-Object -Variable vstestLines | Out-Host
    $vstestExit = $LASTEXITCODE
    $total = 0
    $notExecuted = 0
    $trx = Join-Path $resultsDir 'results.trx'
    if (Test-Path $trx) {
        $run = ([xml](Get-Content $trx -Raw -Encoding UTF8)).TestRun
        $counters = $run.ResultSummary.Counters
        if ($counters) { $total = [int]$counters.total }
        # スキップ（Assert.Inconclusive など）は、結果の outcome が NotExecuted になる。件数は TRX から数える（画面の文字に頼らない）
        $results = @($run.Results.UnitTestResult)
        $notExecuted = @($results | Where-Object { $_ -and $_.outcome -eq 'NotExecuted' }).Count
        if ($counters -and $counters.executed -ne $null) {
            $byCounters = [Math]::Max(0, [int]$counters.total - [int]$counters.executed)
            if ($byCounters -gt $notExecuted) { $notExecuted = $byCounters }
        }
    }
} finally {
    if (Test-Path $resultsDir) { Remove-Item $resultsDir -Recurse -Force }
}
if ($vstestExit -ne 0) { Fail "単体テストに失敗しました（終了コード $vstestExit）" }
if ($total -lt 1) { Fail "単体テストが 1 件も実行されませんでした（テストのアダプターが読み込めていない可能性があります）" }
# スキップ（結論を出さなかったテスト）は、ここでは失敗にしないが、見落とさないよう知らせる。
# 人向けの行「スキップ n 件」と、機械が読む行 MDX-SKIPPED=n を出す（release.ps1 が後者を読み、スキップがあれば中止する）
if ($notExecuted -gt 0) {
    Write-Host ""
    Write-Host "警告: スキップしたテストがあります（結論を出さなかったテスト。ジャンクション・シンボリックリンクを作れない環境の ShareLeaveCheckTests など）。-Detailed で名前を確かめてください。" -ForegroundColor Yellow
}
Write-Host "スキップ $notExecuted 件"
# 機械が読む行（ASCII だけ。release.ps1 が出力の中から探す）
Write-Host "MDX-SKIPPED=$notExecuted"
exit 0
