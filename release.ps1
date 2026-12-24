# MarkdownExplorer リリーススクリプト (PowerShell)
# AssemblyInfo.vb のバージョンで GitHub リリースを作成し、配布 zip（と、その .sha256・リリースノートの .md）をアップロードする。
# 手順の機械的な部分（ビルド・テスト・zip 化・tag・push・gh release）をここに固定し、ぶれをなくす。
# リリースノートの本文（-NotesFile）は呼び出し側で用意する。
# Windows PowerShell 5.1 と PowerShell 7 のどちらでも動く。
#
# 使い方:
#   .\release.ps1 -NotesFile release-notes-v0.1.0.md             # リリースを作成する
#   .\release.ps1 -NotesFile release-notes-v0.1.0.md -DryRun      # 検証のみ（push・リリースはしない。zip・.sha256・.md は dist\ に残す）
#   .\release.ps1 -NotesFile release-notes-v0.1.0.md -SkipTests   # 単体テストを省略する（非推奨）
#   .\release.ps1 -NotesFile release-notes-v0.1.0.md -SkipPerformanceTests   # 性能テストだけを省略する（PC の状態で時間の目標を測れないとき。ユーザーが認めたときか、ほかの作業と CPU を取り合っているのが原因と確かめられたとき。CLAUDE.md）
#
# 配布 zip（dist\MarkdownExplorer-vX.Y.Z-win-x64.zip）には、Release ビルドの出力フォルダ
# （MarkdownExplorer\bin\Release）の中身を、pdb と XML ドキュメントを除いてすべて入れる。
# 実行時に必要なファイル（NuGet の DLL、runtimes\ のネイティブ DLL、Assets\web など）は出力フォルダに出しておくこと。
# zip の隣には、社内の配布フォルダ（docs/02 §11.5）に zip と一緒に置く 2 つのファイルも作り、リリースに添える:
#   MarkdownExplorer-vX.Y.Z-win-x64.zip.sha256  zip の SHA-256（「<16 進 64 文字>  <zip の名前>」の 1 行。sha256sum の形）
#   MarkdownExplorer-vX.Y.Z-win-x64.md          リリースノート（-NotesFile の中身。UTF-8、BOM なし、改行は CRLF）

param(
    [Parameter(Mandatory = $true)][string]$NotesFile,
    [switch]$SkipTests,
    [switch]$SkipPerformanceTests,
    [switch]$DryRun
)

$ErrorActionPreference = "Stop"
# PowerShell 7.3 以降で、ネイティブコマンドの終了コードを例外にしない（終了コードは個別に判定する）
$PSNativeCommandUseErrorActionPreference = $false

$appName = "MarkdownExplorer"
$scriptDir = $PSScriptRoot

function Fail($msg) { Write-Host "エラー: $msg" -ForegroundColor Red; exit 1 }

# リリースの前提条件を満たさないとき、通常は中止し、DryRun では警告して続ける。
# DryRun でビルド・テスト・zip 化までを試せるようにするため。
function FailOrWarn($msg) {
    if (-not $DryRun) { Fail $msg }
    Write-Host "警告: $msg（DryRun のため続行します）" -ForegroundColor Yellow
}

# ネイティブコマンドが成功したか（終了コードが 0 か）を返す。出力は捨てる。
# Windows PowerShell 5.1 では、$ErrorActionPreference = "Stop" のまま標準エラーをリダイレクトすると
# 例外になるため、この中だけ Continue にする。
function Test-NativeCommand([scriptblock]$command) {
    $ErrorActionPreference = "Continue"
    & $command 2>&1 | Out-Null
    return ($LASTEXITCODE -eq 0)
}

# gh を実行して、終了コードと出力（標準エラーを含む）を返す。Windows PowerShell 5.1 では、$ErrorActionPreference = "Stop" のまま
# 標準エラーを受けると例外になるため、この中だけ Continue にする。
function Invoke-Gh([string[]]$ghArgs) {
    $ErrorActionPreference = "Continue"
    $output = & gh @ghArgs 2>&1 | Out-String
    return [pscustomobject]@{ Code = $LASTEXITCODE; Output = $output }
}

