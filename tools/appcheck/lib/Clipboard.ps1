# AppCheck.psm1 から読み込まれる（M4-362b。AppCheck.psm1 の分割）。利用者のクリップボードの退避と戻し。

function Save-UserClipboard {
    <#
    .SYNOPSIS
        利用者のクリップボードを退避する（08 §1。Start-AppCheck が呼ぶ）。テキスト・HTML・RTF・ファイルの一覧（切り取りの印も）・画像を写す。
        それ以外の形式（Office の表・独自の形式など）があれば Restorable を $false にする（戻せないので、クリップボードを使う確かめはしない）。
        Sequence は、変わったかを見るための番号（GetClipboardSequenceNumber）。
    #>
    Add-Type -AssemblyName System.Windows.Forms
    $sequence = [MdxAppCheck.ClipboardNative]::GetClipboardSequenceNumber()
    $data = $null
    for ($i = 0; $i -lt 10 -and -not $data; $i++) {
        try { $data = [Windows.Forms.Clipboard]::GetDataObject() } catch { Start-Sleep -Milliseconds 100 }
    }
    $formats = @()
    if ($data) { $formats = @($data.GetFormats($false)) }
    $saved = [pscustomobject]@{ Sequence = $sequence; Formats = $formats; Restorable = ($null -ne $data); Text = $null; Html = $null; Rtf = $null
                                 Files = $null; DropEffect = $null; Image = $null; Extra = @{} }
    if (-not $data) { return $saved }
    if ($data.GetDataPresent([Windows.Forms.DataFormats]::UnicodeText)) { $saved.Text = [string]$data.GetData([Windows.Forms.DataFormats]::UnicodeText) }
    if ($data.GetDataPresent([Windows.Forms.DataFormats]::Html)) { $saved.Html = [string]$data.GetData([Windows.Forms.DataFormats]::Html) }
    if ($data.GetDataPresent([Windows.Forms.DataFormats]::Rtf)) { $saved.Rtf = [string]$data.GetData([Windows.Forms.DataFormats]::Rtf) }
    if ($data.GetDataPresent([Windows.Forms.DataFormats]::FileDrop)) {
        $saved.Files = [string[]]$data.GetData([Windows.Forms.DataFormats]::FileDrop)
        $effect = $data.GetData('Preferred DropEffect')
        if ($effect -is [IO.Stream]) { $buffer = New-Object byte[] 4; [void]$effect.Read($buffer, 0, 4); $saved.DropEffect = $buffer }
    }
    if ($data.GetDataPresent([Windows.Forms.DataFormats]::Bitmap)) { $saved.Image = $data.GetData([Windows.Forms.DataFormats]::Bitmap) }
    # 写したもので作り直せる形式（OS が足す別名と、ファイルの一覧に付く印を含む）のほかは、中身がバイト列か文字列なら、そのまま写す
    # （ブラウザがコピーに添える出所の印など）。それ以外（Office の表の描画・ハンドルの形式など）があれば、戻しきれない
    $covered = @('UnicodeText', 'Text', 'HTML Format', 'Rich Text Format', 'FileDrop', 'FileNameW', 'FileName', 'Preferred DropEffect',
                 'Shell IDList Array', 'Shell Object Offsets', 'DataObjectAttributes', 'DataObjectAttributesRequiringElevation', 'Bitmap',
                 'DeviceIndependentBitmap', 'Format17', 'PNG')
    $restorable = $true
    foreach ($format in @($formats | Where-Object { $covered -notcontains $_ })) {
        $value = $null
        try { $value = $data.GetData($format) } catch { $value = $null }
        if ($value -is [IO.MemoryStream]) {
            $saved.Extra[$format] = $value.ToArray()
        } elseif ($value -is [string]) {
            $saved.Extra[$format] = $value
        } else {
            $restorable = $false
        }
    }
    $saved.Restorable = $restorable
    return $saved
}

