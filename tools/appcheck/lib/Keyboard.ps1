# AppCheck.psm1 から読み込まれる（M4-362b。AppCheck.psm1 の分割）。キー・文字の送信。

$script:VirtualKeys = @{
    'Enter' = 0x0D; 'Esc' = 0x1B; 'Tab' = 0x09; 'Space' = 0x20; 'Back' = 0x08; 'Delete' = 0x2E; 'Insert' = 0x2D
    'Home' = 0x24; 'End' = 0x23; 'PageUp' = 0x21; 'PageDown' = 0x22
    'Left' = 0x25; 'Up' = 0x26; 'Right' = 0x27; 'Down' = 0x28; 'Apps' = 0x5D
    'Comma' = 0xBC  # Ctrl+Comma で設定を開く
    'Plus' = 0xBB; 'Minus' = 0xBD  # Ctrl+Plus・Ctrl+Minus でビューワ・プレビューを拡大・縮小する（OemPlus・OemMinus。M4-244）
}
$script:ExtendedKeys = @(0x2E, 0x2D, 0x24, 0x23, 0x21, 0x22, 0x25, 0x26, 0x27, 0x28, 0x5D)
$script:Modifiers = @{ 'Ctrl' = 0x11; 'Shift' = 0x10; 'Alt' = 0x12 }

function Get-VirtualKey([string]$Name) {
    if ($script:VirtualKeys.ContainsKey($Name)) { return [byte]$script:VirtualKeys[$Name] }
    if ($Name -match '^F([1-9]|1[0-9]|2[0-4])$') { return [byte](0x70 + [int]$Matches[1] - 1) }
    if ($Name -match '^[A-Za-z0-9]$') { return [byte][char]$Name.ToUpperInvariant() }
    throw "知らないキー: $Name（例: Ctrl+B、Shift+F10、Down、Enter、Esc、F2、A）"
}

function Set-AppForeground {
    <#
    .SYNOPSIS
        アプリの窓を前面に出す（起動したアプリなら効く）。キーを送る前に使う。UIA の SetFocus は WinForms では効かない。
        フォーカスを置く部品には、Send-PostedClick で空いた所をクリックし、Get-FocusedHandle で確かめる。
    #>
    param([Parameter(Mandatory)]$Session, $Handle)
    $hwnd = $Session.MainWindow
    if ($null -ne $Handle) { $hwnd = ConvertTo-Handle $Handle }
    [void][MdxAppCheck.Win32]::SetForegroundWindow($hwnd)
    Start-Sleep -Milliseconds 200
    Assert-AppForeground -Session $Session
}

function Assert-AppForeground {
    param([Parameter(Mandatory)]$Session)
    $foreground = [MdxAppCheck.Win32]::GetForegroundWindow()
    if ($foreground -eq [IntPtr]::Zero -or [MdxAppCheck.Win32]::ProcessOf($foreground) -ne $Session.Pid) {
        throw '前面の窓がアプリのものではない（画面のロック中か、ほかのアプリが前に出た）。キーは送らない'
    }
}

function Send-Keys {
    <#
    .SYNOPSIS
        本物のキーを送る。例: Send-Keys -Session $s -Keys 'Ctrl+B', 'Down', 'Enter'
        送る直前に、前面の窓がアプリのものかを確かめる（ほかのアプリに打たない）。1 つの組み合わせ（修飾キーを押す → キー → 修飾キーを離す）は
        1 回の SendInput で送るので、間に利用者のキー・クリックが入らない（M4-253）。メッセージで送る WM_KEYDOWN では Ctrl などが効かない。
    #>
    param([Parameter(Mandatory)]$Session, [Parameter(Mandatory)][string[]]$Keys, [int]$DelayMs = 80)
    foreach ($combo in $Keys) {
        $parts = @($combo -split '\+')
        $mods = New-Object 'System.Collections.Generic.List[uint16]'
        if ($parts.Count -gt 1) {
            foreach ($part in $parts[0..($parts.Count - 2)]) {
                if (-not $script:Modifiers.ContainsKey($part)) { throw "知らない修飾キー: $part（Ctrl・Shift・Alt）" }
                $mods.Add([uint16]$script:Modifiers[$part])
            }
        }
        $vk = Get-VirtualKey $parts[-1]
        $extended = $script:ExtendedKeys -contains [int]$vk
        Assert-AppForeground -Session $Session
        try {
            [MdxAppCheck.RealInput]::KeyCombo($mods.ToArray(), [uint16]$vk, $extended)
        } catch {
            # 一部だけ入っていたら、修飾キーが押したまま残りうる
            Reset-InputState
            throw
        }
        Start-Sleep -Milliseconds $DelayMs
    }
}

