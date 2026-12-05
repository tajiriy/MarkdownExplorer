Imports System.Drawing.Text
Imports System.Runtime.InteropServices
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Settings

''' <summary>
''' フォントの欄（全般の画面のフォント、ビューワのフォント。02 §10、07 §1 #259、M4-13）の部品。インストールされているフォントの一覧（UI スレッドの外で
''' 1 度だけ作り、アプリで共有する）と、名前を確かめることと、見本のラベルのフォント。
''' </summary>
Friend NotInheritable Class FontChoice

    Private Sub New()
    End Sub

    Private Shared ReadOnly Gate As New Object()
    Private Shared _names As Task(Of IReadOnlyList(Of String))

    ''' <summary>確かめたフォントの名前（使えるなら書体の名前、使えなければ Nothing）。UI スレッドだけで使う。</summary>
    Private Shared ReadOnly Checked As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)

    ''' <summary>
    ''' インストールされているフォントの名前（標準のスタイルがあるもの。並べ替え済み。<see cref="FontNames.Arrange"/>）。初めて呼んだときに、作業のスレッドで
    ''' 作り始める。OS が一覧を返さなければ空の一覧（欄に打って入れることはできる）。
    ''' </summary>
    Friend Shared Function NamesAsync() As Task(Of IReadOnlyList(Of String))
        SyncLock Gate
            If _names Is Nothing Then _names = Task.Run(Function() Enumerate())
            Return _names
        End SyncLock
    End Function

    Private Shared Function Enumerate() As IReadOnlyList(Of String)
        Dim names As New List(Of String)()
        Try
            Using collection As New InstalledFontCollection()
                For Each family As FontFamily In collection.Families
                    Using family
                        Try
                            ' 標準のスタイルがない書体（太字だけのものなど）は使えないので並べない
                            If family.IsStyleAvailable(FontStyle.Regular) Then names.Add(family.Name)
                        Catch ex As ArgumentException
                            ' 壊れた書体など（その 1 つだけ並べない）
                            AppServices.Log.Write(LogLevel.Debug, "フォントの一覧: 書体を読めなかったので並べない（" & ex.Message & "）")
                        End Try
                    End Using
                Next
            End Using
        Catch ex As ExternalException
            ' GDI+ が一覧を返さなかった
            AppServices.Log.Write(LogLevel.Warning, "フォントの一覧を作れなかった: " & ex.Message)
        End Try
        Return FontNames.Arrange(names)
    End Function

    ''' <summary>
    ''' combo の一覧を names にする（入っている文字と、打っている途中の選択はそのまま）。呼ぶ側は、変更として数えないようにしてから呼ぶ。
    ''' </summary>
    Friend Shared Sub Fill(combo As ComboBox, names As IReadOnlyList(Of String))
        Dim text As String = combo.Text
        Dim selectionStart As Integer = combo.SelectionStart
        Dim selectionLength As Integer = combo.SelectionLength
        combo.BeginUpdate()
        Try
            ' 一覧を空にすると、打って入れる欄の文字も消えるので、空のときは消さない
            If combo.Items.Count > 0 Then combo.Items.Clear()
            combo.Items.AddRange(names.Cast(Of Object)().ToArray())
        Finally
            combo.EndUpdate()
        End Try
        If Not String.Equals(combo.Text, text, StringComparison.Ordinal) Then
            combo.Text = text
            combo.Select(Math.Min(selectionStart, text.Length), Math.Min(selectionLength, Math.Max(0, text.Length - selectionStart)))
        End If
    End Sub

    ''' <summary>
    ''' フォントの名前 name が使える（入っていて標準のスタイルがある）なら、その書体の名前（OS の言語での名前）を返す。使えなければ Nothing。UI スレッドで呼ぶ。
    ''' </summary>
    Friend Shared Function Find(name As String) As String
        If String.IsNullOrWhiteSpace(name) Then Return Nothing
        Dim key As String = name.Trim()
        Dim result As String = Nothing
        If Checked.TryGetValue(key, result) Then Return result
        Try
            Using family As New FontFamily(key)
                ' 太字だけの書体などは、標準のスタイルのフォントを作れない
                result = If(family.IsStyleAvailable(FontStyle.Regular), family.Name, Nothing)
            End Using
        Catch ex As ArgumentException
            ' 入っていないフォント（打っている途中の名前、ほかの PC で選んだもの、CSS の総称名など）
            result = Nothing
        End Try
        Checked(key) = result
        Return result
    End Function

    ''' <summary>
    ''' 見本のラベル label を、family（使えなければ fallback）の sizePt（pt）のフォントにする。大きさは、フォームの今の DPI に合わせる
    ''' （<see cref="UiFonts.DpiScale"/>）。sample には前に作ったフォントを渡す（解放して、作ったものを入れる）。
    ''' </summary>
    Friend Shared Sub ShowSample(label As Label, family As String, fallback As String, sizePt As Single, ByRef sample As Font)
        Dim name As String = If(Find(family), fallback)
        Dim created As New Font(name, Math.Max(1.0F, sizePt * UiFonts.DpiScale(label)), FontStyle.Regular, GraphicsUnit.Point)
        Dim previous As Font = sample
        label.Font = created
        sample = created
        If previous IsNot Nothing Then previous.Dispose()
    End Sub

End Class
