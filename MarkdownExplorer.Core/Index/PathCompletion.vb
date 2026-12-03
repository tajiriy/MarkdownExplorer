Imports MarkdownExplorer.Core.FileSystem

Namespace Index

    ''' <summary>アドレスバーの補完の候補 1 件（02 §5.1、M1-97）。</summary>
    Public NotInheritable Class PathCompletionItem

        Public Sub New(path As String, isFolder As Boolean)
            Me.Path = path
            Me.IsFolder = isFolder
        End Sub

        ''' <summary>候補のフルパス（入力したところまでは入力の表記のまま）。</summary>
        Public ReadOnly Property Path As String
        Public ReadOnly Property IsFolder As Boolean

        Public Overrides Function ToString() As String
            Return Path
        End Function

    End Class

    ''' <summary>
    ''' 索引から集めた、アドレスバーの補完の候補（並べる前のもの。<see cref="PathCompletion.Collect"/> の結果）。並べ替えは重いことがあるので、
    ''' 索引の読み取りのロックの外で <see cref="Order"/> を呼ぶ。
    ''' </summary>
    Public NotInheritable Class PathCompletionMatches

        Private ReadOnly _parentPart As String
        Private ReadOnly _names As Dictionary(Of String, Boolean)

        Friend Sub New(parentPart As String, names As Dictionary(Of String, Boolean))
            _parentPart = parentPart
            _names = names
        End Sub

        ''' <summary>集めた候補の数。</summary>
        Public ReadOnly Property Count As Integer
            Get
                Return _names.Count
            End Get
        End Property

        ''' <summary>フォルダが先・名前の順（数字は数として）に並べ、上位 limit 件を返す。</summary>
        Public Function Order(Optional limit As Integer = PathCompletion.DefaultLimit) As List(Of PathCompletionItem)
            If limit <= 0 Then Return New List(Of PathCompletionItem)()
            Return _names.OrderBy(Function(pair) If(pair.Value, 0, 1)).
                ThenBy(Function(pair) pair.Key, NaturalStringComparer.Instance).
                Take(limit).Select(Function(pair) New PathCompletionItem(_parentPart & pair.Key, pair.Value)).ToList()
        End Function

    End Class

    ''' <summary>
    ''' アドレスバーに入力中のパスの候補を、索引から探す（02 §5.1、M1-97）。入力の最後の「\」までをフォルダ、その後を名前の先頭として、
    ''' 索引のそのフォルダの直下から、名前が先頭で一致する（大文字小文字は区別しない）項目を、フォルダが先・名前の順（数字は数として）に返す。
    ''' 入力したフォルダより下にある索引のルート（<c>D:\</c> と打ったときの <c>D:\work</c> など）も、次の階層の名前を候補にする。
    ''' ファイルシステムには触れない（索引にない場所は候補を出さない）。<see cref="Collect"/> は索引の読み取りのロックの中で呼び（UI スレッドからは呼ばない）、
    ''' 並べ替え（<see cref="PathCompletionMatches.Order"/>）はロックの外で行う。
    ''' </summary>
    Public NotInheritable Class PathCompletion

        Private Sub New()
        End Sub

        ''' <summary>候補の数の上限の既定値。</summary>
        Public Const DefaultLimit As Integer = 30

        ''' <summary>
        ''' アドレスバーの入力を、補完の元にする絶対パスの途中にする。環境変数を展開し、先頭の空白と前後の引用符（"）を外し、「/」は「\」にする。
        ''' 相対の入力（<c>sub\na</c>）は currentFolder からの位置にする（「.」「..」を含むものは扱わない）。補完できない形なら Nothing。
        ''' 末尾の区切りや名前の途中はそのまま残す（<see cref="AddressInput.Resolve"/> と違い、整えない）。
        ''' </summary>
        Public Shared Function ToAbsolutePrefix(text As String, currentFolder As String) As String
            If text Is Nothing Then Return Nothing
            Dim expanded As String = Environment.ExpandEnvironmentVariables(text).TrimStart()
            If expanded.StartsWith("""", StringComparison.Ordinal) Then expanded = expanded.Substring(1)
            If expanded.EndsWith("""", StringComparison.Ordinal) Then expanded = expanded.Substring(0, expanded.Length - 1)
            expanded = expanded.Replace("/"c, "\"c)
            If expanded.Length = 0 OrElse expanded.IndexOfAny(IO.Path.GetInvalidPathChars()) >= 0 Then Return Nothing
            ' \\?\・\\.\ の形は補完しない
            If expanded.StartsWith("\\?\", StringComparison.Ordinal) OrElse expanded.StartsWith("\\.\", StringComparison.Ordinal) Then Return Nothing
            If expanded.Length >= 3 AndAlso Char.IsLetter(expanded(0)) AndAlso expanded(1) = ":"c AndAlso expanded(2) = "\"c Then Return expanded
            If expanded.StartsWith("\\", StringComparison.Ordinal) Then Return expanded
            ' 相対の入力。ドライブ相対（C:a）・ルート相対（\a）・「.」「..」は扱わない
            If String.IsNullOrEmpty(currentFolder) OrElse expanded.StartsWith("\", StringComparison.Ordinal) OrElse expanded.IndexOf(":"c) >= 0 Then Return Nothing
            If expanded.Split("\"c).Any(Function(part) part = "." OrElse part = "..") Then Return Nothing
            Return currentFolder.TrimEnd("\"c) & "\" & expanded
        End Function

        ''' <summary>
        ''' prefixPath（<see cref="ToAbsolutePrefix"/> の結果）の候補を、並べて最大 limit 件返す（<see cref="Collect"/> と <see cref="PathCompletionMatches.Order"/>
        ''' を続けて呼ぶ。索引の読み取りのロックの中で並べ替えまで行うので、画面からは分けて呼ぶ）。
        ''' </summary>
        Public Shared Function Complete(index As NameIndex, prefixPath As String, includeHidden As Boolean, Optional limit As Integer = DefaultLimit) As List(Of PathCompletionItem)
            Return Collect(index, prefixPath, includeHidden).Order(limit)
        End Function

        ''' <summary>
        ''' prefixPath（<see cref="ToAbsolutePrefix"/> の結果）の候補を集める（並べない）。includeHidden が False なら、隠し・システムの項目は除く。
        ''' 「\」がない・フォルダが索引にない（ルートより上で、下にルートもない）なら空。サーバーだけの形（<c>\\</c>）の下は探さない（共有の一覧は持たない）。
        ''' 索引の読み取りのロックの中で呼ぶ。
        ''' </summary>
        Public Shared Function Collect(index As NameIndex, prefixPath As String, includeHidden As Boolean) As PathCompletionMatches
            If index Is Nothing Then Throw New ArgumentNullException(NameOf(index))
            ' 名前 → フォルダか（大文字小文字だけが違う名前は 1 つにする）
            Dim found As New Dictionary(Of String, Boolean)(StringComparer.OrdinalIgnoreCase)
            If String.IsNullOrEmpty(prefixPath) Then Return New PathCompletionMatches("", found)
            Dim cut As Integer = prefixPath.LastIndexOf("\"c)
            If cut < 0 Then Return New PathCompletionMatches("", found)
            Dim parentPart As String = prefixPath.Substring(0, cut + 1)
            Dim namePrefix As String = prefixPath.Substring(cut + 1)
            If parentPart = "\\" Then Return New PathCompletionMatches(parentPart, found)
            Dim parent As Integer = index.FindPath(parentPart)
            If parent >= 0 AndAlso index.IsDirectory(parent) Then
                Dim names As NamePool = index.Names
                For Each child As Integer In index.GetChildren(parent)
                    If Not includeHidden AndAlso (index.GetFlags(child) And (EntryFlags.Hidden Or EntryFlags.System)) <> 0 Then Continue For
                    ' 名前は文字列を作らずに先頭を比べ、一致したものだけ作る
                    If index.GetNameLength(child) < namePrefix.Length OrElse Not names.EqualsIgnoreCase(index.GetNameOffset(child), namePrefix.Length, namePrefix) Then Continue For
                    Dim name As String = index.GetName(child)
                    If Not found.ContainsKey(name) Then found.Add(name, index.IsDirectory(child))
                Next
            End If
            ' 入力したフォルダより下にあるルート（サブルートも）は、次の階層の名前を候補にする
            For Each root As Integer In index.Roots
                If index.IsDeleted(root) Then Continue For
                Dim rootPath As String = index.GetName(root).TrimEnd("\"c)
                If rootPath.Length <= parentPart.Length OrElse Not rootPath.StartsWith(parentPart, StringComparison.OrdinalIgnoreCase) Then Continue For
                Dim rest As String = rootPath.Substring(parentPart.Length)
                Dim separator As Integer = rest.IndexOf("\"c)
                Dim name As String = If(separator < 0, rest, rest.Substring(0, separator))
                If name.Length = 0 OrElse Not name.StartsWith(namePrefix, StringComparison.OrdinalIgnoreCase) Then Continue For
                found(name) = True
            Next
            Return New PathCompletionMatches(parentPart, found)
        End Function

    End Class

End Namespace
