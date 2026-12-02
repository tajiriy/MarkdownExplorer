Imports System.Threading
Imports System.Threading.Tasks

''' <summary>
''' 名前索引に対する検索の速さを測る（T3。M0-13・M0-14）。04 §5 のマッチャの素朴な実装。
''' エントリの配列をチャンクに分けて Parallel.For で走査し、一致した件数を数える（上位 N 件の部分ソートは含めない）。
''' 走査中は文字列を作らない（名前プールの Char の配列を直接見る）。
''' </summary>
Friend NotInheritable Class SearchBench

    Private Const ChunkSize As Integer = 16384

    Private ReadOnly _index As NameIndex

    Friend Sub New(index As NameIndex)
        _index = index
    End Sub

    ''' <summary>部分一致（AND）: すべての語が、検索用の名前に含まれる項目の数。語は正規化して渡す。</summary>
    Friend Function CountSubstring(terms As String()) As Integer
        Dim pool As Char() = _index.NormPool
        Return CountParallel(
            Function(i As Integer) As Boolean
                Dim offset As Integer = _index.NormOffset(i)
                Dim length As Integer = _index.NormLength(i)
                For Each term As String In terms
                    If IndexOf(pool, offset, length, term) < 0 Then Return False
                Next
                Return True
            End Function)
    End Function

    ''' <summary>
    ''' パスを含む語（04 §5）: 「親フォルダの検索用のパス + \ + 検索用の名前」に語が含まれる項目の数。
    ''' パスは連結した文字列を作らず、2 つの配列をつないだものとして照合する。
    ''' </summary>
    Friend Function CountPath(term As String) As Integer
        Dim names As Char() = _index.NormPool
        Dim folders As Char() = _index.FolderPathPool
        Return CountParallel(
            Function(i As Integer) As Boolean
                Dim parent As Integer = _index.GetParent(i)
                If parent < 0 Then Return False
                Return VirtualIndexOf(folders, _index.FolderPathOffset(parent), _index.FolderPathLength(parent),
                                      names, _index.NormOffset(i), _index.NormLength(i), term) >= 0
            End Function)
    End Function

    ''' <summary>
    ''' パスを含む語の速い版: 先にフォルダごとに「自分のパスに語が含まれるか」を 1 回だけ調べ、各項目では
    ''' 親のパスの末尾と名前にまたがる部分と、名前の中だけを調べる（親のパス全体を項目ごとに走査しない）。
    ''' </summary>
    Friend Function CountPathFast(term As String) As Integer
        Dim names As Char() = _index.NormPool
        Dim folders As Char() = _index.FolderPathPool
        Dim count As Integer = _index.Count
        Dim m As Integer = term.Length
        ' 1. フォルダのパスに語が含まれるか（フォルダの分だけ）
        Dim folderContains As Boolean() = New Boolean(count - 1) {}
        Parallel.For(0, (count + ChunkSize - 1) \ ChunkSize,
                     Sub(chunk As Integer)
                         Dim last As Integer = Math.Min(count, (chunk + 1) * ChunkSize) - 1
                         For i As Integer = chunk * ChunkSize To last
                             If _index.IsDirectory(i) Then
                                 folderContains(i) = IndexOf(folders, _index.FolderPathOffset(i), _index.FolderPathLength(i), term) >= 0
                             End If
                         Next
                     End Sub)
        ' 2. 各項目: 親のパスに含まれるか、親のパスの末尾から名前にまたがって含まれるか
        Return CountParallel(
            Function(i As Integer) As Boolean
                Dim parent As Integer = _index.GetParent(i)
                If parent < 0 Then Return False
                If folderContains(parent) Then Return True
                Dim aOffset As Integer = _index.FolderPathOffset(parent)
                Dim aLength As Integer = _index.FolderPathLength(parent)
                Dim start As Integer = Math.Max(0, aLength - m + 1)
                Return VirtualIndexOf(folders, aOffset, aLength, names, _index.NormOffset(i), _index.NormLength(i), term, start) >= 0
            End Function)
    End Function

    ''' <summary>ワイルドカード（* と ? だけ）: 検索用の名前全体がパターンに一致する項目の数。パターンは正規化して渡す。</summary>
    Friend Function CountWildcard(pattern As String) As Integer
        Dim pool As Char() = _index.NormPool
        Return CountParallel(Function(i As Integer) WildcardMatch(pool, _index.NormOffset(i), _index.NormLength(i), pattern))
    End Function

    ''' <summary>エントリをチャンクに分けて並列に判定し、一致した数を返す。</summary>
    Friend Function CountParallel(predicate As Func(Of Integer, Boolean)) As Integer
        Dim count As Integer = _index.Count
        Dim chunks As Integer = (count + ChunkSize - 1) \ ChunkSize
        Dim total As Integer = 0
        Parallel.For(0, chunks,
                     Sub(chunk As Integer)
                         Dim local As Integer = 0
                         Dim last As Integer = Math.Min(count, (chunk + 1) * ChunkSize) - 1
                         For i As Integer = chunk * ChunkSize To last
                             If predicate(i) Then local += 1
                         Next
                         Interlocked.Add(total, local)
                     End Sub)
        Return total
    End Function

    ''' <summary>pool(offset..offset+length) の中で term が最初に現れる位置（見つからなければ -1）。序数比較。</summary>
    Friend Shared Function IndexOf(pool As Char(), offset As Integer, length As Integer, term As String) As Integer
        Dim m As Integer = term.Length
        If m = 0 Then Return 0
        Dim first As Char = term(0)
        Dim lastStart As Integer = offset + length - m
        For s As Integer = offset To lastStart
            If pool(s) <> first Then Continue For
            Dim k As Integer = 1
            While k < m AndAlso pool(s + k) = term(k)
                k += 1
            End While
            If k = m Then Return s - offset
        Next
        Return -1
    End Function

    ''' <summary>a(aOffset..) + "\" + b(bOffset..) をつないだものの中で term を探す（連結した文字列は作らない）。</summary>
    Private Shared Function VirtualIndexOf(a As Char(), aOffset As Integer, aLength As Integer,
                                           b As Char(), bOffset As Integer, bLength As Integer, term As String,
                                           Optional start As Integer = 0) As Integer
        ' 親のパスがすでに \ で終わっているとき（ルートの C:\ など）は区切りを足さない
        Dim separator As Integer = If(aLength > 0 AndAlso a(aOffset + aLength - 1) = "\"c, 0, 1)
        Dim total As Integer = aLength + separator + bLength
        Dim m As Integer = term.Length
        For s As Integer = start To total - m
            Dim k As Integer = 0
            While k < m
                Dim p As Integer = s + k
                Dim c As Char
                If p < aLength Then
                    c = a(aOffset + p)
                ElseIf p < aLength + separator Then
                    c = "\"c
                Else
                    c = b(bOffset + p - aLength - separator)
                End If
                If c <> term(k) Then Exit While
                k += 1
            End While
            If k = m Then Return s
        Next
        Return -1
    End Function

    ''' <summary>* と ? だけのワイルドカード。名前全体が一致するか（* の後戻りは 1 か所だけ覚える、よくある方法）。</summary>
    Friend Shared Function WildcardMatch(pool As Char(), offset As Integer, length As Integer, pattern As String) As Boolean
        Dim s As Integer = 0
        Dim p As Integer = 0
        Dim starP As Integer = -1
        Dim starS As Integer = 0
        While s < length
            If p < pattern.Length AndAlso (pattern(p) = "?"c OrElse pattern(p) = pool(offset + s)) Then
                s += 1
                p += 1
            ElseIf p < pattern.Length AndAlso pattern(p) = "*"c Then
                starP = p
                starS = s
                p += 1
            ElseIf starP >= 0 Then
                p = starP + 1
                starS += 1
                s = starS
            Else
                Return False
            End If
        End While
        While p < pattern.Length AndAlso pattern(p) = "*"c
            p += 1
        End While
        Return p = pattern.Length
    End Function

End Class
