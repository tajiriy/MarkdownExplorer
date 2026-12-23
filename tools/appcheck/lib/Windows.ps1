# AppCheck.psm1 から読み込まれる（M4-362b。AppCheck.psm1 の分割）。窓の検索と情報。

function Get-WindowInfo([IntPtr]$Handle) {
    $rect = New-Object MdxAppCheck.Win32+RECT
    [void][MdxAppCheck.Win32]::GetWindowRect($Handle, [ref]$rect)
    return [pscustomobject]@{
        Handle  = $Handle
        Class   = [MdxAppCheck.Win32]::ClassOf($Handle)
        Title   = [MdxAppCheck.Win32]::TitleOf($Handle)
        Visible = [MdxAppCheck.Win32]::IsWindowVisible($Handle)
        Owner   = [MdxAppCheck.Win32]::GetWindow($Handle, 4)
        Id      = [MdxAppCheck.Win32]::GetDlgCtrlID($Handle)
        Left    = $rect.Left
        Top     = $rect.Top
        Width   = $rect.Right - $rect.Left
        Height  = $rect.Bottom - $rect.Top
    }
}

function Get-AppWindow {
    <#
    .SYNOPSIS
        アプリのトップレベルの窓（見えているもの）。-Title と -Class はワイルドカード（* を書かなければ完全一致）。
        ToolStripDropDown の一覧は、題が空で、クラスが WindowsForms10.Window.20808... のトップレベルの窓になる。
        見えている題のある窓を初めて見たとき、確かめのモニターの外にあれば移す（Move-NewWindowOntoScreen。M4-252）。
    #>
    param([Parameter(Mandatory)]$Session, [string]$Title = '*', [string]$Class, [switch]$IncludeHidden)
    $windows = [MdxAppCheck.Win32]::TopLevelWindows($Session.Pid)
    if ($Session.PSObject.Properties['SeenWindows']) {
        # 閉じた窓は忘れる（Windows はハンドルの値を使い回すので、開き直した設定の窓を「見た」扱いにしない）
        $alive = New-Object 'System.Collections.Generic.HashSet[long]'
        foreach ($hwnd in $windows) { [void]$alive.Add($hwnd.ToInt64()) }
        $Session.SeenWindows.IntersectWith($alive)
    }
    foreach ($hwnd in $windows) {
        $visible = [MdxAppCheck.Win32]::IsWindowVisible($hwnd)
        if (-not $IncludeHidden -and -not $visible) { continue }
        if ($visible) { Move-NewWindowOntoScreen -Session $Session -Handle $hwnd }
        $info = Get-WindowInfo $hwnd
        if ($info.Title -notlike $Title) { continue }
        if ($Class -and $info.Class -notlike $Class) { continue }
        $info
    }
}

function Wait-AppWindow {
    param([Parameter(Mandatory)]$Session, [string]$Title = '*', [string]$Class, [int]$TimeoutSec = 15)
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    while ((Get-Date) -lt $deadline) {
        if ($Session.Process.HasExited) { throw "アプリが終わった（終了コード $($Session.Process.ExitCode)）" }
        $found = @(Get-AppWindow -Session $Session -Title $Title -Class $Class)
        if ($found.Count -gt 0) { return $found[0] }
        Start-Sleep -Milliseconds 200
    }
    throw "窓が $TimeoutSec 秒で出なかった（題 '$Title'、クラス '$Class'）"
}

function Find-ChildWindow {
    <#
    .SYNOPSIS
        子孫の窓を探す。-Class と -Text はワイルドカード（* を書かなければ完全一致）。WinForms の部品は WindowsForms10.<種類>.app.0... の形
        （例: '*SysTreeView32*'・'*SysListView32*'・'*EDIT*'）。WebView2 は 'Chrome_WidgetWin_1'（Chrome_RenderWidgetHostHWND に送ったキーは効かない）。
    #>
    param([Parameter(Mandatory)]$Parent, [string]$Class, [string]$Text, [int]$ControlId = -1, [switch]$VisibleOnly)
    $parentHandle = ConvertTo-Handle $Parent
    foreach ($hwnd in [MdxAppCheck.Win32]::Descendants($parentHandle)) {
        if ($VisibleOnly -and -not [MdxAppCheck.Win32]::IsWindowVisible($hwnd)) { continue }
        if ($Class -and [MdxAppCheck.Win32]::ClassOf($hwnd) -notlike $Class) { continue }
        if ($ControlId -ge 0 -and [MdxAppCheck.Win32]::GetDlgCtrlID($hwnd) -ne $ControlId) { continue }
        if ($Text -and [MdxAppCheck.Win32]::TitleOf($hwnd) -notlike $Text) { continue }
        Get-WindowInfo $hwnd
    }
}

function Get-FocusedHandle {
    <# .SYNOPSIS アプリの UI スレッドでフォーカスを持つ窓（GetGUIThreadInfo）。 #>
    param([Parameter(Mandatory)]$Session)
    $info = New-Object MdxAppCheck.Win32+GUITHREADINFO
    $info.cbSize = [Runtime.InteropServices.Marshal]::SizeOf([type][MdxAppCheck.Win32+GUITHREADINFO])
    $thread = [MdxAppCheck.Win32]::ThreadOf($Session.MainWindow)
    if (-not [MdxAppCheck.Win32]::GetGUIThreadInfo($thread, [ref]$info)) { return [IntPtr]::Zero }
    return $info.hwndFocus
}
