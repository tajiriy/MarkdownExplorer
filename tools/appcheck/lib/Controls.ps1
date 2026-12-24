# AppCheck.psm1 から読み込まれる（M4-362b。AppCheck.psm1 の分割）。部品（Win32・MSAA・ツリー・リスト）の読み書き。

function Set-ControlText {
    <#
    .SYNOPSIS
        EDIT などに WM_SETTEXT で文字を入れ（TextChanged が起きる）、読み戻して一致を確かめる。
        Leave を起こすには、別の部品（フォーカスを持てるもの）を Send-PostedClick でクリックする。
    #>
    param([Parameter(Mandatory)]$Handle, [Parameter(Mandatory)][AllowEmptyString()][string]$Text)
    $hwnd = ConvertTo-Handle $Handle
    Assert-AppHandle $hwnd
    [MdxAppCheck.Win32]::SetText($hwnd, $Text)
    $back = [MdxAppCheck.Win32]::GetText($hwnd)
    if ($back -ne $Text) { throw "文字が入らなかった（入れた '$Text'、読めた '$back'）" }
}

function Get-ControlText {
    param([Parameter(Mandatory)]$Handle)
    return [MdxAppCheck.Win32]::GetText((ConvertTo-Handle $Handle))
}

function Invoke-ButtonClick {
    <#
    .SYNOPSIS
        BUTTON に BM_CLICK を送る（Click が起きる。モーダルのダイアログの中でも効く。CheckBox・RadioButton も切り替わる）。
    #>
    param([Parameter(Mandatory)]$Handle)
    $hwnd = ConvertTo-Handle $Handle
    Assert-AppHandle $hwnd
    [void][MdxAppCheck.Win32]::PostMessageW($hwnd, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero)
}

function Send-DriveChange {
    <# .SYNOPSIS メインの窓に WM_DEVICECHANGE（DBT_DEVICEARRIVAL）を送り、サイドバーのドライブを並べ直させる（機器を挿さずに確かめる）。 #>
    param([Parameter(Mandatory)]$Session)
    Assert-AppHandle $Session.MainWindow
    [void][MdxAppCheck.Win32]::PostMessageW($Session.MainWindow, 0x0219, [IntPtr]0x8000, [IntPtr]::Zero)
}

function Get-ComboItems {
    <# .SYNOPSIS ComboBox の項目（CB_GETLBTEXT）。 #>
    param([Parameter(Mandatory)]$Handle)
    return [MdxAppCheck.Win32]::ComboItems((ConvertTo-Handle $Handle))
}

function Get-MsaaInfo {
    <#
    .SYNOPSIS
        MSAA で窓そのものの名前・値・役割・状態・位置を読む（AccItem）。WinForms の CheckBox・RadioButton の状態（BM_GETCHECK はいつも 0）や、UIA で名前のない
        Pane に使う。Checked は STATE_SYSTEM_CHECKED（0x10）、Expanded は 0x200、Collapsed は 0x400。
    #>
    param([Parameter(Mandatory)]$Handle)
    Initialize-Msaa
    return [MdxAppCheck.Acc]::Self((ConvertTo-Handle $Handle))
}

