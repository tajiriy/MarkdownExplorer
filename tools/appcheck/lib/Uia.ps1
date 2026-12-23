# AppCheck.psm1 から読み込まれる（M4-362b。AppCheck.psm1 の分割）。UI Automation。

function Get-UiaElement {
    param([Parameter(Mandatory)]$Handle)
    Initialize-Uia
    return [Windows.Automation.AutomationElement]::FromHandle((ConvertTo-Handle $Handle))
}

function Find-UiaElement {
    <#
    .SYNOPSIS
        UIA で子孫を探す（名前・ControlType・AutomationId）。-Root は窓のハンドルか AutomationElement。
        Show(owner) で開いたフォームは、デスクトップの子ではなく、持ち主の窓の子として出る。
        WinForms の独自の部品は名前のない Pane になる（MSAA の Get-MsaaInfo で読む）。ContextMenuStrip の FindAll は隠れた項目も返す。
    #>
    param([Parameter(Mandatory)]$Root, [string]$Name, [string]$ControlType, [string]$AutomationId, [switch]$All)
    Initialize-Uia
    $element = $Root
    if ($Root -isnot [Windows.Automation.AutomationElement]) { $element = Get-UiaElement $Root }
    $conditions = New-Object 'System.Collections.Generic.List[System.Windows.Automation.Condition]'
    if ($Name) { $conditions.Add((New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::NameProperty, $Name))) }
    if ($AutomationId) { $conditions.Add((New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::AutomationIdProperty, $AutomationId))) }
    if ($ControlType) {
        $field = [Windows.Automation.ControlType].GetField($ControlType)
        if ($null -eq $field) { throw "知らない ControlType: $ControlType（Button・TabItem・MenuItem・ToolBar・ListItem・Edit など）" }
        $type = $field.GetValue($null)
        $conditions.Add((New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ControlTypeProperty, $type)))
    }
    $condition = [Windows.Automation.Condition]::TrueCondition
    if ($conditions.Count -eq 1) { $condition = $conditions[0] }
    if ($conditions.Count -gt 1) { $condition = [Windows.Automation.AndCondition]::new($conditions.ToArray()) }
    if ($All) { return @($element.FindAll([Windows.Automation.TreeScope]::Descendants, $condition)) }
    return $element.FindFirst([Windows.Automation.TreeScope]::Descendants, $condition)
}

function Get-UiaCenter {
    <# .SYNOPSIS UIA の要素の中央の画面座標。 #>
    param([Parameter(Mandatory)]$Element)
    $r = $Element.Current.BoundingRectangle
    if ($r.IsEmpty) { throw "要素が画面に出ていない: $($Element.Current.Name)" }
    return @([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2))
}

function Select-UiaTab {
    <#
    .SYNOPSIS
        TabControl のページを UIA（SelectionItemPattern）で選ぶ。TCM_GETITEMRECT などをほかのプロセスへ送るとアプリが落ちる。
    #>
    param([Parameter(Mandatory)]$Root, [Parameter(Mandatory)][string]$Name)
    $tab = Find-UiaElement -Root $Root -Name $Name -ControlType TabItem
    if ($null -eq $tab) { throw "タブ '$Name' がない" }
    $tab.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
}

function Get-UiaSelectedNames {
    <# .SYNOPSIS リストで選んでいる項目の名前（UIA。仮想モードの一覧〔エクスプローラの一覧〕は項目が出ないので Get-ListViewInfo を使う。LVM_GETITEMTEXT はポインタを渡すので、ほかのプロセスからは使わない）。 #>
    param([Parameter(Mandatory)]$Handle)
    $items = Find-UiaElement -Root $Handle -ControlType ListItem -All
    foreach ($item in $items) {
        $pattern = $null
        if ($item.TryGetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern, [ref]$pattern) -and $pattern.Current.IsSelected) {
            $item.Current.Name
        }
    }
}
