<#
.SYNOPSIS
    T6 のスパイクで表示する xlsx・docx・pptx の見本を、Office に同梱のテンプレートから作る。

.DESCRIPTION
    Office のテンプレート（.xltx・.dotx・.potx）をコピーし、[Content_Types].xml の本体の種類を
    テンプレートから通常の文書に書き換えて、sample.xlsx・sample.docx・sample.pptx にする。
    Office のアプリは起動しない。作るのは -OutDir（既定は一時フォルダの mdexplorer-t6）の中だけ。

.EXAMPLE
    .\spikes\T6-PreviewHandler\make-samples.ps1
    .\spikes\T6-PreviewHandler\make-samples.ps1 -OutDir $env:TEMP\mdexplorer-t6
#>
[CmdletBinding()]
param(
    [string]$OutDir = (Join-Path ([System.IO.Path]::GetTempPath()) 'mdexplorer-t6'),
    [string]$TemplateDir = 'C:\Program Files\Microsoft Office\root\Templates\1041'
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

# テンプレート、出力の名前、本体の種類（テンプレート → 通常の文書）
$samples = @(
    @{ Template = 'BillingStatement.xltx'; Name = 'sample.xlsx'
       From = 'application/vnd.openxmlformats-officedocument.spreadsheetml.template.main+xml'
       To   = 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml' },
    @{ Template = 'AdjacencyLetter.dotx'; Name = 'sample.docx'
       From = 'application/vnd.openxmlformats-officedocument.wordprocessingml.template.main+xml'
       To   = 'application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml' },
    @{ Template = 'QuizShow.potx'; Name = 'sample.pptx'
       From = 'application/vnd.openxmlformats-officedocument.presentationml.template.main+xml'
       To   = 'application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml' }
)

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
foreach ($sample in $samples) {
    $source = Join-Path $TemplateDir $sample.Template
    if (-not (Test-Path -LiteralPath $source)) { throw "テンプレートが見つからない: $source" }
    $target = Join-Path $OutDir $sample.Name
    Copy-Item -LiteralPath $source -Destination $target -Force
    # コピーしたテンプレートの読み取り専用属性などを外す
    (Get-Item -LiteralPath $target).Attributes = 'Normal'

    $zip = [System.IO.Compression.ZipFile]::Open($target, [System.IO.Compression.ZipArchiveMode]::Update)
    try {
        $entry = $zip.GetEntry('[Content_Types].xml')
        $reader = New-Object System.IO.StreamReader($entry.Open())
        try { $xml = $reader.ReadToEnd() } finally { $reader.Dispose() }
        if (-not $xml.Contains($sample.From)) { throw "本体の種類が想定と違う: $($sample.Template)" }
        $entry.Delete()
        $newEntry = $zip.CreateEntry('[Content_Types].xml')
        $writer = New-Object System.IO.StreamWriter($newEntry.Open(), (New-Object System.Text.UTF8Encoding($false)))
        try { $writer.Write($xml.Replace($sample.From, $sample.To)) } finally { $writer.Dispose() }
    }
    finally {
        $zip.Dispose()
    }
    Write-Host "作った: $target"
}