function Send-PostedKey {
    <#
    .SYNOPSIS
        修飾キーのない 1 つのキー（Enter・Esc・F2・Down など。Send-Keys と同じ名前）を、部品へ WM_KEYDOWN・WM_KEYUP で送る（前面でなくても効く。フォームの
        ProcessCmdKey も通る。08 §3）。修飾キーが要るものは Send-Keys（本物のキー）で送る。
    #>
    param([Parameter(Mandatory)]$Handle, [Parameter(Mandatory)][string]$Key, [int]$Count = 1)
    $hwnd = ConvertTo-Handle $Handle
    Assert-AppHandle $hwnd
    $vk = Get-VirtualKey $Key
    for ($i = 0; $i -lt $Count; $i++) {
        [void][MdxAppCheck.Win32]::PostMessageW($hwnd, 0x0100, [IntPtr]$vk, [IntPtr]1)
        [void][MdxAppCheck.Win32]::PostMessageW($hwnd, 0x0101, [IntPtr]$vk, [IntPtr]([long]0xC0000001))
        Start-Sleep -Milliseconds 40
    }
}

function Send-PostedChars {
    <#
    .SYNOPSIS
        文字を WM_CHAR で 1 字ずつ送る（IME を通さない。日本語も届く）。IME の変換中の動きは確かめられないので、要るなら 07 §3 に積む。
    #>
    param([Parameter(Mandatory)]$Handle, [Parameter(Mandatory)][string]$Text, [int]$DelayMs = 10)
    $hwnd = ConvertTo-Handle $Handle
    Assert-AppHandle $hwnd
    foreach ($ch in $Text.ToCharArray()) {
        [void][MdxAppCheck.Win32]::PostMessageW($hwnd, 0x0102, [IntPtr][int]$ch, [IntPtr]1)
        if ($DelayMs -gt 0) { Start-Sleep -Milliseconds $DelayMs }
    }
}

function Send-WebViewChars {
    <#
    .SYNOPSIS
        本文（WebView2）の窓（Find-ChildWindow -Class 'Chrome_RenderWidgetHostHWND'。msedgewebview2 のプロセスのもの）に、文字を WM_CHAR で 1 字ずつ送る
        （IME を通さない。編集モードのランや足す入力欄に打つ）。いちばん上の祖先（GA_ROOT）が起動したアプリの窓のときだけ送る。Send-PostedChars は、
        アプリのプロセスの窓にしか送らない（08 §3。M4-232）。
    #>
    param([Parameter(Mandatory)]$Session, [Parameter(Mandatory)]$Handle, [Parameter(Mandatory)][string]$Text, [int]$DelayMs = 15)
    $hwnd = ConvertTo-Handle $Handle
    if ($hwnd -eq [IntPtr]::Zero -or [MdxAppCheck.Win32]::ProcessOf([MdxAppCheck.Win32]::GetAncestor($hwnd, 2)) -ne $Session.Pid) {
        throw "窓 $hwnd のいちばん上の祖先は、起動したアプリの窓ではない（ほかのアプリに打たない）"
    }
    foreach ($ch in $Text.ToCharArray()) {
        [void][MdxAppCheck.Win32]::PostMessageW($hwnd, 0x0102, [IntPtr][int]$ch, [IntPtr]1)
        if ($DelayMs -gt 0) { Start-Sleep -Milliseconds $DelayMs }
    }
}

function Reset-InputState {
    <# .SYNOPSIS 押したままの修飾キーを離す（Invoke-AppCheck の後始末。マウスのボタンは Send-RealClick・Send-RealDrag が自分で離す）。 #>
    foreach ($m in @(0x11, 0x10, 0x12)) { [MdxAppCheck.Win32]::keybd_event([byte]$m, 0, 2, [UIntPtr]::Zero) }
}