function Find-OutsideChild {
    <#
    .SYNOPSIS
        Parent の子孫の窓のうち、親の窓から左右（-Vertical を付ければ上下も）へ Tolerance 画素より多くはみ出しているものを返す（Left・Right・Top・Bottom が、
        はみ出した画素）。両側に Anchor を付けた部品の位置の崩れを探す（04 §1。M4-381）。部品の文字・フォーカス・選択は、はみ出していても正しく読めるので、
        位置はこれで見る。隠している部品は、出すまで窓がないので、出してから呼ぶ。
        上下のはみ出しは、スクロールする入れ物の中でふつうに起きるので、既定では見ない。一覧の見出し（SysHeader32。列が一覧より広いと、はみ出す）と、
        WebView2 の中の窓は見ない。
    #>
    param([Parameter(Mandatory)]$Parent, [int]$Tolerance = 3, [switch]$Vertical)
    Initialize-Msaa
    foreach ($hwnd in [MdxAppCheck.Win32]::Descendants((ConvertTo-Handle $Parent))) {
        $class = [MdxAppCheck.Win32]::ClassOf($hwnd)
        if ($class -like 'Chrome_*' -or $class -like 'Intermediate D3D*' -or $class -like '*SysHeader32*') { continue }
        $owner = [MdxAppCheck.Win32]::GetAncestor($hwnd, 1)
        $child = New-Object MdxAppCheck.Win32+RECT
        $frame = New-Object MdxAppCheck.Win32+RECT
        if (-not [MdxAppCheck.Win32]::GetWindowRect($hwnd, [ref]$child) -or -not [MdxAppCheck.Win32]::GetWindowRect($owner, [ref]$frame)) { continue }
        if ($child.Right -le $child.Left -or $child.Bottom -le $child.Top) { continue }
        $left = $frame.Left - $child.Left
        $right = $child.Right - $frame.Right
        $top = $frame.Top - $child.Top
        $bottom = $child.Bottom - $frame.Bottom
        $outside = ($left -gt $Tolerance -or $right -gt $Tolerance)
        if ($Vertical -and ($top -gt $Tolerance -or $bottom -gt $Tolerance)) { $outside = $true }
        if (-not $outside) { continue }
        $name = ''
        try { $name = [MdxAppCheck.Acc]::Self($hwnd).Name } catch { }
        [pscustomobject]@{
            Handle = $hwnd; Class = $class; Name = $name; Text = [MdxAppCheck.Win32]::TitleOf($hwnd); Visible = [MdxAppCheck.Win32]::IsWindowVisible($hwnd)
            Left = $left; Right = $right; Top = $top; Bottom = $bottom; ParentClass = [MdxAppCheck.Win32]::ClassOf($owner)
        }
    }
}

function Get-MsaaChildren {
    <#
    .SYNOPSIS
        MSAA で窓の子（ToolStrip の項目・ステータスバーの欄・タブ・一覧の行〔仮想モードでも〕・ツリーの開いている項目など）を、Max 個まで読む（AccItem の配列。
        Index は Invoke-MsaaChild に渡す番号、位置は画面の座標）。UIA では見えない、仮想モードの一覧の行も読める（08 §4）。
    #>
    param([Parameter(Mandatory)]$Handle, [int]$Max = 500)
    Initialize-Msaa
    return @([MdxAppCheck.Acc]::Children((ConvertTo-Handle $Handle), $Max))
}

function Invoke-MsaaChild {
    <#
    .SYNOPSIS
        MSAA で窓の子（Get-MsaaChildren の Index）の既定の動作をする（ToolStrip の項目は押す・ドロップダウンは開く、タブは選ぶ。前面でなくても効く）。
        モーダルのダイアログを開く項目には使わない（閉じるまで返らない。Send-PostedClickAtScreen で押す）。
    #>
    param([Parameter(Mandatory)]$Handle, [Parameter(Mandatory)][int]$Index)
    Initialize-Msaa
    $hwnd = ConvertTo-Handle $Handle
    Assert-AppHandle $hwnd
    [MdxAppCheck.Acc]::DoDefault($hwnd, $Index)
}

function Get-PopupMenuItems {
    <#
    .SYNOPSIS
        Win32 のポップアップのメニューの窓（クラス #32768。Get-AppWindow -Class '#32768'）の項目（MenuEntry: Text・Grayed・Checked・Hilited〔今選ばれている〕・SubMenu・画面の位置）。
        WinForms の ContextMenuStrip ではなく、OS 標準の右クリックメニューやタブ・ペインのメニューに使う。
    #>
    param([Parameter(Mandatory)]$Handle)
    $hwnd = ConvertTo-Handle $Handle
    Assert-AppHandle $hwnd
    return @([MdxAppCheck.Menus]::Items($hwnd))
}

function Get-WindowDpi {
    # 窓の DPI（モニターごと。96 が 100%）
    param([Parameter(Mandatory)]$Handle)
    return [int][MdxAppCheck.Menus]::GetDpiForWindow((ConvertTo-Handle $Handle))
}

function Set-WindowSize {
    # アプリの窓の大きさを替える（位置と重なりの順は替えない。SWP_NOMOVE・SWP_NOZORDER・SWP_NOACTIVATE）
    param([Parameter(Mandatory)]$Handle, [Parameter(Mandatory)][int]$Width, [Parameter(Mandatory)][int]$Height)
    $hwnd = ConvertTo-Handle $Handle
    Assert-AppHandle $hwnd
    [void][MdxAppCheck.Menus]::SetWindowPos($hwnd, [IntPtr]::Zero, 0, 0, $Width, $Height, 0x16)
}

