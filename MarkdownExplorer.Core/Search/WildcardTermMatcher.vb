Imports System.Threading
Imports MarkdownExplorer.Core.Index

Namespace Search

    ''' <summary>
    ''' ワイルドカード（02 §3.4、M1-67）。区切り文字を含まないパターンは名前全体に、含むパターンはフルパスの末尾の部分に当てる（<see cref="WildcardMatcher"/>）。
    ''' 一致の質は部分一致（02 §3.7）。
    '''
    ''' フルパスに当てるとき: <c>*</c>・<c>?</c> は区切り文字に一致しないので、パターンを最後の区切り文字で「頭」と「最後の部分」に分けると、名前に区切り文字の
    ''' ないファイルは「名前全体が最後の部分に一致し、親のパス（ドライブの直下 <c>C:\</c> なら末尾の <c>\</c> を除く）が頭に一致する」ときだけ一致する
    ''' （頭が空、つまりパターンが <c>\</c> + 最後の部分なら、親は問わない）。そこで先にフォルダごとに「自分のパスがパターンに一致するか」「頭に一致するか」を
    ''' 1 回だけ求め（フォルダのパスのキャッシュ）、各ファイルでは名前と親の結果だけを見る。名前に区切り文字（全角の <c>／</c> がなった <c>\</c>）がある
    ''' ファイルだけ、フルパスを組み立てて当てる。
    '''
    ''' フルパス照合（M3-32a）の、区切り文字を含まないパターンは、項目のフルパスを組み立てて、区切り文字の直後から末尾までの部分のどれか（またはフルパス全体）に
    ''' 当てる（<see cref="WildcardMatcher.IsAnySuffixMatch"/>。<c>*</c>・<c>?</c> は区切り文字にも一致する。07 §1 #49）。
    ''' </summary>
    Friend NotInheritable Class WildcardTermMatcher
        Inherits TermMatcher

        Private Const SelfBit As Byte = 1
        Private Const HeadBit As Byte = 2

        Private ReadOnly _matcher As WildcardMatcher

        ''' <summary>頭（フルパスに当てるときだけ。頭が空なら Nothing）と最後の部分。</summary>
        Private ReadOnly _head As WildcardMatcher
        Private ReadOnly _last As WildcardMatcher

        ''' <summary>フォルダの項目の番号ごとの、<see cref="SelfBit"/>・<see cref="HeadBit"/>（<see cref="Prepare"/> で作る）。</summary>
        Private _folderBits As Byte()

        ''' <summary>フルパス照合で、区切り文字を含まないパターン（フルパスの末尾の部分のどれかに当てる）。</summary>
        Private ReadOnly _anySuffix As Boolean

        Public Sub New(matcher As WildcardMatcher, Optional fullPath As Boolean = False)
            _matcher = matcher
            _anySuffix = fullPath AndAlso Not matcher.HasSeparator
            If matcher.HasSeparator Then
                Dim head As String = matcher.Head
                If head.Length > 0 Then _head = New WildcardMatcher(head)
                _last = New WildcardMatcher(matcher.LastComponent)
            End If
        End Sub

        Public Overrides Sub Prepare(index As NameIndex, cancellationToken As CancellationToken)
            If Not _matcher.HasSeparator Then Return
            Dim bits As Byte() = New Byte(index.Count - 1) {}
            Dim chars As Char() = Nothing
            Dim start As Integer
            Dim length As Integer
            For slot As Integer = 0 To index.FolderCount - 1
                If (slot And 4095) = 0 Then cancellationToken.ThrowIfCancellationRequested()
                Dim entry As Integer = index.GetFolderPath(slot, chars, start, length)
                If index.IsDeleted(entry) Then Continue For
                Dim value As Byte = 0
                If _matcher.IsPathMatch(chars, start, length) Then value = SelfBit
                ' 子との境目の \ より前（ドライブの直下 c:\ は、末尾の \ が境目なので、それを除いた c:）
                Dim headLength As Integer = If(index.EndsWithSeparator(entry), length - 1, length)
                If _head Is Nothing OrElse _head.IsPathMatch(chars, start, headLength) Then value = value Or HeadBit
                bits(entry) = value
            Next
            _folderBits = bits
        End Sub

        Public Overrides Function Match(entry As EntryCursor) As MatchQuality
            If _anySuffix Then
                Dim pathChars As Char() = Nothing
                Dim pathStart As Integer
                Dim pathLength As Integer
                entry.LoadFullPath(pathChars, pathStart, pathLength)
                Return If(_matcher.IsAnySuffixMatch(pathChars, pathStart, pathLength), MatchQuality.Substring, MatchQuality.None)
            End If
            If Not _matcher.HasSeparator Then
                Return If(_matcher.IsMatch(entry.NormalizedChars, entry.NormalizedStart, entry.NormalizedLength), MatchQuality.Substring, MatchQuality.None)
            End If
            If _folderBits Is Nothing Then Throw New InvalidOperationException("Prepare を呼んでから使います。")
            If (entry.Flags And EntryFlags.Directory) <> 0 Then
                Return If((_folderBits(entry.EntryIndex) And SelfBit) <> 0, MatchQuality.Substring, MatchQuality.None)
            End If
            If entry.Parent < 0 Then Return MatchQuality.None
            If Not ContainsSeparator(entry.NormalizedChars, entry.NormalizedStart, entry.NormalizedLength) Then
                Return If(_last.IsMatch(entry.NormalizedChars, entry.NormalizedStart, entry.NormalizedLength) AndAlso
                          (_folderBits(entry.Parent) And HeadBit) <> 0, MatchQuality.Substring, MatchQuality.None)
            End If
            ' 名前に区切り文字がある（まれ）: フルパスを組み立てて当てる
            If Not _matcher.IsLastComponentMatch(entry.NormalizedChars, entry.NormalizedStart, entry.NormalizedLength) Then Return MatchQuality.None
            Dim chars As Char() = Nothing
            Dim start As Integer
            Dim length As Integer
            entry.LoadFullPath(chars, start, length)
            Return If(_matcher.IsPathMatch(chars, start, length), MatchQuality.Substring, MatchQuality.None)
        End Function

    End Class

End Namespace
