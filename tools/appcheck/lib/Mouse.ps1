# AppCheck.psm1 から読み込まれる（M4-362b。AppCheck.psm1 の分割）。マウス（送りつけのクリック・本物のクリックとドラッグ）。

function Get-PointLParam([int]$X, [int]$Y) {
    return [IntPtr]((($Y -band 0xFFFF) -shl 16) -bor ($X -band 0xFFFF))
}

function Send-PostedClick {
    <#
    .SYNOPSIS
        窓に、クライアント座標のクリックをメッセージで送る（本物のマウスは動かさない）。
        ツールバーのボタン・メニューの項目・リストの行・ツリーの ▸ やアイコンに効く。ツリーの行の文字には効かない（Send-RealClick を使う）。
        Middle は中ボタン（一覧のフォルダ・パンくずの階層を新しいタブで開く）。
    #>
    param([Parameter(Mandatory)]$Handle, [Parameter(Mandatory)][int]$X, [Parameter(Mandatory)][int]$Y,
          [ValidateSet('Left', 'Right', 'Double', 'Middle')][string]$Button = 'Left')
    $hwnd = ConvertTo-Handle $Handle
    Assert-AppHandle $hwnd
    $lp = Get-PointLParam $X $Y
    $post = { param($msg, $wp) [void][MdxAppCheck.Win32]::PostMessageW($hwnd, $msg, [IntPtr]$wp, $lp) }
    & $post 0x0200 0
    switch ($Button) {
        'Left' { & $post 0x0201 1; & $post 0x0202 0 }
        'Double' { & $post 0x0201 1; & $post 0x0202 0; & $post 0x0203 1; & $post 0x0202 0 }
        'Right' { & $post 0x0204 2; & $post 0x0205 0 }
        'Middle' { & $post 0x0207 0x10; & $post 0x0208 0 }
    }
}

function Test-AppWindowAt {
    # 画面の (X, Y) の窓がアプリのものか。プレビューの WebView2 の窓は msedgewebview2 のプロセスのものなので、いちばん上の祖先（GA_ROOT）の窓で見分ける
    param([Parameter(Mandatory)]$Session, [int]$X, [int]$Y)
    $hwnd = [MdxAppCheck.Win32]::DeepestChildAt($X, $Y)
    if ($hwnd -eq [IntPtr]::Zero) { return $false }
    if ([MdxAppCheck.Win32]::ProcessOf($hwnd) -eq $Session.Pid) { return $true }
    return [MdxAppCheck.Win32]::ProcessOf([MdxAppCheck.Win32]::GetAncestor($hwnd, 2)) -eq $Session.Pid
}

function Assert-AppWindowAt {
    param([Parameter(Mandatory)]$Session, [int]$X, [int]$Y)
    if (-not (Test-AppWindowAt -Session $Session -X $X -Y $Y)) {
        throw "($X, $Y) の窓はアプリのものではない（ほかのアプリをクリックしない）"
    }
    return [MdxAppCheck.Win32]::DeepestChildAt($X, $Y)
}

function Test-RealInputReady {
    <#
    .SYNOPSIS
        本物のマウス・キーの前に、アプリを前面に出し、押す位置（Points に x, y を並べる）がアプリの窓か（プレビューの WebView2 も）を確かめる。利用者の窓が
        前にあれば 3 回まで出し直す。使えるなら $null、使えなければそのわけ（確かめを Skip にして 07 §3 に積む。08 §6）。
    #>
    param([Parameter(Mandatory)]$Session, [int[]]$Points = @())
    $problem = ''
    for ($try = 1; $try -le 3; $try++) {
        try { Set-AppForeground -Session $Session } catch { $problem = $_.Exception.Message; Start-Sleep -Milliseconds 700; continue }
        $problem = ''
        for ($i = 0; $i + 1 -lt $Points.Count; $i += 2) {
            if (-not (Test-AppWindowAt -Session $Session -X $Points[$i] -Y $Points[$i + 1])) {
                $hwnd = [MdxAppCheck.Win32]::DeepestChildAt($Points[$i], $Points[$i + 1])
                $owner = if ($hwnd -eq [IntPtr]::Zero) { 0 } else { [MdxAppCheck.Win32]::ProcessOf([MdxAppCheck.Win32]::GetAncestor($hwnd, 2)) }
                $name = '?'
                try { $name = (Get-Process -Id $owner -ErrorAction Stop).ProcessName } catch { }
                $problem = "($($Points[$i]), $($Points[$i + 1])) にほかのアプリ（$name）の窓がある"
                break
            }
        }
        if (-not $problem) { return $null }
        Start-Sleep -Milliseconds 700
    }
    return $problem
}

