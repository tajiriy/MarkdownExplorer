# アプリのアイコン（MarkdownExplorer\AppIcon.ico）と文書のアイコン（MarkdownExplorer\Assets\MarkdownDocument.ico）を描き直す（03 §4、07 §1 #261。M4-15）。
# 描き方は IconGen.cs。作った ICO はリポジトリに入れる（ビルドでは作らない）。-Sheet に PNG のパスを渡すと、見比べる一覧も書く。
#   .\tools\icon\make-icon.ps1
#   .\tools\icon\make-icon.ps1 -Sheet $env:TEMP\icons.png
param([string]$Sheet)
$ErrorActionPreference = 'Stop'
$repository = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
Add-Type -TypeDefinition ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'IconGen.cs'))) -ReferencedAssemblies System.Drawing
$app = Join-Path $repository 'MarkdownExplorer\AppIcon.ico'
$document = Join-Path $repository 'MarkdownExplorer\Assets\MarkdownDocument.ico'
[IconGen]::WriteIco($app, 'app')
[IconGen]::WriteIco($document, 'document')
"書いた: $app"
"書いた: $document"
if ($Sheet) {
    [IconGen]::Sheet($Sheet)
    "書いた: $Sheet"
}
