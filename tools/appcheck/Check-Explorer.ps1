#Requires -Version 5.1
<#
.SYNOPSIS
    エクスプローラ（ExplorerForm）の見た目と動きを、アプリを起動してくり返し確かめる（M4-199。docs/08-app-checks.md）。

.DESCRIPTION
    ExplorerForm の処理をほかのクラスと Core へ移す作業の各コミットの後に走らせ、「見た目と動きが変わっていないこと」を確かめる。
    07 §3 の #94〜#97（ペインの部品化・ペインを並べる・アクティブなペインの切り替え・ほかのペインへの移動）の確かめも含む。

    - 確かめは ID の付いた小さな塊（TAB-01 など）に分け、結果（ID・07 §3 の項目・確かめたこと・Pass/Fail/Skip・詳細・画像）を返し、最後に表で出す。
      1 つが失敗しても後が続く。起動は組ごと（確認用のフォルダも組ごとに作り直す）。
    - 判定は、なるべく数値で行う（一覧の項目の名前と選択〔MSAA〕、ウィンドウの題、ステータスバー、ログ、settings.json、app.db）。
      画像は失敗の調べと見た目の確かめのために撮る（確認用のフォルダの shots）。
    - 利用者の環境を変えない: 確認用のフォルダ（New-AppCheckWorkspace）の外のファイルを変えない。ごみ箱へ送らない。.md とフォルダ以外を開かない。
      本物のマウス・キーは、メッセージで送れないものだけに使う。前面の窓・押す位置の窓がアプリでなければ（利用者が使っているなど）3 回まで出し直し、
      だめならその確かめを Skip にする（08 §6 の「できなかった」）。

    確かめの ID の頭と、07 §3 の項目:
      BASE・NAV・SORT・SRCH・TAB（#94 の 1〜6・10・11・13・14）、ADDR（アドレスバー）、LAY（プレビューの位置・幅の保存。#94 の 1）、
      DROP・WATCH・DPI（#94 の 7・9・8）、FT（#94 の 12）、P95（#95）、P96（#96）、P97（#97 の 3）、DRV（ドライブ／ネットワークの一覧。#104 の 1。M4-275）、R44（44 回目の要望で変えた動き。#108・#125・#126）。
    同じ組（頭が同じ ID）の確かめは、前の確かめの状態を使うものがあるので、-Only は 'NAV-*' のように組ごとに選ぶのがよい。

    PowerShell 7 と Windows PowerShell 5.1 のどちらでも動く。

.PARAMETER ExePath
    起動する Debug ビルドの exe（必須。ビルドが終わった後に Debug の出力を一時フォルダへ写し、その exe を渡す。bin\Debug から起動しない。08 §2）。

.PARAMETER Only
    走らせる確かめの ID（ワイルドカード可。例: 'TAB-*','ADDR-01'）か、組の名前（'@core'・'@p94'・'@p95'・'@p96'・'@p97'・'@hdr'・'@drv'・'@r44'・'@quick'）。
    省くとすべて。@core は分割の作業が触る所（各コミットの後にくり返す）、@quick はその中の短いもの。
    pwsh -File では配列を渡せないので、-Command で呼ぶ（例を見る）。

.PARAMETER KeepWorkDir
    確認用のフォルダ（%TEMP%\mdx-check-*）を消さずに残す（ログ・画像・settings.json を後で見るとき）。失敗があった組のフォルダは、指定しなくても残す。

.EXAMPLE
    pwsh -NoProfile -Command "& '.\tools\appcheck\Check-Explorer.ps1' -ExePath 'C:\work\app\MarkdownExplorer.exe'"

.EXAMPLE
    pwsh -NoProfile -Command "& '.\tools\appcheck\Check-Explorer.ps1' -Only '@quick' -ExePath 'C:\work\app\MarkdownExplorer.exe'"
