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
    $hwnd = ConvertTo-Handle $Handle
    # 窓の範囲（アプリと同じ段階の座標。System の対応では、主のモニターの拡大率に読み替えた値）
    $info = Get-WindowInfo $hwnd
    # 画面の写しは、実際の画素の座標でしか正しく取れない（System の対応のスレッドから、拡大率の違うモニターの範囲を読み替えた座標で写すと、
    # 別の場所が写る）。この関数の間だけスレッドを PerMonitorV2 にして、実際の画素の範囲を写し、アプリの座標の大きさへ引き伸ばす
    # （写した画像の中の位置を、ほかの関数が返す座標でそのまま引けるように。色を混ぜない最近傍で伸ばす）。2026-12-23
    $previous = [MdxAppCheck.Win32]::SetThreadDpiAwarenessContext([IntPtr]::new(-4))
    try {
        $rect = New-Object MdxAppCheck.Win32+RECT
        [void][MdxAppCheck.Win32]::GetWindowRect($hwnd, [ref]$rect)
        $width = [math]::Max(1, $rect.Right - $rect.Left)
        $height = [math]::Max(1, $rect.Bottom - $rect.Top)
        $captured = New-Object Drawing.Bitmap($width, $height)
        try {
            $graphics = [Drawing.Graphics]::FromImage($captured)
            try { $graphics.CopyFromScreen($rect.Left, $rect.Top, 0, 0, $captured.Size) } finally { $graphics.Dispose() }
            if ($width -eq $info.Width -and $height -eq $info.Height) {
                $captured.Save($Path, [Drawing.Imaging.ImageFormat]::Png)
            } else {
                $bitmap = New-Object Drawing.Bitmap($info.Width, $info.Height)
                try {
                    $scaled = [Drawing.Graphics]::FromImage($bitmap)
                    try {
                        $scaled.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
                        $scaled.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::Half
                        $scaled.DrawImage($captured, (New-Object Drawing.Rectangle(0, 0, $info.Width, $info.Height)), (New-Object Drawing.Rectangle(0, 0, $width, $height)), [Drawing.GraphicsUnit]::Pixel)
                    } finally { $scaled.Dispose() }
                    $bitmap.Save($Path, [Drawing.Imaging.ImageFormat]::Png)
                } finally { $bitmap.Dispose() }
            }
        } finally { $captured.Dispose() }
    } finally {
        if ($previous -ne [IntPtr]::Zero) { [void][MdxAppCheck.Win32]::SetThreadDpiAwarenessContext($previous) }
    }
    return $Path
}
