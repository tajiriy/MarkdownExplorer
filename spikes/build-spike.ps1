# 技術検証（spikes/）のプロジェクトをビルドするスクリプト (PowerShell)
# 本体の build.ps1 と同じく vswhere で環境内の最新の MSBuild を見つけ、指定したスパイクのプロジェクトを
# NuGet の復元つきでビルドする。SDK 形式と旧形式のどちらの vbproj にも使える。
# Windows PowerShell 5.1 と PowerShell 7 のどちらでも動く。
#
# 使い方:
#   .\spikes\build-spike.ps1 T1-WebView2             # spikes\T1-WebView2 の .vbproj を Debug でビルド
#   .\spikes\build-spike.ps1 T1-WebView2 Release     # Release でビルド

param(
    [Parameter(Mandatory = $true)]
    [string]$Spike,
    [ValidateSet("Debug", "Release")]
    [string]$Config = "Debug"
)

$ErrorActionPreference = "Stop"

function Fail($msg) { Write-Host "エラー: $msg" -ForegroundColor Red; exit 1 }

$dir = Join-Path $PSScriptRoot $Spike
if (-not (Test-Path $dir -PathType Container)) { Fail "スパイクのフォルダが見つかりません: $dir" }

# フォルダの直下に .vbproj がちょうど 1 つあることを前提にする
$projects = @(Get-ChildItem -Path $dir -Filter "*.vbproj" -File)
if ($projects.Count -ne 1) {
    Fail "フォルダの直下に .vbproj がちょうど 1 つ必要です（見つかった数: $($projects.Count)）: $dir"
}
$project = $projects[0].FullName

$vswhere = Join-Path ${env:ProgramFiles(x86)} "Microsoft Visual Studio\Installer\vswhere.exe"
if (-not (Test-Path $vswhere)) { Fail "vswhere.exe が見つかりません: $vswhere" }

$msbuild = & $vswhere -latest -prerelease -products * -requires Microsoft.Component.MSBuild `
    -find "MSBuild\**\Bin\MSBuild.exe" | Select-Object -First 1
if (-not $msbuild -or -not (Test-Path $msbuild)) {
    Fail "MSBuild.exe が見つかりません。Visual Studio の「MSBuild」コンポーネントがインストールされているか確認してください。"
}

Write-Host ""
Write-Host "=== スパイクのビルド ($Config) ===" -ForegroundColor Cyan
Write-Host "MSBuild: $msbuild"
Write-Host "対象:    $project"
Write-Host ""

# -restore : NuGet パッケージ（PackageReference）を復元してからビルドする
& $msbuild $project -restore "-p:Configuration=$Config" -verbosity:minimal -nologo
if ($LASTEXITCODE -ne 0) { Fail "ビルドに失敗しました（終了コード $LASTEXITCODE）" }

Write-Host ""
Write-Host "ビルドに成功しました。" -ForegroundColor Green
