Imports MarkdownExplorer.Core.Startup

''' <summary>
''' テスト用の HKCU（メモリの中だけ。実際のレジストリには触れない）。キーは大文字小文字を区別しない。値を書くと、途中のキーも作る（実際の CreateSubKey と同じ）。
''' </summary>
Friend NotInheritable Class FakeUserRegistry
    Implements IUserRegistry

    ''' <summary>キー → 値（名前 → 値）。</summary>
    Private ReadOnly _keys As New Dictionary(Of String, Dictionary(Of String, String))(StringComparer.OrdinalIgnoreCase)

    ''' <summary>書き込み・削除の回数（何も変えないことを確かめる）。</summary>
    Public Property Changes As Integer

    ''' <summary>key（と途中のキー）を作る（テストの準備。数えない）。</summary>
    Public Sub AddKey(key As String)
        EnsureKey(key)
    End Sub

    ''' <summary>テストの準備で値を書く（数えない）。</summary>
    Public Sub Put(key As String, name As String, value As String)
        EnsureKey(key)(name) = value
    End Sub

    Public Function HasKey(key As String) As Boolean
        Return _keys.ContainsKey(key)
    End Function

    ''' <summary>中身の一覧（キーと値を並べたもの。前後の比較に使う）。</summary>
    Public Function Dump() As String()
        Dim lines As New List(Of String)()
        For Each pair As KeyValuePair(Of String, Dictionary(Of String, String)) In _keys
            lines.Add(pair.Key.ToUpperInvariant())
            For Each value As KeyValuePair(Of String, String) In pair.Value
                lines.Add(pair.Key.ToUpperInvariant() & " | " & value.Key & " = " & value.Value)
            Next
        Next
        lines.Sort(StringComparer.Ordinal)
        Return lines.ToArray()
    End Function

    Private Function EnsureKey(key As String) As Dictionary(Of String, String)
        Dim parts As String() = key.Split("\"c)
        Dim path As String = Nothing
        Dim values As Dictionary(Of String, String) = Nothing
        For Each part As String In parts
            path = If(path Is Nothing, part, path & "\" & part)
            If Not _keys.TryGetValue(path, values) Then
                values = New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
                _keys.Add(path, values)
            End If
        Next
        Return values
    End Function

    Public Function GetString(key As String, name As String) As String Implements IUserRegistry.GetString
        Dim values As Dictionary(Of String, String) = Nothing
        Dim value As String = Nothing
        If _keys.TryGetValue(key, values) AndAlso values.TryGetValue(name, value) Then Return value
        Return Nothing
    End Function

    Public Function GetValueNames(key As String) As IReadOnlyList(Of String) Implements IUserRegistry.GetValueNames
        Dim values As Dictionary(Of String, String) = Nothing
        If Not _keys.TryGetValue(key, values) Then Return Nothing
        Return values.Keys.ToList()
    End Function

    Public Function GetSubKeyCount(key As String) As Integer Implements IUserRegistry.GetSubKeyCount
        If Not _keys.ContainsKey(key) Then Return -1
        Dim prefix As String = key & "\"
        Return Enumerable.Count(_keys.Keys, Function(candidate) candidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) AndAlso candidate.IndexOf("\"c, prefix.Length) < 0)
    End Function

    ''' <summary>このキーに書こうとしたら、アクセス拒否にする（途中で書けなかったときの片付けを確かめる。Nothing なら拒否しない）。</summary>
    Public Property FailWhenWriting As String

    Public Sub SetString(key As String, name As String, value As String) Implements IUserRegistry.SetString
        If FailWhenWriting IsNot Nothing AndAlso String.Equals(key, FailWhenWriting, StringComparison.OrdinalIgnoreCase) Then
            Throw New UnauthorizedAccessException("テスト: 書き込みを拒否した: " & key)
        End If
        Changes += 1
        EnsureKey(key)(name) = value
    End Sub

    Public Sub DeleteValue(key As String, name As String) Implements IUserRegistry.DeleteValue
        Dim values As Dictionary(Of String, String) = Nothing
        If _keys.TryGetValue(key, values) AndAlso values.Remove(name) Then Changes += 1
    End Sub

    Public Sub DeleteKeyTree(key As String) Implements IUserRegistry.DeleteKeyTree
        Dim prefix As String = key & "\"
        Dim targets As List(Of String) = _keys.Keys.Where(Function(candidate) String.Equals(candidate, key, StringComparison.OrdinalIgnoreCase) OrElse
                                                                              candidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList()
        For Each target As String In targets
            _keys.Remove(target)
        Next
        If targets.Count > 0 Then Changes += 1
    End Sub

End Class
