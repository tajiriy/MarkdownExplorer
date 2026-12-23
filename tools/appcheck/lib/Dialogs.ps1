# AppCheck.psm1 から読み込まれる（M4-362b。AppCheck.psm1 の分割）。メッセージボックス・ファイルのダイアログ。

function Test-FileDialog([IntPtr]$Handle) {
    foreach ($child in [MdxAppCheck.Win32]::Descendants($Handle)) {
        $cls = [MdxAppCheck.Win32]::ClassOf($child)
        if ($cls -eq 'ComboBoxEx32' -or $cls -eq 'DirectUIHWND') { return $true }
    }
    return $false
}

function Get-MessageBox {
    <#
    .SYNOPSIS
        アプリの、見えている #32770 のダイアログのうち、ファイルのダイアログでないもの（メッセージボックス・シェルの確かめ）。
    #>
    param([Parameter(Mandatory)]$Session, [string]$Title = '*')
    foreach ($hwnd in [MdxAppCheck.Win32]::TopLevelWindows($Session.Pid)) {
        if (-not [MdxAppCheck.Win32]::IsWindowVisible($hwnd)) { continue }
        if ([MdxAppCheck.Win32]::ClassOf($hwnd) -ne '#32770') { continue }
        if ([MdxAppCheck.Win32]::TitleOf($hwnd) -notlike $Title) { continue }
        if (Test-FileDialog $hwnd) { continue }
        $texts = @()
        $buttons = @()
        foreach ($child in [MdxAppCheck.Win32]::Descendants($hwnd)) {
            $cls = [MdxAppCheck.Win32]::ClassOf($child)
            if ($cls -eq 'Static') { $t = [MdxAppCheck.Win32]::TitleOf($child); if ($t) { $texts += $t } }
            if ($cls -eq 'Button') { $buttons += ('{0}={1}' -f [MdxAppCheck.Win32]::GetDlgCtrlID($child), [MdxAppCheck.Win32]::TitleOf($child)) }
        }
        [pscustomobject]@{ Handle = $hwnd; Title = [MdxAppCheck.Win32]::TitleOf($hwnd); Text = ($texts -join ' / '); Buttons = ($buttons -join ', ') }
    }
}

