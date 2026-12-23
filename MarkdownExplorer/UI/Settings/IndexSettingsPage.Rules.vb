Imports MarkdownExplorer.Core.Rules

' 設定ウィンドウの「索引」ページの「除外ルール」タブ（02 §2.3、03 §3。M1-101）。推奨プリセットの ON／OFF と、独自のルールの追加・変更・削除。
' 変更は、ルートと同じく OK・適用のときにまとめて確かめる（影響を受けるルートの再スキャンを、今すぐか次の起動時か。ValidateChanges）。
Partial Class IndexSettingsPage

    ''' <summary>
    ''' 「除外ルール」タブを出し、入力欄に、target を kind のルールとして入れる（エクスプローラの右クリックの「索引から除外...」。M3-26b）。足すのは利用者が
    ''' 「追加」を押したとき（その場で確かめる）、当てるのは OK・適用のとき（影響を受けるルートの再スキャンを確かめる）で、ふだんのルールの追加と同じ。
    ''' </summary>
    Friend Sub DraftRule(target As String, kind As ExclusionKind)
        IndexTabs.SelectedTab = RulesTab
        ' 一覧の選択を外す（選んだままだと「変更」で、選んでいた別のルールを置き換えてしまう）。前の階層制限の深さも持ち越さない
        RuleList.SelectedItems.Clear()
        RuleDepthUnlimitedCheckBox.Checked = True
        RuleKindComboBox.SelectedIndex = CInt(kind)
        RuleTargetTextBox.Text = target
        RuleTargetTextBox.Focus()
        RuleTargetTextBox.SelectAll()
        UpdateRuleButtons()
    End Sub

    ''' <summary>推奨プリセットの木を出し直す（開いていたカテゴリは開いたまま）。</summary>
    Private Sub ShowPresets()
        Dim expanded As New HashSet(Of String)(PresetTree.Nodes.Cast(Of TreeNode)().Where(Function(node) node.IsExpanded).Select(Function(node) CStr(node.Tag)))
        _loading = True
        PresetTree.BeginUpdate()
        Try
            PresetTree.Nodes.Clear()
            For Each category As PresetCategory In RulePresets.Categories
                Dim node As New TreeNode(category.Title) With {.Tag = category.Id, .Checked = _edited.IsPresetCategoryEnabled(category.Id)}
                For Each preset As PresetRule In category.Rules
                    node.Nodes.Add(New TreeNode(RuleKindText(preset.Kind) & ": " & preset.Target & DepthSuffix(preset.Kind, preset.Depth)) With {
                        .Tag = preset.Id, .Checked = _edited.IsPresetEnabled(preset.Id), .ToolTipText = preset.Target})
                Next
                PaintPresetChildren(node)
                PresetTree.Nodes.Add(node)
                If expanded.Contains(category.Id) Then node.Expand()
            Next
        Finally
            PresetTree.EndUpdate()
            _loading = False
        End Try
    End Sub

    ''' <summary>カテゴリを OFF にしたら、項目を薄く出す（項目ごとの ON／OFF は残っていて、カテゴリを ON に戻すと元に戻る）。</summary>
    Private Shared Sub PaintPresetChildren(category As TreeNode)
        For Each child As TreeNode In category.Nodes
            child.ForeColor = If(category.Checked, SystemColors.WindowText, SystemColors.GrayText)
        Next
    End Sub

    Private Sub PresetTree_AfterCheck(sender As Object, e As TreeViewEventArgs) Handles PresetTree.AfterCheck
        If _loading OrElse e.Node Is Nothing Then Return
        Dim id As String = CStr(e.Node.Tag)
        If e.Node.Level = 0 Then
            _edited.SetPresetCategoryEnabled(id, e.Node.Checked)
            PaintPresetChildren(e.Node)
        Else
            _edited.SetPresetEnabled(id, e.Node.Checked)
        End If
        MarkChanged()
    End Sub

    ''' <summary>推奨設定に戻す（プリセットをすべて ON にする。独自のルールは残す。02 §2.3）。</summary>
    Private Sub ResetPresetsButton_Click(sender As Object, e As EventArgs) Handles ResetPresetsButton.Click
        _edited.ResetPresets()
        ShowPresets()
        MarkChanged()
    End Sub

    ''' <summary>独自のルールの一覧を出し直す（selectRule を選ぶ）。使えないルール（手で書いた設定など）は薄く出す（判定では飛ばしている）。</summary>
    Private Sub ShowRules(selectRule As ExclusionRule)
        _loading = True
        RuleList.BeginUpdate()
        Try
            RuleList.Items.Clear()
            For Each rule As ExclusionRule In _edited.Rules
                Dim item As New ListViewItem(RuleKindText(rule.Kind)) With {.Tag = rule, .ToolTipText = rule.Target}
                item.SubItems.Add(If(rule.Target, ""))
                item.SubItems.Add(If(rule.Kind = ExclusionKind.DepthLimit, DepthText(rule.Depth), ""))
                If Not rule.IsValid Then
                    item.ForeColor = SystemColors.GrayText
                    item.ToolTipText = "使えないルールです（索引では飛ばしています）: " & rule.Target
                End If
                RuleList.Items.Add(item)
                If rule Is selectRule Then
                    item.Selected = True
                    item.EnsureVisible()
                End If
            Next
        Finally
            RuleList.EndUpdate()
            _loading = False
        End Try
        UpdateRuleButtons()
    End Sub

    Private Shared Function RuleKindText(kind As ExclusionKind) As String
        Select Case kind
            Case ExclusionKind.Exclude
                Return "完全除外"
            Case ExclusionKind.ExcludeContents
                Return "中身を除外"
            Case ExclusionKind.DepthLimit
                Return "階層制限"
            Case ExclusionKind.Exception
                Return "例外"
            Case Else
                Return "（不明な種類）"
        End Select
    End Function

    Private Shared Function DepthText(depth As Integer?) As String
        Return If(depth.HasValue, depth.Value.ToString(Globalization.CultureInfo.CurrentCulture) & " 階層", "無制限")
    End Function

    Private Shared Function DepthSuffix(kind As ExclusionKind, depth As Integer?) As String
        Return If(kind = ExclusionKind.DepthLimit, "（" & DepthText(depth) & "）", "")
    End Function

    Private Function SelectedRule() As ExclusionRule
        If RuleList.SelectedItems.Count = 0 Then Return Nothing
        Return DirectCast(RuleList.SelectedItems(0).Tag, ExclusionRule)
    End Function

    ''' <summary>選んだルールを、下の入力欄に出す（直して「変更」で置き換えられるように）。</summary>
    Private Sub RuleList_SelectedIndexChanged(sender As Object, e As EventArgs) Handles RuleList.SelectedIndexChanged
        If _loading Then Return
        Dim rule As ExclusionRule = SelectedRule()
        If rule IsNot Nothing Then
            RuleKindComboBox.SelectedIndex = If(rule.Kind = ExclusionKind.Unknown, -1, CInt(rule.Kind))
            RuleTargetTextBox.Text = If(rule.Target, "")
            RuleDepthUnlimitedCheckBox.Checked = Not rule.Depth.HasValue
            If rule.Depth.HasValue Then RuleDepthUpDown.Value = Math.Max(RuleDepthUpDown.Minimum, Math.Min(RuleDepthUpDown.Maximum, rule.Depth.Value))
        End If
        UpdateRuleButtons()
    End Sub

    Private Sub RuleList_KeyDown(sender As Object, e As KeyEventArgs) Handles RuleList.KeyDown
        If e.KeyCode = Keys.Delete AndAlso e.Modifiers = Keys.None AndAlso SelectedRule() IsNot Nothing Then
            e.Handled = True
            RemoveSelectedRule()
        End If
    End Sub

    Private Sub RuleEditor_Changed(sender As Object, e As EventArgs) Handles RuleKindComboBox.SelectedIndexChanged, RuleDepthUnlimitedCheckBox.CheckedChanged
        UpdateRuleButtons()
    End Sub

    ''' <summary>深さの欄は階層制限のときだけ使える。変更・削除は、ルールを選んでいるときだけ。</summary>
    Private Sub UpdateRuleButtons()
        Dim depthLimit As Boolean = RuleKindComboBox.SelectedIndex = CInt(ExclusionKind.DepthLimit)
        RuleDepthUnlimitedCheckBox.Enabled = depthLimit
        RuleDepthUpDown.Enabled = depthLimit AndAlso Not RuleDepthUnlimitedCheckBox.Checked
        Dim selected As Boolean = SelectedRule() IsNot Nothing
        ReplaceRuleButton.Enabled = selected
        RemoveRuleButton.Enabled = selected
    End Sub

    ''' <summary>入力欄のルール（種類を選んでいなければ Unknown）。</summary>
    Private Function EditorRule() As ExclusionRule
        Dim kind As ExclusionKind = If(RuleKindComboBox.SelectedIndex < 0, ExclusionKind.Unknown, CType(RuleKindComboBox.SelectedIndex, ExclusionKind))
        Dim depth As Integer? = Nothing
        If kind = ExclusionKind.DepthLimit AndAlso Not RuleDepthUnlimitedCheckBox.Checked Then depth = CInt(RuleDepthUpDown.Value)
        Return New ExclusionRule(kind, RuleTargetTextBox.Text.Trim().Trim(""""c), depth)
    End Function

    Private Sub AddRuleButton_Click(sender As Object, e As EventArgs) Handles AddRuleButton.Click
        AddRule()
    End Sub

    Private Sub RuleEditor_KeyDown(sender As Object, e As KeyEventArgs) Handles RuleTargetTextBox.KeyDown, RuleKindComboBox.KeyDown, RuleDepthUpDown.KeyDown,
        RuleDepthUnlimitedCheckBox.KeyDown
        ' 入力欄の Enter は、設定ウィンドウの OK ではなく、追加にする（AcceptButton は入力欄にいる間は外している）
        If e.KeyCode = Keys.Enter AndAlso e.Modifiers = Keys.None Then
            e.SuppressKeyPress = True
            e.Handled = True
            AddRule()
        End If
    End Sub

    ''' <summary>入力欄のルールを、その場で確かめてから足す（02 §2.3）。</summary>
    Private Sub AddRule()
        Dim rule As ExclusionRule = EditorRule()
        If Not CheckRule(rule, _edited.Rules) Then Return
        _edited.Rules.Add(rule)
        RuleTargetTextBox.Clear()
        ShowRules(rule)
        MarkChanged()
    End Sub

    ''' <summary>選んだルールを、入力欄のルールに置き換える（同じ位置に）。</summary>
    Private Sub ReplaceRuleButton_Click(sender As Object, e As EventArgs) Handles ReplaceRuleButton.Click
        Dim selected As ExclusionRule = SelectedRule()
        If selected Is Nothing Then Return
        Dim rule As ExclusionRule = EditorRule()
        If Not CheckRule(rule, _edited.Rules.Where(Function(other) other IsNot selected)) Then Return
        ' 知らない項目（新しい版の設定）は引き継ぐ
        rule.Unknown = selected.Unknown
        _edited.Rules(_edited.Rules.IndexOf(selected)) = rule
        ShowRules(rule)
        MarkChanged()
    End Sub

    Private Sub RemoveRuleButton_Click(sender As Object, e As EventArgs) Handles RemoveRuleButton.Click
        RemoveSelectedRule()
    End Sub

    ''' <summary>選んだルールを消す（確かめない。適用までは取り消せ、適用のときに再スキャンを確かめる）。</summary>
    Private Sub RemoveSelectedRule()
        Dim selected As ExclusionRule = SelectedRule()
        If selected Is Nothing Then Return
        Dim index As Integer = _edited.Rules.IndexOf(selected)
        _edited.Rules.Remove(selected)
        ShowRules(If(_edited.Rules.Count = 0, Nothing, _edited.Rules(Math.Min(index, _edited.Rules.Count - 1))))
        MarkChanged()
    End Sub

    ''' <summary>ルールを足せるか確かめ、足せなければわけを出して入力欄へ戻る。</summary>
    Private Function CheckRule(rule As ExclusionRule, others As IEnumerable(Of ExclusionRule)) As Boolean
        Dim problem As String = RuleValidator.Validate(rule, others, AddressOf Environment.ExpandEnvironmentVariables)
        If problem Is Nothing Then
            ' 索引が空になるルールは、足す前に一言確かめる（既定は「いいえ」。B-ST-09）
            Dim caution As String = RuleValidator.Caution(rule, _edited.Roots.Select(Function(root) root.Path), AddressOf Environment.ExpandEnvironmentVariables)
            If caution Is Nothing OrElse MessageBox.Show(FindForm(), caution & vbCrLf & vbCrLf & "このまま足しますか？", "除外ルール", MessageBoxButtons.YesNo,
                                                         MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) = DialogResult.Yes Then Return True
            If Not IsDisposed AndAlso RuleTargetTextBox.CanFocus Then RuleTargetTextBox.Focus()
            Return False
        End If
        MessageBox.Show(FindForm(), problem, "除外ルール", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        If Not IsDisposed AndAlso RuleTargetTextBox.CanFocus Then RuleTargetTextBox.Focus()
        Return False
    End Function

End Class
