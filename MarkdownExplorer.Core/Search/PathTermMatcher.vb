Imports System.Threading
Imports MarkdownExplorer.Core.Index

Namespace Search

    ''' <summary>
    ''' 検索用のフルパスへの部分一致（02 §3.4）: パスを含む語（M1-66）と、除外の名前の語（M1-69。<see cref="QueryTerm.MatchesFullPath"/>）。
    ''' 一致の質は部分一致（02 §3.7）。
    '''
    ''' 項目のフルパスは「親のパス + <c>\</c> + 名前」（親がドライブの直下 <c>C:\</c> なら <c>\</c> は足さない。<see cref="NameIndex.EndsWithSeparator"/>）。
    ''' 語に区切り文字がなければ、語が現れるのは親のパスの中か名前の中だけ（親との境目の <c>\</c> をまたげない）。語に区切り文字があれば、
    ''' 名前に区切り文字がないかぎり、語が現れるのは (1) 親のパスの中か、(2) 親との境目の <c>\</c> を語の最後の区切り文字としてまたぐところ
    ''' （親のパスが語の最後の区切り文字より前〔頭〕で終わり、名前が語の最後の区切り文字より後ろ〔尾〕で始まる）だけ。そこで、
    ''' - 先に、フォルダごとに「パスに語を含むか」「パスが頭で終わるか」を 1 回だけ求めておく（フォルダのパスのキャッシュを、番号の小さい順〔親が先〕に
    '''   読み、含むかは親の結果と名前から求める。削除済みのフォルダは飛ばす）。
    ''' - 各項目では、親の結果と、名前が尾で始まるかだけを調べる（親のパスを項目ごとに走査しない。技術検証 T2 の M0-13）。
    ''' 全角の <c>／</c>・<c>＼</c> が正規化で <c>\</c> になるので、名前に区切り文字があることもある。そのときは、パスを組み立てて（フォルダはキャッシュの
    ''' パス、ファイルは親のパス + 名前）そのまま探す。
    ''' </summary>
    Friend NotInheritable Class PathTermMatcher
        Inherits TermMatcher

        Private Const ContainsBit As Byte = 1
        Private Const EndsWithHeadBit As Byte = 2

        ''' <summary>子のパスとの間に \ を足さないフォルダ（ドライブの直下 <c>C:\</c>。<see cref="NameIndex.EndsWithSeparator"/>）。</summary>
        Private Const OmitsSeparatorBit As Byte = 4

        Private ReadOnly _matcher As SubstringMatcher
        Private ReadOnly _length As Integer

        ''' <summary>語の最後の区切り文字より前（頭）と後ろ（尾）。語に区切り文字がなければ Nothing。</summary>
        Private ReadOnly _head As Char()
        Private ReadOnly _tail As Char()

        ''' <summary>フォルダの項目の番号ごとの、<see cref="ContainsBit"/>・<see cref="EndsWithHeadBit"/>（<see cref="Prepare"/> で作る。フォルダでない項目は 0）。</summary>
        Private _folderBits As Byte()

        ''' <param name="matcher">正規化した語。</param>
        Public Sub New(matcher As SubstringMatcher)
            _matcher = matcher
            Dim pattern As String = matcher.Pattern
            _length = pattern.Length
            Dim lastSeparator As Integer = pattern.LastIndexOf("\"c)
            If lastSeparator >= 0 Then
                _head = pattern.Substring(0, lastSeparator).ToCharArray()
                _tail = pattern.Substring(lastSeparator + 1).ToCharArray()
            End If
        End Sub

        ''' <summary>名前（区切り文字がないもの）と親の結果から、フルパスに語を含むか。</summary>
        Private Function ContainsAcrossParent(parentBits As Byte, chars As Char(), start As Integer, length As Integer) As Boolean
            If (parentBits And ContainsBit) <> 0 Then Return True
            If _head Is Nothing Then Return _matcher.IndexOf(chars, start, length) >= 0
            Return (parentBits And EndsWithHeadBit) <> 0 AndAlso StartsWithTail(chars, start, length)
        End Function

        Public Overrides Sub Prepare(index As NameIndex, cancellationToken As CancellationToken)
            Dim bits As Byte() = New Byte(index.Count - 1) {}
            Dim chars As Char() = Nothing
            Dim start As Integer
            Dim length As Integer
            For slot As Integer = 0 To index.FolderCount - 1
                If (slot And 4095) = 0 Then cancellationToken.ThrowIfCancellationRequested()
                Dim entry As Integer = index.GetFolderPath(slot, chars, start, length)
                ' 削除済みのフォルダ（詰め直すまで残る）は飛ばす。配下も削除済みなので、走査では見ない
                If index.IsDeleted(entry) Then Continue For
                Dim parent As Integer = index.GetParent(entry)
                Dim nameOffset As Integer = index.GetNormalizedOffset(entry)
                Dim nameChars As Char() = index.NormalizedNames.GetChunk(nameOffset >> NamePool.ChunkShift)
                Dim nameStart As Integer = nameOffset And (NamePool.ChunkSize - 1)
                Dim nameLength As Integer = index.GetNormalizedLength(entry)
                Dim contains As Boolean
                If parent < 0 OrElse ContainsSeparator(nameChars, nameStart, nameLength) Then
                    ' ルートと、名前に区切り文字がある（全角の ／ など）フォルダは、キャッシュのパスで探す
                    contains = _matcher.IndexOf(chars, start, length) >= 0
                Else
                    ' 親（番号が小さいので求め済み）の結果と名前から
                    contains = ContainsAcrossParent(bits(parent), nameChars, nameStart, nameLength)
                End If
                Dim value As Byte = If(contains, ContainsBit, CByte(0))
                Dim omitsSeparator As Boolean = index.EndsWithSeparator(entry)
                If omitsSeparator Then value = value Or OmitsSeparatorBit
                If _head IsNot Nothing AndAlso EndsWithHead(chars, start, length, omitsSeparator) Then value = value Or EndsWithHeadBit
                bits(entry) = value
            Next
            _folderBits = bits
        End Sub

        Public Overrides Function Match(entry As EntryCursor) As MatchQuality
            If _folderBits Is Nothing Then Throw New InvalidOperationException("Prepare を呼んでから使います。")
            If (entry.Flags And EntryFlags.Directory) <> 0 Then
                Return If((_folderBits(entry.EntryIndex) And ContainsBit) <> 0, MatchQuality.Substring, MatchQuality.None)
            End If
            ' 親のない項目（ルート。今はフォルダだけ）は、名前がフルパス
            If entry.Parent < 0 Then
                Return If(_matcher.IndexOf(entry.NormalizedChars, entry.NormalizedStart, entry.NormalizedLength) >= 0, MatchQuality.Substring, MatchQuality.None)
            End If
            Dim parentBits As Byte = _folderBits(entry.Parent)
            If ContainsAcrossParent(parentBits, entry.NormalizedChars, entry.NormalizedStart, entry.NormalizedLength) Then Return MatchQuality.Substring
            ' 語に区切り文字がなければ、名前の中も調べ終えている
            If _head Is Nothing Then Return MatchQuality.None
            If Not ContainsSeparator(entry.NormalizedChars, entry.NormalizedStart, entry.NormalizedLength) Then Return MatchQuality.None
            ' 名前に区切り文字がある（まれ）: 親のパスの末尾（語の長さ - 1 文字）+ \ + 名前の中を、そのまま探す
            If entry.LoadParentPath() < 0 Then Return MatchQuality.None
            Dim from As Integer = Math.Max(0, entry.ParentPathLength - _length + 1)
            If _matcher.IndexOfJoined(entry.ParentPathChars, entry.ParentPathStart, entry.ParentPathLength, (parentBits And OmitsSeparatorBit) = 0,
                                      entry.NormalizedChars, entry.NormalizedStart, entry.NormalizedLength, from) >= 0 Then
                Return MatchQuality.Substring
            End If
            Return MatchQuality.None
        End Function

        ''' <summary>名前が尾で始まるか。</summary>
        Private Function StartsWithTail(chars As Char(), start As Integer, length As Integer) As Boolean
            If length < _tail.Length Then Return False
            For i As Integer = 0 To _tail.Length - 1
                If chars(start + i) <> _tail(i) Then Return False
            Next
            Return True
        End Function

        ''' <summary>
        ''' フォルダのパスが頭で終わるか（子との間に \ を足さないフォルダ〔<c>c:\</c>〕は、末尾の \ が子との境目なので、それを除いた <c>c:</c> で見る）。
        ''' </summary>
        Private Function EndsWithHead(chars As Char(), start As Integer, length As Integer, omitsSeparator As Boolean) As Boolean
            If omitsSeparator AndAlso length > 0 Then length -= 1
            If length < _head.Length Then Return False
            Dim offset As Integer = start + length - _head.Length
            For i As Integer = 0 To _head.Length - 1
                If chars(offset + i) <> _head(i) Then Return False
            Next
            Return True
        End Function

    End Class

End Namespace
