Imports System.Threading
Imports MarkdownExplorer.Core.Index

Namespace Search

    ''' <summary>
    ''' クエリを、索引の項目に当てる形にしたもの（04 §5、M1-65）。語には、索引と同じ正規化（<see cref="NameIndex.Normalizer"/>）をかけて比べる。
    ''' 読み取りのロックの中で作り、<see cref="GetPreparations"/> の下ごしらえをすべて済ませてから、同じロックの中で使う（正規化の設定の作り直しで索引の正規化が変わり、
    ''' 詰め直しで番号が変わるため。<see cref="IndexStore.Read"/>）。
    '''
    ''' 項目の一致の質は、満たした語の質のうち最も良いもの（07 §1 #47）。AND の語は入れ替えても結果が同じになるように、語の順には依らない。
    ''' 名前の一致の質で判定できない一致は、部分一致と同じ質にする（02 §3.7）。
    '''
    ''' 除外の語（02 §3.4、M1-69）は、除外でない語と同じ照合の結果を否定する。照合の対象は <see cref="QueryTerm.MatchesFullPath"/> で決める
    ''' （除外の名前の語はフルパスへの部分一致。除外のワイルドカード・<c>ext:</c>・<c>re:</c> は、除外でないときと同じ対象）。
    '''
    ''' ピンの別名（02 §4.2、M1-80）は、除外でない名前の語（区切り文字・ワイルドカードを含まない語）だけが、名前と同じく部分一致で当てる。
    ''' 名前に一致しなくても別名に一致すれば、部分一致の質で満たす（02 §3.7）。除外の語・パスを含む語・ワイルドカード・<c>ext:</c> は、別名を見ない
    ''' （07 §1 #63）。
    '''
    ''' あいまい一致（02 §3.6、M3-30）は、あいまい検索を使うとき、除外でない名前の語（区切り文字・ワイルドカードを含まない語）で、正規化した後の長さが
    ''' <see cref="FuzzyMatcher.MinimumLength"/> 以上のものだけが、名前（別名は見ない）に当てる。まとまり（AND）ごとに、ふつうの照合で満たさなければ、
    ''' あいまい一致を試す。どれかのまとまりをあいまい一致で満たした項目は、あいまい一致（<see cref="MatchQuality.Fuzzy"/>）とし、あいまい一致で満たした
    ''' まとまりのスコア（OR なら最も良いもの）の和をスコアにする。
    '''
    ''' フルパス照合（02 §3.4 の「フルパス」ボタン。M3-32a）では、すべての語をフルパスに当てる: 名前の語はフルパスへの部分一致（パスを含む語と同じ）、区切り文字を
    ''' 含まないワイルドカードは区切り文字の直後から末尾までの部分のどれか（またはフルパス全体）に <c>*</c>・<c>?</c> が区切り文字にも一致する形で
    ''' （07 §1 #49）、正規表現は表示用のフルパスに当てる。区切り文字を含むワイルドカード・<c>ext:</c>・除外の語は、ふだんと同じ。ピンの別名とあいまい一致は
    ''' 使わない（どちらも名前に当てるもの。07 §1 #63）。
    ''' </summary>
    Friend NotInheritable Class QueryMatcher

        ''' <summary>まとまり（AND）ごとの、語（OR）の照合。</summary>
        Private ReadOnly _groups As TermMatcher()()

        ''' <summary>あいまい一致を試す語があるか（なければ、ふつうの照合だけ）。</summary>
        Private ReadOnly _fuzzy As Boolean

        ''' <param name="aliases">ピンの別名（<see cref="PinAliases.Resolve"/>。同じ索引の項目の番号で引いたもの）。Nothing なら別名は見ない。</param>
        ''' <param name="fuzzy">あいまい検索を使うか（02 §3.6。設定で無効にできる）。</param>
        ''' <param name="fullPath">フルパス照合（すべての語をフルパスに当てる。02 §3.4。M3-32a）。</param>
        ''' <exception cref="SearchPatternException">正規表現の語のパターンが正しくない。</exception>
        Public Sub New(query As SearchQuery, normalizer As TextNormalizer, Optional aliases As IReadOnlyList(Of PinAlias) = Nothing, Optional fuzzy As Boolean = False,
                       Optional fullPath As Boolean = False)
            If query Is Nothing Then Throw New ArgumentNullException(NameOf(query))
            If normalizer Is Nothing Then Throw New ArgumentNullException(NameOf(normalizer))
            ' フルパス照合では、別名とあいまい一致を使わない（どちらも名前に当てるもの）
            If fullPath Then
                aliases = Nothing
                fuzzy = False
            End If
            _groups = query.Groups.Select(Function(group) group.Alternatives.Select(Function(term) Compile(term, normalizer, aliases, fuzzy, fullPath)).ToArray()).ToArray()
            _fuzzy = _groups.Any(Function(group) group.Any(Function(alternative) alternative.CanMatchFuzzy))
            HasRegex = query.Terms.Any(Function(term) term.Kind = TermKind.Regex)
        End Sub

        ''' <summary>正規表現の語があるか（あれば、走査の途中でも取り消しと時間の上限を見る。B-FT-05）。</summary>
        Public ReadOnly Property HasRegex As Boolean

        Private Shared Function Compile(term As QueryTerm, normalizer As TextNormalizer, aliases As IReadOnlyList(Of PinAlias), fuzzy As Boolean,
                                        fullPath As Boolean) As TermMatcher
            ' 除外の語は別名を見ない（除外の名前の語はフルパスに当てるので、そもそも別名の照合にならないが、念のため渡さない）。あいまい一致も試さない
            Dim matcher As TermMatcher = CompileTarget(term, normalizer, If(term.Negated, Nothing, aliases), fuzzy AndAlso Not term.Negated, fullPath)
            If term.Negated Then Return New NegatedTermMatcher(matcher)
            Return matcher
        End Function

        ''' <summary>語の照合（除外なら、否定する前のもの）。fuzzy なら、名前の語にあいまい一致も試させる（3 文字以上のとき）。</summary>
        Private Shared Function CompileTarget(term As QueryTerm, normalizer As TextNormalizer, aliases As IReadOnlyList(Of PinAlias), fuzzy As Boolean,
                                              fullPath As Boolean) As TermMatcher
            Select Case term.Kind
                Case TermKind.Name, TermKind.Path
                    Dim normalized As String = normalizer.Normalize(term.Argument)
                    ' フルパスに当てる語（パスを含む語と、除外の名前の語。フルパス照合ではすべて）。正規化した語に \ が残らなくても、フルパスへの部分一致として扱える
                    If term.MatchesFullPath OrElse fullPath Then Return New PathTermMatcher(New SubstringMatcher(normalized))
                    Dim fuzzyMatcher As FuzzyMatcher = If(fuzzy AndAlso normalized.Length >= FuzzyMatcher.MinimumLength, New FuzzyMatcher(normalized), Nothing)
                    Return New NameTermMatcher(New SubstringMatcher(normalized), aliases, fuzzyMatcher)
                Case TermKind.Wildcard
                    ' 区切り文字を含むか（フルパスに当てるか）は、正規化した後のパターンで決める（区切り文字の判定と正規化がずれても、例外にしない）
                    Return New WildcardTermMatcher(New WildcardMatcher(normalizer.Normalize(term.Argument)), fullPath)
                Case TermKind.Extension
                    ' 頭の点は正規化の前に外してあるが、正規化で点になる文字が残っていれば、ここでも外す（拡張子が空になれば、その拡張子は使わない）
                    Return New ExtensionTermMatcher(term.Extensions.Select(Function(extension) normalizer.Normalize(extension).TrimStart("."c)))
                Case TermKind.Regex
                    ' 正規化せず、表示用の名前に大文字小文字を区別せずに当てる（02 §3.4。M3-32）。別名は見ない
                    Return New RegexTermMatcher(term.Argument, fullPath)
            End Select
            Throw New NotSupportedException("まだ扱えない語です: " & term.ToString())
        End Function

        ''' <summary>
        ''' 走査の前の、語ごとの下ごしらえ（フォルダごとに 1 回だけ調べることなど）。語どうしは独立なので、呼び出し側が並列に呼んでよい
        ''' （パスを含む語・パスのワイルドカードが複数あると、1 つずつでは語の数だけ時間がかかる。M1-82）。cancellationToken は途中でも見る。
        ''' </summary>
        Public Function GetPreparations(index As NameIndex, cancellationToken As CancellationToken) As List(Of Action)
            If index Is Nothing Then Throw New ArgumentNullException(NameOf(index))
            Dim preparations As New List(Of Action)()
            For Each group As TermMatcher() In _groups
                For Each alternative As TermMatcher In group
                    Dim matcher As TermMatcher = alternative
                    preparations.Add(Sub() matcher.Prepare(index, cancellationToken))
                Next
            Next
            Return preparations
        End Function

        ''' <summary>カーソルの項目がクエリを満たせば、その一致の質。満たさなければ <see cref="MatchQuality.None"/>。</summary>
        Public Function Match(entry As EntryCursor) As MatchQuality
            Dim fuzzyScore As Integer
            Return Match(entry, fuzzyScore)
        End Function

        ''' <summary>
        ''' カーソルの項目がクエリを満たせば、その一致の質。満たさなければ <see cref="MatchQuality.None"/>。あいまい一致（<see cref="MatchQuality.Fuzzy"/>）なら、
        ''' fuzzyScore にスコアを入れる（ほかは 0）。
        ''' </summary>
        Public Function Match(entry As EntryCursor, ByRef fuzzyScore As Integer) As MatchQuality
            fuzzyScore = 0
            Dim best As MatchQuality = MatchQuality.Substring
            Dim fuzzy As Boolean = False
            Dim fuzzyTotal As Integer = 0
            For Each group As TermMatcher() In _groups
                Dim groupQuality As MatchQuality = MatchQuality.None
                ' OR のまとまりは、満たした語のうち最も良い質を取るので、すべての語を見る（完全一致なら打ち切る）
                For Each alternative As TermMatcher In group
                    Dim quality As MatchQuality = alternative.Match(entry)
                    If quality > groupQuality Then
                        groupQuality = quality
                        If quality = MatchQuality.Exact Then Exit For
                    End If
                Next
                If groupQuality = MatchQuality.None Then
                    ' ふつうの照合で満たさなければ、あいまい一致を試す（OR なら、最も良いスコア）
                    If Not _fuzzy Then Return MatchQuality.None
                    Dim found As Boolean = False
                    Dim groupScore As Integer = 0
                    For Each alternative As TermMatcher In group
                        Dim score As Integer
                        If alternative.CanMatchFuzzy AndAlso alternative.MatchFuzzy(entry, score) AndAlso (Not found OrElse score > groupScore) Then
                            found = True
                            groupScore = score
                        End If
                    Next
                    If Not found Then Return MatchQuality.None
                    fuzzy = True
                    fuzzyTotal += groupScore
                ElseIf groupQuality > best Then
                    best = groupQuality
                End If
            Next
            If fuzzy Then
                fuzzyScore = fuzzyTotal
                Return MatchQuality.Fuzzy
            End If
            Return best
        End Function

    End Class

    ''' <summary>
    ''' 語 1 つの照合（04 §5）。<see cref="Prepare"/> の後は状態を変えないので、走査は複数のスレッドから同時に行ってよい。
    ''' </summary>
    Friend MustInherit Class TermMatcher

        ''' <summary>
        ''' 走査の前の下ごしらえ（既定では何もしない）。走査と同じ読み取りのロックの中で、走査と同じ索引に対して呼ぶ（下ごしらえで作る表は、
        ''' そのときの項目の数と番号で作るので、ロックを放して書き込みが入った後には使えない）。
        ''' </summary>
        Public Overridable Sub Prepare(index As NameIndex, cancellationToken As CancellationToken)
        End Sub

        ''' <summary>カーソルの項目が語を満たせば、その一致の質。満たさなければ <see cref="MatchQuality.None"/>。</summary>
        Public MustOverride Function Match(entry As EntryCursor) As MatchQuality

        ''' <summary>あいまい一致を試せる語か（既定では試せない）。</summary>
        Public Overridable ReadOnly Property CanMatchFuzzy As Boolean
            Get
                Return False
            End Get
        End Property

        ''' <summary>カーソルの項目の名前に、語があいまい一致すれば True を返し、score にスコアを入れる（<see cref="CanMatchFuzzy"/> のときだけ呼ぶ）。</summary>
        Public Overridable Function MatchFuzzy(entry As EntryCursor, ByRef score As Integer) As Boolean
            score = 0
            Return False
        End Function

        ''' <summary>検索用の名前などに区切り文字 \ があるか（全角の ／ などが正規化でなる）。</summary>
        Protected Shared Function ContainsSeparator(chars As Char(), start As Integer, length As Integer) As Boolean
            For i As Integer = start To start + length - 1
                If chars(i) = "\"c Then Return True
            Next
            Return False
        End Function

    End Class

    ''' <summary>
    ''' 名前に当てる部分一致の語（M1-65）。ピンの別名（M1-80）にも当て、名前に一致しなくても別名に一致すれば部分一致の質で満たす。
    ''' 別名に語を含む項目は <see cref="Prepare"/> で 1 回だけ求め、項目の番号のビットで印を付けておく（走査では、名前に一致しなかった項目のビットを見るだけ）。
    ''' </summary>
    Friend NotInheritable Class NameTermMatcher
        Inherits TermMatcher

        Private ReadOnly _matcher As SubstringMatcher

        ''' <summary>あいまい一致（試さないなら Nothing。別名には当てない。02 §4.2・07 §1 #63）。</summary>
        Private ReadOnly _fuzzy As FuzzyMatcher

        ''' <summary>ピンの別名（なければ Nothing）。</summary>
        Private ReadOnly _aliases As IReadOnlyList(Of PinAlias)

        ''' <summary>別名に語を含む項目の印（項目の番号のビット。<see cref="Prepare"/> で作る。そういう項目がなければ Nothing）。</summary>
        Private _aliasBits As Long()

        Public Sub New(matcher As SubstringMatcher, Optional aliases As IReadOnlyList(Of PinAlias) = Nothing, Optional fuzzy As FuzzyMatcher = Nothing)
            _matcher = matcher
            _aliases = aliases
            _fuzzy = fuzzy
        End Sub

        Public Overrides ReadOnly Property CanMatchFuzzy As Boolean
            Get
                Return _fuzzy IsNot Nothing
            End Get
        End Property

        Public Overrides Function MatchFuzzy(entry As EntryCursor, ByRef score As Integer) As Boolean
            score = 0
            If _fuzzy Is Nothing Then Return False
            Return _fuzzy.Match(entry.NormalizedChars, entry.NormalizedStart, entry.NormalizedLength,
                                entry.DisplayChars, entry.DisplayStart, entry.DisplayLength, score)
        End Function

        Public Overrides Sub Prepare(index As NameIndex, cancellationToken As CancellationToken)
            Dim bits As Long() = Nothing
            If _aliases IsNot Nothing Then
                For Each [alias] As PinAlias In _aliases
                    cancellationToken.ThrowIfCancellationRequested()
                    If [alias].Entry < 0 OrElse [alias].Entry >= index.Count Then Continue For
                    If _matcher.IndexOf([alias].Normalized, 0, [alias].Normalized.Length) < 0 Then Continue For
                    If bits Is Nothing Then bits = New Long((index.Count + 63) \ 64 - 1) {}
                    bits([alias].Entry >> 6) = bits([alias].Entry >> 6) Or (1L << ([alias].Entry And 63))
                Next
            End If
            _aliasBits = bits
        End Sub

        Public Overrides Function Match(entry As EntryCursor) As MatchQuality
            Dim quality As MatchQuality = _matcher.Match(entry.NormalizedChars, entry.NormalizedStart, entry.NormalizedLength,
                                                         entry.DisplayChars, entry.DisplayStart, entry.DisplayLength, (entry.Flags And EntryFlags.Directory) = 0)
            If quality = MatchQuality.None AndAlso _aliasBits IsNot Nothing Then
                Dim number As Integer = entry.EntryIndex
                If (number >> 6) < _aliasBits.Length AndAlso (_aliasBits(number >> 6) And (1L << (number And 63))) <> 0 Then Return MatchQuality.Substring
            End If
            Return quality
        End Function

    End Class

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

    ''' <summary>
    ''' 除外の語（02 §3.4、M1-69）: 中の照合の結果を否定する（中の照合が一致しなければ、部分一致の質で満たす）。下ごしらえは中の照合のものをそのまま使う。
    ''' </summary>
    Friend NotInheritable Class NegatedTermMatcher
        Inherits TermMatcher

        Private ReadOnly _inner As TermMatcher

        Public Sub New(inner As TermMatcher)
            If inner Is Nothing Then Throw New ArgumentNullException(NameOf(inner))
            _inner = inner
        End Sub

        Public Overrides Sub Prepare(index As NameIndex, cancellationToken As CancellationToken)
            _inner.Prepare(index, cancellationToken)
        End Sub

        Public Overrides Function Match(entry As EntryCursor) As MatchQuality
            Return If(_inner.Match(entry) = MatchQuality.None, MatchQuality.Substring, MatchQuality.None)
        End Function

    End Class

    ''' <summary>
    ''' 拡張子（<c>ext:</c>。02 §3.4、M1-68）: ファイルの検索用の名前が「<c>.</c> + 拡張子」で終わるか（<c>;</c> 区切りで書いた拡張子のどれか）。拡張子には
    ''' 名前と同じ正規化をかけて比べる（大文字小文字・全角半角を区別しない）。<c>tar.gz</c> のように <c>.</c> を含む拡張子も書ける（<c>ext:gz</c> も
    ''' <c>a.tar.gz</c> に一致する）。フォルダは一致しない（07 §1 #50）。一致の質は部分一致（02 §3.7）。
    ''' </summary>
    Friend NotInheritable Class ExtensionTermMatcher
        Inherits TermMatcher

        ''' <summary>「<c>.</c> + 正規化した拡張子」（重複と空を除く）。</summary>
        Private ReadOnly _suffixes As Char()()

        ''' <param name="normalizedExtensions">正規化した拡張子（先頭の <c>.</c> は外したもの）。</param>
        Public Sub New(normalizedExtensions As IEnumerable(Of String))
            If normalizedExtensions Is Nothing Then Throw New ArgumentNullException(NameOf(normalizedExtensions))
            _suffixes = normalizedExtensions.Where(Function(extension) extension.Length > 0).Distinct(StringComparer.Ordinal).
                Select(Function(extension) ("." & extension).ToCharArray()).ToArray()
        End Sub

        Public Overrides Function Match(entry As EntryCursor) As MatchQuality
            If (entry.Flags And EntryFlags.Directory) <> 0 Then Return MatchQuality.None
            For Each suffix As Char() In _suffixes
                If EndsWith(entry.NormalizedChars, entry.NormalizedStart, entry.NormalizedLength, suffix) Then Return MatchQuality.Substring
            Next
            Return MatchQuality.None
        End Function

        Private Shared Function EndsWith(chars As Char(), start As Integer, length As Integer, suffix As Char()) As Boolean
            If length < suffix.Length Then Return False
            Dim offset As Integer = start + length - suffix.Length
            For i As Integer = 0 To suffix.Length - 1
                If chars(offset + i) <> suffix(i) Then Return False
            Next
            Return True
        End Function

    End Class

    ''' <summary>
    ''' 走査中の項目（検索のスレッドごとに 1 つ。複数のスレッドで共有しない）。<see cref="NameIndex.GetEntryChunk"/> の塊と、その中の位置を持ち、
    ''' 名前プールの中の名前の場所を引いておく。
    ''' </summary>
    Friend NotInheritable Class EntryCursor

        Private ReadOnly _index As NameIndex
        Private _entries As EntryChunk
        Private _position As Integer

        ''' <summary><see cref="LoadParentPath"/> で引いた親の番号（同じ親なら引き直さない。まだ引いていなければ -2）。</summary>
        Private _loadedParent As Integer = -2
        Private _parentSlot As Integer

        Public Sub New(index As NameIndex)
            If index Is Nothing Then Throw New ArgumentNullException(NameOf(index))
            _index = index
        End Sub

        ''' <summary>走査する塊を替える。</summary>
        Public Sub SetChunk(entries As EntryChunk)
            _entries = entries
        End Sub

        ''' <summary>塊の中の position 番目の項目へ移る。</summary>
        Public Sub MoveTo(position As Integer)
            _position = position
            Parent = _entries.Parents(position)
            Flags = _entries.Flags(position)
            Dim offset As Integer = _entries.NormalizedOffsets(position)
            NormalizedChars = _index.NormalizedNames.GetChunk(offset >> NamePool.ChunkShift)
            NormalizedStart = offset And (NamePool.ChunkSize - 1)
            NormalizedLength = _entries.NormalizedLengths(position)
            Dim nameOffset As Integer = _entries.NameOffsets(position)
            DisplayChars = _index.Names.GetChunk(nameOffset >> NamePool.ChunkShift)
            DisplayStart = nameOffset And (NamePool.ChunkSize - 1)
            DisplayLength = _entries.NameLengths(position)
            ' ルートのフォルダは、ルートのパスの最後の部分を名前にする（07 §1 #47。フルパスに当てる語は、フォルダのパスのキャッシュを使う）
            If Parent < 0 AndAlso (Flags And EntryFlags.Directory) <> 0 Then
                Dim normalizedEnd As Integer = NormalizedStart + NormalizedLength
                NormalizedStart = RootName.NameStart(NormalizedChars, NormalizedStart, NormalizedLength)
                NormalizedLength = normalizedEnd - NormalizedStart
                Dim displayEnd As Integer = DisplayStart + DisplayLength
                DisplayStart = RootName.NameStart(DisplayChars, DisplayStart, DisplayLength)
                DisplayLength = displayEnd - DisplayStart
            End If
        End Sub

        ''' <summary>項目の番号。</summary>
        Public ReadOnly Property EntryIndex As Integer
            Get
                Return _entries.Start + _position
            End Get
        End Property

        ''' <summary>
        ''' 親のフォルダのパス（検索用のフルパス）を <see cref="ParentPathChars"/>・<see cref="ParentPathStart"/>・<see cref="ParentPathLength"/> に引き、
        ''' 親のフォルダの番号を返す（親がなければ -1）。直前に引いた親と同じなら引き直さない（同じフォルダの項目は続いて並ぶことが多い）。
        ''' </summary>
        Public Function LoadParentPath() As Integer
            If Parent <> _loadedParent Then
                _loadedParent = Parent
                _parentSlot = If(Parent < 0, -1, _index.GetFolderSlot(Parent))
                If _parentSlot >= 0 Then
                    _index.GetFolderPath(_parentSlot, ParentPathChars, ParentPathStart, ParentPathLength)
                    ParentOmitsSeparator = _index.EndsWithSeparator(Parent)
                End If
            End If
            Return _parentSlot
        End Function

        ''' <summary>
        ''' 項目の検索用のフルパスを chars・start・length に引く。フォルダはフォルダのパスのキャッシュ、ファイルは「親のパス + <c>\</c> + 名前」を
        ''' 作業用の配列に組み立てる（親がドライブの直下 <c>C:\</c> なら <c>\</c> は足さない）。作業用の配列は、次に呼ぶまで使える。
        ''' </summary>
        Public Sub LoadFullPath(ByRef chars As Char(), ByRef start As Integer, ByRef length As Integer)
            If (Flags And EntryFlags.Directory) <> 0 Then
                _index.GetFolderPath(_index.GetFolderSlot(EntryIndex), chars, start, length)
                Return
            End If
            If LoadParentPath() < 0 Then
                ' 親のないファイルはない（ルートはフォルダ）が、あれば名前をそのまま
                chars = NormalizedChars
                start = NormalizedStart
                length = NormalizedLength
                Return
            End If
            Dim needed As Integer = ParentPathLength + 1 + NormalizedLength
            If _pathBuffer Is Nothing OrElse _pathBuffer.Length < needed Then _pathBuffer = New Char(Math.Max(needed, 1024) - 1) {}
            Array.Copy(ParentPathChars, ParentPathStart, _pathBuffer, 0, ParentPathLength)
            Dim position As Integer = ParentPathLength
            If Not ParentOmitsSeparator Then
                _pathBuffer(position) = "\"c
                position += 1
            End If
            Array.Copy(NormalizedChars, NormalizedStart, _pathBuffer, position, NormalizedLength)
            chars = _pathBuffer
            start = 0
            length = position + NormalizedLength
        End Sub

        ''' <summary>ファイルのフルパスを組み立てる作業用の配列（<see cref="LoadFullPath"/>）。</summary>
        Private _pathBuffer As Char()

        ''' <summary>親がドライブの直下（<c>C:\</c>）で、子との間に <c>\</c> を足さない（<see cref="LoadParentPath"/> で引く）。</summary>
        Public ParentOmitsSeparator As Boolean

        ''' <summary>親の番号（ルートは -1）。</summary>
        Public Parent As Integer

        ''' <summary>属性。</summary>
        Public Flags As EntryFlags

        ''' <summary>検索用の名前がある名前プールの塊と、その中の位置・長さ。</summary>
        Public NormalizedChars As Char()
        Public NormalizedStart As Integer
        Public NormalizedLength As Integer

        ''' <summary>表示用の名前がある名前プールの塊と、その中の位置・長さ。</summary>
        Public DisplayChars As Char()
        Public DisplayStart As Integer
        Public DisplayLength As Integer

        ''' <summary>親のフォルダの検索用のフルパスがある塊と、その中の位置・長さ（<see cref="LoadParentPath"/> で引く）。</summary>
        Public ParentPathChars As Char()
        Public ParentPathStart As Integer
        Public ParentPathLength As Integer

    End Class

End Namespace