#>
[CmdletBinding()]
param(
    [string]$ExePath,
    [string[]]$Only,
    [switch]$KeepWorkDir
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 2.0
Import-Module (Join-Path $PSScriptRoot 'AppCheck.psm1') -Force
if (-not $ExePath) { throw '-ExePath に、Debug の出力を一時フォルダへ写した exe を渡す（bin\Debug から起動しない。08 §2）' }

#region 結果

$script:Results = New-Object 'System.Collections.Generic.List[object]'
$script:RealData = New-Object 'System.Collections.Generic.List[object]'
$script:Current = $null
$script:GroupState = $null
$script:Started = Get-Date

# 組の名前（-Only '@core' など）。@core は分割の作業が触る所（各コミットの後にくり返す）
$script:Sets = @{
    'core'  = @('BASE-*', 'NAV-*', 'SORT-*', 'SRCH-*', 'TAB-*', 'ADDR-*', 'LAY-*', 'P95-01', 'P95-02', 'P95-03')
    'p94'   = @('BASE-*', 'NAV-*', 'SORT-*', 'SRCH-*', 'TAB-*', 'LAY-*', 'DROP-*', 'WATCH-*', 'DPI-*', 'FT-*')
    'p95'   = @('P95-*')
    'p96'   = @('P96-*')
    'p97'   = @('P97-*')
    'hdr'   = @('HDR-*')
    'drv'   = @('DRV-*')
    'r44'   = @('R44-*')
    'quick' = @('BASE-*', 'NAV-*', 'SORT-*', 'TAB-*', 'LAY-*')
}

function Test-Selected([string]$Id) {
    if (-not $Only -or $Only.Count -eq 0) { return $true }
    foreach ($pattern in $Only) {
        $patterns = @($pattern)
        if ($pattern.StartsWith('@')) {
            $name = $pattern.Substring(1)
            if (-not $script:Sets.ContainsKey($name)) { throw "知らない組の名前: $pattern（$((@($script:Sets.Keys) | Sort-Object | ForEach-Object { '@' + $_ }) -join '・')）" }
            $patterns = $script:Sets[$name]
        }
        foreach ($p in $patterns) { if ($Id -like $p) { return $true } }
    }
    return $false
}

function Add-Result {
    param([string]$Id, [string]$Item, [string]$What, [string]$Result, [string]$Detail, [string[]]$Shots = @(), [string]$Group, [double]$Seconds = 0)
    # 詳細の中の確認用のフォルダのパスを短くする（files・<確認用のフォルダ>）
    if ($Detail -and (Get-Variable -Scope Script -Name GroupState -ErrorAction SilentlyContinue) -and $script:GroupState -and $script:GroupState.Workspace) {
        $Detail = $Detail.Replace($script:GroupState.Workspace.FilesDir, 'files').Replace($script:GroupState.Workspace.WorkDir, '<確認用のフォルダ>')
    }
    $script:Results.Add([pscustomobject]@{
        Id = $Id; Item = $Item; What = $What; Result = $Result; Detail = $Detail; Shots = @($Shots); Group = $Group; Seconds = [math]::Round($Seconds, 1)
    })
    $color = switch ($Result) { 'Pass' { 'Green' } 'Skip' { 'Yellow' } default { 'Red' } }
    Write-Host ('[{0}] {1} {2}: {3}' -f $Result, $Id, $What, $Detail) -ForegroundColor $color
}

function Test-Recorded([string]$Id) {
    return @($script:Results | Where-Object { $_.Id -eq $Id }).Count -gt 0
}

function Skip-Step([string]$Reason) { throw "SKIP: $Reason" }

function Assert-True {
    param($Condition, [string]$Message)
    if (-not $Condition) { throw $Message }
}

function Assert-Equal {
    param($Expected, $Actual, [string]$What)
    $e = @($Expected) -join ' | '
    $a = @($Actual) -join ' | '
    if ($e -cne $a) { throw "${What}: 期待「$e」、実際「$a」" }
}

function Invoke-Step {
    <#
    .SYNOPSIS
        確かめ 1 つ。Body が文字列を返せば Pass（詳細）、例外なら Fail（SKIP: で始まれば Skip）。失敗したら窓の画像を撮る。
    #>
    param([Parameter(Mandatory)]$Session, [Parameter(Mandatory)][string]$Id, [string]$Item, [string]$What, [Parameter(Mandatory)][scriptblock]$Body)
    if (-not (Test-Selected $Id)) { return }
    $script:Current = [pscustomobject]@{ Id = $Id; Shots = (New-Object 'System.Collections.Generic.List[string]'); Session = $Session }
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $result = 'Pass'
    $detail = ''
    try {
        $out = & $Body
        $detail = (@($out) | Where-Object { $_ -is [string] }) -join ' '
    } catch {
        $message = $_.Exception.Message
        if ($message.StartsWith('SKIP: ')) {
            $result = 'Skip'
            $detail = $message.Substring(6)
        } elseif ($message -like '*前面の窓がアプリのものではない*' -or $message -like '*の窓はアプリのものではない（ほかのアプリをクリックしない）*') {
            # 道具が本物の入力を断った（利用者の窓が前に出た・画面のロック中）。アプリの問題ではないので、できなかったとする（08 §6）
            $result = 'Skip'
            $detail = "本物の入力を使えなかった: $message（行 $($_.InvocationInfo.ScriptLineNumber)）"
        } else {
            $result = 'Fail'
            $line = $_.InvocationInfo.ScriptLineNumber
            $detail = "$message（行 $line）"
            try { [void](Save-Shot -Name 'fail') } catch { $detail += "（失敗の画像を撮れなかった: $($_.Exception.Message)）" }
        }
    } finally {
        try { Reset-Modifiers } catch { }
    }
    Add-Result -Id $Id -Item $Item -What $What -Result $result -Detail $detail -Shots $script:Current.Shots.ToArray() -Group $script:GroupName -Seconds $watch.Elapsed.TotalSeconds
    $script:Current = $null
}

function Save-Shot {
    param([string]$Name, $Handle)
    $s = $script:Current.Session
    if ($null -eq $Handle) { $Handle = $s.MainWindow }
    $path = Join-Path $s.ShotsDir ('{0}-{1}.png' -f $script:Current.Id, $Name)
    [void](Save-WindowImage -Handle $Handle -Path $path)
    $script:Current.Shots.Add($path)
    return $path
}

function Reset-Modifiers {
    foreach ($m in @(0x11, 0x10, 0x12)) { [MdxAppCheck.Win32]::keybd_event([byte]$m, 0, 2, [UIntPtr]::Zero) }
}

#endregion

#region 待つ・読む

function Wait-Until {
    param([Parameter(Mandatory)][scriptblock]$Condition, [int]$TimeoutMs = 5000, [string]$Message = '条件', [int]$IntervalMs = 100)
    $deadline = (Get-Date).AddMilliseconds($TimeoutMs)
    $last = $null
    while ($true) {
        try {
            $value = & $Condition
            if ($value) { return $value }
        } catch { $last = $_.Exception.Message }
        if ((Get-Date) -ge $deadline) { break }
        Start-Sleep -Milliseconds $IntervalMs
    }
    if ($last) { throw "$Message が $TimeoutMs ms で満たされなかった（最後の例外: $last）" }
    throw "$Message が $TimeoutMs ms で満たされなかった"
}

function Get-LogLines($s) { return @(Get-AppLog -Session $s) }

function Get-NewLogLines($s, [int]$Skip) {
    $lines = @(Get-AppLog -Session $s)
    if ($lines.Count -le $Skip) { return @() }
    return @($lines[$Skip..($lines.Count - 1)])
}

function Wait-LogLine {
    # Skip 行目より後に、Pattern（部分一致）を含む行が出るまで待つ
    param($Session, [string]$Pattern, [int]$Skip = 0, [int]$TimeoutMs = 8000)
    return Wait-Until -TimeoutMs $TimeoutMs -Message "ログの「$Pattern」" -Condition {
        $found = @(Get-NewLogLines $Session $Skip | Where-Object { $_.Contains($Pattern) })
        if ($found.Count -gt 0) { $found } else { $null }
    }
}

function Get-ErrorLines($s) {
    return @(Get-AppLog -Session $s | Where-Object { $_ -match '\[(ERROR|FATAL)' })
}

function Get-Title($s, $Handle) {
    if ($null -eq $Handle) { $Handle = $s.MainWindow }
    return [MdxAppCheck.Win32]::TitleOf([IntPtr]$Handle)
}

function Get-FolderTitle([string]$Path) {
    # 題の先頭（「名前 - MarkdownExplorer x.y.z」の名前）
    return [IO.Path]::GetFileName($Path.TrimEnd('\'))
}

function Find-AccChild($Handle, [string]$Name) {
    $found = @(Get-MsaaChildren $Handle | Where-Object { $_.Name -eq $Name })
    if ($found.Count -eq 0) { throw "「$Name」が見つからない（あるもの: $((@(Get-MsaaChildren $Handle) | ForEach-Object { $_.Name }) -join '、')）" }
    return $found[0]
}

function Invoke-AccChild($Handle, [string]$Name) {
    $child = Find-AccChild $Handle $Name
    Invoke-MsaaChild -Handle $Handle -Index $child.Index
}

function Get-Ui($s, $Window) {
    <#
    .SYNOPSIS
        エクスプローラの窓の部品のハンドル（MSAA の名前・役割で見分ける）。一覧は見えているものだけを、ペインの番号（MSAA の名前「ペイン n: …」）で並べる。
    #>
    if ($null -eq $Window) { $Window = $s.MainWindow }
    $ui = [ordered]@{ Window = [IntPtr]$Window; Lists = @(); Headers = @(); Search = [IntPtr]::Zero; Address = [IntPtr]::Zero; Breadcrumb = [IntPtr]::Zero
        Nav = [IntPtr]::Zero; Command = [IntPtr]::Zero; Options = [IntPtr]::Zero; Modes = [IntPtr]::Zero; Status = [IntPtr]::Zero; Tabs = [IntPtr]::Zero
        Tree = [IntPtr]::Zero; Completion = [IntPtr]::Zero; Preview = [IntPtr]::Zero; Web = [IntPtr]::Zero }
    $lists = @()
    foreach ($hwnd in [MdxAppCheck.Win32]::Descendants([IntPtr]$Window)) {
        $class = [MdxAppCheck.Win32]::ClassOf($hwnd)
        $visible = [MdxAppCheck.Win32]::IsWindowVisible($hwnd)
        if ($class -like '*SysListView32*') {
            if (-not $visible) { continue }
            $name = (Get-MsaaInfo $hwnd).Name
            $pane = 0
            if ($name -match '^ペイン (\d+): ') { $pane = [int]$Matches[1] }
            $lists += [pscustomobject]@{ Handle = $hwnd; Pane = $pane; Name = $name }
            continue
        }
        if ($class -like '*SysTreeView32*') { if ($visible) { $ui.Tree = $hwnd }; continue }
        if ($class -like '*LISTBOX*') { $ui.Completion = $hwnd; continue }
        if ($class -eq 'Chrome_WidgetWin_1') { if ($ui.Web -eq [IntPtr]::Zero) { $ui.Web = $hwnd }; continue }
        if ($class -like '*STATIC*') {
            if ($visible) {
                $text = [MdxAppCheck.Win32]::TitleOf($hwnd)
                if ($text -match '^(\d): ') { $ui.Headers += [pscustomobject]@{ Handle = $hwnd; Pane = [int]$Matches[1]; Text = $text } }
            }
            continue
        }
        if ($class -like '*EDIT*') {
            $parentClass = [MdxAppCheck.Win32]::ClassOf([MdxAppCheck.Win32]::GetAncestor($hwnd, 1))
            if ($parentClass -like '*SysListView32*' -or $parentClass -like '*COMBOBOX*') { continue }
            # アドレスの入力欄は、パンくず（MSAA の名前「アドレスバー」の ToolStrip）と同じ親の中にある（入力していない間は隠れている）
            $parent = [MdxAppCheck.Win32]::GetAncestor($hwnd, 1)
            $isAddress = $false
            foreach ($sibling in [MdxAppCheck.Win32]::Descendants($parent)) {
                if ($sibling -eq $hwnd -or [MdxAppCheck.Win32]::ClassOf($sibling) -notlike '*Window.8*') { continue }
                try { if ((Get-MsaaInfo $sibling).Name -eq 'アドレスバー') { $isAddress = $true; break } } catch { }
            }
            if ($isAddress) { $ui.Address = $hwnd } elseif ($visible) { $ui.Search = $hwnd }
            continue
        }
        if ($class -like '*Window.8*' -and $visible) {
            $self = $null
            try { $self = Get-MsaaInfo $hwnd } catch { continue }
            if ($self.Role -eq 23) { $ui.Status = $hwnd; continue }
            if ($self.Name -eq 'タブ' -and $self.Role -eq 60) { $ui.Tabs = $hwnd; continue }
            if ($self.Name -eq 'アドレスバー' -and $self.Role -eq 22) { $ui.Breadcrumb = $hwnd; continue }
            if ($self.Name -eq 'プレビュー' -and $self.Role -eq 10) { $ui.Preview = $hwnd; continue }
            if ($self.Role -eq 22) {
                $names = @(Get-MsaaChildren $hwnd 20 | ForEach-Object { $_.Name })
                if ($names -contains '戻る') { $ui.Nav = $hwnd }
                elseif ($names -contains 'ペイン') { $ui.Command = $hwnd }
                elseif ($names -contains '正規表現') { $ui.Options = $hwnd }
                elseif ($names -contains '本文') { $ui.Modes = $hwnd }
            }
        }
    }
    $ui.Lists = @($lists | Sort-Object Pane)
    $ui.Headers = @($ui.Headers | Sort-Object Pane)
    return [pscustomobject]$ui
}

function Get-List($s, [int]$Pane = 1, $Ui) {
    if ($null -eq $Ui) { $Ui = Get-Ui $s }
    $found = @($Ui.Lists | Where-Object { $_.Pane -eq $Pane })
    if ($found.Count -eq 0) { throw "ペイン $Pane の一覧が見えていない（見えている一覧: $((@($Ui.Lists) | ForEach-Object { $_.Name }) -join '、')）" }
    return $found[0].Handle
}

function Get-Items($List) {
    # 一覧の行（MSAA の役割 34 = 一覧の項目）。見出しのコントロールは除く
    return @(Get-MsaaChildren $List 5000 | Where-Object { $_.Role -eq 34 })
}

function Select-Tab($s, [int]$Index) {
    # タブを MSAA の既定の動作で選ぶ（TabStripBar の TabAccessibleObject.DoDefaultAction → RequestSelect）
    $tabs = @(Get-Tabs $s)
    if ($Index -ge $tabs.Count) { throw "タブ $Index がない（$($tabs.Count) 個）" }
    Invoke-MsaaChild -Handle (Get-Ui $s).Tabs -Index $tabs[$Index].Index
    [void](Wait-Until -Message "タブ $Index を選ぶ" -Condition { @(Get-Tabs $s)[$Index].Selected })
    Start-Sleep -Milliseconds 400
}

function Get-SelectedTabIndex($s) {
    $tabs = @(Get-Tabs $s)
    for ($i = 0; $i -lt $tabs.Count; $i++) { if ($tabs[$i].Selected) { return $i } }
    return -1
}

function Focus-SearchBox($s) {
    $ui = Get-Ui $s
    Send-PostedClick -Handle $ui.Search -X 30 -Y 8
    [void](Wait-Until -Message '検索ボックスにフォーカス' -Condition { (Get-FocusedHandle -Session $s) -eq $ui.Search })
    return $ui.Search
}

function Focus-List($s, [int]$Pane = 1) {
    # 一覧の行のない所を押してフォーカスを置く（アクティブなペインも替わる）
    $list = Get-List $s $Pane
    $rect = Get-Rect $list
    $items = @(Get-Items $list)
    $y = $rect.Height - 15
    if ($items.Count -gt 0) {
        $last = $items[-1]
        if ($last.Height -gt 0 -and ($last.Top + $last.Height - $rect.Top + 20) -lt ($rect.Height - 10)) { $y = $last.Top + $last.Height - $rect.Top + 20 }
    }
    Send-PostedClick -Handle ([IntPtr]$list) -X 40 -Y $y
    [void](Wait-Until -Message "ペイン $Pane の一覧にフォーカス" -Condition { (Get-FocusedHandle -Session $s) -eq [IntPtr]$list })
    return $list
}

function Get-ItemNames($List) { return @(Get-Items $List | ForEach-Object { $_.Name }) }

function Get-SelectedNames($List) { return @(Get-Items $List | Where-Object { $_.Selected } | ForEach-Object { $_.Name }) }

function Get-ColumnHeaders($List) {
    $header = @(Find-ChildWindow -Parent ([IntPtr]$List) -Class 'SysHeader32')
    if ($header.Count -eq 0) { throw '一覧の見出しの窓がない' }
    $columns = @(Get-MsaaChildren $header[0].Handle 50 | Where-Object { $_.Width -gt 0 })
    return [pscustomobject]@{ Handle = $header[0].Handle; Columns = $columns }
}

function Get-SortArrows($List) {
    <#
    .SYNOPSIS
        列の見出しの並べ替えの矢印（HDF_SORTUP・HDF_SORTDOWN。見出しの上の端の真ん中の小さな山形）を画像から読む。列の名前 → 'up'（^。昇順）・'down'（v。降順）。
        見出しの窓へ HDM_GETITEM を送ると（ポインタを渡すので）アプリが落ちるので、画像で見る。
    #>
    Add-Type -AssemblyName System.Drawing
    $h = Get-ColumnHeaders $List
    $origin = Get-Rect $h.Handle
    $path = Join-Path ([IO.Path]::GetTempPath()) ('mdx-header-' + [guid]::NewGuid().ToString('N') + '.png')
    $result = @{}
    try {
        [void](Save-WindowImage -Handle ([IntPtr]$h.Handle) -Path $path)
        $bitmap = New-Object Drawing.Bitmap($path)
        try {
            $band = [math]::Max(4, [int]($bitmap.Height * 0.25))
            foreach ($column in $h.Columns) {
                $center = $column.CenterX - $origin.Left
                $rows = @()
                for ($y = 0; $y -lt $band; $y++) {
                    $xs = @()
                    for ($x = [math]::Max(0, $center - 20); $x -le [math]::Min($bitmap.Width - 1, $center + 20); $x++) {
                        $c = $bitmap.GetPixel($x, $y)
                        # 山形は細い線で、端はなめらかにぼかして描かれる（150% の大きさでは、いちばん濃い所でも明るさ 140〜180）。地（255）より 40 以上暗い点を拾う
                        if (($c.R + $c.G + $c.B) / 3 -lt 215) { $xs += $x }
                    }
                    if ($xs.Count -gt 0) { $rows += [pscustomobject]@{ Y = $y; Span = ($xs[-1] - $xs[0]) } }
                }
                $arrow = $null
                if ($rows.Count -ge 2) {
                    # 上の半分の行と下の半分の行の、幅の平均を比べる（端の 1 行だけで決めない。ぼかしで片側が欠けた行があっても決まるように）
                    $half = [int][math]::Floor($rows.Count / 2)
                    $upper = ($rows[0..($half - 1)] | Measure-Object -Property Span -Average).Average
                    $lower = ($rows[($rows.Count - $half)..($rows.Count - 1)] | Measure-Object -Property Span -Average).Average
                    if ($upper -lt $lower) { $arrow = 'up' } elseif ($upper -gt $lower) { $arrow = 'down' }
                }
                $result[$column.Name] = $arrow
            }
        } finally { $bitmap.Dispose() }
    } finally { Remove-Item -LiteralPath $path -ErrorAction SilentlyContinue }
    return $result
}

function Assert-SortArrow($List, [string]$Column, [string]$Direction) {
    $arrows = Get-SortArrows $List
    $shown = @($arrows.Keys | Where-Object { $arrows[$_] } | ForEach-Object { "$_=$($arrows[$_])" })
    $expected = "$Column=$Direction"
    Assert-True ((($shown | Sort-Object) -join ',') -eq $expected) "並べ替えの矢印: 期待「$expected」、実際「$($shown -join ',')」"
}

function Get-StatusTexts($s, $Ui) {
    if ($null -eq $Ui) { $Ui = Get-Ui $s }
    return @(Get-MsaaChildren $Ui.Status 30 | ForEach-Object { $_.Name } | Where-Object { $_ })
}

function Get-CountText($s, $Ui) {
    $texts = @(Get-StatusTexts $s $Ui | Where-Object { $_ -match '個の項目|件' })
    if ($texts.Count -eq 0) { return '' }
    return $texts[0]
}

function Get-Tabs($s, $Ui) {
    if ($null -eq $Ui) { $Ui = Get-Ui $s }
    return @(Get-MsaaChildren $Ui.Tabs 100 | Where-Object { $_.Role -eq 37 })
}

function Get-Crumbs($s, $Ui) {
    if ($null -eq $Ui) { $Ui = Get-Ui $s }
    return @(Get-MsaaChildren $Ui.Breadcrumb 100)
}

function Get-CrumbNames($s, $Ui) {
    # パンくずの階層の名前（区切りの「… の中のフォルダ」と「«」は除く）
    return @(Get-Crumbs $s $Ui | Where-Object { $_.Role -eq 43 } | ForEach-Object { $_.Name })
}

function Get-NavState($s, $Ui) {
    if ($null -eq $Ui) { $Ui = Get-Ui $s }
    $kids = @(Get-MsaaChildren $Ui.Nav 10)
    $state = @{}
    foreach ($k in $kids) { $state[$k.Name] = -not $k.Unavailable }
    return [pscustomobject]@{ Back = [bool]$state['戻る']; Forward = [bool]$state['進む']; Up = [bool]$state['上へ'] }
}

function Get-SearchText($s, $Ui) {
    if ($null -eq $Ui) { $Ui = Get-Ui $s }
    return Get-ControlText -Handle $Ui.Search
}

function Get-Settings($ws) {
    return Get-Content -LiteralPath $ws.SettingsPath -Raw -Encoding UTF8 | ConvertFrom-Json
}

function Get-Rect($Handle) {
    $r = New-Object MdxAppCheck.Win32+RECT
    [void][MdxAppCheck.Win32]::GetWindowRect([IntPtr]$Handle, [ref]$r)
    return [pscustomobject]@{ Left = $r.Left; Top = $r.Top; Right = $r.Right; Bottom = $r.Bottom; Width = $r.Right - $r.Left; Height = $r.Bottom - $r.Top }
}

function Test-HeaderActive($Header) {
    # アクティブなペインの見出しは、背景が選択の色（SystemColors.Highlight。02 §5.1）
    Add-Type -AssemblyName System.Drawing
    $color = Get-WindowPixel -Handle $Header.Handle -X 2 -Y 2
    $highlight = [Drawing.SystemColors]::Highlight
    return ($color.R -eq $highlight.R -and $color.G -eq $highlight.G -and $color.B -eq $highlight.B)
}

function Get-ActivePaneByHeader($s, $Ui) {
    if ($null -eq $Ui) { $Ui = Get-Ui $s }
    $active = @($Ui.Headers | Where-Object { Test-HeaderActive $_ } | ForEach-Object { $_.Pane })
    return $active
}

function Get-PreviewLabel($s, [int]$Skip = 0) {
    # プレビューが最後に出した文書（Debug のログの「プレビュー: 表示した（…）: 名前」）
    $lines = @(Get-NewLogLines $s $Skip | Where-Object { $_ -match 'プレビュー: 表示した（' })
    if ($lines.Count -eq 0) { return $null }
    return ($lines[-1] -replace '^.*）: ', '')
}

#endregion

#region 送る

function ConvertTo-Client($Handle, [int]$X, [int]$Y) {
    $pt = New-Object MdxAppCheck.Win32+POINT
    $pt.X = $X; $pt.Y = $Y
    [void][MdxAppCheck.Win32]::ScreenToClient([IntPtr]$Handle, [ref]$pt)
    return @($pt.X, $pt.Y)
}

function Send-ClickAtScreen {
    # 画面の座標 (X, Y) を、窓 Handle のクライアント座標にしてメッセージで押す（窓の上にほかの窓があっても、その窓へ送る）
    param($Handle, [int]$X, [int]$Y, [ValidateSet('Left', 'Right', 'Double', 'Middle')][string]$Button = 'Left')
    $c = ConvertTo-Client $Handle $X $Y
    Send-PostedClick -Handle ([IntPtr]$Handle) -X $c[0] -Y $c[1] -Button $Button
}

function Use-RealInput {
    # 本物のマウス・キーの前に、アプリを前面に出し、押す位置（Xy に x, y を並べる）がアプリの窓かを確かめる。使えなければ、その確かめを Skip にする（08 §6）
    param([Parameter(Mandatory)]$Session, [int[]]$Xy = @())
    $problem = Test-RealInputReady -Session $Session -Points $Xy
    if ($problem) { Skip-Step "本物の入力を使えなかった: $problem（利用者の窓が前にある・画面のロック中など。08 §6）" }
}

function Select-Row {
    <#
    .SYNOPSIS
        一覧の行を名前で探し、メッセージのクリックで選ぶ（見えていない行は、Home と ↓ で選ぶ）。選べたことを確かめる。
    #>
    param($Session, $List, [string]$Name, [ValidateSet('Left', 'Right', 'Double', 'Middle')][string]$Button = 'Left')
    $items = @(Get-Items $List)
    $found = @($items | Where-Object { $_.Name -eq $Name })
    if ($found.Count -eq 0) { throw "一覧に「$Name」がない（あるもの: $((@($items) | Select-Object -First 30 | ForEach-Object { $_.Name }) -join '、')）" }
    $item = $found[0]
    $listRect = Get-Rect $List
    $visible = $item.Height -gt 0 -and $item.Top -ge ($listRect.Top + 20) -and ($item.Top + $item.Height) -le $listRect.Bottom
    if (-not $visible) {
        if ($Button -ne 'Left') { throw "「$Name」が見えていない（$Button のクリックは見えている行だけ）" }
        Send-PostedClick -Handle ([IntPtr]$List) -X 5 -Y 5
        Send-PostedKey -Handle $List -Key Home
        Send-PostedKey -Handle $List -Key Down -Count $item.Index
        [void](Wait-Until -Message "「$Name」を選ぶ" -Condition { @(Get-SelectedNames $List) -contains $Name })
        return
    }
    # 名前の文字の上を押すと、選んでいる行ではクリックでの名前の変更が始まるので、行の右の空いた所（名前の列の外でも行は選べる）を押す
    $x = [math]::Min($item.Left + $item.Width - 20, $listRect.Right - 30)
    Send-ClickAtScreen -Handle $List -X $x -Y $item.CenterY -Button $Button
    if ($Button -eq 'Left' -or $Button -eq 'Double') {
        [void](Wait-Until -Message "「$Name」を選ぶ" -Condition { @(Get-SelectedNames $List) -contains $Name })
    }
}

function Click-Header {
    param($List, [string]$Column)
    $h = Get-ColumnHeaders $List
    $found = @($h.Columns | Where-Object { $_.Name -eq $Column })
    if ($found.Count -eq 0) { throw "列「$Column」がない（あるもの: $((@($h.Columns) | ForEach-Object { $_.Name }) -join '、')）" }
    # 列が一覧の見えている所の外なら（窓の中身が 150% のまま開いて一覧が狭いときなど。08 §6）、一覧を横に動かして見せてから押す（LVM_SCROLL）
    $rect = Get-Rect $List
    if ($found[0].CenterX -gt ($rect.Right - 20) -or $found[0].CenterX -lt ($rect.Left + 5)) {
        $dx = $found[0].CenterX - [int](($rect.Left + $rect.Right) / 2)
        [void][MdxAppCheck.Win32]::SendMessageW([IntPtr]$List, 0x1014, [IntPtr]$dx, [IntPtr]::Zero)
        Start-Sleep -Milliseconds 200
        $h = Get-ColumnHeaders $List
        $found = @($h.Columns | Where-Object { $_.Name -eq $Column })
    }
    Send-ClickAtScreen -Handle $h.Handle -X $found[0].CenterX -Y $found[0].CenterY
}

function Open-Address {
    <#
    .SYNOPSIS
        アドレスバーにパスを入れて Enter で移る（パンくずの空いた所のクリックで入力に切り替え、WM_SETTEXT で入れ、Enter をメッセージで送る）。
        フォルダを出し終えるまで待つ（Debug のログの「フォルダを表示した: パス」か、題）。
    #>
    param($Session, [string]$Path, [switch]$NoWait)
    $s = $Session
    $ui = Get-Ui $s
    $skip = @(Get-LogLines $s).Count
    # 入力欄は、初めて入力に切り替えるまで窓がない（WinForms は隠れた部品の窓を作らない）。パンくずの最後の階層より右の空いた所を押す
    # （右端は ToolStrip のはみ出しのボタンの場所なので避ける）
    $ui = Start-AddressEdit $s
    Set-ControlText -Handle $ui.Address -Text $Path
    Send-PostedKey -Handle $ui.Address -Key Enter
    if ($NoWait) { return }
    Wait-Shown -Session $s -Path $Path -Skip $skip
}

function Wait-Shown {
    # フォルダ（zip の中も）を出し終えるまで待つ（Debug のログの「フォルダを表示した: パス、」。zip の中は題で待つ）
    param($Session, [string]$Path, [int]$Skip, [int]$TimeoutMs = 8000)
    $name = Get-FolderTitle $Path
    if ($Path -match '\.zip(\\|$)') {
        [void](Wait-Until -TimeoutMs $TimeoutMs -Message "題が「$name」" -Condition { (Get-Title $Session).StartsWith($name + ' - ') })
        Start-Sleep -Milliseconds 300
        return
    }
    [void](Wait-LogLine -Session $Session -Pattern ("フォルダを表示した: " + $Path.TrimEnd('\') + "、") -Skip $Skip -TimeoutMs $TimeoutMs)
    [void](Wait-Until -TimeoutMs 3000 -Message "題が「$name」" -Condition { (Get-Title $Session).StartsWith($name + ' - ') })
}

function Wait-ListNames {
    param($List, [string[]]$Expected, [int]$TimeoutMs = 5000, [switch]$Contains)
    try {
        return Wait-Until -TimeoutMs $TimeoutMs -Message '一覧の項目' -Condition {
            $names = @(Get-ItemNames $List)
            if ($Contains) {
                foreach ($e in $Expected) { if ($names -notcontains $e) { return $null } }
                return ,$names
            }
            if (($names -join '|') -ceq ($Expected -join '|')) { return ,$names }
            return $null
        }
    } catch {
        throw "一覧の項目が期待と違う: 期待「$($Expected -join '、')」、実際「$((@(Get-ItemNames $List)) -join '、')」"
    }
}

function Set-SearchText {
    param($Session, [string]$Text)
    $ui = Get-Ui $Session
    Set-ControlText -Handle $ui.Search -Text $Text
}

function Wait-Results {
    # 検索結果が出るまで待つ（ステータスバーの「n / m 件」）。Contains の名前がすべて一覧に出るまで待つ
    param($Session, [int]$Pane = 1, [string[]]$Contains = @(), [int]$TimeoutMs = 8000)
    $list = Get-List $Session $Pane
    return Wait-Until -TimeoutMs $TimeoutMs -Message "検索結果（$($Contains -join '、')）" -Condition {
        $names = @(Get-ItemNames $list)
        foreach ($c in $Contains) { if ($names -notcontains $c) { return $null } }
        if ((Get-CountText $Session) -notmatch ' / .*件') { return $null }
        return ,$names
    }
}

function Open-DropDown {
    <#
    .SYNOPSIS
        ToolStrip のドロップダウン（ペイン・プレビューの位置・パンくずの ▸）を MSAA の既定の動作で開き、出た一覧の窓（題が空の WindowsForms10.Window.20808）を返す。
    #>
    param($Session, $Strip, [string]$Name)
    $before = @(Get-AppWindow -Session $Session -Class '*Window.20808*' | ForEach-Object { $_.Handle })
    Invoke-AccChild $Strip $Name
    return Wait-Until -Message "「$Name」の一覧" -Condition {
        $now = @(Get-AppWindow -Session $Session -Class '*Window.20808*' | Where-Object { $before -notcontains $_.Handle -or $true })
        $menus = @($now | Where-Object { $_.Title -eq '' -and (@(Get-MsaaChildren $_.Handle 5).Count -gt 0) })
        if ($menus.Count -gt 0) { $menus[-1] } else { $null }
    }
}

function Close-DropDown($Session, $Menu) {
    if ($null -eq $Menu) { return }
    if ([MdxAppCheck.Win32]::IsWindowVisible([IntPtr]$Menu.Handle)) { Send-PostedKey -Handle $Menu.Handle -Key Esc }
    Start-Sleep -Milliseconds 150
}

function Get-PopupMenus($Session) { return @(Get-AppWindow -Session $Session -Class '#32768') }

function Close-PopupMenus($Session) {
    # Win32 のポップアップのメニューを閉じる（メニューの窓へ Esc をメッセージで送る。閉じなければ本物の Esc）
    for ($i = 0; $i -lt 4; $i++) {
        $menus = @(Get-PopupMenus $Session)
        if ($menus.Count -eq 0) { return }
        Send-PostedKey -Handle $menus[-1].Handle -Key Esc
        Start-Sleep -Milliseconds 200
    }
    if (@(Get-PopupMenus $Session).Count -gt 0) {
        Set-AppForeground -Session $Session
        Send-Keys -Session $Session -Keys 'Esc', 'Esc', 'Esc'
    }
}

function Open-RowFolder($Session, [string]$Name) {
    # 一覧の行（フォルダ・zip）を選び、Enter のメッセージで中へ入る（アドレスバーを使わない）。題がその名前になるまで待つ
    $list = Get-List $Session
    Select-Row -Session $Session -List $list -Name $Name
    Send-PostedKey -Handle $list -Key Enter
    [void](Wait-Until -TimeoutMs 8000 -Message "題が「$Name」" -Condition { (Get-Title $Session).StartsWith($Name + ' - ') })
    Start-Sleep -Milliseconds 300
}

function Invoke-PopupItem {
    <#
    .SYNOPSIS
        Win32 のポップアップのメニュー（右クリックのメニュー）の項目を、メッセージのキー（↓ と Enter）で選ぶ（本物のマウス・キーを使わない。前面でなくても効く）。
        ↓ を送るたびに、反転している項目（MenuEntry.Hilited）を読み、目当ての項目が反転したときだけ Enter を送る（違う項目を実行しない）。
        Text は、ニーモニックの & とタブより後ろ（キーの表示）を除いた文字。項目がない・淡い・選べなかったときは、メニューを閉じて止める。
    #>
    param($Session, $Menu, [string]$Text)
    $plain = { param($e) (($e.Text -replace '\t.*$', '') -replace '&', '') }
    $items = @(Get-PopupMenuItems $Menu.Handle)
    $target = @($items | Where-Object { (& $plain $_) -eq $Text })
    if ($target.Count -eq 0) {
        $names = ($items | Where-Object { $_.Text } | ForEach-Object { & $plain $_ }) -join '、'
        Close-PopupMenus $Session
        throw "メニューに「$Text」がない（$names）"
    }
    if ($target[0].Grayed) { Close-PopupMenus $Session; throw "メニューの「$Text」が選べない（淡い）" }
    for ($i = 0; $i -le ($items.Count + 1); $i++) {
        $now = @(Get-PopupMenuItems $Menu.Handle | Where-Object { $_.Hilited })
        if ($now.Count -gt 0 -and $now[0].Index -eq $target[0].Index) {
            Send-PostedKey -Handle $Menu.Handle -Key Enter
            return
        }
        Send-PostedKey -Handle $Menu.Handle -Key Down
        Start-Sleep -Milliseconds 80
    }
    Close-PopupMenus $Session
    throw "メニューの「$Text」を、キーで選べなかった"
}

#endregion

#region 確認用のファイル

$script:Utf8 = New-Object Text.UTF8Encoding($false)

function Write-TextFile([string]$Path, [string]$Text, [datetime]$Time) {
    [void][IO.Directory]::CreateDirectory((Split-Path $Path))
    [IO.File]::WriteAllText($Path, $Text, $script:Utf8)
    if ($Time) { [IO.File]::SetLastWriteTime($Path, $Time) }
}

function New-Fixture($ws) {
    <#
    .SYNOPSIS
        確認用のファイルを作る（すべて files の中）。a・b・c（c に a と同じ名前のファイル）、many（60 個）、sort（更新日時と大きさを決めたもの）、
        nest\deep\inner（外からの名前の変更・削除）、arch.zip（中にフォルダ）、隠しファイル。
    #>
    $f = $ws.FilesDir
    $base = Get-Date '2026-01-01 09:00'
    Write-TextFile (Join-Path $f 'README.md') "# 確認用`r`n`r`n見本の本文。`r`n" $base
    Write-TextFile (Join-Path $f 'alpha.md') "# alpha`r`n`r`nアルファの本文に marker-alpha がある。`r`n" $base.AddDays(1)
    Write-TextFile (Join-Path $f 'beta.txt') "beta`r`n" $base.AddDays(2)
    Write-TextFile (Join-Path $f 'gamma.md') "# gamma`r`n`r`nガンマの本文。`r`n" $base.AddDays(3)
    Write-TextFile (Join-Path $f 'a\a-note.md') "# a-note`r`n`r`nペイン 1 の文書。`r`n" $base
    Write-TextFile (Join-Path $f 'a\a-data.txt') "a-data`r`n" $base
    Write-TextFile (Join-Path $f 'a\shared.md') "# shared (a)`r`n`r`nA の版。`r`n" $base
    Write-TextFile (Join-Path $f 'b\b-note.md') "# b-note`r`n`r`nペイン 2 の文書。`r`n" $base
    Write-TextFile (Join-Path $f 'b\b-data.txt') "b-data`r`n" $base
    [void][IO.Directory]::CreateDirectory((Join-Path $f 'b\b-sub'))
    Write-TextFile (Join-Path $f 'c\c-note.md') "# c-note`r`n`r`nペイン 3 の文書。`r`n" $base
    Write-TextFile (Join-Path $f 'c\shared.md') "# shared (c)`r`n`r`nC の版。中身が違う。`r`n" $base
    for ($i = 1; $i -le 60; $i++) {
        Write-TextFile (Join-Path $f ('many\item-{0:D3}.txt' -f $i)) ("item $i`r`n") $base.AddMinutes($i)
    }
    # 並べ替え: 名前の順 apple < banana < cherry、更新日時の順 banana（新）> cherry > apple（古）、大きさ cherry > apple > banana
    Write-TextFile (Join-Path $f 'sort\apple.md') ('a' * 500) (Get-Date '2025-01-01 10:00')
    Write-TextFile (Join-Path $f 'sort\banana.md') ('b' * 10) (Get-Date '2026-06-01 10:00')
    Write-TextFile (Join-Path $f 'sort\cherry.md') ('c' * 5000) (Get-Date '2025-06-01 10:00')
    Write-TextFile (Join-Path $f 'nest\deep\inner\inner.md') "# inner`r`n" $base
    Write-TextFile (Join-Path $f 'nest\keep.md') "# keep`r`n" $base
    Write-TextFile (Join-Path $f 'hide\visible.md') "# visible`r`n" $base
    Write-TextFile (Join-Path $f 'hide\secret.md') "# secret`r`n" $base
    $secret = Get-Item -LiteralPath (Join-Path $f 'hide\secret.md')
    $secret.Attributes = $secret.Attributes -bor [IO.FileAttributes]::Hidden
    # zip（中にフォルダ docs・src と、根に top.md）
    Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
    $zipSource = Join-Path $ws.WorkDir 'zip-source'
    Write-TextFile (Join-Path $zipSource 'top.md') "# top`r`n`r`nzip の根の文書。`r`n" $base
    Write-TextFile (Join-Path $zipSource 'docs\zip-readme.md') "# zip-readme`r`n`r`nzip の中の文書。`r`n" $base
    Write-TextFile (Join-Path $zipSource 'docs\zip-guide.md') "# zip-guide`r`n" $base
    Write-TextFile (Join-Path $zipSource 'src\main.txt') "main`r`n" $base
    [IO.Compression.ZipFile]::CreateFromDirectory($zipSource, (Join-Path $f 'arch.zip'))
    Remove-Item -LiteralPath $zipSource -Recurse -Force
}

function Get-FixturePath($ws, [string]$Relative) { return (Join-Path $ws.FilesDir $Relative) }

#endregion

#region 組（起動のまとまり）

$script:GroupName = ''

function Invoke-Group {
    <#
    .SYNOPSIS
        確認用のフォルダを作り、アプリを起動して Phases を順に走らせる（起動ごとに 1 つ。同じ確認用のフォルダ・保存先で起動し直す）。
        Ids のうち走らなかったもの（起動の失敗など）は Fail にする。
    #>
    param(
        [Parameter(Mandatory)][string]$Name,
        [Parameter(Mandatory)][string[]]$Ids,
        [Parameter(Mandatory)][scriptblock[]]$Phases,
        [hashtable]$Settings = @{},
        [switch]$Index,
        [scriptblock]$Prepare,
        [string[]]$PhaseArguments
    )
    $wanted = @($Ids | Where-Object { Test-Selected $_ })
    if ($wanted.Count -eq 0) { return }
    $script:GroupName = $Name
    Write-Host ''
    Write-Host "=== $Name（$($wanted -join '・')）" -ForegroundColor Cyan
    $groupWatch = [Diagnostics.Stopwatch]::StartNew()
    $ws = $null
    $failure = $null
    try {
        $ws = New-AppCheckWorkspace
        New-Fixture $ws
        Set-WorkspaceSetting -Workspace $ws -Name General -Value @{ LogLevel = 'Debug' }
        if ($Index) {
            Set-WorkspaceSetting -Workspace $ws -Name Indexing -Value @{ Roots = @(@{ Path = $ws.FilesDir; Kind = 'Folder' }); DisabledPresets = @('profile.temp') }
        }
        foreach ($key in $Settings.Keys) { Set-WorkspaceSetting -Workspace $ws -Name $key -Value $Settings[$key] }
        if ($Prepare) { & $Prepare $ws }
        $script:GroupState = @{ Workspace = $ws }
        for ($i = 0; $i -lt $Phases.Count; $i++) {
            $phase = $Phases[$i]
            $arguments = @($ws.FilesDir)
            if ($PhaseArguments -and $i -lt $PhaseArguments.Count) {
                $arguments = @(switch ($PhaseArguments[$i]) { '' { } '<files>' { $ws.FilesDir } default { Join-Path $ws.FilesDir $_ } })
            }
            $script:PhaseError = $null
            $run = Invoke-AppCheck -Workspace $ws -ExePath $ExePath -Arguments $arguments -Body {
                param($s)
                # 確かめの失敗は Invoke-Step が受ける。ここで受けるのは準備の失敗（後始末の結果を残すため、投げずに覚える）
                $script:AppPid = $s.Pid
                try {
                    [void](Wait-AppLog -Session $s -Pattern 'プレビューの WebView2 を用意した' -TimeoutSec 30)
                    if ($Index) { [void](Wait-AppLog -Session $s -Pattern '索引の起動の流れを終えた' -TimeoutSec 60) }
                    Start-Sleep -Milliseconds 500
                    & $phase $s $ws
                } catch {
                    $script:PhaseError = "$($_.Exception.Message)（行 $($_.InvocationInfo.ScriptLineNumber)）"
                }
            }
            $script:RealData.Add([pscustomobject]@{ Group = $Name; Phase = $i + 1; RealDataUnchanged = $run.Stop.RealDataUnchanged; Changes = @($run.Stop.RealDataChanges) })
            if ($run.Stop.RealDataUnchanged -eq $false) {
                throw "本物の保存先が変わった（RealDataUnchanged = False）。止める: $(@($run.Stop.RealDataChanges) -join '、')"
            }
            if ($script:PhaseError) { throw "起動 $($i + 1) の準備で失敗: $($script:PhaseError)" }
        }
    } catch {
        $failure = $_.Exception.Message
        Write-Host "組 $Name が途中で止まった: $failure" -ForegroundColor Red
        if ($failure -like '*RealDataUnchanged = False*') { $script:StopAll = $true }
    } finally {
        foreach ($id in $wanted) {
            if (-not (Test-Recorded $id)) {
                Add-Result -Id $id -What '（走らなかった）' -Result 'Fail' -Detail ("組 $Name が途中で止まった: " + $(if ($failure) { $failure } else { '確かめが呼ばれなかった' })) -Group $Name
            }
        }
        if ($ws) {
            # 失敗があった組は、調べられるように確認用のフォルダ（画像・ログ）を残す
            $failed = @($script:Results | Where-Object { $_.Group -eq $Name -and $_.Result -eq 'Fail' }).Count -gt 0
            if ($KeepWorkDir -or $failed) {
                Write-Host "確認用のフォルダを残した: $($ws.WorkDir)"
            } else {
                Remove-Workspace $ws
            }
        }
        Write-Host ('組 {0}: {1:N0} 秒' -f $Name, $groupWatch.Elapsed.TotalSeconds)
    }
}

function Remove-Workspace($ws) {
    # 一時フォルダの直下の mdx-check-* で、New-AppCheckWorkspace の印があるものだけを消す（WebView2 が少し遅れて手放すので、何度か試す）
    $full = [IO.Path]::GetFullPath($ws.WorkDir).TrimEnd('\')
    $temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
    if ((Split-Path $full) -ne $temp -or -not (Split-Path $full -Leaf).StartsWith('mdx-check-') -or -not (Test-Path -LiteralPath (Join-Path $full '.appcheck-workspace'))) {
        Write-Warning "確認用のフォルダではないので消さない: $full"
        return
    }
    for ($i = 0; $i -lt 20 -and (Test-Path -LiteralPath $full); $i++) {
        Remove-Item -LiteralPath $full -Recurse -Force -ErrorAction SilentlyContinue
        if (Test-Path -LiteralPath $full) { Start-Sleep -Milliseconds 500 }
    }
    if (Test-Path -LiteralPath $full) { Write-Warning "確認用のフォルダを消せなかった: $full" }
}

$script:StopAll = $false

#endregion

#region 確かめ: 起動と一覧（BASE）

$script:TopNames = @('a', 'b', 'c', 'hide', 'many', 'nest', 'sort', 'alpha.md', 'arch.zip', 'beta.txt', 'gamma.md', 'README.md')

function Invoke-BaseGroup {
    Invoke-Group -Name 'BASE' -Ids @('BASE-01', 'BASE-02') -Phases @({
        param($s, $ws)
        Invoke-Step -Session $s -Id 'BASE-01' -Item '最優先 / #94 の 1' -What '起動して窓が出て、フォルダの一覧が出て、ログに ERROR がない' -Body {
            $title = Get-Title $s
            Assert-True ($title -like 'files - MarkdownExplorer *') "題が「$title」"
            $list = Get-List $s 1
            [void](Wait-ListNames -List $list -Expected $script:TopNames)
            $errors = @(Get-ErrorLines $s)
            Assert-True ($errors.Count -eq 0) ("ログに ERROR: " + ($errors -join ' / '))
            [void](Save-Shot -Name 'window')
            "題「$title」、$(@(Get-ItemNames $list).Count) 項目、ERROR なし"
        }
        Invoke-Step -Session $s -Id 'BASE-02' -Item '#94 の 1' -What '一覧の列・行の高さ・アイコン（画像）・ステータスバーの件数' -Body {
            $list = Get-List $s 1
            $h = Get-ColumnHeaders $list
            $names = @($h.Columns | ForEach-Object { $_.Name })
            Assert-Equal @('名前', '更新日時', '種類', 'サイズ') $names '列の見出し'
            $items = @(Get-Items $list)
            $heights = @($items | ForEach-Object { $_.Height } | Sort-Object -Unique)
            Assert-True ($heights.Count -eq 1) "行の高さがそろわない: $($heights -join ', ')"
            $dpi = Get-WindowDpi $list
            $logical = [math]::Round($heights[0] * 96 / $dpi, 1)
            Assert-True ($logical -ge 20 -and $logical -le 26) "行の高さ $($heights[0]) px（96 DPI で $logical）が 20〜26 の外"
            $count = Get-CountText $s
            Assert-Equal '12 個の項目' $count 'ステータスバーの件数'
            [void](Save-Shot -Name 'list' -Handle $list)
            "列 $($names -join '・')、行の高さ $($heights[0]) px（DPI $dpi、96 DPI で $logical）、$count"
        }
    })
}

#endregion

#region 確かめ: 移動・F5・名前の変更・打って飛ぶ・外からの変更（NAV）

function Invoke-NavGroup {
    Invoke-Group -Name 'NAV' -Ids @('NAV-01', 'NAV-02', 'NAV-03', 'NAV-04', 'NAV-05', 'NAV-06', 'NAV-07', 'NAV-08', 'NAV-09', 'NAV-10', 'NAV-11') -Phases @({
        param($s, $ws)
        $files = $ws.FilesDir
        Invoke-Step -Session $s -Id 'NAV-01' -Item '#94 の 2' -What 'フォルダへ移る（一覧の Enter）' -Body {
            $list = Get-List $s 1
            [void](Wait-ListNames -List $list -Expected $script:TopNames)
            $skip = @(Get-LogLines $s).Count
            Select-Row -Session $s -List $list -Name 'a'
            Send-PostedKey -Handle $list -Key Enter
            Wait-Shown -Session $s -Path (Join-Path $files 'a') -Skip $skip
            [void](Wait-ListNames -List (Get-List $s 1) -Expected @('a-data.txt', 'a-note.md', 'shared.md'))
            $nav = Get-NavState $s
            Assert-True ($nav.Back -and -not $nav.Forward) "戻る・進む: $($nav.Back)・$($nav.Forward)"
            $crumbs = @(Get-CrumbNames $s)
            Assert-Equal 'a' $crumbs[-1] 'パンくずの最後'
            "題「$(Get-Title $s)」、パンくず …$($crumbs[-2]) > $($crumbs[-1])"
        }
        Invoke-Step -Session $s -Id 'NAV-02' -Item '#94 の 2' -What '戻る（来たフォルダを選んでいる）' -Body {
            $skip = @(Get-LogLines $s).Count
            Invoke-AccChild (Get-Ui $s).Nav '戻る'
            Wait-Shown -Session $s -Path $files -Skip $skip
            $list = Get-List $s 1
            [void](Wait-Until -Message '「a」を選ぶ' -Condition { @(Get-SelectedNames $list) -contains 'a' })
            $nav = Get-NavState $s
            Assert-True ((-not $nav.Back) -and $nav.Forward) "戻る・進む: $($nav.Back)・$($nav.Forward)"
            "選択「$((Get-SelectedNames $list) -join '、')」"
        }
        Invoke-Step -Session $s -Id 'NAV-03' -Item '#94 の 2' -What '進む' -Body {
            $skip = @(Get-LogLines $s).Count
            Invoke-AccChild (Get-Ui $s).Nav '進む'
            Wait-Shown -Session $s -Path (Join-Path $files 'a') -Skip $skip
            $nav = Get-NavState $s
            Assert-True ($nav.Back -and -not $nav.Forward) "戻る・進む: $($nav.Back)・$($nav.Forward)"
            "題「$(Get-Title $s)」"
        }
        Invoke-Step -Session $s -Id 'NAV-04' -Item '#94 の 2' -What '上へ（来た道のフォルダを選ぶ）' -Body {
            Open-Address -Session $s -Path (Join-Path $files 'nest\deep\inner')
            $skip = @(Get-LogLines $s).Count
            Invoke-AccChild (Get-Ui $s).Nav '上へ'
            Wait-Shown -Session $s -Path (Join-Path $files 'nest\deep') -Skip $skip
            $list = Get-List $s 1
            [void](Wait-Until -Message '「inner」を選ぶ' -Condition { @(Get-SelectedNames $list) -contains 'inner' })
            $skip = @(Get-LogLines $s).Count
            Invoke-AccChild (Get-Ui $s).Nav '上へ'
            Wait-Shown -Session $s -Path (Join-Path $files 'nest') -Skip $skip
            [void](Wait-Until -Message '「deep」を選ぶ' -Condition { @(Get-SelectedNames (Get-List $s 1)) -contains 'deep' })
            'inner → deep（inner を選ぶ）→ nest（deep を選ぶ）'
        }
        Invoke-Step -Session $s -Id 'NAV-05' -Item '最優先 / #94 の 2' -What 'F5 の後も選択と一番上の行が残る' -Body {
            Open-Address -Session $s -Path (Join-Path $files 'many')
            $list = Get-List $s 1
            Select-Row -Session $s -List $list -Name 'item-045.txt'
            $before = Get-ListViewInfo -Handle $list
            Assert-True ($before.TopIndex -gt 0) "一番上の行が 0（スクロールしていない）"
            $skip = @(Get-LogLines $s).Count
            Send-PostedKey -Handle $list -Key F5
            [void](Wait-LogLine -Session $s -Pattern ('フォルダを表示した: ' + (Join-Path $files 'many') + '、') -Skip $skip)
            Start-Sleep -Milliseconds 300
            $after = Get-ListViewInfo -Handle $list
            Assert-Equal @('item-045.txt') @(Get-SelectedNames $list) 'F5 の後の選択'
            Assert-Equal $before.TopIndex $after.TopIndex 'F5 の後の一番上の行'
            "選択 item-045.txt、一番上の行 $($before.TopIndex) → $($after.TopIndex)"
        }
        Invoke-Step -Session $s -Id 'NAV-09' -Item '最優先 / #94 の 11' -What 'フォルダの一覧で文字を打って項目へ飛ぶ' -Body {
            if (-not (Get-Title $s).StartsWith('many - ')) { Open-Address -Session $s -Path (Join-Path $files 'many') }
            $list = Get-List $s 1
            Select-Row -Session $s -List $list -Name 'item-001.txt'
            Start-Sleep -Milliseconds 1200
            Send-PostedChars -Handle ([IntPtr]$list) -Text 'item-03'
            [void](Wait-Until -Message '打った「item-03」の項目を選ぶ' -Condition { (@(Get-SelectedNames $list) -join '|') -eq 'item-030.txt' })
            Start-Sleep -Milliseconds 1200
            Send-PostedChars -Handle ([IntPtr]$list) -Text 'item-012'
            [void](Wait-Until -Message '打った「item-012」の項目を選ぶ' -Condition { (@(Get-SelectedNames $list) -join '|') -eq 'item-012.txt' })
            'item-03 → item-030.txt、間をあけて item-012 → item-012.txt'
        }
        Invoke-Step -Session $s -Id 'NAV-06' -Item '#94 の 2' -What 'Ctrl+H で隠しファイルの表示が替わる（本物のキー）' -Body {
            Open-Address -Session $s -Path (Join-Path $files 'hide')
            $list = Get-List $s 1
            [void](Wait-ListNames -List $list -Expected @('visible.md'))
            Set-AppForeground -Session $s
            Send-Keys -Session $s -Keys 'Ctrl+H'
            [void](Wait-ListNames -List $list -Expected @('secret.md', 'visible.md'))
            Set-AppForeground -Session $s
            Send-Keys -Session $s -Keys 'Ctrl+H'
            [void](Wait-ListNames -List $list -Expected @('visible.md'))
            'visible.md → secret.md も出る → 戻る'
        }
        Invoke-Step -Session $s -Id 'NAV-07' -Item '最優先 / #94 の 7' -What 'F2 で名前を変えた後、その項目を選んでいる' -Body {
            Open-Address -Session $s -Path (Join-Path $files 'b')
            $list = Get-List $s 1
            Select-Row -Session $s -List $list -Name 'b-data.txt'
            Send-PostedKey -Handle $list -Key F2
            $edit = Wait-Until -Message '名前の欄' -Condition { @(Find-ChildWindow -Parent ([IntPtr]$list) -Class 'Edit' -VisibleOnly) | Select-Object -First 1 }
            Set-ControlText -Handle $edit.Handle -Text 'b-renamed.txt'
            Send-PostedKey -Handle $edit.Handle -Key Enter
            [void](Wait-Until -Message 'ディスクの名前が変わる' -Condition { Test-Path -LiteralPath (Join-Path $files 'b\b-renamed.txt') })
            [void](Wait-Until -Message '新しい名前を選ぶ' -Condition { (@(Get-SelectedNames $list) -join '|') -eq 'b-renamed.txt' })
            Assert-True (-not (Test-Path -LiteralPath (Join-Path $files 'b\b-data.txt'))) '前の名前のファイルが残っている'
            "選択「$((Get-SelectedNames $list) -join '、')」"
        }
        Invoke-Step -Session $s -Id 'NAV-08' -Item '#94 の 7' -What '選んでいる項目の名前のクリックで名前の変更が始まる（Esc でやめる）' -Body {
            $list = Get-List $s 1
            # 直前の名前の変更の後の自動の読み直しで一覧の中身が替わると、待っていたクリックは取り消される（正しい動き）ので、落ち着くのを待ち、やり直す
            Start-Sleep -Milliseconds 1500
            $edit = $null
            for ($try = 1; $try -le 3 -and $null -eq $edit; $try++) {
                Select-Row -Session $s -List $list -Name 'b-note.md'
                Start-Sleep -Milliseconds 800
                $item = @(Get-Items $list | Where-Object { $_.Name -eq 'b-note.md' })[0]
                # 名前の文字の上（アイコンの右）を押す
                $c = ConvertTo-Client $list ($item.Left + [int](30 * (Get-WindowDpi $list) / 96)) $item.CenterY
                Send-PostedClick -Handle ([IntPtr]$list) -X $c[0] -Y $c[1]
                try {
                    $edit = Wait-Until -TimeoutMs 2500 -Message '名前の欄（クリックから）' -Condition { @(Find-ChildWindow -Parent ([IntPtr]$list) -Class 'Edit' -VisibleOnly) | Select-Object -First 1 }
                } catch { if ($try -eq 3) { throw } }
            }
            $text = Get-ControlText -Handle $edit.Handle
            Send-PostedKey -Handle $edit.Handle -Key Esc
            [void](Wait-Until -Message '名前の欄が閉じる' -Condition { @(Find-ChildWindow -Parent ([IntPtr]$list) -Class 'Edit' -VisibleOnly).Count -eq 0 })
            Assert-True (Test-Path -LiteralPath (Join-Path $files 'b\b-note.md')) 'Esc でやめたのに名前が変わった'
            "名前の欄に「$text」（$try 回目）、Esc で閉じた"
        }
        Invoke-Step -Session $s -Id 'NAV-10' -Item '#94 の 3' -What '外からファイルを足す・消すと一覧が自動で替わる' -Body {
            $list = Get-List $s 1
            $path = Join-Path $files 'b\b-external.md'
            Write-TextFile $path "# external`r`n"
            [void](Wait-ListNames -List $list -Expected @('b-external.md') -Contains -TimeoutMs 6000)
            Remove-Item -LiteralPath $path
            [void](Wait-Until -TimeoutMs 6000 -Message '消したファイルが一覧から消える' -Condition { @(Get-ItemNames $list) -notcontains 'b-external.md' })
            "足す → 出る、消す → 消える（$((Get-ItemNames $list) -join '、')）"
        }
        Invoke-Step -Session $s -Id 'NAV-11' -Item '#94 の 7' -What '右クリックのメニューが出る' -Body {
            $list = Get-List $s 1
            Select-Row -Session $s -List $list -Name 'b-note.md'
            Select-Row -Session $s -List $list -Name 'b-note.md' -Button Right
            $menu = Wait-Until -Message '右クリックのメニュー' -Condition { @(Get-PopupMenus $s) | Select-Object -First 1 }
            Start-Sleep -Milliseconds 300
            $entries = @(Get-PopupMenuItems $menu | ForEach-Object { ($_.Text -split "`t")[0] } | Where-Object { $_ })
            [void](Save-Shot -Name 'menu')
            Close-PopupMenus $s
            foreach ($expected in @('ビューワで開く', 'コピー', '削除', '名前の変更', 'パスのコピー')) {
                Assert-True (@($entries | Where-Object { $_ -like "$expected*" }).Count -gt 0) "メニューに「$expected」がない（$($entries -join '、')）"
            }
            "項目 $($entries.Count) 個: $(($entries | Select-Object -First 8) -join '、')…"
        }
    })
}

#endregion

#region 確かめ: 列の見出しでの並べ替え（SORT）

function Invoke-SortGroup {
    Invoke-Group -Name 'SORT' -Ids @('SORT-01', 'SORT-02', 'SORT-03') -PhaseArguments @('sort') -Phases @({
        param($s, $ws)
        $folder = Join-Path $ws.FilesDir 'sort'
        Invoke-Step -Session $s -Id 'SORT-01' -Item '最優先 / #94 の 2' -What '列の見出しのクリックで並べ替え（名前・更新日時、昇順・降順）と矢印（画像）' -Body {
            $list = Get-List $s 1
            [void](Wait-ListNames -List $list -Expected @('apple.md', 'banana.md', 'cherry.md'))
            [void](Save-Shot -Name '0-name-asc' -Handle (Get-ColumnHeaders $list).Handle)
            Assert-SortArrow $list '名前' 'up'
            Click-Header $list '名前'
            [void](Wait-ListNames -List $list -Expected @('cherry.md', 'banana.md', 'apple.md'))
            [void](Save-Shot -Name '1-name-desc' -Handle (Get-ColumnHeaders $list).Handle)
            Assert-SortArrow $list '名前' 'down'
            Click-Header $list '更新日時'
            [void](Wait-ListNames -List $list -Expected @('banana.md', 'cherry.md', 'apple.md'))
            [void](Save-Shot -Name '2-modified-desc' -Handle (Get-ColumnHeaders $list).Handle)
            Assert-SortArrow $list '更新日時' 'down'
            Click-Header $list '更新日時'
            [void](Wait-ListNames -List $list -Expected @('apple.md', 'cherry.md', 'banana.md'))
            [void](Save-Shot -Name '3-modified-asc' -Handle (Get-ColumnHeaders $list).Handle)
            Assert-SortArrow $list '更新日時' 'up'
            Click-Header $list 'サイズ'
            [void](Wait-ListNames -List $list -Expected @('banana.md', 'apple.md', 'cherry.md'))
            Assert-SortArrow $list 'サイズ' 'up'
            '名前↑（矢印 ^）→ 名前↓ cherry,banana,apple（v）→ 更新日時↓ banana,cherry,apple（v）→ 更新日時↑ apple,cherry,banana（^）→ サイズ↑ banana,apple,cherry（^）'
        }
        Invoke-Step -Session $s -Id 'SORT-02' -Item '最優先 / #94 の 14' -What '並べ替えたまま F5 でも順が残る' -Body {
            $list = Get-List $s 1
            Click-Header $list '更新日時'
            [void](Wait-ListNames -List $list -Expected @('banana.md', 'cherry.md', 'apple.md'))
            $skip = @(Get-LogLines $s).Count
            Send-PostedKey -Handle $list -Key F5
            [void](Wait-LogLine -Session $s -Pattern ('フォルダを表示した: ' + $folder + '、') -Skip $skip)
            Start-Sleep -Milliseconds 300
            Assert-Equal @('banana.md', 'cherry.md', 'apple.md') @(Get-ItemNames $list) 'F5 の後の順'
            '更新日時↓のまま F5: banana,cherry,apple'
        }
        Invoke-Step -Session $s -Id 'SORT-03' -Item '#94 の 14' -What '並べ替えたまま自動の読み直し（外からの追加）でも順が残る' -Body {
            $list = Get-List $s 1
            Write-TextFile (Join-Path $folder 'date-mid.md') 'mid' (Get-Date '2025-09-01 10:00')
            [void](Wait-ListNames -List $list -Expected @('banana.md', 'date-mid.md', 'cherry.md', 'apple.md') -TimeoutMs 6000)
            '更新日時↓に date-mid.md（2025-09）が banana と cherry の間に入った'
        }
    })
}

#endregion

#region 確かめ: 検索（SRCH）

function Wait-FullTextReady($s) {
    # 本文索引の取り込みが終わるまで待つ（Debug のログの「本文索引: 取り込んだ（…残り 0）」）
    # ログの「残り 0」は取り込みの途中の区切りでも出るので、ステータスバーの「本文索引を作成中」が消えたことも見る
    [void](Wait-Until -TimeoutMs 30000 -Message '本文索引の取り込み' -Condition {
        (@(Get-AppLog -Session $s | Where-Object { $_ -match '本文索引: 取り込んだ（.*残り 0）' }).Count -gt 0) -and -not ((@(Get-StatusTexts $s) -join ' ') -like '*本文索引を作成中*')
    })
}

function Get-ScopeText($s) {
    $ui = Get-Ui $s
    return (@(Get-MsaaChildren $ui.Options 10) | Where-Object { $_.Role -eq 46 } | Select-Object -First 1).Name
}

function Set-Scope($s, [string]$Name) {
    # 範囲のコンボボックスへ ↓／↑ をメッセージで送る（全体 → このフォルダ以下 → このフォルダ直下）
    $combo = @(Find-ChildWindow -Parent $s.MainWindow -Class '*COMBOBOX*' -VisibleOnly)[0].Handle
    $order = @('全体', 'このフォルダ以下', 'このフォルダ直下')
    for ($i = 0; $i -lt 4 -and (Get-ScopeText $s) -ne $Name; $i++) {
        $key = if ($order.IndexOf($Name) -gt $order.IndexOf((Get-ScopeText $s))) { 'Down' } else { 'Up' }
        Send-PostedKey -Handle $combo -Key $key
        Start-Sleep -Milliseconds 200
    }
    Assert-Equal $Name (Get-ScopeText $s) '検索の範囲'
}

function Invoke-SearchGroup {
    Invoke-Group -Name 'SRCH' -Index -Ids @('SRCH-01', 'SRCH-02', 'SRCH-03', 'SRCH-04', 'SRCH-05', 'SRCH-06', 'SRCH-07', 'SRCH-08', 'SRCH-09') -Phases @({
        param($s, $ws)
        $files = $ws.FilesDir
        Wait-FullTextReady $s
        Invoke-Step -Session $s -Id 'SRCH-01' -Item '最優先 / #94 の 4' -What '名前の検索の結果（場所の列・件数）' -Body {
            Set-SearchText -Session $s -Text 'gamma'
            $names = Wait-Results -Session $s -Contains @('gamma.md')
            $columns = @((Get-ColumnHeaders (Get-List $s 1)).Columns | ForEach-Object { $_.Name })
            Assert-True ($columns -contains '場所') "検索結果の列に「場所」がない（$($columns -join '・')）"
            [void](Save-Shot -Name 'results')
            "結果 $($names -join '、')、列 $($columns -join '・')、$(Get-CountText $s)"
        }
        Invoke-Step -Session $s -Id 'SRCH-02' -Item '#94 の 4' -What '本文の検索の結果と抜粋の列（抜粋の中身は画像）' -Body {
            Invoke-AccChild (Get-Ui $s).Modes '本文'
            Set-SearchText -Session $s -Text 'marker-alpha'
            $names = Wait-Results -Session $s -Contains @('alpha.md')
            $columns = @((Get-ColumnHeaders (Get-List $s 1)).Columns | ForEach-Object { $_.Name })
            Assert-True ($columns -contains '抜粋') "本文検索の結果の列に「抜粋」がない（$($columns -join '・')）"
            Start-Sleep -Milliseconds 800
            [void](Save-Shot -Name 'body')
            Invoke-AccChild (Get-Ui $s).Modes 'すべて'
            "結果 $($names -join '、')、列 $($columns -join '・')"
        }
        Invoke-Step -Session $s -Id 'SRCH-03' -Item '#94 の 4' -What '検索結果の並べ替え（名前の列）' -Body {
            Set-SearchText -Session $s -Text 'note'
            $list = Get-List $s 1
            [void](Wait-Results -Session $s -Contains @('a-note.md', 'b-note.md', 'c-note.md'))
            $asc = 'a-note.md,b-note.md,c-note.md'
            $desc = 'c-note.md,b-note.md,a-note.md'
            $notes = { (@(Get-ItemNames $list | Where-Object { $_ -match '^[abc]-note\.md$' }) -join ',') }
            $initial = & $notes
            $arrows0 = Get-SortArrows $list
            # 検索結果は一致の質の順で出る。名前の列を押すと名前の昇順、もう一度で降順（M1-85a）
            Click-Header $list '名前'
            [void](Wait-Until -Message '名前の昇順' -Condition { (& $notes) -eq $asc })
            Assert-SortArrow $list '名前' 'up'
            Click-Header $list '名前'
            [void](Wait-Until -Message '名前の降順' -Condition { (& $notes) -eq $desc })
            Assert-SortArrow $list '名前' 'down'
            "はじめ $initial（矢印 $(@($arrows0.Keys | Where-Object { $arrows0[$_] }).Count) 個）→ 名前↑ $asc（^）→ 名前↓ $desc（v）"
        }
        Invoke-Step -Session $s -Id 'SRCH-04' -Item '最優先 / #94 の 4' -What '検索ボックスの Esc でフォルダの一覧に戻る' -Body {
            $box = Focus-SearchBox $s
            Send-PostedKey -Handle $box -Key Esc
            [void](Wait-ListNames -List (Get-List $s 1) -Expected $script:TopNames)
            Assert-Equal '' (Get-SearchText $s) 'Esc の後の検索ボックス'
            "フォルダ表示に戻った（$(Get-CountText $s)）"
        }
        Invoke-Step -Session $s -Id 'SRCH-05' -Item '#94 の 4' -What '空の検索ボックスの ↓ で候補表示（よく使う・最近使った）、Esc で戻る' -Body {
            # 使った記録を作る（アドレスバーから移ったフォルダは数える）
            Open-Address -Session $s -Path (Join-Path $files 'c')
            Open-Address -Session $s -Path $files
            $box = Focus-SearchBox $s
            Send-PostedKey -Handle $box -Key Down
            $list = Get-List $s 1
            $names = Wait-Until -Message '候補表示' -Condition { $n = @(Get-ItemNames $list); if (($n -contains 'c') -and (Get-CountText $s) -match '^候補') { ,$n } else { $null } }
            [void](Save-Shot -Name 'candidates')
            $count = Get-CountText $s
            Send-PostedKey -Handle $box -Key Esc
            [void](Wait-ListNames -List $list -Expected $script:TopNames)
            "候補「$($names -join '、')」（$count）→ Esc でフォルダ表示"
        }
        Invoke-Step -Session $s -Id 'SRCH-06' -Item '最優先' -What '検索 → 結果のフォルダへ移る → 戻るで検索結果と入力が戻る → 進む' -Body {
            Set-SearchText -Session $s -Text 'b-sub'
            [void](Wait-Results -Session $s -Contains @('b-sub'))
            $list = Get-List $s 1
            Select-Row -Session $s -List $list -Name 'b-sub'
            $skip = @(Get-LogLines $s).Count
            Send-PostedKey -Handle $list -Key Enter
            Wait-Shown -Session $s -Path (Join-Path $files 'b\b-sub') -Skip $skip
            $afterOpen = Get-SearchText $s
            Invoke-AccChild (Get-Ui $s).Nav '戻る'
            [void](Wait-Results -Session $s -Contains @('b-sub'))
            Assert-Equal 'b-sub' (Get-SearchText $s) '戻った後の検索ボックス'
            $back = Get-Title $s
            $skip = @(Get-LogLines $s).Count
            Invoke-AccChild (Get-Ui $s).Nav '進む'
            Wait-Shown -Session $s -Path (Join-Path $files 'b\b-sub') -Skip $skip
            Invoke-AccChild (Get-Ui $s).Nav '戻る'
            [void](Wait-Results -Session $s -Contains @('b-sub'))
            Assert-Equal 'b-sub' (Get-SearchText $s) '2 度目に戻った後の検索ボックス'
            "移った後の検索ボックス「$afterOpen」、戻る → 結果と「b-sub」、題「$back」、進む → b-sub、戻る → 結果"
        }
        Invoke-Step -Session $s -Id 'SRCH-07' -Item '#94 の 10' -What '検索結果を出している間に表示中のフォルダの中身を変え、Esc で戻ると映っている' -Body {
            $box = Focus-SearchBox $s
            Send-PostedKey -Handle $box -Key Esc
            [void](Wait-Until -Message 'フォルダ表示' -Condition { (Get-CountText $s) -match '個の項目' })
            Open-Address -Session $s -Path (Join-Path $files 'b')
            Set-SearchText -Session $s -Text 'gamma'
            [void](Wait-Results -Session $s -Contains @('gamma.md'))
            Write-TextFile (Join-Path $files 'b\b-while-results.md') "# while`r`n"
            Start-Sleep -Milliseconds 1500
            $box = Focus-SearchBox $s
            Send-PostedKey -Handle $box -Key Esc
            [void](Wait-ListNames -List (Get-List $s 1) -Expected @('b-while-results.md') -Contains)
            "Esc の後の一覧: $((Get-ItemNames (Get-List $s 1)) -join '、')"
        }
        Invoke-Step -Session $s -Id 'SRCH-08' -Item '最優先 / #94 の 11' -What '検索結果の一覧で文字を打って項目へ飛ぶ' -Body {
            Set-SearchText -Session $s -Text 'note'
            [void](Wait-Results -Session $s -Contains @('a-note.md', 'b-note.md', 'c-note.md'))
            $list = Get-List $s 1
            Select-Row -Session $s -List $list -Name 'a-note.md'
            Start-Sleep -Milliseconds 1200
            Send-PostedChars -Handle ([IntPtr]$list) -Text 'c-n'
            [void](Wait-Until -Message '打った「c-n」の項目を選ぶ' -Condition { (@(Get-SelectedNames $list) -join '|') -eq 'c-note.md' })
            $box = Focus-SearchBox $s
            Send-PostedKey -Handle $box -Key Esc
            'a-note.md から「c-n」→ c-note.md'
        }
        Invoke-Step -Session $s -Id 'SRCH-09' -Item '#94 の 5・13' -What 'zip の中へ入る・出る、zip の中での検索（範囲「このフォルダ以下」）' -Body {
            Open-Address -Session $s -Path $files
            $list = Get-List $s 1
            Select-Row -Session $s -List $list -Name 'arch.zip'
            Send-PostedKey -Handle $list -Key Enter
            [void](Wait-Until -Message 'zip の中' -Condition { (Get-Title $s).StartsWith('arch.zip - ') })
            [void](Wait-ListNames -List $list -Expected @('docs', 'src', 'top.md'))
            Select-Row -Session $s -List $list -Name 'docs'
            Send-PostedKey -Handle $list -Key Enter
            [void](Wait-ListNames -List $list -Expected @('zip-guide.md', 'zip-readme.md'))
            Assert-True ((Get-Title $s).StartsWith('docs - ')) "題が「$(Get-Title $s)」"
            $crumbs = @(Get-CrumbNames $s)
            Assert-Equal 'files|arch.zip|docs' (($crumbs | Select-Object -Last 3) -join '|') 'zip の中のパンくず'
            Set-Scope $s 'このフォルダ以下'
            Invoke-AccChild (Get-Ui $s).Nav '上へ'
            [void](Wait-ListNames -List $list -Expected @('docs', 'src', 'top.md'))
            [void](Wait-Until -Message '来た道の docs を選ぶ' -Condition { @(Get-SelectedNames $list) -contains 'docs' })
            Set-SearchText -Session $s -Text 'zip-'
            [void](Wait-Results -Session $s -Contains @('zip-guide.md', 'zip-readme.md'))
            $results = @(Get-ItemNames $list)
            $box = Focus-SearchBox $s
            Send-PostedKey -Handle $box -Key Esc
            [void](Wait-ListNames -List $list -Expected @('docs', 'src', 'top.md'))
            Set-Scope $s '全体'
            Invoke-AccChild (Get-Ui $s).Nav '上へ'
            [void](Wait-ListNames -List $list -Expected $script:TopNames)
            [void](Wait-Until -Message '来た道の arch.zip を選ぶ' -Condition { @(Get-SelectedNames $list) -contains 'arch.zip' })
            "zip → docs（パンくず …$($crumbs[-3]) > $($crumbs[-2]) > $($crumbs[-1])）→ 上へ（docs を選ぶ）→ 検索「zip-」: $($results -join '、') → 上へ（arch.zip を選ぶ）"
        }
    })
}

#endregion

#region 確かめ: タブ（TAB）

function Invoke-TabGroup {
    Invoke-Group -Name 'TAB' -Index -Ids @('TAB-01', 'TAB-02', 'TAB-03', 'TAB-04', 'TAB-05') -Phases @({
        param($s, $ws)
        $files = $ws.FilesDir
        Invoke-Step -Session $s -Id 'TAB-01' -Item '#94 の 6' -What '新しいタブ（＋）が今のフォルダで開き、選ばれる' -Body {
            Open-Address -Session $s -Path (Join-Path $files 'a')
            Invoke-AccChild (Get-Ui $s).Tabs '新しいタブ'
            [void](Wait-Until -Message 'タブが 2 つ' -Condition { @(Get-Tabs $s).Count -eq 2 })
            Assert-Equal 1 (Get-SelectedTabIndex $s) '選んでいるタブ'
            [void](Wait-ListNames -List (Get-List $s 1) -Expected @('a-data.txt', 'a-note.md', 'shared.md'))
            $nav = Get-NavState $s
            "タブ $((@(Get-Tabs $s) | ForEach-Object { $_.Name }) -join '・')、新しいタブの戻る $($nav.Back)"
        }
        Invoke-Step -Session $s -Id 'TAB-02' -Item '最優先 / #94 の 6' -What 'タブの切り替えで、タブごとの履歴と検索の入力が残る' -Body {
            # タブ 2: c へ移り、検索「gamma」
            Open-Address -Session $s -Path (Join-Path $files 'c')
            Set-SearchText -Session $s -Text 'gamma'
            [void](Wait-Results -Session $s -Contains @('gamma.md'))
            # タブ 1: a のまま、検索は空
            Select-Tab $s 0
            [void](Wait-ListNames -List (Get-List $s 1) -Expected @('a-data.txt', 'a-note.md', 'shared.md'))
            Assert-Equal '' (Get-SearchText $s) 'タブ 1 の検索ボックス'
            Assert-True ((Get-Title $s).StartsWith('a - ')) "タブ 1 の題「$(Get-Title $s)」"
            $nav1 = Get-NavState $s
            # タブ 2 に戻ると、検索の入力と結果が戻り、戻るで c へ
            Select-Tab $s 1
            [void](Wait-Results -Session $s -Contains @('gamma.md'))
            Assert-Equal 'gamma' (Get-SearchText $s) 'タブ 2 の検索ボックス'
            Invoke-AccChild (Get-Ui $s).Nav '戻る'
            [void](Wait-ListNames -List (Get-List $s 1) -Expected @('c-note.md', 'shared.md'))
            Assert-Equal '' (Get-SearchText $s) 'タブ 2 で戻った後の検索ボックス'
            Invoke-AccChild (Get-Ui $s).Nav '戻る'
            [void](Wait-ListNames -List (Get-List $s 1) -Expected @('a-data.txt', 'a-note.md', 'shared.md'))
            Invoke-AccChild (Get-Ui $s).Nav '進む'
            [void](Wait-ListNames -List (Get-List $s 1) -Expected @('c-note.md', 'shared.md'))
            Invoke-AccChild (Get-Ui $s).Nav '進む'
            [void](Wait-Results -Session $s -Contains @('gamma.md'))
            "タブ 1: a・検索は空・戻る $($nav1.Back)。タブ 2: 結果と「gamma」→ 戻る c → 戻る a → 進む c → 進む 結果"
        }
        Invoke-Step -Session $s -Id 'TAB-03' -Item '最優先 / #94 の 6' -What 'タブの右クリックの「タブを複製」で、履歴と検索の入力が写る' -Body {
            $tabs = @(Get-Tabs $s)
            $ui = Get-Ui $s
            Send-ClickAtScreen -Handle $ui.Tabs -X $tabs[1].CenterX -Y $tabs[1].CenterY -Button Right
            $menu = Wait-Until -Message 'タブの右クリックのメニュー' -Condition { @(Get-AppWindow -Session $s -Class '*Window.20808*' | Where-Object { @(Get-MsaaChildren $_.Handle 10 | Where-Object { $_.Name -eq 'タブを複製' }).Count -gt 0 }) | Select-Object -First 1 }
            Invoke-AccChild $menu.Handle 'タブを複製'
            [void](Wait-Until -Message 'タブが 3 つ' -Condition { @(Get-Tabs $s).Count -eq 3 })
            $selected = Get-SelectedTabIndex $s
            Assert-Equal 2 $selected '複製の後に選んでいるタブ'
            [void](Wait-Results -Session $s -Contains @('gamma.md'))
            Assert-Equal 'gamma' (Get-SearchText $s) '複製したタブの検索ボックス'
            Invoke-AccChild (Get-Ui $s).Nav '戻る'
            [void](Wait-ListNames -List (Get-List $s 1) -Expected @('c-note.md', 'shared.md'))
            "複製したタブ（3 つ目）: 結果と「gamma」、戻るで c"
        }
        Invoke-Step -Session $s -Id 'TAB-04' -Item '#94 の 6' -What 'タブを閉じる（右クリックの「タブを閉じる」）' -Body {
            $tabs = @(Get-Tabs $s)
            $ui = Get-Ui $s
            Send-ClickAtScreen -Handle $ui.Tabs -X $tabs[2].CenterX -Y $tabs[2].CenterY -Button Right
            $menu = Wait-Until -Message 'タブの右クリックのメニュー' -Condition { @(Get-AppWindow -Session $s -Class '*Window.20808*' | Where-Object { @(Get-MsaaChildren $_.Handle 10 | Where-Object { $_.Name -eq 'タブを閉じる' }).Count -gt 0 }) | Select-Object -First 1 }
            Invoke-AccChild $menu.Handle 'タブを閉じる'
            [void](Wait-Until -Message 'タブが 2 つ' -Condition { @(Get-Tabs $s).Count -eq 2 })
            "残ったタブ: $((@(Get-Tabs $s) | ForEach-Object { $_.Name }) -join '・')、選んでいるのは $((Get-SelectedTabIndex $s) + 1) 番目"
        }
        Invoke-Step -Session $s -Id 'TAB-05' -Item '#94 の 6' -What '一覧のフォルダの中クリックで後ろに新しいタブ（今のタブはそのまま）' -Body {
            Select-Tab $s 0
            Open-Address -Session $s -Path $files
            $list = Get-List $s 1
            $before = @(Get-Tabs $s).Count
            $title = Get-Title $s
            Select-Row -Session $s -List $list -Name 'nest'
            Select-Row -Session $s -List $list -Name 'nest' -Button Middle
            [void](Wait-Until -Message 'タブが増える' -Condition { @(Get-Tabs $s).Count -eq $before + 1 })
            Start-Sleep -Milliseconds 300
            $tabs = @(Get-Tabs $s)
            Assert-Equal 0 (Get-SelectedTabIndex $s) '中クリックの後に選んでいるタブ'
            Assert-Equal 'nest' $tabs[1].Name '新しいタブの名前'
            Assert-Equal $title (Get-Title $s) '題'
            "タブ: $(($tabs | ForEach-Object { $_.Name }) -join '・')（今のタブのまま）"
        }
    })
}

#endregion

#region 確かめ: アドレスバー（ADDR）

function Get-CompletionNames($s) {
    # 補完の候補の一覧（ListBox）の項目。出ていなければ空
    $ui = Get-Ui $s
    if ($ui.Completion -eq [IntPtr]::Zero -or -not [MdxAppCheck.Win32]::IsWindowVisible($ui.Completion)) { return ,@() }
    return ,@(Get-MsaaChildren $ui.Completion 100 | Where-Object { $_.Role -eq 34 } | ForEach-Object { $_.Name })
}

function Start-AddressEdit($s) {
    # アドレスバーを入力に切り替える（パンくずの空いた所のクリック。もう入力中ならそのまま）。入力欄の見えている Ui を返す
    $ui = Get-Ui $s
    if ($ui.Address -ne [IntPtr]::Zero -and [MdxAppCheck.Win32]::IsWindowVisible($ui.Address)) { return $ui }
    # フォルダを移った直後は、パンくずを作り直している途中のことがある（読んだ階層の位置が古く、押した所が空いた所でない）。出なければ、
    # 階層を読み直して押し直す（3 回まで。ほかの作業のビルドが走っていて重いときに、1 回では切り替わらないことがあった。2026-12-23）
    for ($try = 1; $try -le 3; $try++) {
        $ui = Get-Ui $s
        $rect = Get-Rect $ui.Breadcrumb
        $kids = @(Get-MsaaChildren $ui.Breadcrumb)
        $x = $rect.Width - 40
        if ($kids.Count -gt 0) { $x = [math]::Min($x, $kids[-1].Left + $kids[-1].Width - $rect.Left + 30) }
        Send-PostedClick -Handle $ui.Breadcrumb -X $x -Y ([int]($rect.Height / 2))
        try {
            return Wait-Until -TimeoutMs $(if ($try -lt 3) { 1700 } else { 5000 }) -Message 'アドレスの入力欄が出る' -Condition {
                $now = Get-Ui $s
                if ($now.Address -ne [IntPtr]::Zero -and [MdxAppCheck.Win32]::IsWindowVisible($now.Address)) { $now } else { $null }
            }
        } catch {
            if ($try -ge 3) { throw }
            Start-Sleep -Milliseconds 400
        }
    }
}

function Get-AddressPlace($Ui) {
    # アドレスの入力欄と、その枠（親の窓）との余白（画素。負なら、枠の外へはみ出している）
    $edit = Get-Rect $Ui.Address
    $frame = Get-Rect ([MdxAppCheck.Win32]::GetAncestor($Ui.Address, 1))
    return [pscustomobject]@{
        Left = $edit.Left - $frame.Left; Right = $frame.Right - $edit.Right; Top = $edit.Top - $frame.Top; Bottom = $frame.Bottom - $edit.Bottom
        Width = $edit.Width; FrameWidth = $frame.Width
    }
}

function Assert-AddressPlace($Ui, [string]$When) {
    # 入力欄が枠の中にあり、左右の余白が小さく、そろっている（文字を読むだけでは、枠の外に置かれていても気づけない。M4-381）
    $place = Get-AddressPlace $Ui
    $limit = [int](12 * (Get-WindowDpi $Ui.Window) / 96)
    $where = "余白 左 $($place.Left)・右 $($place.Right)・上 $($place.Top)・下 $($place.Bottom)、幅 $($place.Width)（枠 $($place.FrameWidth)）"
    Assert-True ($place.Left -ge 0 -and $place.Right -ge 0 -and $place.Top -ge 0 -and $place.Bottom -ge 0) "${When}: 入力欄が枠の外へ出ている（$where）"
    Assert-True ($place.Left -le $limit -and $place.Right -le $limit -and [math]::Abs($place.Left - $place.Right) -le 2) "${When}: 入力欄の左右の余白が広い・そろっていない（$where）"
    return $place
}

function Invoke-AddressGroup {
    Invoke-Group -Name 'ADDR' -Index -Ids @('ADDR-08', 'ADDR-01', 'ADDR-02', 'ADDR-03', 'ADDR-04', 'ADDR-05', 'ADDR-06', 'ADDR-07') -Phases @({
        param($s, $ws)
        $files = $ws.FilesDir
        # 起動して最初のクリックで確かめる（入力欄の窓は、初めて見せるときに作る）ので、番号は後でも先に走らせる
        Invoke-Step -Session $s -Id 'ADDR-08' -Item '#134 の 1・2' -What 'パンくずの空いた所のクリックで、入力欄が枠の中に出て、今のフォルダのパスが入り、全体を選ぶ（幅を変えても枠に付いていく。Esc でパンくずに戻る）' -Body {
            $rect = Get-Rect $s.MainWindow
            $ui = Start-AddressEdit $s
            [void](Wait-Until -Message '入力欄にフォーカス' -Condition { (Get-FocusedHandle -Session $s) -eq $ui.Address })
            $text = Get-ControlText -Handle $ui.Address
            Assert-Equal $files $text 'クリックの後の入力欄'
            # EM_GETSEL（下位のワードが始まり、上位のワードが終わり）
            $selection = [MdxAppCheck.Win32]::Send($ui.Address, 0x00B0, [IntPtr]::Zero, [IntPtr]::Zero)
            Assert-Equal "0-$($text.Length)" "$($selection -band 0xFFFF)-$(($selection -shr 16) -band 0xFFFF)" '選んだ範囲'
            $first = Assert-AddressPlace $ui 'クリックの後'
            # 窓のほかの部品も、親の枠から左右へはみ出していない（両側に Anchor を付けた部品の崩れ。04 §1）
            $outside = @(Find-OutsideChild -Parent $s.MainWindow)
            Assert-True ($outside.Count -eq 0) "親の枠から左右へはみ出した部品がある: $((@($outside) | ForEach-Object { "$($_.Class)「$($_.Name)」左 $($_.Left)・右 $($_.Right)" }) -join '、')"
            [void](Save-Shot -Name 'edit')
            try {
                Set-WindowSize $s.MainWindow ($rect.Width - 120) $rect.Height
                $narrow = Wait-Until -Message '幅を狭めると、入力欄が枠に付いていく' -Condition {
                    $p = Get-AddressPlace $ui
                    if ($p.FrameWidth -lt $first.FrameWidth -and $p.Left -eq $first.Left -and $p.Right -eq $first.Right) { $p } else { $null }
                }
            } finally {
                Set-WindowSize $s.MainWindow $rect.Width $rect.Height
                Start-Sleep -Milliseconds 400
            }
            [void](Wait-Until -Message '幅を戻すと、入力欄の幅も戻る' -Condition { $p = Get-AddressPlace $ui; $p.FrameWidth -eq $first.FrameWidth -and $p.Width -eq $first.Width })
            $back = Assert-AddressPlace $ui '幅を戻した後'
            Send-PostedKey -Handle $ui.Address -Key Esc
            [void](Wait-Until -Message 'Esc でパンくずに戻る' -Condition { -not [MdxAppCheck.Win32]::IsWindowVisible($ui.Address) -and [MdxAppCheck.Win32]::IsWindowVisible((Get-Ui $s).Breadcrumb) })
            "入力欄「$text」・選択 0〜$($text.Length)・余白 左 $($first.Left) 右 $($first.Right) 上 $($first.Top) 下 $($first.Bottom)（DPI $(Get-WindowDpi $s.MainWindow)）、幅 $($first.Width) → 狭めて $($narrow.Width) → 戻して $($back.Width)、Esc でパンくず"
        }
        Invoke-Step -Session $s -Id 'ADDR-01' -Item '最優先' -What 'ウィンドウの幅を狭めると、パンくずの先頭が「«」にまとまる（今のフォルダは残る）' -Body {
            $rect = Get-Rect $s.MainWindow
            $wide = @(Get-Crumbs $s | ForEach-Object { $_.Name })
            Assert-True ($wide -notcontains '上の階層') "広いときに「«」がある: $($wide -join '、')"
            try {
                # 狭める幅は DPI に合わせる（150% で 1000 px。96 DPI のモニターで 1000 px にすると、パンくずが収まって「«」が出ない。M4-232）
                $narrowWidth = [int](1000 * (Get-WindowDpi $s.MainWindow) / 144)
                Set-WindowSize $s.MainWindow $narrowWidth $rect.Height
                Start-Sleep -Milliseconds 400
                $narrow = Wait-Until -Message '「«」' -Condition { $n = @(Get-Crumbs $s | ForEach-Object { $_.Name }); if ($n -contains '上の階層') { ,$n } else { $null } }
                [void](Save-Shot -Name 'narrow')
                Assert-Equal 'files' (@(Get-CrumbNames $s)[-1]) '狭いときのパンくずの最後'
                $menu = Open-DropDown -Session $s -Strip (Get-Ui $s).Breadcrumb -Name '上の階層'
                $hidden = @(Get-MsaaChildren $menu.Handle 50 | ForEach-Object { $_.Name })
                Close-DropDown $s $menu
                Assert-True ($hidden -contains 'Users') "「«」のメニューに Users がない: $($hidden -join '、')"
            } finally {
                Set-WindowSize $s.MainWindow $rect.Width $rect.Height
                Start-Sleep -Milliseconds 400
            }
            [void](Wait-Until -Message '「«」が消える' -Condition { @(Get-Crumbs $s | ForEach-Object { $_.Name }) -notcontains '上の階層' })
            "幅 $($rect.Width) → $($narrowWidth)（DPI $(Get-WindowDpi $s.MainWindow)）: パンくず「$((@($narrow) | Where-Object { $_ -notlike '* の中のフォルダ' }) -join ' > ')」、«のメニュー「$($hidden -join '、')」→ 戻すと «が消える"
        }
        Invoke-Step -Session $s -Id 'ADDR-02' -Item '最優先' -What 'パンくずの ▸ のメニュー（普通のフォルダ）と、項目で移る' -Body {
            $menu = Open-DropDown -Session $s -Strip (Get-Ui $s).Breadcrumb -Name ((Split-Path $ws.WorkDir -Leaf) + ' の中のフォルダ')
            $items = Wait-Until -Message '▸ のメニューの読み込み' -Condition { $n = @(Get-MsaaChildren $menu.Handle 50); if (@($n | Where-Object { $_.Name -eq 'files' }).Count -gt 0) { ,$n } else { $null } }
            $checked = @($items | Where-Object { $_.Checked } | ForEach-Object { $_.Name })
            Close-DropDown $s $menu
            Assert-Equal 'files' ($checked -join ',') '表示中のフォルダへ続く階層の印'
            $menu = Open-DropDown -Session $s -Strip (Get-Ui $s).Breadcrumb -Name 'files の中のフォルダ'
            $names = Wait-Until -Message '▸ のメニューの読み込み' -Condition { $n = @(Get-MsaaChildren $menu.Handle 50 | ForEach-Object { $_.Name }); if ($n -contains 'b') { ,$n } else { $null } }
            [void](Save-Shot -Name 'menu' -Handle $menu.Handle)
            $skip = @(Get-LogLines $s).Count
            Invoke-AccChild $menu.Handle 'b'
            Wait-Shown -Session $s -Path (Join-Path $files 'b') -Skip $skip
            "上の階層の ▸: files に印。files の ▸: $($names -join '、') → b へ移った"
        }
        Invoke-Step -Session $s -Id 'ADDR-03' -Item '最優先' -What 'パンくずの ▸ のメニュー（zip の中）と、項目で移る' -Body {
            Open-Address -Session $s -Path (Join-Path $files 'arch.zip')
            [void](Wait-ListNames -List (Get-List $s 1) -Expected @('docs', 'src', 'top.md'))
            $menu = Open-DropDown -Session $s -Strip (Get-Ui $s).Breadcrumb -Name 'arch.zip の中のフォルダ'
            $names = Wait-Until -Message '▸ のメニューの読み込み' -Condition { $n = @(Get-MsaaChildren $menu.Handle 50 | ForEach-Object { $_.Name }); if ($n -contains 'docs') { ,$n } else { $null } }
            Invoke-AccChild $menu.Handle 'src'
            [void](Wait-ListNames -List (Get-List $s 1) -Expected @('main.txt'))
            Assert-True ((Get-Title $s).StartsWith('src - ')) "題「$(Get-Title $s)」"
            "arch.zip の ▸: $($names -join '、') → src へ移った（main.txt）"
        }
        Invoke-Step -Session $s -Id 'ADDR-04' -Item '最優先' -What 'パンくずの階層の中クリックで新しいタブ（後ろ）' -Body {
            Open-Address -Session $s -Path (Join-Path $files 'nest\deep')
            $before = @(Get-Tabs $s).Count
            $crumb = @(Get-Crumbs $s | Where-Object { $_.Name -eq 'nest' })[0]
            Send-ClickAtScreen -Handle (Get-Ui $s).Breadcrumb -X $crumb.CenterX -Y $crumb.CenterY -Button Middle
            [void](Wait-Until -Message 'タブが増える' -Condition { @(Get-Tabs $s).Count -eq $before + 1 })
            $tabs = @(Get-Tabs $s)
            Assert-Equal 'nest' $tabs[-1].Name '新しいタブ'
            Assert-True ((Get-Title $s).StartsWith('deep - ')) "今のタブが替わった（題「$(Get-Title $s)」）"
            "タブ: $(($tabs | ForEach-Object { $_.Name }) -join '・')、今のタブは deep のまま"
        }
        Invoke-Step -Session $s -Id 'ADDR-05' -Item '最優先' -What 'パンくずの階層をサイドバーのクイックアクセスへドラッグするとピン留め（本物のマウス）' -Body {
            if (-not (Get-Title $s).StartsWith('deep - ')) { Open-Address -Session $s -Path (Join-Path $files 'nest\deep') }
            $ui = Get-Ui $s
            $crumb = @(Get-Crumbs $s $ui | Where-Object { $_.Name -eq 'deep' })[0]
            $node = @(Get-MsaaChildren $ui.Tree 40 | Where-Object { $_.Name -eq 'クイックアクセス' })[0]
            Set-AppForeground -Session $s
            Use-RealInput -Session $s -Xy @($crumb.CenterX, $crumb.CenterY, $node.CenterX, $node.CenterY)
            Send-RealDrag -Session $s -From @($crumb.CenterX, $crumb.CenterY) -To @($node.CenterX, $node.CenterY) -HoverMs 500
            $pinned = Wait-Until -Message 'ピンが出る' -Condition { $n = @(Get-MsaaChildren (Get-Ui $s).Tree 40 | ForEach-Object { $_.Name }); if ($n -contains 'deep') { ,$n } else { $null } }
            "サイドバー: $((@($pinned) | Select-Object -First 4) -join '、')…"
        }
        Invoke-Step -Session $s -Id 'ADDR-06' -Item '最優先' -What 'Alt+D でパスを打ち、補完が出て、↓・Tab・Esc・Enter で操作できる' -Body {
            if (-not (Get-Title $s).StartsWith('deep - ')) { Open-Address -Session $s -Path (Join-Path $files 'nest\deep') }
            Set-AppForeground -Session $s
            Send-Keys -Session $s -Keys 'Alt+D'
            $ui = Wait-Until -Message 'アドレスの入力欄' -Condition { $u = Get-Ui $s; if ($u.Address -ne [IntPtr]::Zero -and [MdxAppCheck.Win32]::IsWindowVisible($u.Address)) { $u } else { $null } }
            [void](Wait-Until -Message '入力欄にフォーカス' -Condition { (Get-FocusedHandle -Session $s) -eq $ui.Address })
            $initial = Get-ControlText -Handle $ui.Address
            Assert-Equal (Join-Path $files 'nest\deep') $initial 'Alt+D の後の入力欄'
            Set-ControlText -Handle $ui.Address -Text ($files + '\')
            Send-PostedKey -Handle $ui.Address -Key End
            Send-PostedChars -Handle $ui.Address -Text 'n'
            $first = Wait-Until -Message '補完の候補' -Condition { $n = Get-CompletionNames $s; if ($n.Count -gt 0) { ,$n } else { $null } }
            Send-PostedKey -Handle $ui.Address -Key Down
            Start-Sleep -Milliseconds 200
            $index = [MdxAppCheck.Win32]::Send((Get-Ui $s).Completion, 0x0188, [IntPtr]::Zero, [IntPtr]::Zero)
            Assert-Equal 0 $index '↓ の後の候補の選択'
            Send-PostedKey -Handle $ui.Address -Key Tab
            [void](Wait-Until -Message 'Tab で入る' -Condition { (Get-ControlText -Handle $ui.Address) -eq (Join-Path $files 'nest') + '\' })
            $second = Wait-Until -Message 'Tab の後の候補' -Condition { $n = Get-CompletionNames $s; if ($n.Count -ge 2) { ,$n } else { $null } }
            [void](Save-Shot -Name 'completion')
            Send-PostedKey -Handle $ui.Address -Key Esc
            [void](Wait-Until -Message 'Esc で候補が閉じる' -Condition { (Get-CompletionNames $s).Count -eq 0 })
            Assert-True ([MdxAppCheck.Win32]::IsWindowVisible($ui.Address)) 'Esc で入力欄まで閉じた（候補だけを閉じる）'
            $skip = @(Get-LogLines $s).Count
            Send-PostedKey -Handle $ui.Address -Key Enter
            Wait-Shown -Session $s -Path (Join-Path $files 'nest') -Skip $skip
            "Alt+D →「$initial」、「files\n」の候補「$($first -join '、')」→ ↓ で 0 番 → Tab で「nest\」と候補「$($second -join '、')」→ Esc で候補だけ閉じる → Enter で nest"
        }
        Invoke-Step -Session $s -Id 'ADDR-07' -Item '最優先' -What '補完を出したままウィンドウの大きさを変えると補完が閉じる' -Body {
            $rect = Get-Rect $s.MainWindow
            $ui = Start-AddressEdit $s
            Set-ControlText -Handle $ui.Address -Text ($files + '\')
            Send-PostedKey -Handle $ui.Address -Key End
            Send-PostedChars -Handle $ui.Address -Text 's'
            $names = Wait-Until -Message '補完の候補' -Condition { $n = Get-CompletionNames $s; if ($n.Count -gt 0) { ,$n } else { $null } }
            try {
                Set-WindowSize $s.MainWindow ($rect.Width - 80) $rect.Height
                Start-Sleep -Milliseconds 400
                [void](Wait-Until -Message '大きさを変えて候補が閉じる' -Condition { (Get-CompletionNames $s).Count -eq 0 })
            } finally {
                Set-WindowSize $s.MainWindow $rect.Width $rect.Height
                Start-Sleep -Milliseconds 400
            }
            Send-PostedKey -Handle $ui.Address -Key Esc
            "候補「$($names -join '、')」→ 幅を 80 px 狭めて閉じた"
        }
    })
}

#endregion

#region 確かめ: レイアウト（LAY）

function Get-Layout($s) {
    $ui = Get-Ui $s
    $list = Get-List $s 1 $ui
    $listRect = Get-Rect $list
    $treeRect = Get-Rect $ui.Tree
    $previewRect = Get-Rect $ui.Preview
    $columns = @((Get-ColumnHeaders $list).Columns)
    return [pscustomobject]@{
        Tree = $treeRect; List = $listRect; Preview = $previewRect
        NameColumn = @($columns | Where-Object { $_.Name -eq '名前' })[0].Width
        Columns = @($columns | ForEach-Object { $_.Width })
    }
}

function Invoke-LayoutGroup {
    Invoke-Group -Name 'LAY' -Ids @('LAY-01', 'LAY-02', 'LAY-03') -PhaseArguments @('a', 'a') -Phases @({
        param($s, $ws)
        Invoke-Step -Session $s -Id 'LAY-01' -Item '最優先' -What 'プレビューを右と下で切り替える（プレビューの位置のメニュー。印と置き場所）' -Body {
            $ui = Get-Ui $s
            $menu = Open-DropDown -Session $s -Strip $ui.Command -Name 'プレビューの位置'
            $items = @(Get-MsaaChildren $menu.Handle 10)
            $checked = @($items | Where-Object { $_.Checked } | ForEach-Object { $_.Name })
            Assert-Equal '右に表示' ($checked -join ',') 'はじめの印'
            $skip = @(Get-LogLines $s).Count
            Invoke-AccChild $menu.Handle '下に表示'
            [void](Wait-LogLine -Session $s -Pattern 'プレビューの位置を替えた: Bottom' -Skip $skip)
            Start-Sleep -Milliseconds 500
            $bottom = Get-Layout $s
            [void](Save-Shot -Name 'bottom')
            Assert-True ($bottom.Preview.Top -ge $bottom.List.Bottom - 2) "下にしたのにプレビュー（上 $($bottom.Preview.Top)）が一覧（下 $($bottom.List.Bottom)）の下にない"
            $menu = Open-DropDown -Session $s -Strip (Get-Ui $s).Command -Name 'プレビューの位置'
            $checked2 = @(Get-MsaaChildren $menu.Handle 10 | Where-Object { $_.Checked } | ForEach-Object { $_.Name })
            $skip = @(Get-LogLines $s).Count
            Invoke-AccChild $menu.Handle '右に表示'
            [void](Wait-LogLine -Session $s -Pattern 'プレビューの位置を替えた: Right' -Skip $skip)
            Start-Sleep -Milliseconds 500
            $right = Get-Layout $s
            Assert-Equal '下に表示' ($checked2 -join ',') '下にした後の印'
            Assert-True ($right.Preview.Left -ge $right.List.Right - 2) "右に戻したのにプレビュー（左 $($right.Preview.Left)）が一覧（右 $($right.List.Right)）の右にない"
            "下: プレビュー 上 $($bottom.Preview.Top) ≥ 一覧の下 $($bottom.List.Bottom)、印「下に表示」→ 右: プレビュー 左 $($right.Preview.Left) ≥ 一覧の右 $($right.List.Right)"
        }
        Invoke-Step -Session $s -Id 'LAY-02' -Item '最優先 / #94 の 1' -What '列の幅・サイドバーとプレビューの幅を変える（本物のマウスのドラッグ）' -Body {
            $before = Get-Layout $s
            $list = Get-List $s 1
            $h = Get-ColumnHeaders $list
            $name = @($h.Columns | Where-Object { $_.Name -eq '名前' })[0]
            Set-AppForeground -Session $s
            $edge = $name.Left + $name.Width - 1
            Use-RealInput -Session $s -Xy @($edge, $name.CenterY, ($edge + 90), $name.CenterY)
            Send-RealDrag -Session $s -From @($edge, $name.CenterY) -To @(($edge + 90), $name.CenterY) -HoverMs 100
            # サイドバーとプレビューの分割線（ツリーと一覧、一覧とプレビューの間）
            $y = [int](($before.List.Top + $before.List.Bottom) / 2)
            $sidebarGap = [int](($before.Tree.Right + $before.List.Left) / 2)
            Use-RealInput -Session $s -Xy @($sidebarGap, $y, ($sidebarGap + 60), $y)
            Send-RealDrag -Session $s -From @($sidebarGap, $y) -To @(($sidebarGap + 60), $y) -HoverMs 100
            Start-Sleep -Milliseconds 300
            $mid = Get-Layout $s
            $previewGap = [int](($mid.List.Right + $mid.Preview.Left) / 2)
            Use-RealInput -Session $s -Xy @($previewGap, $y, ($previewGap - 120), $y)
            Send-RealDrag -Session $s -From @($previewGap, $y) -To @(($previewGap - 120), $y) -HoverMs 100
            Start-Sleep -Milliseconds 300
            $after = Get-Layout $s
            [void](Save-Shot -Name 'after')
            Assert-True ([math]::Abs($after.NameColumn - $before.NameColumn - 90) -le 6) "名前の列: $($before.NameColumn) → $($after.NameColumn)（+90 のはず）"
            Assert-True ([math]::Abs($after.Tree.Width - $before.Tree.Width - 60) -le 6) "サイドバー: $($before.Tree.Width) → $($after.Tree.Width)（+60 のはず）"
            Assert-True ([math]::Abs($after.Preview.Width - $before.Preview.Width - 120) -le 6) "プレビュー: $($before.Preview.Width) → $($after.Preview.Width)（+120 のはず）"
            $script:GroupState.Layout = $after
            "名前の列 $($before.NameColumn) → $($after.NameColumn)、サイドバー $($before.Tree.Width) → $($after.Tree.Width)、プレビュー $($before.Preview.Width) → $($after.Preview.Width) px"
        }
    }, {
        param($s, $ws)
        Invoke-Step -Session $s -Id 'LAY-03' -Item '最優先 / #94 の 1' -What '閉じて開き直すと、列の幅・サイドバーとプレビューの幅が戻る（settings.json にも）' -Body {
            if (-not $script:GroupState.ContainsKey('Layout')) { throw 'LAY-02 が走っていない（幅を変えていない）' }
            $saved = $script:GroupState.Layout
            $now = Get-Layout $s
            $settings = (Get-Settings $ws).Explorer
            [void](Save-Shot -Name 'reopened')
            Assert-True ([math]::Abs($now.NameColumn - $saved.NameColumn) -le 3) "名前の列: 閉じる前 $($saved.NameColumn)、開き直して $($now.NameColumn)"
            Assert-True ([math]::Abs($now.Tree.Width - $saved.Tree.Width) -le 3) "サイドバー: 閉じる前 $($saved.Tree.Width)、開き直して $($now.Tree.Width)"
            Assert-True ([math]::Abs($now.Preview.Width - $saved.Preview.Width) -le 3) "プレビュー: 閉じる前 $($saved.Preview.Width)、開き直して $($now.Preview.Width)"
            Assert-True ($settings.ColumnWidths[0] -ne 220 -and $settings.SidebarWidth -ne 220 -and $settings.PreviewWidth -ne 356) "settings.json の幅が既定のまま（列 $($settings.ColumnWidths[0])・サイドバー $($settings.SidebarWidth)・プレビュー $($settings.PreviewWidth)）"
            "開き直して: 名前の列 $($now.NameColumn)・サイドバー $($now.Tree.Width)・プレビュー $($now.Preview.Width) px（settings.json: 列 $($settings.ColumnWidths[0])・サイドバー $($settings.SidebarWidth)・プレビュー $($settings.PreviewWidth)。96 DPI の値）"
        }
    })
}

#endregion

#region ペインの道具

function Set-PaneLayout($s, [string]$Name) {
    # ツールバーの「ペイン」のメニューで並べ方を選ぶ（MSAA の既定の動作で一覧を出し、項目を押す）
    $menu = Open-DropDown -Session $s -Strip (Get-Ui $s).Command -Name 'ペイン'
    Invoke-AccChild $menu.Handle $Name
    $count = switch -Wildcard ($Name) { '1 つ' { 1 } '2 つ*' { 2 } '3 つ*' { 3 } default { throw "知らない並べ方: $Name" } }
    [void](Wait-Until -Message "ペインが $count つ" -Condition { @((Get-Ui $s).Lists).Count -eq $count })
    Start-Sleep -Milliseconds 400
}

function Get-PaneLayoutChecks($s) {
    $menu = Open-DropDown -Session $s -Strip (Get-Ui $s).Command -Name 'ペイン'
    $items = @(Get-MsaaChildren $menu.Handle 20)
    Close-DropDown $s $menu
    return [pscustomobject]@{ Checked = @($items | Where-Object { $_.Checked } | ForEach-Object { $_.Name }); Items = $items }
}

function Click-PaneHeader($s, [int]$Pane) {
    $ui = Get-Ui $s
    $header = @($ui.Headers | Where-Object { $_.Pane -eq $Pane })
    if ($header.Count -eq 0) { throw "ペイン $Pane の見出しが見えていない" }
    Send-PostedClick -Handle ([IntPtr]$header[0].Handle) -X 12 -Y 6
    [void](Wait-Until -Message "ペイン $Pane がアクティブ" -Condition { (@(Get-ActivePaneByHeader $s) -join ',') -eq "$Pane" })
    Start-Sleep -Milliseconds 200
}

function Assert-ActivePane($s, [int]$Pane, [string]$Folder) {
    # アクティブなペイン（見出しの色）・題・パンくずの最後が、ペイン Pane のフォルダ Folder のものか
    $active = @(Get-ActivePaneByHeader $s)
    Assert-Equal "$Pane" ($active -join ',') 'アクティブなペイン（見出しの色）'
    $title = Get-Title $s
    Assert-True ($title.StartsWith($Folder + ' - ')) "題が「$title」（$Folder のはず）"
    Assert-Equal $Folder (@(Get-CrumbNames $s)[-1]) 'パンくずの最後'
}

function Get-TreeSelected($s) {
    $ui = Get-Ui $s
    # 隠しファイルを表示して %TEMP% まで開くと、項目が数百になる
    return @(Get-MsaaChildren $ui.Tree 5000 | Where-Object { $_.Selected } | ForEach-Object { $_.Name })
}

function Open-InPane($s, [int]$Pane, [string]$Path) {
    # ペイン Pane をアクティブにして（見出しのクリック）、アドレスバーで移る
    if (@((Get-Ui $s).Headers).Count -gt 0) { Click-PaneHeader $s $Pane }
    Open-Address -Session $s -Path $Path
}

function Get-PaneListNames($s, $Ui) {
    if ($null -eq $Ui) { $Ui = Get-Ui $s }
    return @($Ui.Lists | ForEach-Object { $_.Name })
}

#endregion

#region 確かめ: ペインを並べる（07 §3 の #95）

function Invoke-Pane95Group {
    Invoke-Group -Name 'P95' -Index -Ids @('P95-01', 'P95-02', 'P95-03', 'P95-04', 'P95-05', 'P95-06', 'P95-07', 'P95-08', 'P95-09') -Settings @{ Explorer = @{ ExpandTreeToCurrentFolder = $true } } -Prepare {
        param($ws)
        foreach ($n in 'a', 'b', 'c') {
            $path = Join-Path $ws.FilesDir "$n\hidden-$n.md"
            Write-TextFile $path "# hidden $n`r`n"
            $item = Get-Item -LiteralPath $path
            $item.Attributes = $item.Attributes -bor [IO.FileAttributes]::Hidden
        }
    } -PhaseArguments @('<files>', '') -Phases @({
        param($s, $ws)
        $files = $ws.FilesDir
        Invoke-Step -Session $s -Id 'P95-01' -Item '#95 の 1・最優先' -What 'ペインのメニューの今の並べ方に印。3 つにすると見出しが出て、行の高さがそろう' -Body {
            $checks = Get-PaneLayoutChecks $s
            Assert-Equal '1 つ' ($checks.Checked -join ',') '1 つのときの印'
            $swap = @($checks.Items | Where-Object { $_.Name -eq 'ペインを入れ替える' })[0]
            Assert-True $swap.Unavailable '1 つのときに「ペインを入れ替える」が淡くない'
            Assert-Equal 0 @((Get-Ui $s).Headers).Count '1 つのときの見出し'
            Set-PaneLayout $s '3 つ（左右）'
            $checks3 = Get-PaneLayoutChecks $s
            Assert-Equal '3 つ（左右）' ($checks3.Checked -join ',') '3 つのときの印'
            $ui = Get-Ui $s
            $headers = @($ui.Headers | ForEach-Object { $_.Text })
            Assert-Equal @('1', '2', '3') @($ui.Headers | ForEach-Object { "$($_.Pane)" }) '見出しの番号'
            foreach ($text in $headers) {
                # フォルダはフルパス。幅に入らなければ、頭と末尾のフォルダ名を残して間を「…」にする（M4-235）
                $place = $text -replace '^\d: ', ''
                $fitted = ($place -match '^[A-Za-z]:\\…\\(.+)$') -and $files.EndsWith('\' + $Matches[1], [StringComparison]::OrdinalIgnoreCase)
                Assert-True (($place -eq $files) -or $fitted) "見出しがフォルダのフルパスでない: $text"
            }
            $heights = @($ui.Lists | ForEach-Object { @(Get-Items $_.Handle)[0].Height })
            Assert-True (@($heights | Sort-Object -Unique).Count -eq 1) "行の高さがそろわない: $($heights -join ', ')"
            [void](Save-Shot -Name 'three')
            "1 つ: 印「1 つ」・入れ替えは淡い・見出しなし → 3 つ（左右）: 印「3 つ（左右）」、見出し $($headers -join '／')、行の高さ $($heights -join '・') px"
        }
        Invoke-Step -Session $s -Id 'P95-02' -Item '#95 の 2' -What '一覧のクリック・見出しのクリック・Shift+F6・F6 でアクティブなペインが替わり、題・パンくず・戻る／進む・件数・プレビュー・ツリーがそのペインのもの' -Body {
            if (@((Get-Ui $s).Lists).Count -ne 3) { Set-PaneLayout $s '3 つ（左右）' }
            Open-InPane $s 1 (Join-Path $files 'a')
            Open-InPane $s 2 (Join-Path $files 'b')
            Open-Address -Session $s -Path (Join-Path $files 'b\b-sub')
            Invoke-AccChild (Get-Ui $s).Nav '戻る'
            [void](Wait-ListNames -List (Get-List $s 2) -Expected @('b-sub', 'b-data.txt', 'b-note.md'))
            Open-InPane $s 3 (Join-Path $files 'c')
            $results = @()
            # 一覧の行のクリックでペイン 1 → a-note.md のプレビュー
            $skip = @(Get-LogLines $s).Count
            Select-Row -Session $s -List (Get-List $s 1) -Name 'a-note.md'
            Assert-ActivePane $s 1 'a'
            $nav = Get-NavState $s
            Assert-True ($nav.Back -and -not $nav.Forward) "ペイン 1 の戻る・進む: $($nav.Back)・$($nav.Forward)"
            Assert-Equal '3 個の項目' (Get-CountText $s) 'ペイン 1 の件数'
            [void](Wait-Until -Message 'ペイン 1 のプレビュー' -Condition { (Get-PreviewLabel $s $skip) -like '*a-note.md' })
            $results += 'ペイン 1（行のクリック）: a・戻る○進む×・3 個・プレビュー a-note.md'
            # 一覧の行のクリックでペイン 2 → b-note.md
            $skip = @(Get-LogLines $s).Count
            Select-Row -Session $s -List (Get-List $s 2) -Name 'b-note.md'
            Assert-ActivePane $s 2 'b'
            $nav = Get-NavState $s
            Assert-True ($nav.Back -and $nav.Forward) "ペイン 2 の戻る・進む: $($nav.Back)・$($nav.Forward)"
            Assert-Equal '3 個の項目' (Get-CountText $s) 'ペイン 2 の件数'
            [void](Wait-Until -Message 'ペイン 2 のプレビュー' -Condition { (Get-PreviewLabel $s $skip) -like '*b-note.md' })
            $results += 'ペイン 2（行のクリック）: b・戻る○進む○・3 個・プレビュー b-note.md'
            # 見出しのクリックでペイン 3（選んでいない）
            Click-PaneHeader $s 3
            Assert-ActivePane $s 3 'c'
            Assert-Equal '2 個の項目' (Get-CountText $s) 'ペイン 3 の件数'
            $results += 'ペイン 3（見出し）: c・2 個'
            # Shift+F6（本物のキー）で前のペイン、F6（メッセージ）で次のペイン
            Set-AppForeground -Session $s
            Send-Keys -Session $s -Keys 'Shift+F6'
            [void](Wait-Until -Message 'Shift+F6 でペイン 2' -Condition { (@(Get-ActivePaneByHeader $s) -join ',') -eq '2' })
            Assert-ActivePane $s 2 'b'
            Send-PostedKey -Handle (Get-List $s 2) -Key F6
            [void](Wait-Until -Message 'F6 でペイン 3' -Condition { (@(Get-ActivePaneByHeader $s) -join ',') -eq '3' })
            Send-PostedKey -Handle (Get-List $s 3) -Key F6
            [void](Wait-Until -Message 'F6 でペイン 1（端から反対の端へ）' -Condition { (@(Get-ActivePaneByHeader $s) -join ',') -eq '1' })
            Assert-ActivePane $s 1 'a'
            Assert-Equal ([IntPtr](Get-List $s 1)) (Get-FocusedHandle -Session $s) 'F6 の後のフォーカス'
            $results += 'Shift+F6 → 2、F6 → 3、F6 → 1（一覧にフォーカス）'
            # アクティブでないペインの選択はプレビューに映らない（ペイン 2 は b-note.md を選んだまま）
            $skip = @(Get-LogLines $s).Count
            Start-Sleep -Milliseconds 1500
            $label = Get-PreviewLabel $s $skip
            Assert-True ($null -eq $label -or $label -like '*a-note.md') "ペイン 1 がアクティブなのにプレビューが「$label」"
            Click-PaneHeader $s 2
            [void](Wait-Until -Message 'ペイン 2 のプレビュー' -Condition { (Get-PreviewLabel $s $skip) -like '*b-note.md' })
            $skip = @(Get-LogLines $s).Count
            Click-PaneHeader $s 1
            [void](Wait-Until -Message 'ペイン 1 のプレビュー' -Condition { (Get-PreviewLabel $s $skip) -like '*a-note.md' })
            $results += 'ペイン 1 のときプレビューは a-note.md（ペイン 2 の b-note.md は映らない）、見出しで替えるとそのペインの選択が映る'
            [void](Save-Shot -Name 'active1')
            $results -join '。'
        }
        Invoke-Step -Session $s -Id 'P95-03' -Item '#95 の 3' -What 'ペインごとの検索の入力と結果。候補表示のままほかのペインを押すとフォルダ表示に戻る' -Body {
            Click-PaneHeader $s 1
            Set-SearchText -Session $s -Text 'note'
            [void](Wait-Results -Session $s -Pane 1 -Contains @('a-note.md', 'b-note.md', 'c-note.md'))
            Click-PaneHeader $s 2
            Assert-Equal '' (Get-SearchText $s) 'ペイン 2 の検索ボックス'
            Assert-Equal '3 個の項目' (Get-CountText $s) 'ペイン 2 の件数'
            $pane1 = @(Get-ItemNames (Get-List $s 1))
            Assert-True ($pane1 -contains 'c-note.md') "ペイン 2 をアクティブにしたら、ペイン 1 の結果が消えた: $($pane1 -join '、')"
            Click-PaneHeader $s 1
            Assert-Equal 'note' (Get-SearchText $s) 'ペイン 1 に戻った検索ボックス'
            [void](Wait-Results -Session $s -Pane 1 -Contains @('a-note.md', 'b-note.md', 'c-note.md'))
            # 候補表示のままペイン 2 を押す
            $box = Focus-SearchBox $s
            Send-PostedKey -Handle $box -Key Esc
            [void](Wait-Until -Message 'ペイン 1 がフォルダ表示' -Condition { (Get-CountText $s) -match '個の項目' })
            $box = Focus-SearchBox $s
            Send-PostedKey -Handle $box -Key Down
            [void](Wait-Until -Message 'ペイン 1 の候補表示' -Condition { (Get-CountText $s) -match '^候補' })
            $candidates = @(Get-ItemNames (Get-List $s 1))
            Select-Row -Session $s -List (Get-List $s 2) -Name 'b-data.txt'
            [void](Wait-ListNames -List (Get-List $s 1) -Expected @('a-data.txt', 'a-note.md', 'shared.md'))
            "ペイン 1 の「note」の結果 → ペイン 2 は空の検索・ペイン 1 の結果は残る → ペイン 1 に戻ると「note」と結果。候補「$($candidates -join '、')」のままペイン 2 を押すとペイン 1 はフォルダ表示"
        }
        Invoke-Step -Session $s -Id 'P95-04' -Item '#95 の 6' -What 'Ctrl+H で、すべてのペインの隠しファイルの表示が替わる（本物のキー）' -Body {
            Set-AppForeground -Session $s
            Send-Keys -Session $s -Keys 'Ctrl+H'
            foreach ($p in 1, 2, 3) {
                $n = @('a', 'b', 'c')[$p - 1]
                [void](Wait-ListNames -List (Get-List $s $p) -Expected @("hidden-$n.md") -Contains)
            }
            Set-AppForeground -Session $s
            Send-Keys -Session $s -Keys 'Ctrl+H'
            foreach ($p in 1, 2, 3) {
                $n = @('a', 'b', 'c')[$p - 1]
                [void](Wait-Until -Message "ペイン $p の隠しファイルが消える" -Condition { @(Get-ItemNames (Get-List $s $p)) -notcontains "hidden-$n.md" })
            }
            '3 つのペインに hidden-a/b/c.md が出て、もう一度で消えた'
        }
        Invoke-Step -Session $s -Id 'P95-05' -Item '#95 の 5' -What '新しいタブが同じ並べ方とフォルダ。タブごとに並べ方・検索の入力が戻る。同じ並べ方のタブの間では分割の位置を保ち、違う並べ方からは等分（02 §5.1）' -Body {
            $results = @()
            $equal = (Get-Rect (Get-List $s 1)).Width
            # タブ 1 の分割をドラッグで動かす（ペイン 1 と 2 の境目）
            $l1 = Get-Rect (Get-List $s 1)
            $l2 = Get-Rect (Get-List $s 2)
            $gap = [int](($l1.Right + $l2.Left) / 2)
            $y = [int](($l1.Top + $l1.Bottom) / 2)
            Set-AppForeground -Session $s
            Use-RealInput -Session $s -Xy @($gap, $y, ($gap + 100), $y)
            Send-RealDrag -Session $s -From @($gap, $y) -To @(($gap + 100), $y) -HoverMs 100
            Start-Sleep -Milliseconds 300
            $dragged = (Get-Rect (Get-List $s 1)).Width
            Assert-True ([math]::Abs($dragged - $l1.Width - 100) -le 6) "ペイン 1 の幅: $($l1.Width) → $dragged（+100 のはず）"
            # 新しいタブ（タブ 2）: 同じ並べ方とフォルダ、分割の位置も同じ
            Invoke-AccChild (Get-Ui $s).Tabs '新しいタブ'
            [void](Wait-Until -Message 'タブ 2' -Condition { @(Get-Tabs $s).Count -eq 2 -and (Get-SelectedTabIndex $s) -eq 1 })
            $names = Wait-Until -Message '新しいタブのペイン' -Condition { $n = @(Get-PaneListNames $s); if (($n -join '|') -eq 'ペイン 1: a|ペイン 2: b|ペイン 3: c') { ,$n } else { $null } }
            $width2 = (Get-Rect (Get-List $s 1)).Width
            Assert-True ([math]::Abs($width2 - $dragged) -le 3) "新しいタブ（同じ並べ方）のペイン 1 の幅: $width2（$dragged のはず）"
            $results += "ペイン 1 の幅をドラッグで $($l1.Width) → $dragged。新しいタブ: $($names -join '・')、幅 $width2"
            # タブ 2 を 1 つ並べにして検索
            Set-PaneLayout $s '1 つ'
            Set-SearchText -Session $s -Text 'gamma'
            [void](Wait-Results -Session $s -Contains @('gamma.md'))
            # タブ 1: 3 つ並べに戻る（並べ方が違うタブから来たので等分）。ペイン 3 で検索
            Select-Tab $s 0
            [void](Wait-Until -Message 'タブ 1 のペイン 3 つ' -Condition { @((Get-Ui $s).Lists).Count -eq 3 })
            $widths = @(1, 2, 3 | ForEach-Object { (Get-Rect (Get-List $s $_)).Width })
            Assert-True (([math]::Abs($widths[0] - $widths[1]) -le 3) -and ([math]::Abs($widths[1] - $widths[2]) -le 3)) "1 つ並べのタブから戻ったタブ 1 が等分でない: $($widths -join '・')"
            Assert-True ((Get-SearchText $s) -ne 'gamma') 'タブ 1 の検索ボックスがタブ 2 の「gamma」'
            Click-PaneHeader $s 3
            Set-SearchText -Session $s -Text 'note'
            [void](Wait-Results -Session $s -Pane 3 -Contains @('a-note.md'))
            # タブ 2 へ: 1 つ並べと「gamma」
            Select-Tab $s 1
            [void](Wait-Until -Message 'タブ 2 のペイン 1 つ' -Condition { @((Get-Ui $s).Lists).Count -eq 1 })
            Assert-Equal 'gamma' (Get-SearchText $s) 'タブ 2 の検索ボックス'
            Assert-Equal 0 @((Get-Ui $s).Headers).Count 'タブ 2（1 つ並べ）の見出し'
            # タブ 1 へ: ペイン 3 の結果が戻る
            Select-Tab $s 0
            [void](Wait-Until -Message 'タブ 1 のペイン 3 つ' -Condition { @((Get-Ui $s).Lists).Count -eq 3 })
            [void](Wait-Results -Session $s -Pane 3 -Contains @('a-note.md'))
            Assert-Equal 'note' (Get-SearchText $s) 'タブ 1（ペイン 3）の検索ボックス'
            Assert-Equal '3' (@(Get-ActivePaneByHeader $s) -join ',') 'タブ 1 のアクティブなペイン'
            $results += "タブ 2 を 1 つ並べ・「gamma」→ タブ 1 は 3 つ並べ・等分（$($widths -join '・')）→ ペイン 3 で「note」→ タブ 2 は 1 つ並べ・見出しなし・「gamma」→ タブ 1 のペイン 3 に結果と「note」"
            # 同じ並べ方のタブの間で、分割の位置が保たれる（タブ 1 をドラッグ → 新しいタブ 3 → タブ 1 へ戻る）
            $l1 = Get-Rect (Get-List $s 1)
            $l2 = Get-Rect (Get-List $s 2)
            $gap = [int](($l1.Right + $l2.Left) / 2)
            Set-AppForeground -Session $s
            Use-RealInput -Session $s -Xy @($gap, $y, ($gap - 80), $y)
            Send-RealDrag -Session $s -From @($gap, $y) -To @(($gap - 80), $y) -HoverMs 100
            Start-Sleep -Milliseconds 300
            $dragged = (Get-Rect (Get-List $s 1)).Width
            Invoke-AccChild (Get-Ui $s).Tabs '新しいタブ'
            [void](Wait-Until -Message 'タブ 3' -Condition { @(Get-Tabs $s).Count -eq 3 })
            [void](Wait-Until -Message 'タブ 3 のペイン 3 つ' -Condition { @((Get-Ui $s).Lists).Count -eq 3 })
            $width3 = (Get-Rect (Get-List $s 1)).Width
            Select-Tab $s 0
            $width1 = (Get-Rect (Get-List $s 1)).Width
            Assert-True ([math]::Abs($width3 - $dragged) -le 3 -and [math]::Abs($width1 - $dragged) -le 3) "同じ並べ方のタブのペイン 1 の幅: タブ 3 で $width3、タブ 1 に戻って $width1（$dragged のはず）"
            $results += "タブ 1 で幅 $dragged に → タブ 3（3 つ並べ）$width3 → タブ 1 $width1"
            # 後の確かめのため、タブ 2・3 を閉じる（右クリックのメニュー）
            foreach ($i in 2, 1) {
                $tabs = @(Get-Tabs $s)
                Send-ClickAtScreen -Handle (Get-Ui $s).Tabs -X $tabs[$i].CenterX -Y $tabs[$i].CenterY -Button Right
                $menu = Wait-Until -Message 'タブの右クリックのメニュー' -Condition { @(Get-AppWindow -Session $s -Class '*Window.20808*' | Where-Object { @(Get-MsaaChildren $_.Handle 10 | Where-Object { $_.Name -eq 'タブを閉じる' }).Count -gt 0 }) | Select-Object -First 1 }
                Invoke-AccChild $menu.Handle 'タブを閉じる'
                [void](Wait-Until -Message 'タブが減る' -Condition { @(Get-Tabs $s).Count -eq $i })
            }
            $results -join '。'
        }
        Invoke-Step -Session $s -Id 'P95-06' -Item '#95 の 7' -What 'Ctrl+N の新しいウィンドウが、今のタブの並べ方とフォルダ・アクティブなペインの位置で開く（本物のキー）' -Body {
            Click-PaneHeader $s 2
            $before = @(Get-AppWindow -Session $s -Title '*MarkdownExplorer*' | ForEach-Object { $_.Handle })
            Set-AppForeground -Session $s
            Send-Keys -Session $s -Keys 'Ctrl+N'
            $window = Wait-Until -TimeoutMs 10000 -Message '新しいウィンドウ' -Condition { @(Get-AppWindow -Session $s -Title '*MarkdownExplorer*' | Where-Object { $before -notcontains $_.Handle -and $_.Class -notlike '#32770' }) | Select-Object -First 1 }
            try {
                $ui = Wait-Until -TimeoutMs 8000 -Message '新しいウィンドウのペイン' -Condition { $u = Get-Ui $s $window.Handle; if (@($u.Lists).Count -eq 3 -and (@($u.Lists | ForEach-Object { $_.Name }) -join '|') -eq 'ペイン 1: a|ペイン 2: b|ペイン 3: c') { $u } else { $null } }
                Start-Sleep -Milliseconds 500
                $active = @(Get-ActivePaneByHeader $s $ui)
                $title = Get-Title $s $window.Handle
                [void](Save-Shot -Name 'new-window' -Handle $window.Handle)
                Assert-Equal '2' ($active -join ',') '新しいウィンドウのアクティブなペイン'
                Assert-True ($title.StartsWith('b - ')) "新しいウィンドウの題「$title」"
            } finally {
                [void][MdxAppCheck.Win32]::PostMessageW([IntPtr]$window.Handle, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero)
                [void](Wait-Until -Message '新しいウィンドウが閉じる' -Condition { -not [MdxAppCheck.Win32]::IsWindow([IntPtr]$window.Handle) })
            }
            "新しいウィンドウ: $((@($ui.Lists) | ForEach-Object { $_.Name }) -join '・')、アクティブなペイン 2、題「$title」"
        }
        Invoke-Step -Session $s -Id 'P95-07' -Item '#95 の 8' -What '3 つ並べのまま閉じる（settings.json に並べ方とペインのフォルダ）' -Body {
            # ペイン 1 を a のフォルダ表示にしてから閉じる（検索結果なら下のフォルダを覚える）
            # 最後に選んだ並べ方が起動の並べ方になる（02 §5.1）。P95-05 でタブ 2 を 1 つ並べにしたので、3 つ（左右）を選び直す
            Set-PaneLayout $s '3 つ（左右）'
            Click-PaneHeader $s 1
            Assert-ActivePane $s 1 'a'
            $script:GroupState.Closed = $true
            '3 つ（左右）を選び直し、ペイン 1: a・2: b・3: c のまま閉じる（次の起動で確かめる）'
        }
    }, {
        param($s, $ws)
        $files = $ws.FilesDir
        Invoke-Step -Session $s -Id 'P95-08' -Item '#95 の 8' -What '開き直すと 3 つ並べで、ペイン 1 は前回のフォルダ、ペイン 2・3 は閉じたときのフォルダ' -Body {
            $settings = (Get-Settings $ws).Explorer
            $names = Wait-Until -Message '3 つ並べのペイン' -Condition { $n = @(Get-PaneListNames $s); if ($n.Count -eq 3) { ,$n } else { $null } }
            [void](Save-Shot -Name 'reopened')
            # 引数なしの起動では、検索ボックスにフォーカスを置いてペイン 1 に候補を出す（02 §3.1）。題とパンくずはペイン 1 のフォルダ
            $first = $names[0]
            Assert-True ((Get-Title $s).StartsWith('a - ')) "題「$(Get-Title $s)」（a のはず）"
            Assert-Equal 'a' (@(Get-CrumbNames $s)[-1]) 'パンくずの最後'
            $box = Focus-SearchBox $s
            Send-PostedKey -Handle $box -Key Esc
            $names = Wait-Until -Message 'ペイン 1 がフォルダ表示' -Condition { $n = @(Get-PaneListNames $s); if ($n[0] -eq 'ペイン 1: a') { ,$n } else { $null } }
            Assert-Equal 'ペイン 1: a|ペイン 2: b|ペイン 3: c' ($names -join '|') '開き直したペイン'
            Assert-Equal 'ThreeSideBySide' $settings.PaneLayout 'settings.json の PaneLayout'
            "起動の直後は「$first」（引数なしの起動の候補表示）・題とパンくずは a、Esc で $($names -join '・')。settings.json: PaneLayout $($settings.PaneLayout)、LastFolder …\$(Split-Path $settings.LastFolder -Leaf)、PaneFolders $((@($settings.PaneFolders) | ForEach-Object { if ($_) { Split-Path $_ -Leaf } else { '(なし)' } }) -join '・')"
        }
        Invoke-Step -Session $s -Id 'P95-09' -Item '#95 の 9' -What '1 つ並べに戻すと見出しが出ず、今までと同じ見た目（画像）' -Body {
            Set-PaneLayout $s '1 つ'
            $ui = Get-Ui $s
            Assert-Equal 0 @($ui.Headers).Count '1 つ並べの見出し'
            Assert-Equal 'ペイン 1: a' (@(Get-PaneListNames $s $ui) -join '|') '1 つ並べのペイン'
            Assert-True ((Get-Title $s).StartsWith('a - ')) "題「$(Get-Title $s)」"
            [void](Save-Shot -Name 'one')
            "1 つ並べ: 見出しなし、ペイン 1: a"
        }
    })
}

#endregion

#region 確かめ: 2 つのペインの間の操作（07 §3 の #96）

function Get-RowPoint($List, [string]$Name, [switch]$Text) {
    # 行の画面の位置。Text なら名前の文字の上（アイコンの右）、でなければ行の右の空いた所
    $item = @(Get-Items $List | Where-Object { $_.Name -eq $Name })
    if ($item.Count -eq 0) { throw "一覧に「$Name」がない" }
    $item = $item[0]
    $dpi = Get-WindowDpi $List
    if ($Text) { return @(([int]($item.Left + 40 * $dpi / 96)), $item.CenterY) }
    $rect = Get-Rect $List
    return @(([math]::Min($item.Left + $item.Width - 20, $rect.Right - 30)), $item.CenterY)
}

function Get-BlankPoint($List) {
    # 一覧の行のない所（最後の行の下）の画面の位置
    $rect = Get-Rect $List
    $items = @(Get-Items $List)
    $y = $rect.Bottom - 40
    if ($items.Count -gt 0) {
        $last = $items[-1]
        $below = $last.Top + $last.Height + 40
        if ($below -lt $rect.Bottom - 20) { $y = $below }
    }
    return @(($rect.Left + 60), $y)
}

function Get-FileHashText([string]$Path) { return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash }

function Invoke-Pane95TreeGroup {
    # 表示中のフォルダまでツリーを開く（P95-10）。確認用のフォルダは %TEMP%（隠しフォルダの AppData の下）にあり、隠しファイルを表示しないと、ツリーは
    # AppData の手前で止まる（02 §4.1。その名前がないところで止める）。ほかの確かめの件数を変えないよう、隠しファイルを表示する別の組にする（M4-216）
    Invoke-Group -Name 'P95T' -Ids @('P95-10', 'P95-11', 'P95-12') -Settings @{ Explorer = @{ ExpandTreeToCurrentFolder = $true; ShowHidden = $true } } -PhaseArguments @('<files>') -Phases @({
        param($s, $ws)
        $files = $ws.FilesDir
        Set-PaneLayout $s '3 つ（左右）'
        Open-InPane $s 1 (Join-Path $files 'a')
        Open-InPane $s 2 (Join-Path $files 'b')
        Open-InPane $s 3 (Join-Path $files 'c')
        Invoke-Step -Session $s -Id 'P95-10' -Item '#95 の 2（ツリー）' -What '設定「表示中のフォルダまでツリーを開く」が ON のとき、サイドバーのツリーがアクティブなペインのフォルダまで開いて選ばれる' -Body {
            $seen = @()
            foreach ($p in 1, 2, 3) {
                $name = @('a', 'b', 'c')[$p - 1]
                Click-PaneHeader $s $p
                if ($p -eq 1) {
                    # 見出しのクリックで替わらない（すでにアクティブ）ときのため、アドレスバーで同じフォルダへ移り直す
                    Open-Address -Session $s -Path (Join-Path $files $name)
                }
                $ok = $true
                try { [void](Wait-Until -TimeoutMs 6000 -Message "ツリーで $name が選ばれる" -Condition { (@(Get-TreeSelected $s) -join ',') -eq $name }) } catch { $ok = $false }
                $expanded = @(Get-MsaaChildren (Get-Ui $s).Tree 400 | Where-Object { $_.State -band 0x200 } | ForEach-Object { $_.Name })
                $seen += "ペイン $p（$name）: 選ばれた項目「$((@(Get-TreeSelected $s)) -join '、')」・開いている項目「$($expanded -join '、')」"
                if (-not $ok) {
                    [void](Save-Shot -Name "tree$p")
                    throw ("ツリーがアクティブなペインのフォルダまで開かない。" + ($seen -join '。'))
                }
            }
            $seen -join '。'
        }
        Invoke-Step -Session $s -Id 'P95-11' -Item '07 §1 の 438（M4-219）' -What '表示中のフォルダまで開ききれない（隠しフォルダを出していない）ときは、ツリーの選択を外す（本物のキー）' -Body {
            # 隠しファイルを出さないと、確認用のフォルダの上の AppData がツリーに出ないので、開くのは途中で止まる
            $before = @(Get-TreeSelected $s) -join '、'
            if (-not $before) { throw 'ツリーで何も選ばれていない（P95-10 の後のはず）' }
            Use-RealInput -Session $s
            Send-Keys -Session $s -Keys 'Ctrl+H'
            Start-Sleep -Milliseconds 1500
            Open-InPane $s 1 (Join-Path $files 'a')
            $cleared = $true
            try { [void](Wait-Until -TimeoutMs 6000 -Message 'ツリーの選択が外れる' -Condition { @(Get-TreeSelected $s).Count -eq 0 }) } catch { $cleared = $false }
            $after = @(Get-TreeSelected $s) -join '、'
            # 隠しファイルの表示を戻す（設定は確認用の保存先のもの）
            Set-AppForeground -Session $s
            Send-Keys -Session $s -Keys 'Ctrl+H'
            if (-not $cleared) {
                [void](Save-Shot -Name 'tree-stopped')
                throw "開ききれないのに、ツリーで「$after」が選ばれたまま（前は「$before」）"
            }
            "前は「$before」→ 隠しファイルを出さずに a へ移ると、選択なし"
        }
        Invoke-Step -Session $s -Id 'P95-12' -Item '#91 の 4（M4-220）' -What '中にフォルダのないフォルダの下に、外でフォルダを作ってすぐ移ると、ツリーもそこまで開く' -Body {
            # a には中にフォルダがない（ツリーの a には開閉の印がない）
            Open-InPane $s 1 (Join-Path $files 'a')
            [void](Wait-Until -TimeoutMs 6000 -Message 'ツリーで a が選ばれる' -Condition { (@(Get-TreeSelected $s) -join ',') -eq 'a' })
            $made = Join-Path $files 'a\newone'
            New-Item -ItemType Directory -Path $made | Out-Null
            Open-Address -Session $s -Path $made
            $ok = $true
            try { [void](Wait-Until -TimeoutMs 6000 -Message 'ツリーで newone が選ばれる' -Condition { (@(Get-TreeSelected $s) -join ',') -eq 'newone' }) } catch { $ok = $false }
            if (-not $ok) {
                [void](Save-Shot -Name 'tree-newone')
                throw "ツリーが newone まで開かない（選ばれた項目「$((@(Get-TreeSelected $s)) -join '、')」）"
            }
            'a を選んだ後、外で a\newone を作って移ると、ツリーで newone が選ばれる'
        }
    })
}

function Invoke-Pane96Group {
    Invoke-Group -Name 'P96' -Ids @('P96-01', 'P96-02', 'P96-03', 'P96-04', 'P96-05', 'P96-06', 'P96-07') -PhaseArguments @('a') -Phases @({
        param($s, $ws)
        $files = $ws.FilesDir
        Set-PaneLayout $s '2 つ（左右）'
        Open-InPane $s 2 (Join-Path $files 'b')
        Click-PaneHeader $s 1
        Invoke-Step -Session $s -Id 'P96-01' -Item '#96 の 1' -What 'ペイン 1 で F2 の名前の変更の途中に、ペイン 2 の一覧を押すと名前が確定する（ペイン 1 の行は新しい名前、ペイン 2 の名前はそのまま）' -Body {
            $list1 = Get-List $s 1
            Select-Row -Session $s -List $list1 -Name 'a-data.txt'
            Send-PostedKey -Handle $list1 -Key F2
            $edit = Wait-Until -Message '名前の欄' -Condition { @(Find-ChildWindow -Parent ([IntPtr]$list1) -Class 'Edit' -VisibleOnly) | Select-Object -First 1 }
            Set-ControlText -Handle $edit.Handle -Text 'a-data-renamed.txt'
            [void](Focus-List $s 2)
            [void](Wait-Until -Message 'ディスクの名前が変わる' -Condition { Test-Path -LiteralPath (Join-Path $files 'a\a-data-renamed.txt') })
            [void](Wait-ListNames -List $list1 -Expected @('a-data-renamed.txt') -Contains)
            Assert-True (@(Get-ItemNames $list1) -notcontains 'a-data.txt') 'ペイン 1 に前の名前が残っている'
            [void](Wait-ListNames -List (Get-List $s 2) -Expected @('b-sub', 'b-data.txt', 'b-note.md'))
            Assert-Equal '2' (@(Get-ActivePaneByHeader $s) -join ',') 'アクティブなペイン'
            "ペイン 1: $((Get-ItemNames $list1) -join '、')。ペイン 2: $((Get-ItemNames (Get-List $s 2)) -join '、')（アクティブ）"
        }
        Invoke-Step -Session $s -Id 'P96-02' -Item '#96 の 2' -What 'IME の変換の途中にほかのペインを押す' -Body {
            Skip-Step 'IME の変換の途中は道具で作れない（本物の IME の操作が要る）。利用者に頼む'
        }
        Invoke-Step -Session $s -Id 'P96-03' -Item '#96 の 2' -What 'プレビューを押してから F6 で、次のペインがアクティブになり、その一覧にフォーカスが移る（本物のマウスとキー）' -Body {
            Click-PaneHeader $s 1
            $skip = @(Get-LogLines $s).Count
            Select-Row -Session $s -List (Get-List $s 1) -Name 'a-note.md'
            [void](Wait-Until -Message 'プレビュー' -Condition { (Get-PreviewLabel $s $skip) -like '*a-note.md' })
            Start-Sleep -Milliseconds 500
            $ui = Get-Ui $s
            # プレビューの WebView2 の窓（Chrome_WidgetWin_1）の、ウィンドウに見えている範囲の下のほう（文書の下の空いた所）を押す
            $web = Get-Rect $ui.Web
            $main = Get-Rect $s.MainWindow
            $x = [int](([math]::Max($web.Left, $main.Left) + [math]::Min($web.Right, $main.Right)) / 2)
            $y = [int]([math]::Min($web.Bottom, $main.Bottom) - 80)
            Set-AppForeground -Session $s
            Use-RealInput -Session $s -Xy @($x, $y)
            Send-RealClick -Session $s -X $x -Y $y
            Start-Sleep -Milliseconds 400
            $focus = Get-FocusedHandle -Session $s
            $lists = @($ui.Lists | ForEach-Object { [IntPtr]$_.Handle })
            Assert-True ($lists -notcontains $focus) 'プレビューを押してもフォーカスが一覧にある'
            Send-Keys -Session $s -Keys 'F6'
            [void](Wait-Until -Message 'F6 でペイン 2' -Condition { (@(Get-ActivePaneByHeader $s) -join ',') -eq '2' })
            [void](Wait-Until -Message 'ペイン 2 の一覧にフォーカス' -Condition { (Get-FocusedHandle -Session $s) -eq [IntPtr](Get-List $s 2) })
            "プレビューを押す（フォーカス $focus）→ F6 → ペイン 2 がアクティブで、一覧にフォーカス"
        }
        Invoke-Step -Session $s -Id 'P96-04' -Item '#96 の 3' -What 'ペイン 1 からペイン 2 の空いた所へドラッグで移す（ペイン 2 がアクティブ、両方の一覧が替わる。本物のマウス）' -Body {
            Click-PaneHeader $s 1
            $list1 = Get-List $s 1
            $list2 = Get-List $s 2
            Select-Row -Session $s -List $list1 -Name 'a-note.md'
            $from = Get-RowPoint $list1 'a-note.md' -Text
            $to = Get-BlankPoint $list2
            Set-AppForeground -Session $s
            Use-RealInput -Session $s -Xy @($from[0], $from[1], $to[0], $to[1])
            Send-RealDrag -Session $s -From $from -To $to -HoverMs 400
            # 落とした直後からのアクティブなペイン（見出しの色）とフォーカスの移り変わりを残す（替わらないときの手がかり）
            $trace = @()
            for ($i = 0; $i -lt 8; $i++) {
                $focus = Get-FocusedHandle -Session $s
                $where = if ($focus -eq [IntPtr]$list1) { '一覧 1' } elseif ($focus -eq [IntPtr]$list2) { '一覧 2' } else { "$focus" }
                $trace += "$(@(Get-ActivePaneByHeader $s) -join ',')/$where"
                Start-Sleep -Milliseconds 150
            }
            $script:GroupState.DropTrace = $trace -join ' '
            [void](Wait-Until -TimeoutMs 8000 -Message 'b に移る' -Condition { (Test-Path -LiteralPath (Join-Path $files 'b\a-note.md')) -and -not (Test-Path -LiteralPath (Join-Path $files 'a\a-note.md')) })
            [void](Wait-ListNames -List $list2 -Expected @('a-note.md') -Contains)
            [void](Wait-Until -Message 'ペイン 1 から消える' -Condition { @(Get-ItemNames $list1) -notcontains 'a-note.md' })
            try {
                [void](Wait-Until -Message 'ペイン 2 がアクティブ' -Condition { (@(Get-ActivePaneByHeader $s) -join ',') -eq '2' })
            } catch {
                throw "ファイルは b に移り、両方の一覧も替わったが、ペイン 2 がアクティブにならない（題「$(Get-Title $s)」。落とした直後からのアクティブなペイン/フォーカス: $($script:GroupState.DropTrace)）"
            }
            "ペイン 1: $((Get-ItemNames $list1) -join '、')。ペイン 2: $((Get-ItemNames $list2) -join '、')（アクティブ）"
        }
        Invoke-Step -Session $s -Id 'P96-05' -Item '#96 の 3' -What 'ペイン 1 からペイン 2 のフォルダの行へ Ctrl を押したままドラッグでコピー（本物のマウスとキー）' -Body {
            Click-PaneHeader $s 1
            $list1 = Get-List $s 1
            $list2 = Get-List $s 2
            Select-Row -Session $s -List $list1 -Name 'shared.md'
            $from = Get-RowPoint $list1 'shared.md' -Text
            $to = Get-RowPoint $list2 'b-sub' -Text
            Set-AppForeground -Session $s
            Use-RealInput -Session $s -Xy @($from[0], $from[1], $to[0], $to[1])
            try {
                Send-RealDrag -Session $s -From $from -To $to -HoverMs 300 -OnHover {
                    [MdxAppCheck.Win32]::keybd_event([byte]0x11, 0, 0, [UIntPtr]::Zero)
                    Start-Sleep -Milliseconds 400
                }
            } finally { Reset-Modifiers }
            [void](Wait-Until -TimeoutMs 8000 -Message 'b-sub にコピー' -Condition { Test-Path -LiteralPath (Join-Path $files 'b\b-sub\shared.md') })
            Assert-True (Test-Path -LiteralPath (Join-Path $files 'a\shared.md')) 'コピーのはずが、もとのファイルがない（移った）'
            Assert-True (@(Get-ItemNames $list1) -contains 'shared.md') 'ペイン 1 から shared.md が消えた'
            try {
                [void](Wait-Until -Message 'ペイン 2 がアクティブ' -Condition { (@(Get-ActivePaneByHeader $s) -join ',') -eq '2' })
            } catch {
                throw "コピーはできた（a\shared.md は残り、b\b-sub\shared.md ができた）が、ペイン 2 がアクティブにならない（題「$(Get-Title $s)」）"
            }
            'a\shared.md を b\b-sub へコピー（もとは残る）。ペイン 2 がアクティブ'
        }
        Invoke-Step -Session $s -Id 'P96-06' -Item '#96 の 4' -What 'ペイン 2 の一覧にフォーカスがあるとき、ペイン 1 の見出しを押すとペイン 1 の一覧へ移り、↓ で選択とプレビューが動く。検索ボックスにフォーカスがあるときは、見出しを押しても検索ボックスのまま' -Body {
            $list1 = Get-List $s 1
            $names = @(Get-ItemNames $list1)
            $first = $names[0]
            $next = $names[1]
            Select-Row -Session $s -List $list1 -Name $first
            [void](Focus-List $s 2)
            Click-PaneHeader $s 1
            [void](Wait-Until -Message 'ペイン 1 の一覧にフォーカス' -Condition { (Get-FocusedHandle -Session $s) -eq [IntPtr]$list1 })
            $skip = @(Get-LogLines $s).Count
            Send-PostedKey -Handle $list1 -Key Down
            [void](Wait-Until -Message "↓ で次の行（$next）" -Condition { (@(Get-SelectedNames $list1) -join '|') -eq $next })
            [void](Wait-Until -Message 'プレビューが替わる' -Condition { (Get-PreviewLabel $s $skip) -like "*$next" })
            $box = Focus-SearchBox $s
            Click-PaneHeader $s 2
            Start-Sleep -Milliseconds 300
            Assert-Equal $box (Get-FocusedHandle -Session $s) '見出しを押した後のフォーカス（検索ボックスのはず）'
            "ペイン 2 の一覧 → ペイン 1 の見出し: ペイン 1 の一覧にフォーカス、↓ で $first → $next とプレビュー。検索ボックス → ペイン 2 の見出し: 検索ボックスのまま"
        }
        Invoke-Step -Session $s -Id 'P96-07' -Item '#96 の 5' -What '遅い場所での操作' -Body {
            Skip-Step '遅い場所（応答の遅い共有など）は確認用のフォルダの中で作れない'
        }
    })
}

#endregion

#region 確かめ: ほかのペインへ移すときの名前の衝突（07 §3 の #97 の 3）

function Invoke-Pane97Group {
    Invoke-Group -Name 'P97' -Ids @('P97-01') -PhaseArguments @('a') -Phases @({
        param($s, $ws)
        $files = $ws.FilesDir
        Invoke-Step -Session $s -Id 'P97-01' -Item '#97 の 3' -What '右クリックの「ほかのペインへ移動 > 3: c」で、c に同じ名前のファイルがあると OS の確かめが出る（閉じて取り消し、ファイルは変わらない。本物のマウス）' -Body {
            Set-PaneLayout $s '3 つ（左右）'
            Open-InPane $s 2 (Join-Path $files 'b')
            Open-InPane $s 3 (Join-Path $files 'c')
            Click-PaneHeader $s 1
            $source = Join-Path $files 'a\shared.md'
            $target = Join-Path $files 'c\shared.md'
            $hashes = @((Get-FileHashText $source), (Get-FileHashText $target))
            $list1 = Get-List $s 1
            Select-Row -Session $s -List $list1 -Name 'shared.md'
            $before = @(Get-AppWindow -Session $s | ForEach-Object { $_.Handle })
            Select-Row -Session $s -List $list1 -Name 'shared.md' -Button Right
            $menu = Wait-Until -Message '右クリックのメニュー' -Condition { @(Get-PopupMenus $s) | Select-Object -First 1 }
            Start-Sleep -Milliseconds 300
            $entry = @(Get-PopupMenuItems $menu | Where-Object { ($_.Text -replace '&', '') -like 'ほかのペインへ移動*' })
            if ($entry.Count -eq 0) { Close-PopupMenus $s; throw "メニューに「ほかのペインへ移動」がない（$((Get-PopupMenuItems $menu | ForEach-Object { $_.Text }) -join '、')）" }
            Set-AppForeground -Session $s
            Send-RealClick -Session $s -X ([int](($entry[0].Left + $entry[0].Right) / 2)) -Y ([int](($entry[0].Top + $entry[0].Bottom) / 2))
            $sub = Wait-Until -Message 'サブメニュー' -Condition { $m = @(Get-PopupMenus $s); if ($m.Count -ge 2) { $m | Where-Object { $_.Handle -ne $menu.Handle } | Select-Object -First 1 } else { $null } }
            Start-Sleep -Milliseconds 300
            $subEntries = @(Get-PopupMenuItems $sub)
            [void](Save-Shot -Name 'submenu')
            # 項目はペインの見出しの縮めない文字（「3: <フルパス>」。M4-235）
            $c = @($subEntries | Where-Object { ($_.Text -replace '&&', '&') -eq "3: $(Join-Path $files 'c')" })
            if ($c.Count -eq 0) { Close-PopupMenus $s; throw "サブメニューに「3: $(Join-Path $files 'c')」がない（$(($subEntries | ForEach-Object { $_.Text }) -join '、')）" }
            Send-RealClick -Session $s -X ([int](($c[0].Left + $c[0].Right) / 2)) -Y ([int](($c[0].Top + $c[0].Bottom) / 2))
            $dialog = Wait-Until -TimeoutMs 10000 -Message 'OS の確かめ（名前の衝突）' -Condition {
                @(Get-AppWindow -Session $s | Where-Object { $before -notcontains $_.Handle -and $_.Class -ne '#32768' -and $_.Title -ne '' -and $_.Handle -ne $s.MainWindow }) | Select-Object -First 1
            }
            Start-Sleep -Milliseconds 800
            [void](Save-Shot -Name 'conflict' -Handle $dialog.Handle)
            $info = "「$($dialog.Title)」（$($dialog.Class)）"
            [void][MdxAppCheck.Win32]::PostMessageW([IntPtr]$dialog.Handle, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero)
            [void](Wait-Until -TimeoutMs 8000 -Message 'OS の確かめが閉じる' -Condition { -not [MdxAppCheck.Win32]::IsWindowVisible([IntPtr]$dialog.Handle) })
            Start-Sleep -Milliseconds 1500
            Assert-True ((Test-Path -LiteralPath $source) -and (Test-Path -LiteralPath $target)) 'どちらかの shared.md がない'
            Assert-Equal ($hashes -join ',') (@((Get-FileHashText $source), (Get-FileHashText $target)) -join ',') 'shared.md の中身（a と c）'
            $errors = @(Get-ErrorLines $s)
            Assert-Equal 0 $errors.Count "ログの ERROR（$($errors -join ' / ')）"
            "サブメニュー $(($subEntries | ForEach-Object { $_.Text -replace '&', '' }) -join '・') → 「3: c」→ OS の確かめ $info → 閉じる（WM_CLOSE）→ a と c の shared.md は変わらない"
        }
    })
}

#endregion

#region 確かめ: ペインの見出しのフルパス（M4-235。02 §5.1）

function Get-HeaderText($s, [int]$Pane) {
    $found = @((Get-Ui $s).Headers | Where-Object { $_.Pane -eq $Pane })
    if ($found.Count -eq 0) { throw "ペイン $Pane の見出しが見えていない" }
    return $found[0].Text
}

function Test-HeaderPlace([string]$Text, [int]$Pane, [string]$Path) {
    <#
    .SYNOPSIS
        見出し（メニューの項目も）Text が「Pane: Path」か、Path の頭と末尾のフォルダ名を残して間を「…」にした形（最後の名前だけでも入らなければ、
        その名前の頭を「…」にした形）か。縮めていれば $true、そのままなら $false。どちらでもなければ止める。
    #>
    $prefix = "${Pane}: "
    if (-not $Text.StartsWith($prefix, [StringComparison]::Ordinal)) { throw "「$Text」の番号が $Pane でない" }
    $place = $Text.Substring($prefix.Length)
    if ($place -eq $Path) { return $false }
    if ($place -match '^([A-Za-z]:\\)…\\(.+)$' -and $Path.StartsWith($Matches[1], [StringComparison]::OrdinalIgnoreCase) -and
        $Path.EndsWith('\' + $Matches[2], [StringComparison]::OrdinalIgnoreCase)) { return $true }
    if ($place -match '^([A-Za-z]:\\)…([^\\]+)$' -and $Path.StartsWith($Matches[1], [StringComparison]::OrdinalIgnoreCase) -and
        $Path.EndsWith($Matches[2], [StringComparison]::OrdinalIgnoreCase) -and $Path.Substring($Path.LastIndexOf('\') + 1).Length -gt $Matches[2].Length) { return $true }
    throw "「$Text」が「${Pane}: $Path」でも、それを縮めた形でもない"
}

function Invoke-PaneHeaderGroup {
    Invoke-Group -Name 'HDR' -Index -Ids @('HDR-01', 'HDR-02', 'HDR-03', 'HDR-04') -PhaseArguments @('<files>') -Prepare {
        param($ws)
        $base = Get-Date '2026-01-01 09:00'
        Write-TextFile (Join-Path $ws.FilesDir 'Projects\Customer Alpha Holdings\Department of Information Systems\2026\Certificates\SSI\ssl.md') "# ssl`r`n" $base
        Write-TextFile (Join-Path $ws.FilesDir 'R&D\plan.md') "# plan`r`n" $base
    } -Phases @({
        param($s, $ws)
        $files = $ws.FilesDir
        $deep = Join-Path $files 'Projects\Customer Alpha Holdings\Department of Information Systems\2026\Certificates\SSI'
        $rnd = Join-Path $files 'R&D'
        $zip = Join-Path $files 'arch.zip\docs'
        Invoke-Step -Session $s -Id 'HDR-01' -Item 'M4-236' -What '3 つ並べの見出しがフルパス（長いパスは頭と末尾のフォルダ名を残して間を「…」。「&」の名前・zip の中も）' -Body {
            Set-PaneLayout $s '3 つ（左右）'
            Open-InPane $s 1 $deep
            Open-InPane $s 2 $rnd
            Open-InPane $s 3 $zip
            $h = @(1..3 | ForEach-Object { Get-HeaderText $s $_ })
            Assert-True (Test-HeaderPlace $h[0] 1 $deep) "長いパスを縮めていない: $($h[0])"
            Assert-True ($h[0].EndsWith('\SSI', [StringComparison]::Ordinal)) "末尾のフォルダ名がない: $($h[0])"
            $rndShort = Test-HeaderPlace $h[1] 2 $rnd
            Assert-True ($h[1].EndsWith('\R&D', [StringComparison]::Ordinal)) "「&」の名前: $($h[1])"
            $zipShort = Test-HeaderPlace $h[2] 3 $zip
            [void](Save-Shot -Name 'headers-three')
            "見出し: $($h -join ' ／ ')（R&D は$(if ($rndShort) { '縮めた' } else { 'そのまま' })、zip は$(if ($zipShort) { '縮めた' } else { 'そのまま' })）"
        }
        Invoke-Step -Session $s -Id 'HDR-02' -Item 'M4-236' -What '窓を狭める・戻す・2 つ並べにすると、見出しを縮め直す（末尾のフォルダ名は残る）' -Body {
            $before = Get-HeaderText $s 1
            $rect = Get-Rect $s.MainWindow
            $steps = @()
            try {
                # 窓を狭めると、プレビューの幅は保ったまま一覧の側が狭まる。見出しの幅は一覧の幅とそろう（文字を替えたラベルが、デザイナの
                # 幅のまま残らない。M4-235）
                $headerWidth = (Get-Rect (@((Get-Ui $s).Headers)[0].Handle)).Width
                $listWidth = 0
                foreach ($ratio in 0.8, 0.7, 0.6) {
                    Set-WindowSize $s.MainWindow ([int]($rect.Width * $ratio)) $rect.Height
                    Start-Sleep -Milliseconds 500
                    $width = (Get-Rect (@((Get-Ui $s).Headers)[0].Handle)).Width
                    $listWidth = (Get-Rect (Get-List $s 1)).Width
                    $steps += "$ratio「$(Get-HeaderText $s 1)」（見出しの幅 $width px、一覧 $listWidth px）"
                    if ($width -lt $headerWidth * 0.8) { break }
                }
                $narrow = Wait-Until -Message "狭めた見出し（$($steps -join '、')）" -Condition { $t = Get-HeaderText $s 1; if ($t -ne $before) { $t } else { $null } }
                [void](Save-Shot -Name 'headers-narrow')
                Assert-Equal $listWidth (Get-Rect (@((Get-Ui $s).Headers)[0].Handle)).Width '狭めた見出しの幅（一覧の幅とそろう）'
                Assert-True (Test-HeaderPlace $narrow 1 $deep) "狭めた見出し: $narrow"
                Assert-True ($narrow.Length -lt $before.Length -and $narrow.EndsWith('\SSI', [StringComparison]::Ordinal)) "狭めても短くならない・末尾がない: $before → $narrow"
            } finally {
                Set-WindowSize $s.MainWindow $rect.Width $rect.Height
            }
            [void](Wait-Until -Message '戻した見出し' -Condition { if ((Get-HeaderText $s 1) -eq $before) { $true } else { $null } })
            Click-PaneHeader $s 1
            Set-PaneLayout $s '2 つ（左右）'
            $two = Get-HeaderText $s 1
            [void](Save-Shot -Name 'headers-two')
            [void](Test-HeaderPlace $two 1 $deep)
            Assert-True ($two.Length -gt $before.Length) "2 つにしても長くならない: $before → $two"
            Set-PaneLayout $s '3 つ（左右）'
            Open-InPane $s 3 $zip
            "3 つ「$before」→ 狭めて $($steps -join '、') → 戻して同じ → 2 つ「$two」"
        }
        Invoke-Step -Session $s -Id 'HDR-03' -Item 'M4-236' -What '「ほかのペインへコピー」の項目がフルパス（100 文字を超えるパスだけ縮める）。検索結果の見出しは「検索: …」' -Body {
            Click-PaneHeader $s 2
            $list2 = Get-List $s 2
            Select-Row -Session $s -List $list2 -Name 'plan.md'
            Select-Row -Session $s -List $list2 -Name 'plan.md' -Button Right
            $menu = Wait-Until -Message '右クリックのメニュー' -Condition { @(Get-PopupMenus $s) | Select-Object -First 1 }
            Start-Sleep -Milliseconds 300
            $entries = @(Get-PopupMenuItems $menu.Handle)
            $index = -1
            for ($i = 0; $i -lt $entries.Count; $i++) { if (($entries[$i].Text -replace '&', '') -like 'ほかのペインへコピー*') { $index = $i; break } }
            if ($index -lt 0) { Close-PopupMenus $s; throw "メニューに「ほかのペインへコピー」がない（$(($entries | ForEach-Object { $_.Text }) -join '、')）" }
            # サブメニューはキーで開く（MN_SELECTITEM の後に →）
            [void][MdxAppCheck.Win32]::Send([IntPtr]$menu.Handle, 0x01E5, [IntPtr]$index, [IntPtr]::Zero)
            Send-PostedKey -Handle $menu.Handle -Key Right
            $sub = Wait-Until -Message 'サブメニュー' -Condition { $m = @(Get-PopupMenus $s); if ($m.Count -ge 2) { $m | Where-Object { $_.Handle -ne $menu.Handle } | Select-Object -First 1 } else { $null } }
            Start-Sleep -Milliseconds 300
            $subEntries = @(Get-PopupMenuItems $sub.Handle)
            [void](Save-Shot -Name 'headers-menu')
            Close-PopupMenus $s
            # メニューを閉じた後、アプリが一覧（ペイン 2）へフォーカスを戻し終えるのを待つ（すぐにペイン 3 の見出しを押すと、戻るフォーカスで
            # アクティブなペインが 2 に戻り、検索がペイン 2 で走ることがあった。100% の大きさで描くようになって、間が詰まった。2026-12-23）
            Start-Sleep -Milliseconds 700
            $texts = @($subEntries | ForEach-Object { $_.Text -replace '&&', '&' })
            Assert-Equal 2 $texts.Count "サブメニューの項目（$($texts -join '、')）"
            Assert-True (Test-HeaderPlace $texts[0] 1 $deep) "100 文字を超えるパスを縮めていない: $($texts[0])"
            Assert-True ($texts[0].Length - 3 -le 100 -and $texts[0].EndsWith('\SSI', [StringComparison]::Ordinal)) "100 文字に縮めていない: $($texts[0])"
            Assert-Equal "3: $zip" $texts[1] 'zip の中のペインの項目'
            Assert-True $subEntries[1].Grayed 'zip の中のペインの項目が淡くない'
            # 検索結果の見出しは今までどおり
            Click-PaneHeader $s 3
            Open-InPane $s 3 $files
            Set-SearchText -Session $s -Text 'plan'
            [void](Wait-Results -Session $s -Pane 3 -Contains @('plan.md'))
            $search = Get-HeaderText $s 3
            Assert-Equal '3: 検索: plan' $search '検索結果の見出し'
            $errors = @(Get-ErrorLines $s)
            Assert-Equal 0 $errors.Count "ログの ERROR（$($errors -join ' / ')）"
            "サブメニュー: $($texts -join ' ／ ')（3 は淡い）。検索結果の見出し「$search」"
        }
        Invoke-Step -Session $s -Id 'HDR-04' -Item 'M4-236' -What 'アクティブでないペインで開けなかったとき、長いパスを縮めても「（開けません）」の印が残る' -Body {
            $gone = Join-Path $files 'Projects\Customer Alpha Holdings\Department of Information Systems\2026\Removed Later'
            [void][IO.Directory]::CreateDirectory($gone)
            Open-InPane $s 2 $gone
            Click-PaneHeader $s 1
            # 別のタブにいる間に消し、戻ってタブを出し直す（アクティブでないペイン 2 が読み込めない）
            Invoke-AccChild (Get-Ui $s).Tabs '新しいタブ'
            [void](Wait-Until -Message 'タブが 2 つ' -Condition { @(Get-Tabs $s).Count -eq 2 })
            Start-Sleep -Milliseconds 500
            [IO.Directory]::Delete($gone)
            Select-Tab $s 0
            $text = Wait-Until -Message '「（開けません）」の印' -Condition { $t = Get-HeaderText $s 2; if ($t.EndsWith('（開けません）', [StringComparison]::Ordinal)) { $t } else { $null } }
            [void](Save-Shot -Name 'headers-unreadable')
            # 番号と印は残し、残りの幅にパスを縮める（幅によっては、最後の名前の頭も「…」になる）
            Assert-True (Test-HeaderPlace ($text.Substring(0, $text.Length - '（開けません）'.Length)) 2 $gone) "長いパスを縮めていない: $text"
            "アクティブでないペイン 2 の見出し「$text」"
        }
    })
}

#endregion

#region 確かめ: 外からの変更・ドロップの強調・拡大率（07 §3 の #94 の 7・8・9）

function Invoke-Misc94Group {
    Invoke-Group -Name 'M94' -Ids @('DROP-01', 'WATCH-01', 'WATCH-02', 'WATCH-03', 'WATCH-04', 'WATCH-05', 'WATCH-06', 'DPI-01') -Phases @({
        param($s, $ws)
        $files = $ws.FilesDir
        Invoke-Step -Session $s -Id 'DROP-01' -Item '#94 の 7' -What '一覧の上へドラッグすると、入る先のフォルダの行が強調される（本物のマウス。落とさずに Esc でやめる）' -Body {
            $list = Get-List $s 1
            [void](Wait-ListNames -List $list -Expected $script:TopNames)
            Select-Row -Session $s -List $list -Name 'alpha.md'
            $from = Get-RowPoint $list 'alpha.md' -Text
            $to = Get-RowPoint $list 'many' -Text
            $target = @(Get-Items $list | Where-Object { $_.Name -eq 'many' })[0]
            $other = @(Get-Items $list | Where-Object { $_.Name -eq 'nest' })[0]
            $script:DropProbe = $null
            $shot = Join-Path $s.ShotsDir 'DROP-01-hover.png'
            Set-AppForeground -Session $s
            Use-RealInput -Session $s -Xy @($from[0], $from[1], $to[0], $to[1])
            Send-RealDrag -Session $s -From $from -To $to -HoverMs 500 -Cancel -OnHover {
                [void](Save-ScreenImage -Handle $list -Path $shot)
                Add-Type -AssemblyName System.Drawing
                $rect = Get-Rect $list
                $bitmap = New-Object Drawing.Bitmap($shot)
                try {
                    $script:DropProbe = @{
                        Target = $bitmap.GetPixel(($target.Left + 3 - $rect.Left), ($target.CenterY - $rect.Top))
                        Other = $bitmap.GetPixel(($other.Left + 3 - $rect.Left), ($other.CenterY - $rect.Top))
                    }
                } finally { $bitmap.Dispose() }
            }
            $script:Current.Shots.Add($shot)
            if ($null -eq $script:DropProbe) { throw 'ドラッグの途中の画像を撮れなかった' }
            $highlight = [Drawing.SystemColors]::Highlight
            $t = $script:DropProbe.Target
            $o = $script:DropProbe.Other
            Assert-True ($t.R -eq $highlight.R -and $t.G -eq $highlight.G -and $t.B -eq $highlight.B) "入る先の行（many）が強調されていない（色 $($t.R),$($t.G),$($t.B)）"
            Assert-True (-not ($o.R -eq $highlight.R -and $o.G -eq $highlight.G -and $o.B -eq $highlight.B)) 'ほかの行（nest）まで強調されている'
            Start-Sleep -Milliseconds 500
            Assert-True (Test-Path -LiteralPath (Join-Path $files 'alpha.md')) 'やめたはずが alpha.md が動いた'
            "many の行が選択の色（$($t.R),$($t.G),$($t.B)）、nest は（$($o.R),$($o.G),$($o.B)）。Esc でやめて、ファイルは動かない"
        }
        Invoke-Step -Session $s -Id 'WATCH-01' -Item '#94 の 9' -What '表示中のフォルダを外で消すと、残っている上のフォルダへ移る' -Body {
            $inner = Join-Path $files 'nest\deep\inner'
            Open-Address -Session $s -Path $inner
            Start-Sleep -Milliseconds 500
            Remove-Item -LiteralPath $inner -Recurse -Force
            [void](Wait-Until -TimeoutMs 10000 -Message '上のフォルダ（deep）へ移る' -Condition { (Get-Title $s).StartsWith('deep - ') })
            $crumbs = @(Get-CrumbNames $s)
            Assert-Equal 'deep' $crumbs[-1] 'パンくずの最後'
            "inner を消す → 題「$(Get-Title $s)」、パンくず …$($crumbs[-2]) > $($crumbs[-1])"
        }
        Invoke-Step -Session $s -Id 'WATCH-02' -Item '#94 の 9' -What '表示中のフォルダの名前を外で変えると、一覧が新しい名前の場所を追う' -Body {
            $deep = Join-Path $files 'nest\deep'
            if (-not (Get-Title $s).StartsWith('deep - ')) { Open-Address -Session $s -Path $deep }
            Write-TextFile (Join-Path $deep 'deep-note.md') "# deep`r`n"
            [void](Wait-ListNames -List (Get-List $s 1) -Expected @('deep-note.md') -Contains -TimeoutMs 8000)
            [IO.Directory]::Move($deep, (Join-Path $files 'nest\deep2'))
            try {
                [void](Wait-Until -TimeoutMs 10000 -Message '題が deep2' -Condition { (Get-Title $s).StartsWith('deep2 - ') })
            } catch {
                # 追わなかった。そのときの表示と、F5 で何が起きるかを書いて失敗にする
                [void](Save-Shot -Name 'stale')
                $staleTitle = Get-Title $s
                $staleNames = (Get-ItemNames (Get-List $s 1)) -join '、'
                $list = Focus-List $s 1
                Send-PostedKey -Handle $list -Key F5
                Start-Sleep -Milliseconds 2500
                $crumbs = @(Get-CrumbNames $s)
                throw "deep → deep2 の後 10 秒、題「$staleTitle」・一覧「$staleNames」のまま（古いパスを出し続ける）。F5 の後は題「$(Get-Title $s)」・パンくず …$($crumbs[-2]) > $($crumbs[-1])・一覧「$((Get-ItemNames (Get-List $s 1)) -join '、')」"
            }
            [void](Wait-ListNames -List (Get-List $s 1) -Expected @('deep-note.md'))
            $crumbs = @(Get-CrumbNames $s)
            Assert-Equal 'deep2' $crumbs[-1] 'パンくずの最後'
            "deep → deep2 → 題「$(Get-Title $s)」、パンくず …$($crumbs[-2]) > $($crumbs[-1])、一覧 $((Get-ItemNames (Get-List $s 1)) -join '、')"
        }
        Invoke-Step -Session $s -Id 'WATCH-03' -Item '#94 の 9' -What '表示中のフォルダの上のフォルダの名前を外で変える（Windows が断るなら、07 §1 の 410 のとおり）' -Body {
            $shown = Join-Path $files 'nest\deep2'
            if (-not (Get-Title $s).StartsWith('deep2 - ')) { Open-Address -Session $s -Path $shown }
            try {
                [IO.Directory]::Move((Join-Path $files 'nest'), (Join-Path $files 'nest2'))
            } catch {
                Skip-Step "Windows が断った（$($_.Exception.InnerException.Message)）。表示中のフォルダの見張りが祖先の名前の変更を断るのは、07 §1 の 410 に書いてある既知の制約"
            }
            [void](Wait-Until -TimeoutMs 10000 -Message 'パンくずが nest2 > deep2' -Condition { $c = @(Get-CrumbNames $s); $c.Count -ge 2 -and $c[-1] -eq 'deep2' -and $c[-2] -eq 'nest2' })
            "nest → nest2 → パンくず …nest2 > deep2"
        }
        Invoke-Step -Session $s -Id 'WATCH-04' -Item '07 §1 の 437（M4-219）' -What '一覧で名前を編集している間に表示中のフォルダの名前を外で変えると、編集を終えてから新しい名前の場所へ移る' -Body {
            # 右クリックのメニュー（OS のメニュー）を出している間は、シェルがフォルダを開いていて Windows が名前の変更を断るので、名前の編集で確かめる
            # （WATCH-03 で Windows が断らなかったときは nest2 の下にある）
            $parent = if (Test-Path -LiteralPath (Join-Path $files 'nest2')) { Join-Path $files 'nest2' } else { Join-Path $files 'nest' }
            $shown = Join-Path $parent 'deep2'
            if (-not (Get-Title $s).StartsWith('deep2 - ')) { Open-Address -Session $s -Path $shown }
            $list = Get-List $s 1
            [void](Wait-ListNames -List $list -Expected @('deep-note.md'))
            Select-Row -Session $s -List $list -Name 'deep-note.md'
            Send-PostedKey -Handle $list -Key F2
            $edit = Wait-Until -Message '名前の欄' -Condition { @(Find-ChildWindow -Parent ([IntPtr]$list) -Class 'Edit' -VisibleOnly) | Select-Object -First 1 }
            try {
                [IO.Directory]::Move($shown, (Join-Path $parent 'deep3'))
                Start-Sleep -Milliseconds 1500
                $during = Get-Title $s
                $editing = [MdxAppCheck.Win32]::IsWindowVisible([IntPtr]$edit.Handle)
            } finally {
                if ([MdxAppCheck.Win32]::IsWindowVisible([IntPtr]$edit.Handle)) { Send-PostedKey -Handle $edit.Handle -Key Esc }
            }
            Assert-True $editing '名前の編集が先に終わった（編集の間に追わないことを確かめられない）'
            Assert-True ($during.StartsWith('deep2 - ')) "名前の編集の間に移った（題「$during」）"
            [void](Wait-Until -TimeoutMs 8000 -Message '編集をやめた後に題が deep3' -Condition { (Get-Title $s).StartsWith('deep3 - ') })
            [void](Wait-ListNames -List (Get-List $s 1) -Expected @('deep-note.md'))
            Assert-True (Test-Path -LiteralPath (Join-Path $parent 'deep3\deep-note.md')) 'やめたはずの名前の変更で deep-note.md の名前が変わった'
            "編集の間は題「$during」のまま → Esc でやめると「$(Get-Title $s)」"
        }
        Invoke-Step -Session $s -Id 'WATCH-05' -Item '07 §1 の 437（M4-219）' -What '表示中のフォルダを外でほかのフォルダへ移すと、消えたときと同じく残っている上のフォルダへ移る' -Body {
            $parent = if (Test-Path -LiteralPath (Join-Path $files 'nest2')) { Join-Path $files 'nest2' } else { Join-Path $files 'nest' }
            $shown = Join-Path $parent 'deep3'
            if (-not (Get-Title $s).StartsWith('deep3 - ')) { Open-Address -Session $s -Path $shown }
            Start-Sleep -Milliseconds 500
            $away = Join-Path $files 'moved-away'
            New-Item -ItemType Directory -Path $away | Out-Null
            [IO.Directory]::Move($shown, (Join-Path $away 'deep3'))
            $parentName = Split-Path -Leaf $parent
            [void](Wait-Until -TimeoutMs 10000 -Message "上のフォルダ（$parentName）へ移る" -Condition { (Get-Title $s).StartsWith($parentName + ' - ') })
            "$parentName\deep3 → moved-away\deep3 → 題「$(Get-Title $s)」"
        }
        Invoke-Step -Session $s -Id 'WATCH-06' -Item '07 §1 の 437（M4-219）' -What 'zip の中を出している間に、zip のあるフォルダの名前を外で変えると、新しい場所の同じ zip の中へ移る' -Body {
            $dir = Join-Path $files 'zipdir'
            New-Item -ItemType Directory -Path $dir | Out-Null
            Copy-Item -LiteralPath (Join-Path $files 'arch.zip') -Destination $dir
            Open-Address -Session $s -Path (Join-Path $dir 'arch.zip\docs')
            [void](Wait-ListNames -List (Get-List $s 1) -Expected @('zip-guide.md', 'zip-readme.md'))
            Start-Sleep -Milliseconds 500
            try {
                [IO.Directory]::Move($dir, (Join-Path $files 'zipdir2'))
            } catch {
                throw "zip を出している間に、zip のあるフォルダの名前を変えられなかった（$($_.Exception.InnerException.Message)）"
            }
            [void](Wait-Until -TimeoutMs 10000 -Message 'パンくずが zipdir2 > arch.zip > docs' -Condition { $c = @(Get-CrumbNames $s); $c.Count -ge 3 -and (($c | Select-Object -Last 3) -join '|') -eq 'zipdir2|arch.zip|docs' })
            [void](Wait-ListNames -List (Get-List $s 1) -Expected @('zip-guide.md', 'zip-readme.md'))
            $crumbs = @(Get-CrumbNames $s)
            "zipdir → zipdir2 → パンくず …$(($crumbs | Select-Object -Last 3) -join ' > ')、一覧 $((Get-ItemNames (Get-List $s 1)) -join '、')"
        }
        Invoke-Step -Session $s -Id 'DPI-01' -Item '#94 の 8' -What '拡大率の違うモニターへ移したときの列の幅と分割の位置' -Body {
            Skip-Step '拡大率の違うモニターが要る（この PC の画面の構成に依る）。利用者に頼む'
        }
    })
}

#endregion

#region 確かめ: 本文索引を作っている間の知らせ（07 §3 の #94 の 12）

function Invoke-FullTextGroup {
    Invoke-Group -Name 'FT' -Index -Ids @('FT-01') -Prepare {
        param($ws)
        $bulk = Join-Path $ws.FilesDir 'bulk'
        [void][IO.Directory]::CreateDirectory($bulk)
        $body = "# bulk`r`n`r`n" + ('本文索引の作成中を確かめるための文書。 ' * 40) + "`r`nbulkword`r`n"
        for ($i = 1; $i -le 6000; $i++) {
            [IO.File]::WriteAllText((Join-Path $bulk ('bulk-{0:D5}.md' -f $i)), $body, $script:Utf8)
        }
    } -Phases @({
        param($s, $ws)
        Invoke-Step -Session $s -Id 'FT-01' -Item '#94 の 12' -What '本文索引を作っている間の本文検索に「本文索引を作成中」の知らせの行が出て、作り終えると消える' -Body {
            Invoke-AccChild (Get-Ui $s).Modes '本文'
            # 知らせの行は検索したときに作る（作り始めても検索し直さず、ある行を書き換えるだけ）ので、取り込みを積む前に検索すると出ない。
            # ステータスバーに「本文索引を作成中」が出てから検索する（スキャンを終えた直後に検索すると、出るか出ないかが揺れた。M4-255）
            try {
                [void](Wait-Until -TimeoutMs 20000 -IntervalMs 50 -Message 'ステータスバーの「本文索引を作成中」' -Condition { (@(Get-StatusTexts $s) -join ' ') -like '*本文索引を作成中*' })
            } catch {
                Skip-Step '本文索引の取り込みが、ステータスバーに出る前に終わった（間に合わない。bulk の数を増やす）'
            }
            Set-SearchText -Session $s -Text 'marker-alpha'
            $list = Get-List $s 1
            $notice = $null
            try {
                $notice = Wait-Until -TimeoutMs 8000 -Message '知らせの行' -Condition { @(Get-ItemNames $list | Where-Object { $_ -like '本文索引を作成中*' }) | Select-Object -First 1 }
            } catch {
                # 取り込みが速く、検索する前に終わっていた（ステータスバーに「本文索引を作成中」がない）なら、間に合わなかったとする
                if (-not ((@(Get-StatusTexts $s) -join ' ') -like '*本文索引を作成中*')) { Skip-Step '本文索引の取り込みが、知らせの行を読む前に終わった（間に合わない。bulk の数を増やす）' }
                throw
            }
            [void](Save-Shot -Name 'notice')
            $status = @(Get-StatusTexts $s) -join ' / '
            # 作り終えるまで待つ（ステータスバーの「本文索引を作成中」が消える。ログの「残り 0」は、取り込みの途中の区切りでも出る）
            [void](Wait-Until -TimeoutMs 90000 -IntervalMs 500 -Message '本文索引を作り終える' -Condition { -not ((@(Get-StatusTexts $s) -join ' ') -like '*本文索引を作成中*') })
            [void](Wait-Until -TimeoutMs 10000 -Message '知らせの行が消える' -Condition { @(Get-ItemNames $list | Where-Object { $_ -like '本文索引を作成中*' }).Count -eq 0 })
            $partial = (@(Get-ItemNames $list) -join '、')
            [void](Save-Shot -Name 'done')
            # 作り終えても検索し直しはしない（知らせの行を消すだけ。02 §3.9）。打ち直して、すべてを探せることを確かめる
            Set-SearchText -Session $s -Text 'marker-alph'
            Start-Sleep -Milliseconds 300
            Set-SearchText -Session $s -Text 'marker-alpha'
            [void](Wait-Results -Session $s -Contains @('alpha.md'))
            Invoke-AccChild (Get-Ui $s).Modes 'すべて'
            "作成中: 行「$notice」・ステータスバー「$status」→ 作り終えると知らせの行が消える（そのときの結果「$partial」。検索し直しはしない）→ 打ち直すと alpha.md"
        }
    })
}

#endregion

#region 確かめ: ドライブ／ネットワークの一覧（DRV。42 回目の要望。07 §3 の #104・#106。M4-275）

$script:DriveListPath = '::{20D04FE0-3AEA-1069-A2D8-08002B30309D}'
$script:DriveListName = 'ドライブ／ネットワーク'
# 行に出す共有（索引のルートにする）。この PC の中（ループバック）の、ない共有なので、外とは通信せず、空きは取れない。消す・名前を変えるキーを
# 試す行にもする（断る処理が外れていても、消える物がない）
$script:NoShare = '\\127.0.0.1\mdx-check-noshare'
$script:DriveOperationNotice = 'ドライブ／ネットワークの一覧では、この操作はできません'
$script:DrivePasteNotice = 'ドライブを開いてから貼り付けてください'
$script:DriveSelectNotice = 'ドライブを選んでください'
$script:DriveScopeNotice = 'ドライブ／ネットワークでは、すべての場所から探します。'

function Wait-DriveList {
    # ドライブの一覧を出し終えるまで待つ（Debug のログの「フォルダを表示した: 印、」と題）
    param($Session, [int]$Skip, [int]$TimeoutMs = 8000)
    [void](Wait-LogLine -Session $Session -Pattern ('フォルダを表示した: ' + $script:DriveListPath + '、') -Skip $Skip -TimeoutMs $TimeoutMs)
    [void](Wait-Until -TimeoutMs 3000 -Message "題が「$($script:DriveListName)」" -Condition { (Get-Title $Session).StartsWith($script:DriveListName + ' - ') })
}

function Wait-DriveRoot {
    # ドライブ・共有の根（C:\ など）を出し終えるまで待つ（ログの「フォルダを表示した: C:\、」）
    param($Session, [string]$Root, [int]$Skip, [int]$TimeoutMs = 8000)
    [void](Wait-LogLine -Session $Session -Pattern ('フォルダを表示した: ' + $Root + '、') -Skip $Skip -TimeoutMs $TimeoutMs)
}

function Open-DriveListFromSidebar {
    <#
    .SYNOPSIS
        サイドバーの「ドライブ／ネットワーク」の見出しを選び、Enter でアクティブなペインにドライブの一覧を出す。見出しは一番下の節なので、End で最後の行
        （節の最後の共有）へ行き、← で見出しまで上がる（ツリーの行はメッセージのクリックでは選ぶだけ。08 §2）。
    #>
    param($Session)
    $ui = Get-Ui $Session
    Send-PostedKey -Handle $ui.Tree -Key End
    for ($i = 0; $i -lt 8; $i++) {
        Start-Sleep -Milliseconds 200
        if ((@(Get-TreeSelected $Session) -join '|') -eq $script:DriveListName) { break }
        Send-PostedKey -Handle $ui.Tree -Key Left
    }
    Assert-Equal $script:DriveListName (@(Get-TreeSelected $Session) -join '|') 'サイドバーで選んだ行'
    $skip = @(Get-LogLines $Session).Count
    Send-PostedKey -Handle $ui.Tree -Key Enter
    Wait-DriveList -Session $Session -Skip $skip
}

function Get-ExpectedDriveRoots {
    # 行になるはずの根（サイドバーの順: この PC の論理ドライブ、索引のルートの共有）
    return @(@([Environment]::GetLogicalDrives()) + @($script:NoShare))
}

function Get-DriveRowRoot([string]$Name) {
    # 行の名前（「ローカル ディスク (C:)」・取れるまでは「C:」・共有はパス）から根を読む
    if ($Name.StartsWith('\\')) { return $Name.TrimEnd('\') }
    if ($Name -match '([A-Za-z]):') { return ($Matches[1].ToUpperInvariant() + ':\') }
    return $Name
}

function Get-DriveRowRoots($List) { return @(Get-ItemNames $List | ForEach-Object { Get-DriveRowRoot $_ }) }

function Find-DriveRowName($List, [string]$Root) {
    $names = @(Get-ItemNames $List)
    $found = @($names | Where-Object { (Get-DriveRowRoot $_) -eq $Root.TrimEnd('\') -or (Get-DriveRowRoot $_) -eq $Root })
    if ($found.Count -eq 0) { throw "ドライブの一覧に「$Root」の行がない（$($names -join '、')）" }
    return $found[0]
}

function Restore-DriveNameOrder {
    # 確かめが途中で落ちても、後の確かめに並べ替えを残さない（名前の昇順〔サイドバーの順〕へ戻す。名前の見出しを 2 回まで押す）
    param($List, [string[]]$Expected)
    for ($i = 0; $i -le 2; $i++) {
        if ((@(Get-DriveRowRoots $List) -join '|') -ceq ($Expected -join '|')) { return }
        if ($i -eq 2) { break }
        try { Click-Header $List '名前' } catch { Write-Warning "ドライブの一覧を名前の順に戻せない: $($_.Exception.Message)"; return }
        Start-Sleep -Milliseconds 800
    }
    Write-Warning 'ドライブの一覧を名前の順に戻せなかった'
}

function Wait-DriveRows {
    # 一覧の行の根が Expected の順になるまで待つ
    param($List, [string[]]$Expected, [int]$TimeoutMs = 10000, [string]$What = 'ドライブの一覧の行')
    try {
        return Wait-Until -TimeoutMs $TimeoutMs -Message $What -Condition {
            $roots = @(Get-DriveRowRoots $List)
            if (($roots -join '|') -ceq ($Expected -join '|')) { return ,$roots }
            return $null
        }
    } catch {
        throw "${What}: 期待「$($Expected -join '、')」、実際「$((Get-DriveRowRoots $List) -join '、')」"
    }
}

function Get-DriveSizeOrder([string]$Property, [switch]$Descending) {
    # 合計サイズ・空き領域の順（取れるドライブを値の順に〔同じ値ならサイドバーの順〕、取れない行〔CD・DVD・メディアなし・共有〕は向きによらず後ろにサイドバーの順）
    $expected = @(Get-ExpectedDriveRoots)
    $known = @{}
    foreach ($drive in [IO.DriveInfo]::GetDrives()) {
        if ($drive.DriveType -eq [IO.DriveType]::CDRom) { continue }
        try { if ($drive.IsReady) { $known[$drive.Name] = [long]$drive.$Property } } catch { }
    }
    $rows = for ($i = 0; $i -lt $expected.Count; $i++) { [pscustomobject]@{ Root = $expected[$i]; Order = $i; Known = $known.ContainsKey($expected[$i]); Value = $(if ($known.ContainsKey($expected[$i])) { $known[$expected[$i]] } else { 0L }) } }
    $withValue = @($rows | Where-Object { $_.Known } | Sort-Object -Property @{ Expression = 'Value'; Descending = [bool]$Descending }, @{ Expression = 'Order'; Descending = $false })
    $without = @($rows | Where-Object { -not $_.Known } | Sort-Object Order)
    return @(@($withValue) + @($without) | ForEach-Object { $_.Root })
}

function Get-StatusMessage($s) { return (@(Get-StatusTexts $s) -join ' / ') }

function Wait-StatusMessage {
    param($Session, [string]$Text, [int]$TimeoutMs = 3000)
    [void](Wait-Until -TimeoutMs $TimeoutMs -Message "ステータスバーの「$Text」" -Condition { (Get-StatusMessage $Session).Contains($Text) })
}

function Set-ListColumnWidth($List, [int]$Column, [int]$Width) {
    # LVM_SETCOLUMNWIDTH（列の幅を変える。見出しのドラッグと同じく ColumnWidthChanged が起きる）
    [void][MdxAppCheck.Win32]::SendMessageW([IntPtr]$List, 0x101E, [IntPtr]$Column, [IntPtr]$Width)
}

function Invoke-DriveListGroup {
    Invoke-Group -Name 'DRV' -Ids @('DRV-01', 'DRV-02', 'DRV-03', 'DRV-04', 'DRV-05', 'DRV-06', 'DRV-07', 'DRV-08', 'DRV-09', 'DRV-10', 'DRV-11') -Prepare {
        param($ws)
        Set-WorkspaceSetting -Workspace $ws -Name Indexing -Value @{
            Roots = @(@{ Path = $ws.FilesDir; Kind = 'Folder' }, @{ Path = $script:NoShare; Kind = 'Network' }); DisabledPresets = @('profile.temp')
        }
    } -PhaseArguments @('<files>', '') -Phases @({
        param($s, $ws)
        $files = $ws.FilesDir
        $expected = @(Get-ExpectedDriveRoots)
        $system = $env:SystemDrive + '\'
        Invoke-Step -Session $s -Id 'DRV-01' -Item '#104 の 1' -What 'サイドバーの見出しの Enter で、一覧にドライブと共有の行（サイドバーの順）・4 つの列・件数・題・パンくず。上へは淡い' -Body {
            Open-DriveListFromSidebar $s
            $list = Get-List $s 1
            [void](Wait-DriveRows -List $list -Expected $expected)
            $h = Get-ColumnHeaders $list
            Assert-Equal @('名前', '種類', '合計サイズ', '空き領域') @($h.Columns | ForEach-Object { $_.Name }) '列の見出し'
            Assert-Equal ('{0} 個の項目' -f $expected.Count) (Get-CountText $s) 'ステータスバーの件数'
            Assert-Equal $script:DriveListName (@(Get-CrumbNames $s)[-1]) 'パンくずの最後'
            $nav = Get-NavState $s
            Assert-True (-not $nav.Up) '上へが淡くない'
            # 表示名・種類・空きが届くまで待ってから撮る（棒）
            Start-Sleep -Milliseconds 2500
            [void](Save-Shot -Name 'window')
            [void](Save-Shot -Name 'list' -Handle $list)
            $errors = @(Get-ErrorLines $s)
            Assert-True ($errors.Count -eq 0) ("ログに ERROR: " + ($errors -join ' / '))
            "題「$(Get-Title $s)」、行「$((Get-ItemNames $list) -join '、')」、$(Get-CountText $s)、上へは淡い"
        }
        Invoke-Step -Session $s -Id 'DRV-02' -Item '42 回目の要望' -What '列の見出しのクリックで並べ替え（合計サイズ↑↓・名前↑↓〔サイドバーの順とその逆〕）と矢印、F5 で順が残る' -Body {
            $list = Get-List $s 1
            try {
                Click-Header $list '合計サイズ'
                [void](Wait-DriveRows -List $list -Expected (Get-DriveSizeOrder 'TotalSize') -What '合計サイズの昇順')
                Assert-SortArrow $list '合計サイズ' 'up'
                Click-Header $list '合計サイズ'
                [void](Wait-DriveRows -List $list -Expected (Get-DriveSizeOrder 'TotalSize' -Descending) -What '合計サイズの降順')
                Assert-SortArrow $list '合計サイズ' 'down'
                [void](Save-Shot -Name 'total-desc' -Handle $list)
                Click-Header $list '名前'
                [void](Wait-DriveRows -List $list -Expected $expected -What '名前の昇順（サイドバーの順）')
                Assert-SortArrow $list '名前' 'up'
                Click-Header $list '名前'
                $reversed = @($expected[($expected.Count - 1)..0])
                [void](Wait-DriveRows -List $list -Expected $reversed -What '名前の降順（サイドバーの逆）')
                Assert-SortArrow $list '名前' 'down'
                $skip = @(Get-LogLines $s).Count
                # F5 はドライブを並べ直して空きを問い合わせ直す（フォルダの読み込みではないので、ログの「フォルダを表示した」は出ない）
                Send-PostedKey -Handle $list -Key F5
                Start-Sleep -Milliseconds 1500
                Assert-Equal $reversed @(Get-DriveRowRoots $list) 'F5 の後の順'
                Assert-SortArrow $list '名前' 'down'
                Click-Header $list '名前'
                [void](Wait-DriveRows -List $list -Expected $expected -What '名前の昇順に戻す')
            } finally {
                # 落ちたときも、後の確かめ（DRV-04・DRV-07・DRV-09 は名前の順を前提にする）に並べ替えを残さない
                Restore-DriveNameOrder -List $list -Expected $expected
            }
            "合計サイズ↑ $((Get-DriveSizeOrder 'TotalSize') -join ',')（^）→ ↓（v）→ 名前↑ サイドバーの順（^）→ 名前↓ 逆（v）→ F5 でも逆のまま → 名前↑"
        }
        Invoke-Step -Session $s -Id 'DRV-03' -Item '42 回目の要望' -What '行の Enter でドライブを開き、上へでドライブの一覧へ戻ってその行を選ぶ。戻る・進むでも、その行を選ぶ' -Body {
            $list = Get-List $s 1
            $name = Find-DriveRowName $list $system
            Select-Row -Session $s -List $list -Name $name
            $skip = @(Get-LogLines $s).Count
            Send-PostedKey -Handle $list -Key Enter
            Wait-DriveRoot -Session $s -Root $system -Skip $skip
            $nav = Get-NavState $s
            Assert-True $nav.Up "$system で上へが淡い"
            $skip = @(Get-LogLines $s).Count
            Invoke-AccChild (Get-Ui $s).Nav '上へ'
            Wait-DriveList -Session $s -Skip $skip
            [void](Wait-Until -Message "上へで「$name」を選ぶ" -Condition { (@(Get-SelectedNames $list) -join '|') -eq $name })
            $skip = @(Get-LogLines $s).Count
            Invoke-AccChild (Get-Ui $s).Nav '戻る'
            Wait-DriveRoot -Session $s -Root $system -Skip $skip
            $skip = @(Get-LogLines $s).Count
            Invoke-AccChild (Get-Ui $s).Nav '進む'
            Wait-DriveList -Session $s -Skip $skip
            [void](Wait-Until -Message "進むで「$name」を選ぶ" -Condition { (@(Get-SelectedNames $list) -join '|') -eq $name })
            "「$name」の Enter → $system（上へは使える）→ 上へ: ドライブの一覧で「$name」を選ぶ → 戻る: $system → 進む: 「$name」を選ぶ"
        }
        Invoke-Step -Session $s -Id 'DRV-04' -Item '42 回目の要望' -What '行で効かないキー（Delete・F2・Ctrl+C・Ctrl+V）は知らせだけ。行を選んでいない Ctrl+Shift+C は「ドライブを選んでください」' -Body {
            $list = Get-List $s 1
            Select-Row -Session $s -List $list -Name (Find-DriveRowName $list $script:NoShare)
            [void](Wait-Until -Message '一覧にフォーカス' -Condition { (Get-FocusedHandle -Session $s) -eq [IntPtr]$list })
            Send-PostedKey -Handle $list -Key Delete
            Wait-StatusMessage $s $script:DriveOperationNotice
            Set-AppForeground -Session $s
            Send-Keys -Session $s -Keys 'Ctrl+V'
            Wait-StatusMessage $s $script:DrivePasteNotice
            Send-PostedKey -Handle $list -Key F2
            Wait-StatusMessage $s $script:DriveOperationNotice
            Start-Sleep -Milliseconds 300
            Assert-Equal 0 @(Find-ChildWindow -Parent ([IntPtr]$list) -Class 'Edit' -VisibleOnly).Count 'F2 の後の名前の欄'
            Set-AppForeground -Session $s
            Send-Keys -Session $s -Keys 'Ctrl+V'
            Wait-StatusMessage $s $script:DrivePasteNotice
            Set-AppForeground -Session $s
            Send-Keys -Session $s -Keys 'Ctrl+C'
            Wait-StatusMessage $s $script:DriveOperationNotice
            Assert-Equal $expected @(Get-DriveRowRoots $list) 'キーの後の行'
            [void](Focus-List $s 1)
            Assert-Equal 0 @(Get-SelectedNames $list).Count '空いた所のクリックの後の選択'
            Set-AppForeground -Session $s
            Send-Keys -Session $s -Keys 'Ctrl+Shift+C'
            Wait-StatusMessage $s $script:DriveSelectNotice
            "Delete・F2・Ctrl+C:「$($script:DriveOperationNotice)」、Ctrl+V:「$($script:DrivePasteNotice)」、選んでいない Ctrl+Shift+C:「$($script:DriveSelectNotice)」。名前の欄は出ない"
        }
        Invoke-Step -Session $s -Id 'DRV-05' -Item '42 回目の要望' -What '行の右クリックで、そのドライブのメニュー（貼り付けにキーの表示がない）' -Body {
            $list = Get-List $s 1
            $name = Find-DriveRowName $list $system
            Select-Row -Session $s -List $list -Name $name
            Select-Row -Session $s -List $list -Name $name -Button Right
            $menu = Wait-Until -Message '右クリックのメニュー' -Condition { @(Get-PopupMenus $s) | Select-Object -First 1 }
            Start-Sleep -Milliseconds 400
            $items = @(Get-PopupMenuItems $menu)
            $texts = @($items | ForEach-Object { $_.Text } | Where-Object { $_ })
            [void](Save-Shot -Name 'menu')
            Close-PopupMenus $s
            $paste = @($texts | Where-Object { ($_ -split "`t")[0] -like '貼り付け*' })
            Assert-True ($paste.Count -gt 0) "メニューに「貼り付け」がない（$($texts -join '、')）"
            Assert-True (-not $paste[0].Contains("`t")) "「貼り付け」にキーの表示がある: $($paste[0])"
            Assert-Equal @($name) @(Get-SelectedNames $list) 'メニューを閉じた後の選択'
            "項目 $($texts.Count) 個: $(($texts | ForEach-Object { $_ -replace "`t", '［' } | Select-Object -First 14) -join '、')…"
        }
        Invoke-Step -Session $s -Id 'DRV-06' -Item '42 回目の要望' -What '打った文字で行へ飛ぶ（表示名の頭）' -Body {
            $list = Get-List $s 1
            Select-Row -Session $s -List $list -Name (Find-DriveRowName $list $system)
            Start-Sleep -Milliseconds 1200
            Send-PostedChars -Handle ([IntPtr]$list) -Text '\\1'
            $target = Find-DriveRowName $list $script:NoShare
            [void](Wait-Until -Message "打った「\\1」で「$target」を選ぶ" -Condition { (@(Get-SelectedNames $list) -join '|') -eq $target })
            "「\\1」→「$target」"
        }
        Invoke-Step -Session $s -Id 'DRV-07' -Item '42 回目の要望' -What '検索は「すべて」から探し、範囲が「このフォルダ以下」・./ なら知らせの行。本文検索も同じ。検索を消すと行に戻る' -Body {
            $list = Get-List $s 1
            Set-Scope $s 'このフォルダ以下'
            Set-SearchText -Session $s -Text 'alpha'
            [void](Wait-Results -Session $s -Contains @('alpha.md', $script:DriveScopeNotice) -TimeoutMs 30000)
            [void](Save-Shot -Name 'scope-children')
            Set-Scope $s '全体'
            Set-SearchText -Session $s -Text './gamma'
            [void](Wait-Results -Session $s -Contains @('gamma.md', $script:DriveScopeNotice))
            Set-SearchText -Session $s -Text 'gamma'
            [void](Wait-Until -Message '「全体」では知らせの行がない' -Condition { $n = @(Get-ItemNames $list); ($n -contains 'gamma.md') -and ($n -notcontains $script:DriveScopeNotice) })
            Invoke-AccChild (Get-Ui $s).Modes '本文'
            Set-Scope $s 'このフォルダ以下'
            Wait-FullTextReady $s
            Set-SearchText -Session $s -Text 'marker-alpha'
            [void](Wait-Results -Session $s -Contains @('alpha.md', $script:DriveScopeNotice) -TimeoutMs 15000)
            [void](Save-Shot -Name 'fulltext')
            Invoke-AccChild (Get-Ui $s).Modes 'すべて'
            Set-Scope $s '全体'
            $box = Focus-SearchBox $s
            Send-PostedKey -Handle $box -Key Esc
            [void](Wait-DriveRows -List $list -Expected $expected -What 'Esc の後の行')
            Assert-Equal ('{0} 個の項目' -f $expected.Count) (Get-CountText $s) 'Esc の後の件数'
            "このフォルダ以下「alpha」・全体「./gamma」・本文「marker-alpha」に知らせの行、全体「gamma」にはない。Esc でドライブの行（$(Get-CountText $s)）"
        }
        Invoke-Step -Session $s -Id 'DRV-08' -Item '42 回目の要望' -What 'プレビュー: 空きの取れたドライブはフォルダのプレビュー、取れない共有はファイル情報（画像）' -Body {
            $list = Get-List $s 1
            Select-Row -Session $s -List $list -Name (Find-DriveRowName $list $system)
            Start-Sleep -Milliseconds 1500
            [void](Save-Shot -Name 'drive')
            Select-Row -Session $s -List $list -Name (Find-DriveRowName $list $script:NoShare)
            Start-Sleep -Milliseconds 1500
            [void](Save-Shot -Name 'share')
            $errors = @(Get-ErrorLines $s)
            Assert-True ($errors.Count -eq 0) ("ログに ERROR: " + ($errors -join ' / '))
            '画像を見る（drive・share）'
        }
        Invoke-Step -Session $s -Id 'DRV-09' -Item '42 回目の要望' -What '2 つのペインがどちらもドライブの一覧。F5 で両方とも残る。新しいタブ・Ctrl+W・行の Ctrl+Enter と中クリック・Ctrl+N' -Body {
            Set-PaneLayout $s '2 つ（左右）'
            Click-PaneHeader $s 2
            Open-DriveListFromSidebar $s
            $ui = Get-Ui $s
            [void](Wait-DriveRows -List (Get-List $s 2 $ui) -Expected $expected -What 'ペイン 2 の行')
            [void](Wait-DriveRows -List (Get-List $s 1 $ui) -Expected $expected -What 'ペイン 1 の行')
            $headers = @($ui.Headers | ForEach-Object { $_.Text })
            [void](Save-Shot -Name 'two-panes')
            Send-PostedKey -Handle (Get-List $s 2) -Key F5
            Start-Sleep -Milliseconds 1000
            [void](Wait-DriveRows -List (Get-List $s 2) -Expected $expected -What 'F5 の後のペイン 2 の行')
            [void](Wait-DriveRows -List (Get-List $s 1) -Expected $expected -What 'F5 の後のペイン 1 の行')
            Set-PaneLayout $s '1 つ'
            Invoke-AccChild (Get-Ui $s).Tabs '新しいタブ'
            [void](Wait-Until -Message 'タブが 2 つ' -Condition { @(Get-Tabs $s).Count -eq 2 })
            [void](Wait-DriveRows -List (Get-List $s 1) -Expected $expected -What '新しいタブの行')
            $tabNames = @(Get-Tabs $s | ForEach-Object { $_.Name })
            Set-AppForeground -Session $s
            Send-Keys -Session $s -Keys 'Ctrl+W'
            [void](Wait-Until -Message 'タブが 1 つ' -Condition { @(Get-Tabs $s).Count -eq 1 })
            # 行の Ctrl+Enter・中クリックは、そのドライブを後ろの新しいタブに開く（今のタブはドライブの一覧のまま）
            $list = Get-List $s 1
            $name = Find-DriveRowName $list $system
            Select-Row -Session $s -List $list -Name $name
            Set-AppForeground -Session $s
            Send-Keys -Session $s -Keys 'Ctrl+Enter'
            [void](Wait-Until -Message 'Ctrl+Enter でタブが 2 つ' -Condition { @(Get-Tabs $s).Count -eq 2 })
            Assert-Equal 0 (Get-SelectedTabIndex $s) 'Ctrl+Enter の後に選んでいるタブ'
            Select-Row -Session $s -List $list -Name $name -Button Middle
            [void](Wait-Until -Message '中クリックでタブが 3 つ' -Condition { @(Get-Tabs $s).Count -eq 3 })
            Assert-Equal 0 (Get-SelectedTabIndex $s) '中クリックの後に選んでいるタブ'
            $opened = @(Get-Tabs $s | ForEach-Object { $_.Name })
            while (@(Get-Tabs $s).Count -gt 1) {
                $count = @(Get-Tabs $s).Count
                Select-Tab $s ($count - 1)
                Set-AppForeground -Session $s
                Send-Keys -Session $s -Keys 'Ctrl+W'
                [void](Wait-Until -Message "タブが $($count - 1) つ" -Condition { @(Get-Tabs $s).Count -eq ($count - 1) })
            }
            [void](Wait-Until -Message "題が「$($script:DriveListName)」" -Condition { (Get-Title $s).StartsWith($script:DriveListName + ' - ') })
            [void](Wait-DriveRows -List (Get-List $s 1) -Expected $expected -What 'タブを閉じた後の行')
            $before = @(Get-AppWindow -Session $s -Title '*MarkdownExplorer*' | ForEach-Object { $_.Handle })
            Set-AppForeground -Session $s
            Send-Keys -Session $s -Keys 'Ctrl+N'
            $window = Wait-Until -TimeoutMs 10000 -Message '新しいウィンドウ' -Condition { @(Get-AppWindow -Session $s -Title '*MarkdownExplorer*' | Where-Object { $before -notcontains $_.Handle -and $_.Class -notlike '#32770' }) | Select-Object -First 1 }
            try {
                $newTitle = Wait-Until -Message '新しいウィンドウの題' -Condition { $t = Get-Title $s $window.Handle; if ($t.StartsWith($script:DriveListName + ' - ')) { $t } else { $null } }
                $newUi = Wait-Until -Message '新しいウィンドウの一覧' -Condition { $u = Get-Ui $s $window.Handle; if (@($u.Lists).Count -ge 1) { $u } else { $null } }
                [void](Wait-DriveRows -List (Get-List $s 1 $newUi) -Expected $expected -What '新しいウィンドウの行')
                [void](Save-Shot -Name 'new-window' -Handle $window.Handle)
            } finally {
                [void][MdxAppCheck.Win32]::PostMessageW([IntPtr]$window.Handle, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero)
                [void](Wait-Until -Message '新しいウィンドウが閉じる' -Condition { -not [MdxAppCheck.Win32]::IsWindow([IntPtr]$window.Handle) })
            }
            "見出し $($headers -join '／')、F5 の後も両方とも行が残る。新しいタブ（$($tabNames -join '・')）も行、Ctrl+W で 1 つ。行の Ctrl+Enter・中クリックで後ろにタブ（$($opened -join '・')）。Ctrl+N の題「$newTitle」"
        }
        Invoke-Step -Session $s -Id 'DRV-10' -Item '42 回目の要望' -What '空き領域の列の幅を変えて閉じる（settings.json に 8 つの列の幅と、前回のフォルダに印）' -Body {
            $list = Get-List $s 1
            Set-ListColumnWidth $list 3 300
            Start-Sleep -Milliseconds 400
            $columns = @((Get-ColumnHeaders $list).Columns)
            $width = @($columns | Where-Object { $_.Name -eq '空き領域' })[0].Width
            Assert-True ([math]::Abs($width - 300) -le 2) "空き領域の列の幅 $width（300 のはず）"
            $script:GroupState.FreeWidth = $width
            $script:GroupState.NameWidth = @($columns | Where-Object { $_.Name -eq '名前' })[0].Width
            "空き領域の列を $width px にして閉じる（次の起動で確かめる）"
        }
    }, {
        param($s, $ws)
        $expected = @(Get-ExpectedDriveRoots)
        Invoke-Step -Session $s -Id 'DRV-11' -Item '42 回目の要望' -What '引数なしで開き直すと、ドライブの一覧（候補表示から Esc で行）・空き領域の列の幅が残る。入れ替えたほかの列の幅は既定のまま' -Body {
            $settings = (Get-Settings $ws).Explorer
            Assert-Equal $script:DriveListPath $settings.LastFolder 'settings.json の LastFolder'
            Assert-Equal 8 @($settings.ColumnWidths).Count 'settings.json の ColumnWidths の数'
            # 検索結果・本文検索・ドライブの一覧で列を入れ替えても、ほかの列の幅で上書きしない（場所・抜粋・合計サイズはデザイナの幅のまま。M4-275a）
            Assert-Equal @(260, 360, 100) @($settings.ColumnWidths[4..6]) 'settings.json の場所・抜粋・合計サイズの列の幅'
            [void](Wait-Until -Message "題が「$($script:DriveListName)」" -Condition { (Get-Title $s).StartsWith($script:DriveListName + ' - ') })
            $first = (Get-CountText $s)
            $box = Focus-SearchBox $s
            Send-PostedKey -Handle $box -Key Esc
            $list = Get-List $s 1
            [void](Wait-DriveRows -List $list -Expected $expected -What '開き直した後の行')
            # 開き直した窓は、中身が 150% のまま出ることがある（08 §6 の「ディスプレイ 1 に直接開いた窓」）。名前の列（どちらの起動でも同じ幅）との比で比べる
            $columns = @((Get-ColumnHeaders $list).Columns)
            $width = @($columns | Where-Object { $_.Name -eq '空き領域' })[0].Width
            $nameWidth = @($columns | Where-Object { $_.Name -eq '名前' })[0].Width
            $scale = $nameWidth / $script:GroupState.NameWidth
            $expectedWidth = [math]::Round($script:GroupState.FreeWidth * $scale)
            Assert-True ([math]::Abs($width - $expectedWidth) -le 3) "空き領域の列の幅 $width（名前の列 $nameWidth との比で $expectedWidth のはず。閉じる前は $($script:GroupState.FreeWidth)・名前の列 $($script:GroupState.NameWidth)）"
            [void](Save-Shot -Name 'reopened')
            $scaleNote = if ([math]::Abs($scale - 1) -gt 0.05) { "（中身の拡大率が閉じる前の $([math]::Round($scale, 2)) 倍。08 §6 の既知の件）" } else { '' }
            "起動の直後「$first」→ Esc で行（$(Get-CountText $s)）、空き領域の列 $width px$scaleNote。settings.json: LastFolder 印、ColumnWidths $(@($settings.ColumnWidths) -join ',')"
        }
    })
}

#endregion

#region 確かめ: 44 回目の要望（全体レビューの指摘の修正）で変えた動き（R44。07 §3 の #108・#125・#126）

function Invoke-Review44Group {
    Invoke-Group -Name 'R44' -Ids @('R44-01', 'R44-02', 'R44-03', 'R44-04', 'R44-05', 'R44-06', 'R44-07') -Prepare {
        param($ws)
        $f = $ws.FilesDir
        $base = Get-Date '2026-01-01 09:00'
        # zip の圧縮・展開・中の削除に使うフォルダ（M4-359。07 §3 の #129）
        Write-TextFile (Join-Path $f 'zipwork\pack\p1.md') "# p1`r`n`r`nzip に入れる文書。`r`n" $base
        Write-TextFile (Join-Path $f 'zipwork\pack\sub\p2.md') "# p2`r`n" $base
        Write-TextFile (Join-Path $f 'zipwork\keep.md') "# keep`r`n" $base
        # & を含む名前（ステータスバーのラベル。M4-326）
        Write-TextFile (Join-Path $f 'A&B\x&y.md') "# amp`r`n`r`n本文。`r`n" $base
        # 実行できる種類を含む zip（開く前の確かめ。M4-316）。走ると印のファイルを作る
        Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
        $zipSource = Join-Path $ws.WorkDir 'zip-exec'
        Write-TextFile (Join-Path $zipSource 'run.bat') ("@echo ran> `"" + (Join-Path $ws.WorkDir 'ran-from-zip.txt') + "`"`r`n") $base
        Write-TextFile (Join-Path $zipSource 'note.md') "# note`r`n" $base
        [IO.Compression.ZipFile]::CreateFromDirectory($zipSource, (Join-Path $f 'exec.zip'))
        Remove-Item -LiteralPath $zipSource -Recurse -Force
        # ジャンクションの先の画像（同じ PC の中のリンクは読む。M4-288）と、ふつうの画像
        Add-Type -AssemblyName System.Drawing
        $real = Join-Path $f 'pics\real'
        [void][IO.Directory]::CreateDirectory($real)
        foreach ($pair in @(@('red.png', 'Red'), @('blue.png', 'Blue'))) {
            $bitmap = New-Object System.Drawing.Bitmap 120, 60
            $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
            $graphics.Clear([System.Drawing.Color]::FromName($pair[1]))
            $graphics.Dispose()
            $bitmap.Save((Join-Path $real $pair[0]), [System.Drawing.Imaging.ImageFormat]::Png)
            $bitmap.Dispose()
        }
        & cmd.exe /c mklink /J (Join-Path $f 'pics\imgj') $real | Out-Null
        if (-not (Test-Path -LiteralPath (Join-Path $f 'pics\imgj\blue.png'))) { throw 'ジャンクションを作れなかった' }
        Write-TextFile (Join-Path $f 'pics\doc.md') "# pics`r`n`r`nふつうの画像:`r`n`r`n![red](real/red.png)`r`n`r`nジャンクションの先の画像:`r`n`r`n![blue](imgj/blue.png)`r`n`r`n終わり。`r`n" $base
    } -Phases @({
        param($s, $ws)
        Invoke-Step -Session $s -Id 'R44-01' -Item '#126 の 4' -What 'ステータスバーの知らせに、名前の & がそのまま出る（下線にならない）' -Body {
            Open-Address -Session $s -Path (Get-FixturePath $ws 'A&B')
            $list = Get-List $s
            [void](Wait-ListNames -List $list -Expected @('x&y.md'))
            # ない場所（名前に & を含む）へ移ろうとして、知らせを出させる
            Open-Address -Session $s -Path (Get-FixturePath $ws 'A&B\no&such') -NoWait
            $said = Wait-Until -TimeoutMs 9000 -Message 'ない場所の知らせ' -Condition {
                $t = @(Get-StatusTexts $s | Where-Object { $_ -match 'such' })
                if ($t.Count -gt 0) { return ($t -join ' ｜ ') }
                return $null
            }
            [void](Save-Shot -Name 'amp')
            # MSAA の名前は、ニーモニックの & を除いたもの。& が 1 つのまま入っていれば「nosuch」に、2 つにしてあれば「no&such」になる
            Assert-True ($said -like '*A&B\no&such*') "知らせの & が消えている: $said"
            "知らせ「$said」"
        }
        Invoke-Step -Session $s -Id 'R44-02' -Item '#126 の 2' -What 'アドレスバーに、ない場所を打つと、移らずに知らせる' -Body {
            $before = Get-Title $s
            $missing = Get-FixturePath $ws 'no-such-folder-r44'
            Open-Address -Session $s -Path $missing -NoWait
            $said = Wait-Until -TimeoutMs 9000 -Message 'ない場所の知らせ' -Condition {
                $t = @(Get-StatusTexts $s | Where-Object { $_ -match '見つかりません|開けません|ありません|確かめられません|応答' })
                if ($t.Count -gt 0) { return ($t -join ' ｜ ') }
                return $null
            }
            Assert-Equal $before (Get-Title $s) '題（移っていない）'
            "知らせ「$said」"
        }
        Invoke-Step -Session $s -Id 'R44-04' -Item '#125 の 1・2' -What 'プレビューに、ふつうの画像とジャンクションの先の画像が出る（外への要求の既定拒否・リンクの確かめの後も）' -Body {
            Open-Address -Session $s -Path (Get-FixturePath $ws 'pics')
            $list = Get-List $s
            [void](Wait-ListNames -List $list -Expected @('doc.md') -Contains)
            $skip = @(Get-LogLines $s).Count
            Select-Row -Session $s -List $list -Name 'doc.md'
            [void](Wait-LogLine -Session $s -Pattern 'プレビュー: 表示した（' -Skip $skip -TimeoutMs 15000)
            Start-Sleep -Milliseconds 1500
            $shot = Save-Shot -Name 'pics-preview'
            $new = @(Get-NewLogLines $s $skip)
            $denied = @($new | Where-Object { $_ -match '外への要求を既定で拒否|ほかの共有へ出る|画像を読めな' })
            Assert-True ($denied.Count -eq 0) "拒んだ・読めなかった記録がある: $($denied -join ' ｜ ')"
            # 画像が出たかは、撮った窓の画像の中の色で見る（赤と青の矩形。プレビューの領域だけを数える）
            $ui = Get-Ui $s
            $rect = Get-Rect $ui.Web
            $window = Get-Rect $s.MainWindow
            $reds = 0; $blues = 0
            $bitmap = New-Object System.Drawing.Bitmap($shot)
            try {
                $left = [math]::Max(0, $rect.Left - $window.Left); $right = [math]::Min($bitmap.Width - 1, $rect.Right - $window.Left)
                $top = [math]::Max(0, $rect.Top - $window.Top); $bottom = [math]::Min($bitmap.Height - 1, $rect.Bottom - $window.Top)
                for ($y = $top; $y -lt $bottom; $y += 4) {
                    for ($x = $left; $x -lt $right; $x += 4) {
                        $c = $bitmap.GetPixel($x, $y)
                        if ($c.R -gt 230 -and $c.G -lt 30 -and $c.B -lt 30) { $reds++ }
                        if ($c.B -gt 230 -and $c.R -lt 30 -and $c.G -lt 30) { $blues++ }
                    }
                }
            } finally { $bitmap.Dispose() }
            Assert-True ($reds -gt 3) "ふつうの画像（赤）が見えない（赤の点 $reds）"
            Assert-True ($blues -gt 3) "ジャンクションの先の画像（青）が見えない（青の点 $blues）"
            "赤の点 $reds、青の点 $blues"
        }
        Invoke-Step -Session $s -Id 'R44-03' -Item '#108 の 2' -What 'zip の中の実行できる種類は、開く前に確かめる（既定は「いいえ」。「いいえ」で何も走らない）' -Body {
            $zip = Get-FixturePath $ws 'exec.zip'
            Open-Address -Session $s -Path $zip
            $list = Get-List $s
            [void](Wait-ListNames -List $list -Expected @('run.bat') -Contains)
            Select-Row -Session $s -List $list -Name 'run.bat'
            Send-PostedKey -Handle $list -Key Enter
            $box = Wait-Until -TimeoutMs 8000 -Message '開く前の確かめの窓' -Condition { @(Get-MessageBox -Session $s) | Select-Object -First 1 }
            [void](Save-Shot -Name 'exec-confirm')
            $text = $box.Text
            $buttons = $box.Buttons
            Close-MessageBox -Session $s -ButtonId 7
            Start-Sleep -Milliseconds 1500
            Assert-True ($text -like '*.bat*') "確かめの文に本当の拡張子がない: $text"
            Assert-True (-not (Test-Path -LiteralPath (Join-Path $ws.WorkDir 'ran-from-zip.txt'))) 'run.bat が走った'
            "確かめ「$text」、ボタン $buttons"
        }
        Invoke-Step -Session $s -Id 'R44-05' -Item '#129 の 1' -What '右クリックの「ZIP ファイルに圧縮する」で zip ができ、作った zip の名前の編集が始まる（メニューはキーのメッセージで選ぶ）' -Body {
            $work = Get-FixturePath $ws 'zipwork'
            # 前の確かめ（zip の中）から、「上へ」で確認用のフォルダへ戻り、行の Enter で入る（深い場所ではパンくずが欄を埋めて、アドレスの入力に切り替えられない）
            for ($i = 0; $i -lt 3 -and -not (Get-Title $s).StartsWith('files - '); $i++) {
                Invoke-AccChild (Get-Ui $s).Nav '上へ'
                Start-Sleep -Milliseconds 800
            }
            Open-RowFolder $s 'zipwork'
            $list = Get-List $s
            [void](Wait-ListNames -List $list -Expected @('pack', 'keep.md'))
            Select-Row -Session $s -List $list -Name 'pack'
            Select-Row -Session $s -List $list -Name 'pack' -Button Right
            $menu = Wait-Until -Message '右クリックのメニュー' -Condition { @(Get-PopupMenus $s) | Select-Object -First 1 }
            Start-Sleep -Milliseconds 300
            Invoke-PopupItem -Session $s -Menu $menu -Text 'ZIP ファイルに圧縮する'
            $edit = Wait-Until -TimeoutMs 10000 -Message '作った zip の名前の欄' -Condition { @(Find-ChildWindow -Parent ([IntPtr]$list) -Class 'Edit' -VisibleOnly) | Select-Object -First 1 }
            $said = (@(Get-StatusTexts $s | Where-Object { $_ -match '作りました' }) -join ' ｜ ')
            [void](Save-Shot -Name 'zip-created')
            Send-PostedKey -Handle $edit.Handle -Key Esc
            [void](Wait-Until -Message '名前の欄が閉じる' -Condition { @(Find-ChildWindow -Parent ([IntPtr]$list) -Class 'Edit' -VisibleOnly).Count -eq 0 })
            $zip = Join-Path $work 'pack.zip'
            Assert-True (Test-Path -LiteralPath $zip) 'pack.zip ができていない'
            Assert-True ($said -like '*pack.zip*') "「作りました」の知らせがない: $said"
            $archive = [IO.Compression.ZipFile]::OpenRead($zip)
            try { $entries = @($archive.Entries | ForEach-Object { $_.FullName } | Sort-Object) } finally { $archive.Dispose() }
            foreach ($expected in @('pack/p1.md', 'pack/sub/p2.md')) { Assert-True ($entries -contains $expected) "zip に $expected がない（$($entries -join '、')）" }
            $left = @(Get-ChildItem -LiteralPath $work -Force | Where-Object { $_.Name -like '*.tmp' -or $_.Name -like '*.bak' } | ForEach-Object { $_.Name })
            Assert-Equal 0 $left.Count "書きかけのファイル（$($left -join '、')）"
            [void](Wait-ListNames -List $list -Expected @('pack.zip') -Contains)
            "知らせ「$said」、zip の中: $($entries -join '、')"
        }
        Invoke-Step -Session $s -Id 'R44-06' -Item '#129 の 2' -What '右クリックの「すべて展開」で、zip の名前のフォルダ（あれば (2)）に取り出す' -Body {
            $work = Get-FixturePath $ws 'zipwork'
            $list = Get-List $s
            Select-Row -Session $s -List $list -Name 'pack.zip'
            Select-Row -Session $s -List $list -Name 'pack.zip' -Button Right
            $menu = Wait-Until -Message '右クリックのメニュー' -Condition { @(Get-PopupMenus $s) | Select-Object -First 1 }
            Start-Sleep -Milliseconds 300
            Invoke-PopupItem -Session $s -Menu $menu -Text 'すべて展開'
            $said = Wait-Until -TimeoutMs 15000 -Message '展開の知らせ' -Condition {
                $t = @(Get-StatusTexts $s | Where-Object { $_ -match '展開しました|展開できません|展開しません|取り消しました' })
                if ($t.Count -gt 0) { return ($t -join ' ｜ ') }
                return $null
            }
            [void](Save-Shot -Name 'zip-extracted')
            Assert-True ($said -like '*に展開しました*') "展開の知らせが違う: $said"
            $out = Join-Path $work 'pack (2)\pack'
            foreach ($relative in @('p1.md', 'sub\p2.md')) {
                $copy = Join-Path $out $relative
                Assert-True (Test-Path -LiteralPath $copy) "取り出した $relative がない"
                Assert-Equal (Get-FileHashText (Join-Path $work ('pack\' + $relative))) (Get-FileHashText $copy) "取り出した $relative の中身"
            }
            [void](Wait-ListNames -List $list -Expected @('pack (2)') -Contains)
            "知らせ「$said」"
        }
        Invoke-Step -Session $s -Id 'R44-07' -Item '#129 の 5' -What 'zip の中の項目の Delete は、確かめてから zip を書き直す（既定は「いいえ」。「はい」で消え、一覧が読み直される。書きかけが残らない）' -Body {
            $work = Get-FixturePath $ws 'zipwork'
            $zip = Join-Path $work 'pack.zip'
            Open-RowFolder $s 'pack.zip'
            Open-RowFolder $s 'pack'
            $list = Get-List $s
            [void](Wait-ListNames -List $list -Expected @('sub', 'p1.md'))
            Select-Row -Session $s -List $list -Name 'p1.md'
            Send-PostedKey -Handle $list -Key Delete
            $box = Wait-Until -TimeoutMs 8000 -Message '削除の確かめの窓' -Condition { @(Get-MessageBox -Session $s) | Select-Object -First 1 }
            $text = $box.Text
            Close-MessageBox -Session $s -ButtonId 6
            [void](Wait-ListNames -List $list -Expected @('sub') -TimeoutMs 15000)
            $said = (@(Get-StatusTexts $s | Where-Object { $_ -match '削除' }) -join ' ｜ ')
            [void](Save-Shot -Name 'zip-deleted')
            Assert-True ($text -like '*zip の中から*p1.md*元に戻せません*') "確かめの文が違う: $text"
            Assert-True ($said -like '*を zip の中から削除しました*') "削除の知らせが違う: $said"
            $archive = [IO.Compression.ZipFile]::OpenRead($zip)
            try { $entries = @($archive.Entries | ForEach-Object { $_.FullName } | Sort-Object) } finally { $archive.Dispose() }
            Assert-True ($entries -notcontains 'pack/p1.md') "zip に pack/p1.md が残っている（$($entries -join '、')）"
            Assert-True ($entries -contains 'pack/sub/p2.md') "zip から pack/sub/p2.md が消えた（$($entries -join '、')）"
            $left = @(Get-ChildItem -LiteralPath $work -Force | Where-Object { $_.Name -like '*.tmp' -or $_.Name -like '*.bak' } | ForEach-Object { $_.Name })
            Assert-Equal 0 $left.Count "書きかけ・控えのファイル（$($left -join '、')）"
            "確かめ「$text」→ はい → 知らせ「$said」、zip の中: $($entries -join '、')"
        }
        # ジャンクションは、確認用のフォルダを消す前に外す（リンクだけを消す。先の中身は確認用のフォルダの中）
        try { [IO.Directory]::Delete((Get-FixturePath $ws 'pics\imgj'), $false) } catch { Write-Warning "ジャンクションを外せなかった: $($_.Exception.Message)" }
    })
}

#endregion

#region 実行と結果の表

$groups = @(
    'Invoke-BaseGroup', 'Invoke-NavGroup', 'Invoke-SortGroup', 'Invoke-SearchGroup', 'Invoke-TabGroup', 'Invoke-AddressGroup', 'Invoke-LayoutGroup', 'Invoke-Misc94Group', 'Invoke-FullTextGroup', 'Invoke-Pane95Group', 'Invoke-Pane95TreeGroup', 'Invoke-Pane96Group', 'Invoke-Pane97Group', 'Invoke-PaneHeaderGroup', 'Invoke-DriveListGroup', 'Invoke-Review44Group'
)
foreach ($group in $groups) {
    if ($script:StopAll) { break }
    & $group
}

$elapsed = (Get-Date) - $script:Started
Write-Host ''
Write-Host ('=== 結果（{0:N0} 秒）' -f $elapsed.TotalSeconds) -ForegroundColor Cyan
$script:Results | Format-Table -AutoSize -Wrap -Property Id, Result, Item, What, Detail | Out-String -Width 250 | Write-Host
$summary = $script:Results | Group-Object Result | ForEach-Object { '{0} {1}' -f $_.Name, $_.Count }
Write-Host ('合計: ' + ($summary -join '、'))
foreach ($failure in @($script:Results | Where-Object { $_.Result -eq 'Fail' -and @($_.Shots).Count -gt 0 })) {
    Write-Host ("失敗の画像 {0}: {1}" -f $failure.Id, (@($failure.Shots) -join '、'))
}
$realValues = @($script:RealData | ForEach-Object { $_.RealDataUnchanged })
$real = if (@($realValues | Where-Object { $_ -eq $false }).Count -gt 0) { $false } elseif (@($realValues | Where-Object { $null -eq $_ }).Count -gt 0) { $null } else { $true }
Write-Host "本物の保存先（RealDataUnchanged）: $(if ($null -eq $real) { '比べられない（利用者のアプリが起動中）' } else { $real })"

[pscustomobject]@{
    Results           = $script:Results.ToArray()
    RealData          = $script:RealData.ToArray()
    RealDataUnchanged = $real
    Seconds           = [math]::Round($elapsed.TotalSeconds)
}

#endregion
