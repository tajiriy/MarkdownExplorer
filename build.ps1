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

param(
    [ValidateSet("Debug", "Release")]
    [string]$Config = "Debug",
    [switch]$SkipTests,
    [switch]$SkipPerformanceTests,
    [switch]$Detailed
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
#   -prerelease  : Preview 版も対象に含める
#   -products *  : Build Tools 単体のインストールも対象に含める
#   -find        : MSBuild.exe のパスを直接返す
$vswhere = Join-Path ${env:ProgramFiles(x86)} "Microsoft Visual Studio\Installer\vswhere.exe"
if (-not (Test-Path $vswhere)) {
    Fail "vswhere.exe が見つかりません。Visual Studio または Build Tools がインストールされているか確認してください: $vswhere"
}

$msbuild = & $vswhere -latest -prerelease -products * -requires Microsoft.Component.MSBuild `
    -find "MSBuild\**\Bin\MSBuild.exe" | Select-Object -First 1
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
& $msbuild $solution -restore "-p:Configuration=$Config" -m -verbosity:minimal -nologo
if ($LASTEXITCODE -ne 0) { Fail "ビルドに失敗しました（終了コード $LASTEXITCODE）" }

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
    $trx = Join-Path $resultsDir 'results.trx'
    if (Test-Path $trx) {
        $counters = ([xml](Get-Content $trx -Raw -Encoding UTF8)).TestRun.ResultSummary.Counters
        if ($counters) { $total = [int]$counters.total }
    }
} finally {
    if (Test-Path $resultsDir) { Remove-Item $resultsDir -Recurse -Force }
}
if ($vstestExit -ne 0) { Fail "単体テストに失敗しました（終了コード $vstestExit）" }
if ($total -lt 1) { Fail "単体テストが 1 件も実行されませんでした（テストのアダプターが読み込めていない可能性があります）" }
# スキップ（結論を出さなかった性能テストなど）は失敗にしないが、見落とさないよう知らせる
$skipped = $vstestLines | Where-Object { $_ -match '^\s*(スキップ|Skipped):\s*[1-9]' }
if ($skipped) {
    Write-Host ""
    Write-Host "警告: スキップしたテストがあります（テストと同じ見分けの MarkdownExplorer が起動中だと、メモリの性能テストは測りません。Release のテストでは利用者のアプリも同じ見分けです）。" -ForegroundColor Yellow
}
exit 0
