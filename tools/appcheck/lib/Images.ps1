# AppCheck.psm1 から読み込まれる（M4-362b。AppCheck.psm1 の分割）。窓・画面の画像の保存。

function Save-WindowImage {
    <#
    .SYNOPSIS
        PrintWindow（PW_RENDERFULLCONTENT）で窓を画像にする。ほかの窓に隠れていても撮れる。WebView2 の中身も写る。
    #>
    param([Parameter(Mandatory)]$Handle, [Parameter(Mandatory)][string]$Path)
    Add-Type -AssemblyName System.Drawing
    $hwnd = ConvertTo-Handle $Handle
    $info = Get-WindowInfo $hwnd
    if ($info.Width -le 0 -or $info.Height -le 0) { throw "窓の大きさが 0（閉じたか、最小化している）: $hwnd" }
    $bitmap = New-Object Drawing.Bitmap($info.Width, $info.Height)
    try {
        $graphics = [Drawing.Graphics]::FromImage($bitmap)
        $hdc = $graphics.GetHdc()
        try { [void][MdxAppCheck.Win32]::PrintWindow($hwnd, $hdc, 2) } finally { $graphics.ReleaseHdc($hdc); $graphics.Dispose() }
        $bitmap.Save($Path, [Drawing.Imaging.ImageFormat]::Png)
    } finally { $bitmap.Dispose() }
    return $Path
}

function Save-ScreenImage {
    <#
    .SYNOPSIS
        画面から窓の範囲を写す（CopyFromScreen）。ドラッグの途中など、押している間の見た目を撮るとき。窓が前面で隠れていないこと。
    #>
    param([Parameter(Mandatory)]$Handle, [Parameter(Mandatory)][string]$Path)
    Add-Type -AssemblyName System.Drawing
    $info = Get-WindowInfo (ConvertTo-Handle $Handle)
    $bitmap = New-Object Drawing.Bitmap($info.Width, $info.Height)
    try {
        $graphics = [Drawing.Graphics]::FromImage($bitmap)
        try { $graphics.CopyFromScreen($info.Left, $info.Top, 0, 0, $bitmap.Size) } finally { $graphics.Dispose() }
        $bitmap.Save($Path, [Drawing.Imaging.ImageFormat]::Png)
    } finally { $bitmap.Dispose() }
    return $Path
}