function Send-PostedClickAtScreen {
    <#
    .SYNOPSIS
        画面の座標にある、いちばん深い子の窓へクリックを送る（その窓がアプリのものかを確かめてから）。
        モーダルのダイアログを開くメニューの項目は、UIA の Invoke では止まるので、これで押す。
    #>
    param([Parameter(Mandatory)]$Session, [Parameter(Mandatory)][int]$X, [Parameter(Mandatory)][int]$Y,
          [ValidateSet('Left', 'Right', 'Double')][string]$Button = 'Left')
    $hwnd = Assert-AppWindowAt -Session $Session -X $X -Y $Y
    $pt = New-Object MdxAppCheck.Win32+POINT
    $pt.X = $X; $pt.Y = $Y
    [void][MdxAppCheck.Win32]::ScreenToClient($hwnd, [ref]$pt)
    Send-PostedClick -Handle $hwnd -X $pt.X -Y $pt.Y -Button $Button
}

function Get-RealInputPoint {
    # 本物のマウスで押す位置を決める: カーソルを (X, Y) へ動かして乗った位置を測り（ちょうどに置けなければ 2 px まで許す）、
    # そこがアプリの窓（プレビューの WebView2 も）かを確かめる（M4-253）
    param([Parameter(Mandatory)]$Session, [int]$X, [int]$Y)
    $at = [MdxAppCheck.RealInput]::Locate($X, $Y)
    [void](Assert-AppWindowAt -Session $Session -X $at.X -Y $at.Y)
    return $at
}

function Restore-CursorIfUnmoved {
    # カーソルが、確かめが置いた位置（X, Y）の近くにあれば、元の位置へ戻す。離れていれば、利用者が動かしたのでそのままにする（M4-253）
    param([Parameter(Mandatory)]$Saved, [int]$X, [int]$Y)
    $now = New-Object MdxAppCheck.Win32+POINT
    [void][MdxAppCheck.Win32]::GetCursorPos([ref]$now)
    $near = [MdxAppCheck.RealInput]::Tolerance + 1
    if ([Math]::Abs($now.X - $X) -le $near -and [Math]::Abs($now.Y - $Y) -le $near) {
        [void][MdxAppCheck.Win32]::SetCursorPos($Saved.X, $Saved.Y)
    }
}

function Send-RealClick {
    <#
    .SYNOPSIS
        本物のマウスでクリックする。ツリーの行の文字や、ハンドラで窓を開くボタンに使う。前面にはしないので、先に Test-RealInputReady で確かめる。
        カーソルを (X, Y) へ動かして乗った位置を測り（ちょうどに置けなければ 2 px まで許す）、そこがアプリの窓（プレビューの WebView2 も）で
        なければ押さない。押す・離すは、位置を含めた 1 回の SendInput で送る（間に利用者がマウスを動かしても、測った位置で押す。08 §1。M4-253）。
        終わったらカーソルを戻す（利用者が動かしていたら戻さない）。
    .PARAMETER HoldMs
        押した後、カーソルを戻すまで待つミリ秒。編集モードの右クリックのメニューは、ホストが後に回して、そのときのカーソルの位置に出すので、
        メニューの窓が出るまで（700 ほど）待つ（08 §3）。
    #>
    param([Parameter(Mandatory)]$Session, [Parameter(Mandatory)][int]$X, [Parameter(Mandatory)][int]$Y,
          [ValidateSet('Left', 'Right', 'Double')][string]$Button = 'Left', [int]$HoldMs = 0)
    [void](Assert-AppWindowAt -Session $Session -X $X -Y $Y)
    $saved = New-Object MdxAppCheck.Win32+POINT
    [void][MdxAppCheck.Win32]::GetCursorPos([ref]$saved)
    $at = $null
    try {
        $at = Get-RealInputPoint -Session $Session -X $X -Y $Y
        Start-Sleep -Milliseconds 50
        $down = [MdxAppCheck.RealInput]::LeftDown
        $up = [MdxAppCheck.RealInput]::LeftUp
        if ($Button -eq 'Right') {
            $down = [MdxAppCheck.RealInput]::RightDown
            $up = [MdxAppCheck.RealInput]::RightUp
        }
        $times = 1
        if ($Button -eq 'Double') { $times = 2 }
        for ($i = 0; $i -lt $times; $i++) {
            [MdxAppCheck.RealInput]::Click($at, $down, $up)
            Start-Sleep -Milliseconds 40
        }
        if ($HoldMs -gt 0) { Start-Sleep -Milliseconds $HoldMs }
    } finally {
        if ($null -ne $at) { Restore-CursorIfUnmoved -Saved $saved -X $at.X -Y $at.Y } else { Restore-CursorIfUnmoved -Saved $saved -X $X -Y $Y }
    }
}