function Close-MessageBox {
    <#
    .SYNOPSIS
        メッセージボックスのボタンを BM_CLICK で押し、閉じたことを確かめる（閉じなければ止める）。
        ボタンの ID: OK=1、キャンセル=2、はい=6、いいえ=7。シェルの「ファイルの削除」の確かめは はい=6、いいえ=2（7 はない。
        WM_COMMAND で推測の ID を送ると、閉じても消えてしまうことがある）。ファイルのダイアログには使わない（Set-FileDialogPath）。
    #>
    param([Parameter(Mandatory)]$Session, [int]$ButtonId = 1, [string]$Title = '*', [int]$TimeoutSec = 5)
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    $box = $null
    while ($null -eq $box -and (Get-Date) -lt $deadline) {
        $box = @(Get-MessageBox -Session $Session -Title $Title) | Select-Object -First 1
        if ($null -eq $box) { Start-Sleep -Milliseconds 200 }
    }
    if ($null -eq $box) { throw "メッセージボックス（題 '$Title'）が出ていない" }
    $button = [MdxAppCheck.Win32]::GetDlgItem($box.Handle, $ButtonId)
    if ($button -eq [IntPtr]::Zero -and $ButtonId -eq 1) { $button = [MdxAppCheck.Win32]::GetDlgItem($box.Handle, 2) }
    if ($button -eq [IntPtr]::Zero) { throw "ボタン $ButtonId がない（ボタン: $($box.Buttons)）" }
    [void][MdxAppCheck.Win32]::PostMessageW($button, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero)
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    while ([MdxAppCheck.Win32]::IsWindow($box.Handle) -and [MdxAppCheck.Win32]::IsWindowVisible($box.Handle) -and (Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 100
    }
    if ([MdxAppCheck.Win32]::IsWindow($box.Handle) -and [MdxAppCheck.Win32]::IsWindowVisible($box.Handle)) {
        throw "メッセージボックス（$($box.Title)）が閉じなかった"
    }
    return $box
}

function Set-FileDialogPath {
    <#
    .SYNOPSIS
        保存・開く・フォルダの選択のダイアログで、名前の欄（ID 1148 の ComboBoxEx32 の中の Edit。保存のダイアログでは ComboBox の中の ID 1001 の Edit）に
        確認用のフォルダの中のパスを入れ、読み戻して一致したら OK（ID 1）を押す。見つからない・一致しないときは、キャンセル（ID 2）を押して止める。
    .NOTES
        ダイアログはユーザーの OneDrive のドキュメントで開く。名前の欄を確かめずに OK を押すと、ユーザーのフォルダに書く（2026-12-04）。
        入れたパスがあるフォルダなら、保存せずにその中へ移るだけ。
    #>
    param([Parameter(Mandatory)]$Session, [Parameter(Mandatory)][string]$Path, [int]$TimeoutSec = 10, [switch]$NoConfirm)
    $full = [IO.Path]::GetFullPath($Path)
    if (-not (Test-WorkspaceRemovable $Session.WorkDir) -or -not (Test-InsideWorkspace -Path $full -WorkDir $Session.WorkDir)) {
        throw "New-AppCheckWorkspace で作った確認用のフォルダの外のパスは入れない: $full"
    }
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    $dialog = [IntPtr]::Zero
    $edit = [IntPtr]::Zero
    while ($edit -eq [IntPtr]::Zero -and (Get-Date) -lt $deadline) {
        foreach ($hwnd in [MdxAppCheck.Win32]::TopLevelWindows($Session.Pid)) {
            if (-not [MdxAppCheck.Win32]::IsWindowVisible($hwnd) -or [MdxAppCheck.Win32]::ClassOf($hwnd) -ne '#32770') { continue }
            # ファイルのダイアログだけを見る（メッセージボックスなどほかの #32770 にキャンセルを送らない。要望のレビュー。M4-222）
            if (-not (Test-FileDialog $hwnd)) { continue }
            # 名前の欄が見つからなくても、キャンセルを押せるように覚える（M4-199a。見つからないまま止めると、モーダルのダイアログが残った）
            $dialog = $hwnd
            foreach ($child in [MdxAppCheck.Win32]::Descendants($hwnd)) {
                $class = [MdxAppCheck.Win32]::ClassOf($child)
                # 開く・フォルダの選択（と古い形の保存）: ComboBoxEx32（ID 1148）の中の Edit
                if ($class -eq 'ComboBoxEx32' -and [MdxAppCheck.Win32]::GetDlgCtrlID($child) -eq 1148) {
                    $inner = @([MdxAppCheck.Win32]::Descendants($child) | Where-Object { [MdxAppCheck.Win32]::ClassOf($_) -eq 'Edit' })
                    if ($inner.Count -gt 0) { $edit = $inner[0]; break }
                }
                # 保存（IFileSaveDialog）: DirectUIHWND の中の ComboBox の中の Edit（ID 1001。M4-199a で分かった）
                if ($class -eq 'Edit' -and [MdxAppCheck.Win32]::GetDlgCtrlID($child) -eq 1001 -and [MdxAppCheck.Win32]::IsWindowVisible($child) -and
                    [MdxAppCheck.Win32]::ClassOf([MdxAppCheck.Win32]::GetAncestor($child, 1)) -eq 'ComboBox') { $edit = $child; break }
            }
            if ($edit -ne [IntPtr]::Zero) { break }
        }
        if ($edit -eq [IntPtr]::Zero) { Start-Sleep -Milliseconds 200 }
    }
    $cancel = {
        param($why)
        if ($dialog -ne [IntPtr]::Zero) {
            $c = [MdxAppCheck.Win32]::GetDlgItem($dialog, 2)
            if ($c -ne [IntPtr]::Zero) { [void][MdxAppCheck.Win32]::PostMessageW($c, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero) }
        }
        throw $why
    }
    if ($edit -eq [IntPtr]::Zero) { & $cancel 'ファイルのダイアログの名前の欄が見つからない（キャンセルして止めた。ダイアログが残っていれば Esc で閉じる）' }
    [MdxAppCheck.Win32]::SetText($edit, $full)
    $back = [MdxAppCheck.Win32]::GetText($edit)
    if ($back -ne $full) { & $cancel "名前の欄に入らなかった（読めた '$back'。キャンセルして止めた）" }
    if (-not $NoConfirm) {
        $ok = [MdxAppCheck.Win32]::GetDlgItem($dialog, 1)
        if ($ok -eq [IntPtr]::Zero) { & $cancel 'OK のボタンが見つからない（キャンセルして止めた）' }
        [void][MdxAppCheck.Win32]::PostMessageW($ok, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero)
    }
    return $dialog
}