# build.ps1 は内部で exit を呼ぶため、別プロセスで実行して、このスクリプトが巻き込まれないようにする。
# 子の出力はコンソールに流しつつログにも残す（失敗したときに原因を追えるように）。
# Out-Host で受けないと、子の出力が関数の戻り値に混ざる。
# 戻り値は { Code = 終了コード; Log = ログのパス }。
function Invoke-ChildScript([string]$script, [string[]]$childArgs) {
    $ErrorActionPreference = "Continue"
    $name = [System.IO.Path]::GetFileNameWithoutExtension($script)
    # 別の作業ツリーのリリースと同時に動いても混ざらないよう、プロセスごとの名前にする
    $log = Join-Path $env:TEMP "$appName-release-$name-$PID.log"
    $shell = (Get-Process -Id $PID).Path   # 今のシェル（pwsh / powershell）と同じものを使う
    & $shell -NoProfile -File (Join-Path $scriptDir $script) @childArgs 2>&1 | Tee-Object -FilePath $log | Out-Host
    return [pscustomobject]@{ Code = $LASTEXITCODE; Log = $log }
}

# 起動中のアプリは bin の exe をロックし、ビルドを MSB3027 で失敗させる（テストの失敗と紛らわしい）。
# ビルドの前に終了させる。対象はこのリポジトリの中の exe から起動したものに限る（配布版などは終了させない）。
# 索引のスナップショットなどを保存できるよう、まずウィンドウを閉じ、終わらなければ強制終了する。
function Stop-RepoApp {
    $root = $scriptDir.TrimEnd('\') + '\'
    $procs = Get-CimInstance Win32_Process -Filter "Name = '$appName.exe'" |
        Where-Object { $_.ExecutablePath -and $_.ExecutablePath.StartsWith($root, [System.StringComparison]::OrdinalIgnoreCase) }
    foreach ($p in $procs) {
        $proc = Get-Process -Id $p.ProcessId -ErrorAction SilentlyContinue
        if (-not $proc) { continue }
        Write-Host "起動中の $appName（PID $($proc.Id)）を終了します（exe のロックを避けるため）..." -ForegroundColor Yellow
        [void]$proc.CloseMainWindow()
        if (-not $proc.WaitForExit(5000)) {
            Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue
            [void]$proc.WaitForExit(3000)
        }
    }
}

# .NET の exe の CLR ヘッダーにあるフラグを返す（0x2 = 32BITREQUIRED、0x20000 = 32BITPREFERRED）。
# corflags.exe（Windows SDK）がない環境でも確かめられるよう、PE ヘッダーを直接読む。
function Get-ClrHeaderFlags([string]$path) {
    $bytes = [System.IO.File]::ReadAllBytes($path)
    $pe = [BitConverter]::ToInt32($bytes, 0x3C)
    $sectionCount = [BitConverter]::ToUInt16($bytes, $pe + 6)
    $optionalHeaderSize = [BitConverter]::ToUInt16($bytes, $pe + 20)
    $optionalHeader = $pe + 24
    $magic = [BitConverter]::ToUInt16($bytes, $optionalHeader)
    $dataDirectories = if ($magic -eq 0x20B) { $optionalHeader + 112 } else { $optionalHeader + 96 }
    $clrRva = [BitConverter]::ToInt32($bytes, $dataDirectories + 14 * 8)   # 14 = CLR ランタイム ヘッダー
    if ($clrRva -eq 0) { Fail ".NET の exe ではありません: $path" }

    $sectionTable = $optionalHeader + $optionalHeaderSize
    for ($i = 0; $i -lt $sectionCount; $i++) {
        $section = $sectionTable + $i * 40
        $virtualSize = [BitConverter]::ToInt32($bytes, $section + 8)
        $virtualAddress = [BitConverter]::ToInt32($bytes, $section + 12)
        $rawSize = [BitConverter]::ToInt32($bytes, $section + 16)
        $rawPointer = [BitConverter]::ToInt32($bytes, $section + 20)
        if ($clrRva -ge $virtualAddress -and $clrRva -lt $virtualAddress + [Math]::Max($virtualSize, $rawSize)) {
            return [BitConverter]::ToUInt32($bytes, $clrRva - $virtualAddress + $rawPointer + 16)
        }
    }
    Fail "CLR ヘッダーが見つかりません: $path"
}

# --- 1. リリースノート（カレントフォルダ基準で解決してから、リポジトリのルートへ移る） ---
if (-not (Test-Path $NotesFile -PathType Leaf)) { Fail "リリースノートが見つかりません: $NotesFile" }
$NotesFile = (Resolve-Path $NotesFile).Path
if ((Get-Item $NotesFile).Length -eq 0) { Fail "リリースノートが空です: $NotesFile" }
Set-Location $scriptDir
$notesLeaf = Split-Path $NotesFile -Leaf

# --- 2. バージョン（My Project\AssemblyInfo.vb が正） ---
$assemblyInfo = Join-Path $scriptDir "$appName\My Project\AssemblyInfo.vb"
if (-not (Test-Path $assemblyInfo)) { Fail "AssemblyInfo.vb が見つかりません: $assemblyInfo" }
$assemblyInfoText = Get-Content -Raw -Encoding UTF8 $assemblyInfo

function Get-AssemblyInfoVersion([string]$attribute) {
    # コメント行（' で始まる行）を拾わないよう、行頭からの宣言だけを対象にする
    $m = [regex]::Match($assemblyInfoText, "(?m)^\s*<Assembly:\s*$attribute\(""([^""]+)""\)>")
    if (-not $m.Success) { Fail "AssemblyInfo.vb に $attribute がありません" }
    return $m.Groups[1].Value
}
$fileVersion = Get-AssemblyInfoVersion "AssemblyFileVersion"
$assemblyVersion = Get-AssemblyInfoVersion "AssemblyVersion"
if ($fileVersion -ne $assemblyVersion) {
    Fail "AssemblyVersion（$assemblyVersion）と AssemblyFileVersion（$fileVersion）をそろえてください"
}
$parsed = $null
if (-not [System.Version]::TryParse($fileVersion, [ref]$parsed) -or $parsed.Revision -ne 0) {
    Fail "バージョンは X.Y.Z.0 の形式にしてください（タグは vX.Y.Z になります）: $fileVersion"
}
$tag = "v{0}.{1}.{2}" -f $parsed.Major, $parsed.Minor, $parsed.Build
$shortVersion = "{0}.{1}.{2}" -f $parsed.Major, $parsed.Minor, $parsed.Build

# リリースノートの取り違えを防ぐ（ルートに古い release-notes-v*.md が残っている）。
# ファイル名に版があれば、その版が今のタグと同じこと。なければ、本文に今の版が出てくること
$nameVersion = [regex]::Match($notesLeaf, 'v?(\d+\.\d+\.\d+)')
if ($nameVersion.Success) {
    if ($nameVersion.Groups[1].Value -ne $shortVersion) {
        FailOrWarn "リリースノートのファイル名の版（$($nameVersion.Groups[1].Value)）が、今の版（$shortVersion）と違います: $notesLeaf"
    }
}
elseif ((Get-Content -Raw -Encoding UTF8 $NotesFile) -notmatch [regex]::Escape($shortVersion)) {
    FailOrWarn "リリースノートの本文に、今の版（$shortVersion）が出てきません。別のリリースのノートではありませんか: $notesLeaf"
}
Write-Host "=== リリース $tag ===" -ForegroundColor Cyan
if ($DryRun) { Write-Host "（DryRun: push とリリースの作成はしません）" -ForegroundColor Yellow }

# --- 3. 事前チェック ---
# git と gh は、タグを push した後で見つからないと中途半端に止まるので、先に確かめる
if (-not (Get-Command git -ErrorAction SilentlyContinue)) { Fail "git が見つかりません" }
$haveGh = [bool](Get-Command gh -ErrorAction SilentlyContinue)
if (-not $haveGh) { FailOrWarn "gh（GitHub CLI）が見つかりません" }

# 前回の途中で止まったあとのやり直し: タグが今の HEAD を指していて、リリースがまだなければ続ける
$resume = $false
if (git tag --list $tag) {
    $tagCommit = git rev-parse "$tag^{commit}"
    $headCommit = git rev-parse HEAD
    $releaseExists = $true
    if ($haveGh) {
        # 「リリースなし」と読むのは、gh の出力に release not found があるときだけ。ネットワーク・認証などの失敗は、リリースがあるかどうか分からないので中止する
        $view = Invoke-Gh @("release", "view", $tag)
        if ($view.Code -eq 0) { $releaseExists = $true }
        elseif ($view.Output -match 'release not found') { $releaseExists = $false }
        else { FailOrWarn "gh release view $tag の失敗の理由が「release not found」ではありません（ネットワーク・認証など）。リリースがあるか分からないので続けません: $($view.Output.Trim())" }
    }
    if ($tagCommit -eq $headCommit -and $haveGh -and -not $releaseExists) {
        $resume = $true
        Write-Host "タグ $tag は今の HEAD を指していて、リリースはまだありません。前回の続きとして進めます。" -ForegroundColor Yellow
    }
    else {
        FailOrWarn "タグ $tag はすでにあります（バージョンを上げてください。途中で止まったやり直しは、タグが今の HEAD を指し、リリースがないときだけ続けられます）"
    }
}

$branch = git rev-parse --abbrev-ref HEAD
if ($branch -ne "main") { FailOrWarn "main ブランチではありません（現在: $branch）" }

$dirty = git status --porcelain
if ($dirty) { FailOrWarn "作業ツリーに未コミットの変更があります。先にコミットしてください。`n$($dirty -join "`n")" }

if (-not (Test-NativeCommand { git remote get-url origin })) {
    FailOrWarn "リモート origin が設定されていません（git remote add origin <URL>）"
}
if ($haveGh -and -not (Test-NativeCommand { gh auth status })) {
    FailOrWarn "gh にログインしていません（gh auth login）"
}

# --- 4. ビルドと単体テスト（Release） ---
Stop-RepoApp

# 前回のビルドの残り（外したパッケージの DLL など）が zip に入らないよう、Release の出力を消してから作り直す
foreach ($dir in @("$appName\bin\Release", "$appName\obj\Release")) {
    $path = Join-Path $scriptDir $dir
    if (Test-Path $path) { Remove-Item $path -Recurse -Force }
}

# NuGet の復元は、コミットしたロックファイル（packages.lock.json）のとおりに行う（手元の取得元の状態で版が変わらないように）
$buildArgs = @("Release", "-LockedRestore")
if ($SkipTests) { $buildArgs += "-SkipTests" }
if ($SkipPerformanceTests) { $buildArgs += "-SkipPerformanceTests" }
$build = Invoke-ChildScript "build.ps1" $buildArgs
if ($build.Code -ne 0) {
    Fail ("ビルドまたは単体テストに失敗しました（終了コード $($build.Code)）。出力: $($build.Log)`n" +
        "  ※ MSB3027 / MSB3021（exe のロック）なら、起動中の $appName を終了してから再実行してください。")
}
# build.ps1 が出す「MDX-SKIPPED=n」の行を読む。スキップがあれば（結論を出さなかったテスト）、
# -SkipPerformanceTests を付けていない限り中止する。行が読めないときも中止する（見逃さないため）
if (-not $SkipTests) {
    # 日本語の行は人向け。機械が読むのは ASCII だけの行 MDX-SKIPPED=n（出力の中から探す。最後の行が何であるかには頼らない）
    $skipMatch = $null
    foreach ($logLine in (Get-Content $build.Log)) {
        $m = [regex]::Match([string]$logLine, '^MDX-SKIPPED=(\d+)\s*$')
        if ($m.Success) { $skipMatch = $m }
    }
    if (-not $skipMatch) {
        FailOrWarn "build.ps1 の出力から、テストのスキップの件数（MDX-SKIPPED=n の行）を読めませんでした。出力: $($build.Log)"
    }
    elseif ([int]$skipMatch.Groups[1].Value -gt 0 -and -not $SkipPerformanceTests) {
        FailOrWarn ("テストが $($skipMatch.Groups[1].Value) 件スキップされました（結論を出さなかったテストがあります）。" +
            "build.ps1 の出力でテストの名前とわけを確かめて、やり直してください。性能テストを省くと決めたときだけ -SkipPerformanceTests を付けます。出力: $($build.Log)")
    }
}