function Send-RealDrag {
    <#
    .SYNOPSIS
        本物のマウスでドラッグする（OLE のドラッグ・アンド・ドロップ、分割線）。押したまま小さく動かし、落とす前に OnHover を呼ぶ
        （押している間の見た目は Save-ScreenImage で撮る）。-Cancel で落とさずに Esc で取り消す。最後に必ずボタンを離し、カーソルを戻す
        （利用者が動かしていたら戻さない）。元と先がアプリの窓かを確かめる。押す位置と離す位置は、カーソルを置き直して乗った位置を測り、
        アプリの窓かを確かめてから、位置を含めた SendInput で押す・離す（途中で利用者がマウスを動かしても、ほかのアプリに落とさない。M4-253）。
        外なら、元へ戻して Esc で取り消してから離し、止める。途中の道もほかのアプリの窓の上を通らないように、元と先は同じ窓の中に取る。
    #>
    param([Parameter(Mandatory)]$Session, [Parameter(Mandatory)][int[]]$From, [Parameter(Mandatory)][int[]]$To,
          [int]$Steps = 12, [int]$StepMs = 25, [int]$HoverMs = 300, [scriptblock]$OnHover, [switch]$Cancel)
    [void](Assert-AppWindowAt -Session $Session -X $From[0] -Y $From[1])
    [void](Assert-AppWindowAt -Session $Session -X $To[0] -Y $To[1])
    Assert-AppForeground -Session $Session
    $saved = New-Object MdxAppCheck.Win32+POINT
    [void][MdxAppCheck.Win32]::GetCursorPos([ref]$saved)
    $down = $false
    $last = @($From[0], $From[1])
    $sendEsc = {
        Assert-AppForeground -Session $Session
        [MdxAppCheck.RealInput]::KeyCombo([uint16[]]@(), [uint16]0x1B, $false)
        Start-Sleep -Milliseconds 100
    }
    try {
        $start = Get-RealInputPoint -Session $Session -X $From[0] -Y $From[1]
        $last = @($start.X, $start.Y)
        Start-Sleep -Milliseconds 60
        [MdxAppCheck.RealInput]::Button($start, [MdxAppCheck.RealInput]::LeftDown)
        $down = $true
        Start-Sleep -Milliseconds 60
        # 先に、ドラッグを始める距離を少し越える
        [void][MdxAppCheck.Win32]::SetCursorPos($From[0] + 8, $From[1] + 8)
        Start-Sleep -Milliseconds $StepMs
        for ($i = 1; $i -le $Steps; $i++) {
            $x = [int]($From[0] + ($To[0] - $From[0]) * $i / $Steps)
            $y = [int]($From[1] + ($To[1] - $From[1]) * $i / $Steps)
            [void][MdxAppCheck.Win32]::SetCursorPos($x, $y)
            $last = @($x, $y)
            Start-Sleep -Milliseconds $StepMs
        }
        Start-Sleep -Milliseconds $HoverMs
        if ($OnHover) { & $OnHover }
        if ($Cancel) { & $sendEsc }
        # 離す位置にカーソルを置き直して測り、アプリの窓かを確かめてから、位置を含めて離す（ほかのアプリに落とさない）
        $end = Get-RealInputPoint -Session $Session -X $To[0] -Y $To[1]
        $last = @($end.X, $end.Y)
        [MdxAppCheck.RealInput]::Button($end, [MdxAppCheck.RealInput]::LeftUp)
        $down = $false
        Start-Sleep -Milliseconds 100
    } finally {
        if ($down) {
            # 途中で失敗したら、ドラッグの元へ戻し、Esc で取り消してから、元の位置で離す。元に置けなければ（利用者がマウスを動かしている）、
            # 元へ置き直した直後に位置なしで離す（Esc が効かなかったときも、利用者の窓に落とさないように）
            [void][MdxAppCheck.Win32]::SetCursorPos($From[0], $From[1])
            $last = @($From[0], $From[1])
            Start-Sleep -Milliseconds 100
            try { & $sendEsc } catch { Write-Warning "Esc を送れなかった（取り消せていない。元の位置で離す）: $($_.Exception.Message)" }
            try {
                [MdxAppCheck.RealInput]::Button([MdxAppCheck.RealInput]::Locate($From[0], $From[1]), [MdxAppCheck.RealInput]::LeftUp)
            } catch {
                [void][MdxAppCheck.Win32]::SetCursorPos($From[0], $From[1])
                [MdxAppCheck.RealInput]::Release([MdxAppCheck.RealInput]::LeftUp)
            }
        }
        Restore-CursorIfUnmoved -Saved $saved -X $last[0] -Y $last[1]
    }
}
