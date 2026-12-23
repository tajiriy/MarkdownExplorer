# AppCheck.psm1 から読み込まれる（M4-362b。AppCheck.psm1 の分割）。確かめの窓を置くモニターと、窓の最初の位置。

# 確かめの窓を置くモニター（08 §1。M4-252）。2026-12-18 にユーザーが決めた: 主のモニター（ディスプレイ 2）では利用者が Kindle・動画を
# 見ているので、確かめの窓はディスプレイ 1 に出す。設定の画面の番号と DeviceName（\\.\DISPLAY1）は、この PC では一致する（並びと解像度で
# 確かめた）。ほかの PC・並びでは、環境変数 MDX_APPCHECK_SCREEN か New-AppCheckWorkspace の -Screen で替える（Get-CheckScreen）
$script:DefaultScreen = if ($env:MDX_APPCHECK_SCREEN) { $env:MDX_APPCHECK_SCREEN } else { 'DISPLAY1' }

# 窓の位置を settings.json に書くフォーム（既定の大きさは .Designer.vb の ClientSize から読む）。ビューワは少しずらす（96 DPI での量）
$script:PlacedForms = @(
    [pscustomobject]@{ Section = 'Explorer'; Designer = 'MarkdownExplorer\UI\Explorer\ExplorerForm.Designer.vb'; Offset = 0 }
    [pscustomobject]@{ Section = 'Viewer'; Designer = 'MarkdownExplorer\UI\Viewer\ViewerForm.Designer.vb'; Offset = 32 }
)

function Get-CheckScreen {
    <#
    .SYNOPSIS
        確かめの窓を置くモニター（DeviceName・Primary・Bounds・WorkingArea・Dpi。座標は実際の画素）。見つからなければ $null（OS に任せる）。
    .PARAMETER Name
        DeviceName（'DISPLAY1'・'\\.\DISPLAY1'）か 'Primary'。'None' か空なら $null。既定は環境変数 MDX_APPCHECK_SCREEN、なければ 'DISPLAY1'。
        設定の画面（システム > ディスプレイ）の番号と DeviceName の番号は、PC によっては違う。並びと解像度（Bounds）で確かめてから使う。
    #>
    param([string]$Name = $script:DefaultScreen)
    if (-not $Name -or $Name -eq 'None') { return $null }
    Add-Type -AssemblyName System.Windows.Forms
    $screens = @([System.Windows.Forms.Screen]::AllScreens)
    $device = if ($Name.StartsWith('\\.\')) { $Name } else { '\\.\' + $Name }
    $found = @(if ($Name -eq 'Primary') { $screens | Where-Object { $_.Primary } } else { $screens | Where-Object { $_.DeviceName -eq $device } })
    if ($found.Count -eq 0) {
        Write-Warning ("確かめの窓を置くモニター '$Name' がない（" + (($screens | ForEach-Object { '{0} {1}' -f $_.DeviceName, $_.Bounds }) -join '、') +
                       '）。窓の位置は OS に任せる')
        return $null
    }
    $screen = $found[0]
    $area = $screen.WorkingArea
    return [pscustomobject]@{
        DeviceName  = $screen.DeviceName
        Primary     = $screen.Primary
        Bounds      = $screen.Bounds
        WorkingArea = $area
        Dpi         = [int][MdxAppCheck.Placement]::DpiAt($area.X + [int]($area.Width / 2), $area.Y + [int]($area.Height / 2))
    }
}

function Get-DesignerClientSize([string]$RelativePath) {
    # フォームの既定の大きさ（96 DPI のクライアントの大きさ）。デザイナが書く ClientSize の行から読む。読めなければ $null
    $path = Join-Path $script:RepoRoot $RelativePath
    if (-not (Test-Path -LiteralPath $path)) { return $null }
    $match = [regex]::Match([IO.File]::ReadAllText($path), 'Me\.ClientSize = New System\.Drawing\.Size\((\d+), (\d+)\)')
    if (-not $match.Success) { return $null }
    return @([int]$match.Groups[1].Value, [int]$match.Groups[2].Value)
}

function New-CheckWindowPlacement {
    # settings.json の Window（WindowPlacement。画面の実際の画素）。大きさは、OS に任せたときと同じ（既定のクライアントの大きさをモニターの
    # DPI に合わせ、枠を足す）。作業領域の左上から Offset（96 DPI での量）ずらし、はみ出す分は縮める（ほかのモニターにかからないように）
    param([Parameter(Mandatory)]$Screen, [Parameter(Mandatory)][int[]]$ClientSize, [int]$Offset = 0)
    $scale = $Screen.Dpi / 96.0
    $outer = [MdxAppCheck.Placement]::OuterSize([int][Math]::Round($ClientSize[0] * $scale), [int][Math]::Round($ClientSize[1] * $scale), [uint32]$Screen.Dpi)
    $area = $Screen.WorkingArea
    $shift = [int][Math]::Round($Offset * $scale)
    return @{
        Left      = $area.X + $shift
        Top       = $area.Y + $shift
        Width     = [Math]::Min($outer[0], $area.Width - $shift)
        Height    = [Math]::Min($outer[1], $area.Height - $shift)
        Maximized = $false
    }
}

function Move-NewWindowOntoScreen {
    # 初めて見た題のある窓が、決めたモニターの外にあれば、その作業領域の中央へ移す（設定の窓など、持ち主がなく、マウスのあるモニターに
    # 出る窓。M4-252）。一度見た窓は動かさない（確かめが自分で動かした窓を戻さない）
    param([Parameter(Mandatory)]$Session, [IntPtr]$Handle)
    if (-not $Session.PSObject.Properties['SeenWindows'] -or $null -eq $Session.Screen) { return }
    if (-not $Session.SeenWindows.Add($Handle.ToInt64())) { return }
    $area = $Session.Screen.WorkingArea
    if ([MdxAppCheck.Placement]::MoveOnto($Handle, $area.X, $area.Y, $area.Width, $area.Height)) {
        Write-Host ('窓「{0}」を確かめのモニター（{1}）へ移した' -f [MdxAppCheck.Win32]::TitleOf($Handle), $Session.Screen.DeviceName)
    }
}