# --- 5. 出来上がった exe の確認 ---
$binDir = Join-Path $scriptDir "$appName\bin\Release"
$exe = Join-Path $binDir "$appName.exe"
if (-not (Test-Path $exe)) { Fail "exe が見つかりません: $exe" }

$exeVersion = (Get-Item $exe).VersionInfo.FileVersion
if ($exeVersion -ne $fileVersion) {
    Fail "exe のバージョン（$exeVersion）が AssemblyInfo.vb（$fileVersion）と一致しません"
}

# 64bit で動くこと（docs/01 §6、docs/04 §1）。.NET Framework の exe は、vbproj で Prefer32Bit を
# false にしないと既定で「32bit 優先」になり、64bit の Windows でも 32bit で動いてしまう。
if ((Get-ClrHeaderFlags $exe) -band 0x20002) {
    FailOrWarn "exe が 32bit で動く設定です。vbproj の Release 構成を <PlatformTarget>AnyCPU</PlatformTarget> と <Prefer32Bit>false</Prefer32Bit> にしてください"
}

# 更新用の exe（docs/04 §10.1。自動更新で、展開した新しい版から動く）。出力にあり、版が本体と同じで、64bit で動くこと
$updater = Join-Path $binDir "$appName.Updater.exe"
if (-not (Test-Path $updater)) { Fail "更新用の exe が見つかりません: $updater" }
$updaterVersion = (Get-Item $updater).VersionInfo.FileVersion
if ($updaterVersion -ne $fileVersion) {
    Fail "更新用の exe のバージョン（$updaterVersion）が AssemblyInfo.vb（$fileVersion）と一致しません。$appName.Updater.vbproj の版をそろえてください"
}
if ((Get-ClrHeaderFlags $updater) -band 0x20002) {
    FailOrWarn "更新用の exe が 32bit で動く設定です。$appName.Updater.vbproj を <PlatformTarget>AnyCPU</PlatformTarget> と <Prefer32Bit>false</Prefer32Bit> にしてください"
}