function Restore-UserClipboard {
    <#
    .SYNOPSIS
        Save-UserClipboard で退避したクリップボードに戻す（Stop-AppCheck が呼ぶ）。退避した後に変わっていなければ何もしない。
        最後に書いたのが OwnerPids（確認用のアプリと、確かめのスクリプト）でなければ、利用者がコピーしたものなので戻さない（持ち主が分からないときも戻さない）。
        戻したら $true、戻す必要がなければ $null、戻さなかった・戻しきれなかった（戻せない形式があった・書けなかった）なら $false。
    #>
    param(
        [Parameter(Mandatory)]$Saved,
        [uint32[]]$OwnerPids = @([uint32]$PID),
        # 持ち主のプロセス（Stop-AppCheck がアプリを閉じる前に見ておく。閉じると持ち主の窓がなくなるため）。省くと今の持ち主を見る
        [Nullable[uint32]]$Owner = $null
    )
    if ([MdxAppCheck.ClipboardNative]::GetClipboardSequenceNumber() -eq $Saved.Sequence) { return $null }
    if ($null -eq $Owner) { $Owner = [MdxAppCheck.ClipboardNative]::OwnerProcessId() }
    if ($OwnerPids -notcontains $Owner) {
        Write-Warning ("確かめの間にクリップボードが変わったが、最後に書いたのが確かめのプロセスではない（PID $Owner）。利用者がコピーしたかもしれないので戻さない。" +
                       '確かめでクリップボードを使っていたら、ユーザーに報告する')
        return $false
    }
    Add-Type -AssemblyName System.Windows.Forms
    $data = New-Object Windows.Forms.DataObject
    $any = $false
    if ($null -ne $Saved.Text) { $data.SetData([Windows.Forms.DataFormats]::UnicodeText, $false, $Saved.Text); $any = $true }
    if ($null -ne $Saved.Html) { $data.SetData([Windows.Forms.DataFormats]::Html, $Saved.Html); $any = $true }
    if ($null -ne $Saved.Rtf) { $data.SetData([Windows.Forms.DataFormats]::Rtf, $Saved.Rtf); $any = $true }
    if ($null -ne $Saved.Files) {
        $list = New-Object Collections.Specialized.StringCollection
        $list.AddRange($Saved.Files)
        $data.SetFileDropList($list)
        if ($null -ne $Saved.DropEffect) { $data.SetData('Preferred DropEffect', (New-Object IO.MemoryStream(, $Saved.DropEffect))) }
        $any = $true
    }
    if ($null -ne $Saved.Image) { $data.SetData([Windows.Forms.DataFormats]::Bitmap, $Saved.Image); $any = $true }
    foreach ($format in @($Saved.Extra.Keys)) {
        $value = $Saved.Extra[$format]
        if ($value -is [byte[]]) { $data.SetData($format, (New-Object IO.MemoryStream(, $value))) } else { $data.SetData($format, [string]$value) }
        $any = $true
    }
    try {
        if ($any) { [Windows.Forms.Clipboard]::SetDataObject($data, $true, 10, 100) } else { [Windows.Forms.Clipboard]::Clear() }
    } catch {
        Write-Warning "利用者のクリップボードを戻せなかった: $($_.Exception.Message)"
        return $false
    }
    if (-not $Saved.Restorable) {
        Write-Warning ('利用者のクリップボードを戻しきれなかった（戻せない形式があった: ' + ($Saved.Formats -join '、') + '）。ユーザーに報告する')
        return $false
    }
    return $true
}

function Test-UserClipboardRestorable {
    <#
    .SYNOPSIS
        クリップボードを使う確かめ（Ctrl+C・Ctrl+X・パスのコピーなど）をしてよいか。起動したときに退避した利用者のクリップボードを、すべて戻せるなら $true。
        $false なら、その確かめは Skip にする（08 §1）。
    #>
    param([Parameter(Mandatory)]$Session)
    return [bool]$Session.Clipboard.Restorable
}

function Set-CheckClipboardText {
    <#
    .SYNOPSIS
        確かめでクリップボードに文字を入れる（貼り付けや、クリップボードを読む機能の確かめ）。利用者のクリップボードを戻せるときだけ書き、持ち主を
        このプロセスにする（Stop-AppCheck が戻すのは、最後に書いたのが確認用のアプリか確かめのスクリプトのときだけ）。PowerShell 7 の Set-Clipboard は
        持ち主の窓なしで書く（持ち主の PID が 0 になる）ので、道具が利用者のものと見分けられず、戻さない（2026-12-14 に戻らなかった。08 §6）。
    #>
    param([Parameter(Mandatory)]$Session, [Parameter(Mandatory)][string]$Text)
    if (-not (Test-UserClipboardRestorable -Session $Session)) { throw '利用者のクリップボードを戻せないので、クリップボードを使う確かめはしない（Skip にする）' }
    Add-Type -AssemblyName System.Windows.Forms
    $data = New-Object Windows.Forms.DataObject
    $data.SetData([Windows.Forms.DataFormats]::UnicodeText, $false, $Text)
    [Windows.Forms.Clipboard]::SetDataObject($data, $true, 10, 100)
    if ([MdxAppCheck.ClipboardNative]::OwnerProcessId() -ne [uint32]$PID) { throw 'クリップボードの持ち主が確かめのプロセスにならなかった（終わりに戻せない）' }
}
