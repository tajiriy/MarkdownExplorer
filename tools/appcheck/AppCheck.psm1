#Requires -Version 5.1
<#
.SYNOPSIS
    MarkdownExplorer のアプリでの確認（画面を変えたときの動作確認）に使う関数。

.DESCRIPTION
    手順と注意は docs/08-app-checks.md にある。ここには、これまでの確認で効いたやり方を関数にしたものを置く。
    - 利用者の保存データ（%LOCALAPPDATA%\MarkdownExplorer）を書き換えない: Debug ビルドを、一時フォルダの保存先で起動し、
      その保存先の印をアプリが取ったかを確かめ、終わったら本物の保存先が変わっていないかを比べる。
    - 利用者の MarkdownExplorer（Release）が起動していても確かめられる: Debug は単一インスタンスの見分けが違う（M4-197）。
      同じ見分けのもの（ほかの確認の Debug など）が起動していれば止める。
    - アプリの外（ほかのアプリの窓、一時フォルダの外のファイル）に触れない: クリックの位置・キーを送る先・ファイルのダイアログのパスを確かめてから送る。
    - 後始末を必ずする: Invoke-AppCheck で囲むと、失敗してもアプリを閉じる（押したままのボタン・キーも離す）。

    Windows PowerShell 5.1 と PowerShell 7 のどちらでも動く。

.EXAMPLE
    Import-Module .\tools\appcheck\AppCheck.psm1 -Force
    $ws = New-AppCheckWorkspace -WithSampleFiles
    Invoke-AppCheck -Workspace $ws -Arguments @($ws.FilesDir) -Body {
        param($s)
        Save-WindowImage -Handle $s.MainWindow -Path (Join-Path $s.ShotsDir 'explorer.png')
    }
#>

Set-StrictMode -Version 2.0

$script:RepoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$script:DefaultExe = Join-Path $script:RepoRoot 'MarkdownExplorer\bin\Debug\MarkdownExplorer.exe'
$script:RealDataDir = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'MarkdownExplorer'
$script:WorkspaceMarker = '.appcheck-workspace'
$script:AppPids = New-Object 'System.Collections.Generic.HashSet[uint32]'

# 役割ごとのファイルに分けてある（M4-362b。lib\*.ps1。埋め込みの C# は lib\cs\*.cs）。ここから決まった順に dot-source する（モジュールの中で読むので、
# 関数と $script: の変数は、分ける前と同じモジュールの範囲に入る）。公開する関数は、末尾の Export-ModuleMember が決める。
$script:LibDir = Join-Path $PSScriptRoot 'lib'

# 埋め込みの C# を読む。Windows PowerShell 5.1 は BOM のない .cs を ANSI で読むので、文字コードを明示する
function Read-CSharpSource([string]$FileName) {
    return (Get-Content -LiteralPath (Join-Path (Join-Path $script:LibDir 'cs') $FileName) -Raw -Encoding UTF8)
}

. (Join-Path $script:LibDir 'Native.ps1')
. (Join-Path $script:LibDir 'Monitors.ps1')
. (Join-Path $script:LibDir 'Workspace.ps1')
. (Join-Path $script:LibDir 'Clipboard.ps1')
. (Join-Path $script:LibDir 'Session.ps1')
. (Join-Path $script:LibDir 'Windows.ps1')
. (Join-Path $script:LibDir 'Images.ps1')
. (Join-Path $script:LibDir 'Mouse.ps1')
. (Join-Path $script:LibDir 'Keyboard.ps1')
. (Join-Path $script:LibDir 'Controls.ps1')
. (Join-Path $script:LibDir 'Dialogs.ps1')
. (Join-Path $script:LibDir 'Uia.ps1')
. (Join-Path $script:LibDir 'Logs.ps1')

Export-ModuleMember -Function @(
    'New-AppCheckWorkspace', 'Set-WorkspaceSetting', 'Start-AppCheck', 'Stop-AppCheck', 'Invoke-AppCheck', 'Invoke-SecondLaunch', 'Invoke-DiagnosticsLaunch', 'Assert-SafeToOpen', 'Get-CheckScreen',
    'Get-AppWindow', 'Wait-AppWindow', 'Find-ChildWindow', 'Find-OutsideChild', 'Get-FocusedHandle',
    'Save-WindowImage', 'Save-ScreenImage',
    'Send-PostedClick', 'Send-PostedClickAtScreen', 'Send-RealClick', 'Send-RealDrag', 'Test-RealInputReady',
    'Set-AppForeground', 'Send-Keys', 'Send-PostedKey', 'Send-PostedChars', 'Send-WebViewChars',
    'Set-ControlText', 'Get-ControlText', 'Invoke-ButtonClick', 'Send-DriveChange', 'Get-ComboItems', 'Get-MsaaInfo', 'Get-MsaaChildren', 'Invoke-MsaaChild', 'Get-PopupMenuItems',
    'Get-WindowDpi', 'Set-WindowSize', 'Get-WindowPixel', 'Get-TreeViewInfo', 'Get-TreeRowPoint', 'Get-ListViewInfo',
    'Get-MessageBox', 'Close-MessageBox', 'Set-FileDialogPath', 'Test-UserClipboardRestorable', 'Set-CheckClipboardText',
    'Get-UiaElement', 'Find-UiaElement', 'Get-UiaCenter', 'Select-UiaTab', 'Get-UiaSelectedNames',
    'Get-AppLog', 'Wait-AppLog', 'Invoke-AppDbQuery', 'New-FakeEditor',
    'Remove-StaleAppCheckWorkspace'
)