# --- 6. 配布 zip ---
$baseName = "$appName-$tag-win-x64"
$dist = Join-Path $scriptDir "dist"
$staging = Join-Path $dist $baseName
$zip = Join-Path $dist "$baseName.zip"
$zipName = Split-Path $zip -Leaf
$sha256File = "$zip.sha256"
$notesCopy = Join-Path $dist "$baseName.md"
foreach ($path in @($staging, $zip, $sha256File, $notesCopy)) {
    if (Test-Path $path) { Remove-Item $path -Recurse -Force }
}
New-Item -ItemType Directory -Path $staging -Force | Out-Null

# 出力フォルダの中身をすべて入れる。ただし pdb と、DLL・exe に付随する XML ドキュメント（同名の .xml）は除く
$files = Get-ChildItem $binDir -Recurse -File | Where-Object {
    if ($_.Extension -eq ".pdb") { return $false }
    if ($_.Extension -eq ".xml") {
        $stem = Join-Path $_.DirectoryName $_.BaseName
        if ((Test-Path "$stem.dll") -or (Test-Path "$stem.exe")) { return $false }
    }
    return $true
}
# Content の指定（Assets\web\**\*）は、Git が無視するファイル（作業中のメモなど）も出力に写す。
# 出力の Assets\web が、Git で追跡しているファイルだけであることを確かめる
$trackedWeb = @{}
foreach ($t in (git ls-files -- "$appName/Assets/web")) {
    $trackedWeb[($t.Substring("$appName/Assets/web/".Length) -replace '/', '\').ToLowerInvariant()] = $true
}
$webRoot = Join-Path $binDir "Assets\web"
$untracked = @()
if (Test-Path $webRoot) {
    $untracked = @(Get-ChildItem $webRoot -Recurse -File | ForEach-Object { $_.FullName.Substring($webRoot.Length).TrimStart('\') } |
        Where-Object { -not $trackedWeb.ContainsKey($_.ToLowerInvariant()) })
}
if ($untracked.Count -gt 0) {
    FailOrWarn "出力の Assets\web に、Git で追跡していないファイルがあります（配布物に入ります）: $($untracked -join ', ')"
}
foreach ($file in $files) {
    $relative = $file.FullName.Substring($binDir.Length).TrimStart('\')
    $dest = Join-Path $staging $relative
    New-Item -ItemType Directory -Path (Split-Path $dest -Parent) -Force | Out-Null
    Copy-Item $file.FullName $dest
}

# サードパーティのライセンス表記（リポジトリのルートの THIRDPARTY-NOTICES.txt）
$notices = Join-Path $scriptDir "THIRDPARTY-NOTICES.txt"
if (Test-Path $notices) {
    Copy-Item $notices $staging
}
elseif (Get-ChildItem $staging -Recurse -Filter "*.dll" | Where-Object { $_.Name -notlike "$appName*" }) {
    FailOrWarn "サードパーティの DLL を同梱していますが、THIRDPARTY-NOTICES.txt がありません"
}

# 日本語のファイル名が文字化けしないよう、ファイル名を UTF-8 で格納する。zip の中は $baseName のフォルダにまとめる
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$fileCount = @(Get-ChildItem $staging -Recurse -File).Count
# ZipFile.CreateFromDirectory は、Windows PowerShell 5.1（.NET Framework）だと、zip の中の区切りを \ にすることがある。
# 区切りを / にそろえるため、1 つずつ入れる（フォルダ $baseName にまとめる。ファイル名は UTF-8）
$zipStream = [System.IO.File]::Open($zip, [System.IO.FileMode]::Create)
try {
    $archive = New-Object System.IO.Compression.ZipArchive($zipStream, [System.IO.Compression.ZipArchiveMode]::Create, $false, [System.Text.Encoding]::UTF8)
    try {
        $stagingFull = (Get-Item $staging).FullName.TrimEnd('\') + '\'
        foreach ($file in (Get-ChildItem $staging -Recurse -File | Sort-Object FullName)) {
            $entryName = $baseName + '/' + $file.FullName.Substring($stagingFull.Length).Replace('\', '/')
            [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.FullName, $entryName, [System.IO.Compression.CompressionLevel]::Optimal)
        }
    }
    finally { $archive.Dispose() }
}
finally { $zipStream.Dispose() }
Remove-Item $staging -Recurse -Force

# zip の中身の確かめ: 区切りが / であること（\ だと、ほかの環境で展開したときに 1 つのファイル名になる）、
# 必須のファイルがあること。一覧（フォルダごとの件数）も出す
$zipArchive = [System.IO.Compression.ZipFile]::OpenRead($zip)
try {
    $entryNames = @($zipArchive.Entries | ForEach-Object { $_.FullName })
}
finally { $zipArchive.Dispose() }
if ($entryNames | Where-Object { $_ -like '*\*' }) { Fail "zip の中のパスの区切りが \ になっています（/ にしてください）" }
$prefix = "$baseName/"
$required = @("$appName.exe", "$appName.exe.config", "$appName.Updater.exe", "THIRDPARTY-NOTICES.txt",
    "Assets/web/template.html", "Assets/web/app.js", "Assets/web/lib/mermaid/mermaid.min.js", "Assets/web/lib/highlight/highlight.min.js")
foreach ($r in $required) {
    if ($entryNames -notcontains ($prefix + $r)) { FailOrWarn "配布 zip に必須のファイルがありません: $r" }
}
if ($entryNames | Where-Object { $_ -match '\.(pdb|user)$' }) { FailOrWarn "配布 zip に pdb などの不要なファイルが入っています" }
Write-Host "配布 zip の中身（フォルダごとの件数）:"
$entryNames | Where-Object { -not $_.EndsWith('/') } | ForEach-Object {
    $rest = $_.Substring($prefix.Length)
    if ($rest.Contains('/')) { $rest.Substring(0, $rest.IndexOf('/')) + '/' } else { '(直下)' }
} | Group-Object | Sort-Object Name | ForEach-Object { Write-Host ("  {0,-14} {1} ファイル" -f $_.Name, $_.Count) }

$zipMB = [math]::Round((Get-Item $zip).Length / 1MB, 1)
Write-Host "zip を作成しました: $zipName（$fileCount ファイル、$zipMB MB）" -ForegroundColor Green

# --- 7. 配布フォルダに zip と一緒に置くファイル（docs/02 §11.5。アプリが配布フォルダへ写すときと同じ形） ---
# .sha256: 読み込む PC が、写した zip の壊れを見つけるのに使う（ASCII）
$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
[System.IO.File]::WriteAllText($sha256File, "$hash  $zipName`r`n", [System.Text.Encoding]::ASCII)
# .md: 配布フォルダから更新する PC に出すリリースノート。BOM があれば従って読み（なければ UTF-8）、BOM なしの UTF-8・CRLF で書く
$notesText = [System.IO.File]::ReadAllText($NotesFile)
$notesText = $notesText -replace "`r`n", "`n" -replace "`r", "`n" -replace "`n", "`r`n"
[System.IO.File]::WriteAllText($notesCopy, $notesText, (New-Object System.Text.UTF8Encoding $false))
Write-Host "配布フォルダ用のファイルを作成しました: $(Split-Path $sha256File -Leaf)、$(Split-Path $notesCopy -Leaf)" -ForegroundColor Green
$assets = @($zip, $sha256File, $notesCopy)

if ($DryRun) {
    Write-Host "=== DryRun: push とリリースの作成は省略しました（zip・.sha256・.md は残しています） ===" -ForegroundColor Yellow
    foreach ($asset in $assets) { Write-Host $asset }
    exit 0
}

# --- 8. push とタグ ---
# main とタグは --atomic で一緒に push する（片方だけ届いて、やり直せなくなるのを避ける）
Write-Host "=== push と tag ===" -ForegroundColor Cyan
if (-not $resume) {
    git tag $tag
    if ($LASTEXITCODE -ne 0) { Fail "git tag $tag に失敗しました" }
}
git push --atomic origin HEAD "refs/tags/$tag"
if ($LASTEXITCODE -ne 0) {
    Fail "git push --atomic に失敗しました。リリースはまだ作っていません。原因を取り除いてから、同じコマンドでやり直せます（タグ $tag が今の HEAD を指し、リリースがないので、続きから進みます。ローカルのタグを消すなら git tag -d $tag）"
}

# --- 9. リリースの作成と、zip・.sha256・.md のアップロード（リリースの URL は gh が表示する） ---
Write-Host "=== gh release create ===" -ForegroundColor Cyan
gh release create $tag --title "$appName $tag" --notes-file $NotesFile @assets
if ($LASTEXITCODE -ne 0) {
    Fail ("gh release create に失敗しました。タグ $tag は push 済みです。まず gh release view $tag で、リリースができているかを確かめてください。`n" +
        "  ・リリースがない: 原因を取り除いてから、このスクリプトをもう一度実行してください（タグが今の HEAD を指し、リリースがないので、続きから進みます）。`n" +
        "  ・リリースができていて、添付が足りない: 次のコマンドで足してください（gh release upload $tag " + (($assets | ForEach-Object { "`"$_`"" }) -join " ") + " --clobber）。`n" +
        "  ・または、リリースがないまま手で作るなら:`n" +
        "  gh release create $tag --title `"$appName $tag`" --notes-file `"$NotesFile`" " + (($assets | ForEach-Object { "`"$_`"" }) -join " "))
}

# 作成の後に、添付の 3 つがそろい、大きさ（と、gh が返せば digest）が手元と同じことを確かめる
$releaseJson = gh release view $tag --json assets 2>&1
if ($LASTEXITCODE -ne 0) { Fail "リリースの確認（gh release view）に失敗しました: $releaseJson" }
$remoteAssets = @((($releaseJson -join "`n") | ConvertFrom-Json).assets)
foreach ($asset in $assets) {
    $name = Split-Path $asset -Leaf
    $remote = $remoteAssets | Where-Object { $_.name -eq $name } | Select-Object -First 1
    # 添付の照合が合わないとき: リリースはできているので、このスクリプトの再実行では続きから進めない（タグが既にあり、リリースもある）。upload で直す
    $uploadHint = "リリースはできています。次のコマンドで添付を上げ直してください: gh release upload $tag " + (($assets | ForEach-Object { "`"$_`"" }) -join " ") + " --clobber"
    if (-not $remote) { Fail "リリースに添付がありません: $name。$uploadHint" }
    if ([int64]$remote.size -ne (Get-Item $asset).Length) { Fail "添付の大きさが手元と違います: $name。$uploadHint" }
    if ($remote.digest) {
        $localHash = (Get-FileHash -LiteralPath $asset -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($remote.digest -ne "sha256:$localHash") { Fail "添付の digest が手元と違います: $name。$uploadHint" }
    }
}
Write-Host "添付 $($assets.Count) 件を確かめました。" -ForegroundColor Green

# --- 10. 後始末 ---
foreach ($asset in $assets) { Remove-Item $asset -Force }
if (-not (Get-ChildItem $dist -Force)) { Remove-Item $dist -Force }
Write-Host "完了: リリース $tag を作成しました" -ForegroundColor Green
