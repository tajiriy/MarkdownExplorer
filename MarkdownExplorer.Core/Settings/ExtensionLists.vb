Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Rules
Imports MarkdownExplorer.Core.Logging
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq

Namespace Settings

    ''' <summary>拡張子の一覧のそろえ方（Markdown の拡張子・プレビューの対象の拡張子で共通）。</summary>
    Public NotInheritable Class ExtensionLists

        Private Sub New()
        End Sub

        ''' <summary>
        ''' 設定の画面に入力した拡張子の並び（空白・「,」「;」「、」で区切る）を、小文字・先頭に「.」の形にそろえて返す（重複は除く。M3-38）。
        ''' 拡張子にできない語（「.」が 2 つ以上・ファイル名に使えない文字・「.」だけ）は invalid に入れ、返す一覧には入れない。
        ''' </summary>
        Public Shared Function Parse(text As String, invalid As List(Of String)) As List(Of String)
            If invalid Is Nothing Then Throw New ArgumentNullException(NameOf(invalid))
            Dim extensions As New List(Of String)()
            If String.IsNullOrWhiteSpace(text) Then Return extensions
            Dim separators As Char() = {" "c, ChrW(&H3000), ChrW(9), ChrW(13), ChrW(10), ","c, ";"c, "、"c, "，"c, "；"c}
            For Each token As String In text.Split(separators, StringSplitOptions.RemoveEmptyEntries)
                Dim normalized As String = token.Trim().ToLowerInvariant()
                If Not normalized.StartsWith(".", StringComparison.Ordinal) Then normalized = "." & normalized
                Dim body As String = normalized.Substring(1)
                If body.Length = 0 OrElse body.Contains(".") OrElse body.IndexOfAny(IO.Path.GetInvalidFileNameChars()) >= 0 Then
                    If Not invalid.Contains(token) Then invalid.Add(token)
                    Continue For
                End If
                If Not extensions.Contains(normalized) Then extensions.Add(normalized)
            Next
            Return extensions
        End Function

        ''' <summary>小文字・先頭に「.」の形にそろえ、空の要素と重複を除く。すべて空なら defaults に戻す。</summary>
        Friend Shared Function Normalize(list As IEnumerable(Of String), defaults As List(Of String)) As List(Of String)
            Dim extensions As New List(Of String)()
            If list IsNot Nothing Then
                For Each extension As String In list
                    If String.IsNullOrWhiteSpace(extension) Then Continue For
                    Dim normalized As String = extension.Trim().ToLowerInvariant()
                    If Not normalized.StartsWith(".", StringComparison.Ordinal) Then normalized = "." & normalized
                    If Not extensions.Contains(normalized) Then extensions.Add(normalized)
                Next
            End If
            Return If(extensions.Count = 0, defaults, extensions)
        End Function

    End Class

End Namespace
