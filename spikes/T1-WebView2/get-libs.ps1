# T1 のスパイクで使う JS ライブラリ（highlight.js・Mermaid・KaTeX）を npm のレジストリから取得し、
# web\lib に展開するスクリプト (PowerShell)。
# web\lib は .gitignore 済み（Mermaid だけで 5MB を超えるため、スパイクではリポジトリに入れない）。
# バージョンと整合性（npm の dist.integrity。SHA-512）を固定し、一致しなければ中止する。
# Windows PowerShell 5.1 と PowerShell 7 のどちらでも動く（展開には Windows 標準の tar.exe を使う）。
#
# 使い方:
#   .\spikes\T1-WebView2\get-libs.ps1

$ErrorActionPreference = "Stop"

function Fail($msg) { Write-Host "エラー: $msg" -ForegroundColor Red; exit 1 }

$libs = @(
    @{
        Name      = "highlight"
        Url       = "https://registry.npmjs.org/@highlightjs/cdn-assets/-/cdn-assets-11.12.0.tgz"
        Integrity = "sha512-KvOKXODaiFmId9xaq3xc5xCL66wVLUuOngDbO9B/kewbFTqdGbn2nJxNhN3H5R1cgDTVj6R8vH0zgiNDEGjpDw=="
        Files     = @("highlight.min.js", "languages\vbnet.min.js", "styles\github.min.css", "LICENSE")
    },
    @{
        Name      = "mermaid"
        Url       = "https://registry.npmjs.org/mermaid/-/mermaid-12.3.0.tgz"
        Integrity = "sha512-4113TdXeLAsMruJ79OpFL5O8+LTFXhQqZ260rF3tgUmiNAtRm4Uume04I+65PRN6yZ69J4f8rVYWW8zRk65UYw=="
        Files     = @("dist\mermaid.min.js", "LICENSE")
    },
    @{
        Name      = "katex"
        Url       = "https://registry.npmjs.org/katex/-/katex-0.19.1.tgz"
        Integrity = "sha512-jG8uKntjSEcm2EpQOh0XturpPuuC9r3Sq5HLHdsFdWZT27E672SF19QEi+of0/YeOy15lDgRhKvr5614uRrEfA=="
        Files     = @("dist\katex.min.js", "dist\katex.min.css", "dist\fonts\*.woff2", "LICENSE")
    }
)

$libRoot = Join-Path $PSScriptRoot "web\lib"
$work = Join-Path ([System.IO.Path]::GetTempPath()) ("t1-get-libs-" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $work | Out-Null

try {
    foreach ($lib in $libs) {
        Write-Host "取得: $($lib.Url)"
        $tgz = Join-Path $work "$($lib.Name).tgz"
        Invoke-WebRequest -Uri $lib.Url -OutFile $tgz -UseBasicParsing

        # 整合性の確認（npm の integrity は "sha512-" + SHA-512 の Base64）
        $sha = [System.Security.Cryptography.SHA512]::Create()
        try {
            $stream = [System.IO.File]::OpenRead($tgz)
            try { $hash = "sha512-" + [Convert]::ToBase64String($sha.ComputeHash($stream)) } finally { $stream.Dispose() }
        } finally { $sha.Dispose() }
        if ($hash -cne $lib.Integrity) { Fail "整合性が一致しません: $($lib.Name)（$hash）" }

        $extract = Join-Path $work $lib.Name
        New-Item -ItemType Directory -Path $extract | Out-Null
        & "$env:SystemRoot\System32\tar.exe" -xzf $tgz -C $extract
        if ($LASTEXITCODE -ne 0) { Fail "展開に失敗しました: $($lib.Name)" }

        $dest = Join-Path $libRoot $lib.Name
        if (Test-Path $dest) { Remove-Item -Recurse -Force $dest }
        foreach ($pattern in $lib.Files) {
            $sources = @(Get-ChildItem -Path (Join-Path (Join-Path $extract "package") $pattern) -File)
            if ($sources.Count -eq 0) { Fail "ファイルが見つかりません: $($lib.Name)\$pattern" }
            # dist\ と languages\・styles\・fonts\ の構成は、CSS からの相対参照（fonts\）が崩れないように保つ
            $relativeDir = Split-Path $pattern -Parent
            if ($relativeDir -like "dist*") { $relativeDir = $relativeDir.Substring(4).TrimStart('\') }
            $targetDir = if ($relativeDir) { Join-Path $dest $relativeDir } else { $dest }
            New-Item -ItemType Directory -Path $targetDir -Force | Out-Null
            foreach ($source in $sources) { Copy-Item $source.FullName $targetDir }
        }
    }
} finally {
    # 作業用の一時フォルダを消す。消せなくても取得の結果には影響しないので、警告にとどめる
    try { Remove-Item -Recurse -Force $work } catch { Write-Host "警告: 一時フォルダを削除できませんでした: $work（$($_.Exception.Message)）" -ForegroundColor Yellow }
}

Write-Host "web\lib に展開しました。" -ForegroundColor Green
