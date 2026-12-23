# AppCheck.psm1 から読み込まれる（M4-362b。AppCheck.psm1 の分割）。ネイティブの呼び出し（Add-Type の C# は lib\cs\*.cs。型の名前・公開メンバーは変えない）、MSAA・UIA の読み込み、窓のハンドルの変換。

# クリップボードの番号（退避した後に変わったか）と、最後に書いたプロセス（08 §1）。古い Win32 の型を読み込んだままのセッションでも使えるよう、別の型にする
if (-not ('MdxAppCheck.ClipboardNative' -as [type])) {
    Add-Type -Language CSharp -TypeDefinition (Read-CSharpSource 'ClipboardNative.cs')
}

# ポップアップのメニューの項目・窓の DPI と大きさ（Check-Explorer.ps1 から移した。M4-218）
if (-not ('MdxAppCheck.Menus' -as [type])) {
    Add-Type -Language CSharp -TypeDefinition (Read-CSharpSource 'Menus.cs')
}

if (-not ('MdxAppCheck.Win32' -as [type])) {
    Add-Type -Language CSharp -TypeDefinition (Read-CSharpSource 'Win32.cs')
}

# 確かめの窓を置くモニター（08 §1。M4-252）。古い型を読み込んだままのセッションでも使えるよう、別の型にする
if (-not ('MdxAppCheck.Placement' -as [type])) {
    Add-Type -Language CSharp -TypeDefinition (Read-CSharpSource 'Placement.cs')
}

# 本物のマウス・キー（08 §1。M4-253）。押す・離すは、位置を含めた 1 回の SendInput で送る（利用者の入力が間に入らない）。別の型にする
if (-not ('MdxAppCheck.RealInput' -as [type])) {
    Add-Type -Language CSharp -TypeDefinition (Read-CSharpSource 'RealInput.cs')
}

# 確かめる側の DPI の対応の段階を、アプリと同じにする（アプリの App.config の DpiAwareness を読む。正はアプリの側。今は System。04 §1）。
# 段階が違うと、拡大率の違うモニターで、座標と画像が拡大率の分だけ食い違う（08 §6）。読めなければ System
$script:AppDpiAwareness = 'System'
$appConfig = Join-Path $script:RepoRoot 'MarkdownExplorer\App.config'
if (Test-Path -LiteralPath $appConfig) {
    $dpiMatch = [regex]::Match([IO.File]::ReadAllText($appConfig), '<add\s+key="DpiAwareness"\s+value="([^"]+)"')
    if ($dpiMatch.Success) { $script:AppDpiAwareness = $dpiMatch.Groups[1].Value }
}
if ('MdxAppCheck.Win32' -as [type] -and -not [MdxAppCheck.Win32].GetMethod('UseDpiAwareness')) {
    throw 'AppCheck: 古い型（MdxAppCheck.Win32）を読み込んだままのセッションです。新しい PowerShell のプロセスで読み込み直してください。'
}
[void][MdxAppCheck.Win32]::UseDpiAwareness($script:AppDpiAwareness)

function Initialize-Msaa {
    if ('MdxAppCheck.Acc' -as [type]) { return }
    # PowerShell 7 では Accessibility の参照で CS1701 の警告が出て失敗するので -IgnoreWarnings を付ける。List<> は 7 の既定の参照にないので配列で書く
    Add-Type -Language CSharp -ReferencedAssemblies 'Accessibility' -IgnoreWarnings -WarningAction SilentlyContinue -TypeDefinition (Read-CSharpSource 'Acc.cs')
}

function Initialize-Uia {
    if ('System.Windows.Automation.AutomationElement' -as [type]) { return }
    Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
}

function ConvertTo-Handle([object]$Value) {
    if ($Value -is [IntPtr]) { return $Value }
    if ($null -ne $Value -and $Value.PSObject.Properties['Handle']) { return [IntPtr]$Value.Handle }
    return [IntPtr][long]$Value
}
