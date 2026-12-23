Imports System.Reflection
Imports MarkdownExplorer.Core.Settings
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>
''' <see cref="SettingsTransfer.Merge"/> が取り込む項目が、すべて <see cref="SettingsTransfer.CompareItems"/>（確認の画面の「変わる項目」）に出ることの見張り。
''' <c>Merge</c> に項目を足して <c>CompareItems</c> に足し忘れると、確認の画面に出ないまま設定が変わるので、設定の木をリフレクションでたどり、
''' 値を 1 つずつ変えて確かめる（項目を足せば、自動で対象になる）。
''' </summary>
<TestClass>
Public Class SettingsImportCoverageTests

    ''' <summary>たどれない型として飛ばす項目（型ごと。ウィンドウの配置 2 つ・列の幅の一覧 1 つ）。増えたら、探し方か型を見直す。</summary>
    Private Const ExpectedSkipped As Integer = 3

    ''' <summary>値を変えて確かめられた項目の数の下限（探し方が壊れて、何も確かめずに通るのを防ぐ）。</summary>
    Private Const MinimumChecked As Integer = 20

    <TestMethod>
    Public Sub EveryMergedItemIsListedInCompareItems()
        Dim checked As Integer = 0
        Dim skipped As New List(Of String)()
        Dim merged As New List(Of String)()
        For Each sectionProperty As PropertyInfo In GetType(AppSettings).GetProperties()
            If Not sectionProperty.PropertyType.IsClass OrElse sectionProperty.PropertyType = GetType(String) OrElse Not sectionProperty.CanWrite Then Continue For
            If sectionProperty.Name = "Unknown" OrElse sectionProperty.Name = "Indexing" Then Continue For
            For Each leaf As PropertyInfo In sectionProperty.PropertyType.GetProperties()
                If leaf.Name = "Unknown" OrElse Not leaf.CanRead OrElse Not leaf.CanWrite Then Continue For
                Dim name As String = sectionProperty.Name & "." & leaf.Name
                Dim original As AppSettings = New AppSettings()
                Dim baseValue As Object = leaf.GetValue(sectionProperty.GetValue(original, Nothing), Nothing)
                Dim candidates As List(Of Object) = CandidateValues(leaf.PropertyType, baseValue)
                If candidates Is Nothing Then
                    skipped.Add(name)
                    Continue For
                End If
                Dim taken As Boolean = False
                For Each candidate As Object In candidates
                    Dim current As New AppSettings()
                    Dim imported As New AppSettings()
                    leaf.SetValue(sectionProperty.GetValue(imported, Nothing), candidate, Nothing)
                    Dim result As AppSettings = SettingsTransfer.Merge(current, imported, includeIndexing:=False)
                    ' 何も変えない取り込みの結果（読み直しで整う分があっても、それは違いに数えない）
                    Dim baseline As String = SettingsSerializer.Serialize(SettingsTransfer.Merge(current, New AppSettings(), includeIndexing:=False))
                    If SettingsSerializer.Serialize(result) = baseline Then Continue For
                    taken = True
                    Dim changes As List(Of SettingsItemChange) = SettingsTransfer.CompareItems(current, imported)
                    Assert.IsTrue(changes.Count >= 1, "Merge は取り込むが、CompareItems に出ない項目: " & name)
                    Exit For
                Next
                If taken Then
                    checked += 1
                    merged.Add(name)
                End If
            Next
        Next
        Assert.AreEqual(ExpectedSkipped, skipped.Count, "たどれずに飛ばした項目: " & String.Join(", ", skipped))
        Assert.IsTrue(checked >= MinimumChecked, "確かめた項目が少ない（" & checked.ToString() & "）: " & String.Join(", ", merged))
    End Sub

    ''' <summary>型ごとの、変えた値の候補（既定と違う値。範囲に当たって取り込まれなければ、次の候補を使う）。たどれない型は Nothing。</summary>
    Private Shared Function CandidateValues(type As Type, baseValue As Object) As List(Of Object)
        Dim target As Type = If(Nullable.GetUnderlyingType(type), type)
        Dim result As New List(Of Object)()
        If target = GetType(Boolean) Then
            result.Add(Not CBool(If(baseValue, False)))
        ElseIf target = GetType(Integer) Then
            Dim v As Integer = CInt(If(baseValue, 0))
            result.AddRange({v + 1, v - 1, v + 7, 5, 50})
        ElseIf target = GetType(Single) Then
            Dim v As Single = CSng(If(baseValue, 0.0F))
            result.AddRange({v + 1.0F, v - 1.0F, v + 7.0F, 5.0F})
        ElseIf target = GetType(Double) Then
            Dim v As Double = CDbl(If(baseValue, 0.0))
            result.AddRange({v + 1.0, v - 1.0, v + 0.5, 5.0})
        ElseIf target = GetType(String) Then
            result.AddRange({"テスト項目", "Arial", "C:\テスト", ".テスト"})
        ElseIf target.IsEnum Then
            For Each value As Object In [Enum].GetValues(target)
                If baseValue Is Nothing OrElse Not value.Equals(baseValue) Then result.Add(value)
            Next
        ElseIf type = GetType(List(Of String)) Then
            Dim extended As New List(Of String)(CType(If(baseValue, New List(Of String)()), List(Of String)))
            extended.Add(".テスト")
            result.Add(extended)
        Else
            Return Nothing
        End If
        Return result
    End Function

End Class