function Get-WindowPixel {
    # 窓を画像にして（隠れていても撮れる）、窓の中の位置 (X, Y) の色を読む（System.Drawing.Color）
    param([Parameter(Mandatory)]$Handle, [int]$X, [int]$Y)
    Add-Type -AssemblyName System.Drawing
    $path = Join-Path ([IO.Path]::GetTempPath()) ('mdx-pixel-' + [guid]::NewGuid().ToString('N') + '.png')
    try {
        [void](Save-WindowImage -Handle (ConvertTo-Handle $Handle) -Path $path)
        $bitmap = New-Object Drawing.Bitmap($path)
        try { return $bitmap.GetPixel([math]::Min($X, $bitmap.Width - 1), [math]::Min($Y, $bitmap.Height - 1)) } finally { $bitmap.Dispose() }
    } finally { Remove-Item -LiteralPath $path -ErrorAction SilentlyContinue }
}

function Get-TreeViewInfo {
    <#
    .SYNOPSIS
        TreeView の行の高さ・項目の数・根・先頭に見えている行・選んでいる行（TVGN_CARET）のハンドル。どれもポインタを渡さないので、ほかのプロセスからでも安全。
        選択が動いたかは Caret を前後で比べる。TVM_GETCOUNT が返るまでの時間で、UI スレッドが塞がっている長さも測れる。
    #>
    param([Parameter(Mandatory)]$Handle)
    $hwnd = ConvertTo-Handle $Handle
    $send = { param($msg, $wp) [MdxAppCheck.Win32]::Send($hwnd, $msg, [IntPtr]$wp, [IntPtr]::Zero) }
    $root = & $send 0x110A 0
    $first = & $send 0x110A 5
    $origin = New-Object MdxAppCheck.Win32+POINT
    [void][MdxAppCheck.Win32]::ClientToScreen($hwnd, [ref]$origin)
    return [pscustomobject]@{
        ItemHeight   = [int](& $send 0x111C 0)
        Count        = [int](& $send 0x1105 0)
        Root         = $root
        FirstVisible = $first
        Caret        = (& $send 0x110A 9)
        Scrolled     = ($first -ne $root)
        ClientLeft   = $origin.X
        ClientTop    = $origin.Y
    }
}

function Get-ListViewInfo {
    <#
    .SYNOPSIS
        ListView の項目の数・選んでいる項目の番号（0 から）・先頭に見えている項目の番号。ポインタを渡さないメッセージだけを使う。
        一覧は仮想モードなので、UIA に項目が出ない。名前は画像で確かめるか、アプリのログ・保存データで確かめる。
    #>
    param([Parameter(Mandatory)]$Handle)
    $hwnd = ConvertTo-Handle $Handle
    $count = [int][MdxAppCheck.Win32]::Send($hwnd, 0x1004, [IntPtr]::Zero, [IntPtr]::Zero)
    $selected = @()
    $index = -1
    while ($true) {
        $index = [int][MdxAppCheck.Win32]::Send($hwnd, 0x100C, [IntPtr]$index, [IntPtr]2)
        if ($index -lt 0) { break }
        $selected += $index
    }
    return [pscustomobject]@{
        Count    = $count
        Selected = $selected
        TopIndex = [int][MdxAppCheck.Win32]::Send($hwnd, 0x1027, [IntPtr]::Zero, [IntPtr]::Zero)
    }
}

function Get-TreeRowPoint {
    <#
    .SYNOPSIS
        TreeView の、上から Index 番目（0 から）に見えている行の画面座標（行の高さから計算する）。スクロールしていたら止める。
        行は UIA にも MSAA の子にも出ないので、こうして本物のクリック（Send-RealClick）で選ぶか、Home・↓ のキーで選ぶ。
    #>
    param([Parameter(Mandatory)]$Handle, [Parameter(Mandatory)][int]$Index, [int]$X = 40)
    $info = Get-TreeViewInfo -Handle $Handle
    if ($info.Scrolled) { throw 'ツリーがスクロールしている（先頭に見えている行が根でない）。行の位置を計算できない' }
    return @(($info.ClientLeft + $X), ($info.ClientTop + $info.ItemHeight * $Index + [int]($info.ItemHeight / 2)))
}
