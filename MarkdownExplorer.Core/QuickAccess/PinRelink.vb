Imports MarkdownExplorer.Core.Index

Namespace QuickAccess

    ''' <summary>
    ''' リンク切れのピンを付け替える先の候補（02 §4.2、M1-95）。索引から、同じ名前（大文字小文字は区別しない）で同じ種類（フォルダ／ファイル）の項目を探し、
    ''' 元の場所に近い順に並べる。近さは、親のフォルダの名前が後ろから何階層一致するか（多いほど近い）、次にパスの短い順、次にパスの順。
    ''' 名前は文字列を作らずに名前プールの上で比べ、一致した項目だけパスを作る。索引の読み取りのロックの中で呼ぶ（UI スレッドからは呼ばない。全件をなめる）。
    ''' </summary>
    Public NotInheritable Class PinRelink

        Private Sub New()
        End Sub

        ''' <summary>候補の数の上限（選ぶ画面に出す数）。</summary>
        Public Const DefaultLimit As Integer = 20

        ''' <summary>path（見つからないピンの場所）の付け替え先の候補のフルパス（近い順。path 自身は除く）。名前のない場所（ドライブの直下）は空。</summary>
        Public Shared Function FindCandidates(index As NameIndex, path As String, isFolder As Boolean, Optional limit As Integer = DefaultLimit) As List(Of String)
            If index Is Nothing Then Throw New ArgumentNullException(NameOf(index))
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            Dim result As New List(Of String)()
            Dim target As String = Trimmed(path)
            Dim name As String = LastPart(target)
            If name Is Nothing OrElse limit <= 0 Then Return result
            Dim original As String() = ParentSegments(target)
            Dim names As NamePool = index.Names
            Dim found As New List(Of Tuple(Of Integer, String))()
            For i As Integer = 0 To index.Count - 1
                If index.IsDeleted(i) OrElse index.IsDirectory(i) <> isFolder Then Continue For
                If index.GetParent(i) < 0 Then
                    ' ルートは、索引の名前がルートのパスなので、最後の部分で比べる（ルートは少ないので、文字列を作ってよい）
                    If Not String.Equals(LastPart(Trimmed(index.GetName(i))), name, StringComparison.OrdinalIgnoreCase) Then Continue For
                ElseIf index.GetNameLength(i) <> name.Length OrElse Not names.EqualsIgnoreCase(index.GetNameOffset(i), name.Length, name) Then
                    Continue For
                End If
                Dim fullPath As String = Trimmed(index.GetFullPath(i))
                If String.Equals(fullPath, target, StringComparison.OrdinalIgnoreCase) Then Continue For
                found.Add(Tuple.Create(SharedTrailingSegments(original, ParentSegments(fullPath)), index.GetFullPath(i)))
            Next
            Return found.OrderByDescending(Function(candidate) candidate.Item1).
                ThenBy(Function(candidate) candidate.Item2.Length).
                ThenBy(Function(candidate) candidate.Item2, StringComparer.OrdinalIgnoreCase).
                Take(limit).Select(Function(candidate) candidate.Item2).ToList()
        End Function

        ''' <summary>末尾の区切りを除いたパス（ドライブの直下 <c>C:\</c> はそのまま）。</summary>
        Private Shared Function Trimmed(path As String) As String
            Return If(path.Length > 3, path.TrimEnd("\"c), path)
        End Function

        ''' <summary>パスの最後の部分（共有 <c>\\server\share</c> は share）。ドライブの直下など、名前のない場所は Nothing。</summary>
        Private Shared Function LastPart(path As String) As String
            Dim cut As Integer = path.LastIndexOf("\"c)
            If cut < 0 OrElse cut = path.Length - 1 Then Return Nothing
            ' \\server だけ（共有のない形）は名前にしない
            If path.StartsWith("\\", StringComparison.Ordinal) AndAlso cut < 2 Then Return Nothing
            Return path.Substring(cut + 1)
        End Function

        ''' <summary>親のフォルダのパスを区切りで分けた部分（後ろから比べるため）。</summary>
        Private Shared Function ParentSegments(path As String) As String()
            Dim cut As Integer = path.LastIndexOf("\"c)
            If cut <= 0 Then Return Array.Empty(Of String)()
            Return path.Substring(0, cut).Split(New Char() {"\"c}, StringSplitOptions.RemoveEmptyEntries)
        End Function

        ''' <summary>a と b の後ろから一致する部分の数（大文字小文字は区別しない）。</summary>
        Private Shared Function SharedTrailingSegments(a As String(), b As String()) As Integer
            Dim count As Integer = 0
            While count < a.Length AndAlso count < b.Length AndAlso
                  String.Equals(a(a.Length - 1 - count), b(b.Length - 1 - count), StringComparison.OrdinalIgnoreCase)
                count += 1
            End While
            Return count
        End Function

    End Class

End Namespace
