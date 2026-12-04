Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading
Imports MarkdownExplorer.Core.Index

Namespace Search

    ''' <summary>正規表現の語（<c>re:</c>）のパターンが正しくない（02 §3.4。M3-32）。画面は、検索ボックスの下にその旨を出す。</summary>
    Public NotInheritable Class SearchPatternException
        Inherits ArgumentException

        Public Sub New(pattern As String, innerException As Exception)
            MyBase.New("正規表現が正しくありません: " & If(innerException Is Nothing, "", innerException.Message), innerException)
            Me.Pattern = pattern
        End Sub

        ''' <summary>正しくなかったパターン。</summary>
        Public ReadOnly Property Pattern As String

    End Class

    ''' <summary>
    ''' 名前検索の正規表現（02 §3.4、04 §5。M3-32）。正規化せず、表示用の名前（元の表記）に、大文字小文字を区別せずに（<c>IgnoreCase</c>・
    ''' <c>CultureInvariant</c>）当てる。誤った入力で固まらないよう、照合ごとに時間の上限（<see cref="MatchTimeout"/>）を付ける。<c>Compiled</c> は使わない
    ''' （技術検証 T2 の M0-14: 作る時間に見合わず、かえって遅い）。
    '''
    ''' 全件にそのまま当てると 100 万件で 120〜200 ms かかる（M0-14）ので、パターンに必ず含まれる文字列（<see cref="ExtractLiterals"/>）を取り出し、表示用の名前に
    ''' それらがすべて（大文字小文字だけを区別せずに）含まれる項目にだけ正規表現を当てる。取り出しは保守的にし、量指定子・選択・文字クラス・エスケープ・グループ・
    ''' インラインオプションにかかる部分は使わない。選択は別に、枝ごとの文字列のどれか 1 つを必ず含む組（<see cref="ExtractAlternatives"/>。M3-53）として絞る。比べるのは、正規表現と同じ表示用の名前で、正規表現の大文字小文字の扱いと同じく 1 文字ずつ不変カルチャで
    ''' 小文字にして比べる（検索用の名前〔NFKC・かなの同一視〕で絞ると、正規化の前後で部分文字列の関係が崩れる名前を落とすため。M0 のレビュー）。
    ''' </summary>
    Public NotInheritable Class RegexPattern

        Private Sub New()
        End Sub

        ''' <summary>照合 1 回の時間の上限（これを超えたら <see cref="RegexMatchTimeoutException"/>。検索をやめる）。</summary>
        Public Shared ReadOnly MatchTimeout As TimeSpan = TimeSpan.FromSeconds(1)

        ''' <summary>
        ''' pattern の正規表現（大文字小文字を区別しない・不変カルチャ・時間の上限つき）。正しくなければ <see cref="SearchPatternException"/>。
        ''' </summary>
        Public Shared Function Create(pattern As String) As Regex
            If pattern Is Nothing Then Throw New ArgumentNullException(NameOf(pattern))
            Try
                Return New Regex(pattern, RegexOptions.IgnoreCase Or RegexOptions.CultureInvariant, MatchTimeout)
            Catch ex As ArgumentException
                Throw New SearchPatternException(pattern, ex)
            End Try
        End Function

        ''' <summary>
        ''' pattern に一致する文字列が必ず含む文字列（不変カルチャで小文字にしたもの。重なりなし・空なし）。保守的に取り出す:
        ''' - グループ（<c>(…)</c>。先読み・名前付き・条件などすべて）・文字クラス（<c>[…]</c>）・エスケープ（<c>\.</c> <c>\d</c> <c>\x41</c> など）・
        '''   <c>.</c> <c>^</c> <c>$</c> は文字列を切り、中身は使わない。
        ''' - 量指定子（<c>*</c> <c>+</c> <c>?</c> <c>{n,m}</c>）の付いた文字は使わない（その前で切る）。
        ''' - 外側に選択（<c>|</c>）があれば、どれも必ずとは言えないので、何も返さない。インラインオプション（<c>(?i)</c> <c>(?x:…)</c> など。空白の扱いが変わる）・
        '''   コメント（<c>(?#…)</c>。後ろの量指定子が前の文字に掛かる）があっても、何も返さない。
        ''' - 小文字にするのは 1 文字（UTF-16 の 1 単位）ずつ（正規表現の <c>IgnoreCase</c> と同じ）。
        ''' </summary>
        Public Shared Function ExtractLiterals(pattern As String) As String()
            If String.IsNullOrEmpty(pattern) Then Return Array.Empty(Of String)()
            ' インラインオプション・コメント（.NET は原子の後ろのコメントを飛ばして量指定子を探すので、量指定子の掛かる文字を見誤る）があれば取り出さない
            If HasInlineOptions(pattern) OrElse pattern.Contains("(?#") Then Return Array.Empty(Of String)()
            Dim literals As New List(Of String)()
            Dim run As New StringBuilder()
            Dim i As Integer = 0
            Dim n As Integer = pattern.Length
            While i < n
                Dim c As Char = pattern(i)
                Select Case c
                    Case "\"c
                        Flush(run, literals)
                        i = SkipQuantifier(pattern, SkipEscape(pattern, i))
                    Case "["c
                        Flush(run, literals)
                        i = SkipQuantifier(pattern, SkipClass(pattern, i))
                    Case "("c
                        Flush(run, literals)
                        i = SkipQuantifier(pattern, SkipGroup(pattern, i))
                    Case "|"c
                        ' 外側の選択（グループの中は、グループごと飛ばしている）
                        Return Array.Empty(Of String)()
                    Case "."c, "^"c, "$"c, ")"c, "*"c, "+"c, "?"c, "{"c, "}"c
                        Flush(run, literals)
                        i = SkipQuantifier(pattern, i + 1)
                    Case Else
                        If IsQuantifierAt(pattern, i + 1) Then
                            ' 量指定子の付いた文字は、あってもなくても（繰り返しても）よいので使わない
                            Flush(run, literals)
                            i = SkipQuantifier(pattern, i + 1)
                        Else
                            run.Append(c)
                            i += 1
                        End If
                End Select
            End While
            Flush(run, literals)
            Return literals.Distinct(StringComparer.Ordinal).ToArray()
        End Function

        ''' <summary>
        ''' pattern に一致する文字列が、それぞれ少なくとも 1 つを必ず含む文字列の組（どれも不変カルチャで小文字にしたもの。M3-53）。<see cref="ExtractLiterals"/>
        ''' （どれも必ず含む）では使えない選択から、保守的に取り出す:
        ''' - 外側の選択（<c>a|b</c>）: 枝ごとに、その枝が必ず含む文字列（<see cref="ExtractLiterals"/>）のうち最も長いものを並べた組を 1 つ返す（ほかの組は返さない）。
        ''' - 外側に選択がなければ、外側のグループ（<c>(…)</c>・<c>(?:…)</c>。量指定子が付かないか、<c>+</c> だけのもの）の中の選択から、同じく組を作る。
        '''   先読み・後読み・名前付き・アトミック・条件のグループと、量指定子の付いたグループ（なくてもよい）は使わない。
        ''' - どれかの枝に必ず含む文字列がなければ、その選択から組は作らない。インラインオプション・コメントがあれば、何も返さない。
        ''' </summary>
        Public Shared Function ExtractAlternatives(pattern As String) As String()()
            If String.IsNullOrEmpty(pattern) Then Return Array.Empty(Of String())()
            If HasInlineOptions(pattern) OrElse pattern.Contains("(?#") Then Return Array.Empty(Of String())()
            Dim branches As List(Of String) = SplitAlternation(pattern, 0, pattern.Length)
            If branches.Count > 1 Then
                Dim outer As String() = AlternativeSet(branches)
                Return If(outer Is Nothing, Array.Empty(Of String())(), {outer})
            End If
            Dim result As New List(Of String())()
            Dim n As Integer = pattern.Length
            Dim i As Integer = 0
            While i < n
                Select Case pattern(i)
                    Case "\"c
                        i = SkipEscape(pattern, i)
                    Case "["c
                        i = SkipClass(pattern, i)
                    Case "("c
                        Dim close As Integer = SkipGroup(pattern, i)
                        ' 中身の始まり（ふつうのグループと (?: だけ。ほかの (? の形は使わない）
                        Dim start As Integer = -1
                        If i + 1 < n AndAlso pattern(i + 1) <> "?"c Then
                            start = i + 1
                        ElseIf i + 2 < n AndAlso pattern(i + 1) = "?"c AndAlso pattern(i + 2) = ":"c Then
                            start = i + 3
                        End If
                        ' 閉じていて、なくてもよいグループでないもの（量指定子なし、または + 。+? も 1 回は要る）
                        Dim required As Boolean = close <= n AndAlso close > 0 AndAlso pattern(close - 1) = ")"c AndAlso
                            (Not IsQuantifierAt(pattern, close) OrElse pattern(close) = "+"c)
                        If start >= 0 AndAlso required AndAlso close - 1 > start Then
                            Dim inner As List(Of String) = SplitAlternation(pattern, start, close - 1)
                            If inner.Count > 1 Then
                                Dim found As String() = AlternativeSet(inner)
                                If found IsNot Nothing Then result.Add(found)
                            End If
                        End If
                        i = close
                    Case Else
                        i += 1
                End Select
            End While
            Return result.ToArray()
        End Function

        ''' <summary>枝ごとに、必ず含む文字列のうち最も長いものを並べる（どれかの枝になければ Nothing）。</summary>
        Private Shared Function AlternativeSet(branches As List(Of String)) As String()
            Dim chosen As New List(Of String)()
            For Each branch As String In branches
                Dim literals As String() = ExtractLiterals(branch)
                If literals.Length = 0 Then Return Nothing
                chosen.Add(literals.OrderByDescending(Function(literal) literal.Length).First())
            Next
            Return chosen.Distinct(StringComparer.Ordinal).ToArray()
        End Function

        ''' <summary>pattern の start から finish の手前までを、その深さの選択（<c>|</c>）で分ける（エスケープ・文字クラス・グループの中は分けない）。</summary>
        Private Shared Function SplitAlternation(pattern As String, start As Integer, finish As Integer) As List(Of String)
            Dim parts As New List(Of String)()
            Dim begin As Integer = start
            Dim i As Integer = start
            While i < finish
                Select Case pattern(i)
                    Case "\"c
                        i = SkipEscape(pattern, i)
                    Case "["c
                        i = SkipClass(pattern, i)
                    Case "("c
                        i = SkipGroup(pattern, i)
                    Case "|"c
                        parts.Add(pattern.Substring(begin, i - begin))
                        i += 1
                        begin = i
                    Case Else
                        i += 1
                End Select
            End While
            parts.Add(pattern.Substring(begin, Math.Max(0, Math.Min(finish, pattern.Length) - begin)))
            Return parts
        End Function

        ''' <summary>
        ''' chars の start から length 文字に、literal（不変カルチャで小文字にしたもの）が含まれるか（1 文字ずつ不変カルチャで小文字にして比べる。正規表現の
        ''' <c>IgnoreCase</c>・<c>CultureInvariant</c> と同じ比べ方）。
        ''' </summary>
        Public Shared Function ContainsIgnoreCase(chars As Char(), start As Integer, length As Integer, literal As String) As Boolean
            Dim m As Integer = literal.Length
            If m = 0 Then Return True
            Dim first As Char = literal(0)
            For s As Integer = start To start + length - m
                If Char.ToLowerInvariant(chars(s)) <> first Then Continue For
                Dim k As Integer = 1
                While k < m AndAlso Char.ToLowerInvariant(chars(s + k)) = literal(k)
                    k += 1
                End While
                If k = m Then Return True
            Next
            Return False
        End Function

        ''' <summary>text に literal（不変カルチャで小文字にしたもの）が含まれるか（<see cref="ContainsIgnoreCase(Char(), Integer, Integer, String)"/> と同じ比べ方。配列を作らない）。</summary>
        Public Shared Function ContainsIgnoreCase(text As String, literal As String) As Boolean
            Dim m As Integer = literal.Length
            If m = 0 Then Return True
            Dim first As Char = literal(0)
            For s As Integer = 0 To text.Length - m
                If Char.ToLowerInvariant(text(s)) <> first Then Continue For
                Dim k As Integer = 1
                While k < m AndAlso Char.ToLowerInvariant(text(s + k)) = literal(k)
                    k += 1
                End While
                If k = m Then Return True
            Next
            Return False
        End Function

        Private Shared Sub Flush(run As StringBuilder, literals As List(Of String))
            If run.Length > 0 Then
                ' 1 文字（UTF-16 の 1 単位）ずつ小文字にする（正規表現の IgnoreCase と同じ。文字列ごとだと、サロゲート対の大文字を小文字の対にすることがある）
                For i As Integer = 0 To run.Length - 1
                    run(i) = Char.ToLowerInvariant(run(i))
                Next
                literals.Add(run.ToString())
                run.Clear()
            End If
        End Sub

        ''' <summary>インラインオプション（<c>(?</c> の後にオプションの文字 i・m・n・s・x・-）があるか。</summary>
        Private Shared Function HasInlineOptions(pattern As String) As Boolean
            Dim position As Integer = pattern.IndexOf("(?", StringComparison.Ordinal)
            While position >= 0
                If position + 2 < pattern.Length AndAlso "imnsx-".IndexOf(pattern(position + 2)) >= 0 Then Return True
                position = pattern.IndexOf("(?", position + 1, StringComparison.Ordinal)
            End While
            Return False
        End Function

        ''' <summary>i の位置から量指定子（<c>*</c> <c>+</c> <c>?</c> <c>{n}</c> <c>{n,}</c> <c>{n,m}</c>）が始まるか。</summary>
        Private Shared Function IsQuantifierAt(pattern As String, i As Integer) As Boolean
            If i >= pattern.Length Then Return False
            Dim c As Char = pattern(i)
            If c = "*"c OrElse c = "+"c OrElse c = "?"c Then Return True
            Return c = "{"c AndAlso BraceQuantifierEnd(pattern, i) > 0
        End Function

        ''' <summary>i の <c>{</c> が量指定子なら、その <c>}</c> の次の位置（量指定子でなければ 0）。</summary>
        Private Shared Function BraceQuantifierEnd(pattern As String, i As Integer) As Integer
            Dim j As Integer = i + 1
            Dim digits As Integer = 0
            While j < pattern.Length AndAlso Char.IsDigit(pattern(j)) AndAlso pattern(j) < ChrW(128)
                j += 1
                digits += 1
            End While
            If digits = 0 Then Return 0
            If j < pattern.Length AndAlso pattern(j) = ","c Then
                j += 1
                While j < pattern.Length AndAlso Char.IsDigit(pattern(j)) AndAlso pattern(j) < ChrW(128)
                    j += 1
                End While
            End If
            If j < pattern.Length AndAlso pattern(j) = "}"c Then Return j + 1
            Return 0
        End Function

        ''' <summary>i から量指定子があれば、その後ろ（最小一致の <c>?</c> も）の位置。なければ i。</summary>
        Private Shared Function SkipQuantifier(pattern As String, i As Integer) As Integer
            If Not IsQuantifierAt(pattern, i) Then Return i
            Dim j As Integer = If(pattern(i) = "{"c, BraceQuantifierEnd(pattern, i), i + 1)
            If j < pattern.Length AndAlso pattern(j) = "?"c Then j += 1
            Return j
        End Function

        ''' <summary>i の <c>\</c> から始まるエスケープの次の位置。</summary>
        Private Shared Function SkipEscape(pattern As String, i As Integer) As Integer
            Dim n As Integer = pattern.Length
            If i + 1 >= n Then Return n
            Dim c As Char = pattern(i + 1)
            Select Case c
                Case "x"c
                    Return Math.Min(n, i + 4)
                Case "u"c
                    Return Math.Min(n, i + 6)
                Case "c"c
                    Return Math.Min(n, i + 3)
                Case "p"c, "P"c
                    If i + 2 < n AndAlso pattern(i + 2) = "{"c Then
                        Dim close As Integer = pattern.IndexOf("}"c, i + 3)
                        Return If(close < 0, n, close + 1)
                    End If
                    Return i + 2
                Case "k"c
                    If i + 2 < n AndAlso (pattern(i + 2) = "<"c OrElse pattern(i + 2) = "'"c) Then
                        Dim close As Integer = pattern.IndexOf(If(pattern(i + 2) = "<"c, ">"c, "'"c), i + 3)
                        Return If(close < 0, n, close + 1)
                    End If
                    Return i + 2
            End Select
            If c >= "0"c AndAlso c <= "9"c Then
                ' 後方参照・8 進数
                Dim j As Integer = i + 1
                While j < n AndAlso pattern(j) >= "0"c AndAlso pattern(j) <= "9"c
                    j += 1
                End While
                Return j
            End If
            Return i + 2
        End Function

        ''' <summary>i の <c>[</c> から始まる文字クラスの次の位置（差し引き <c>[a-z-[aeiou]]</c> の入れ子も）。</summary>
        Private Shared Function SkipClass(pattern As String, i As Integer) As Integer
            Dim n As Integer = pattern.Length
            Dim j As Integer = i + 1
            If j < n AndAlso pattern(j) = "^"c Then j += 1
            ' 先頭の ] は文字
            If j < n AndAlso pattern(j) = "]"c Then j += 1
            Dim depth As Integer = 1
            While j < n
                Dim c As Char = pattern(j)
                If c = "\"c Then
                    j = SkipEscape(pattern, j)
                    Continue While
                End If
                If c = "["c AndAlso j > 0 AndAlso pattern(j - 1) = "-"c Then
                    depth += 1
                ElseIf c = "]"c Then
                    depth -= 1
                    If depth = 0 Then Return j + 1
                End If
                j += 1
            End While
            Return n
        End Function

        ''' <summary>i の <c>(</c> から始まるグループの次の位置（入れ子・文字クラス・エスケープを数える）。</summary>
        Private Shared Function SkipGroup(pattern As String, i As Integer) As Integer
            Dim n As Integer = pattern.Length
            Dim depth As Integer = 0
            Dim j As Integer = i
            While j < n
                Dim c As Char = pattern(j)
                If c = "\"c Then
                    j = SkipEscape(pattern, j)
                    Continue While
                End If
                If c = "["c Then
                    j = SkipClass(pattern, j)
                    Continue While
                End If
                If c = "("c Then
                    depth += 1
                ElseIf c = ")"c Then
                    depth -= 1
                    If depth = 0 Then Return j + 1
                End If
                j += 1
            End While
            Return n
        End Function

    End Class

    ''' <summary>
    ''' 正規表現の語（<c>re:</c>。02 §3.4、04 §5。M3-32）。表示用の名前（ルートのフォルダは、ルートのパスの最後の部分）に当てる。一致の質は部分一致と同じ
    ''' （02 §3.7）。ピンの別名は見ない（07 §1 #63）。必ず含まれる文字列で絞ってから、正規表現を当てる（<see cref="RegexPattern"/>）。
    ''' <see cref="Regex"/> は照合を複数のスレッドから同時に行ってよい。
    '''
    ''' フルパス照合（M3-32a）では、表示用のフルパスに当てる。<see cref="Prepare"/> でフォルダごとに表示用のフルパスと、必ず含まれる文字列のうち区切り文字を
    ''' 含まないもの（フルパスの中では、親のパスか名前のどちらかに収まる）のどれを含むかを 1 回だけ求め（親が先なので、親の結果と名前から）、各項目では
    ''' 親の結果と名前だけで絞ってから、フルパスを組み立てて当てる。
    ''' </summary>
    Friend NotInheritable Class RegexTermMatcher
        Inherits TermMatcher

        ''' <summary>フルパス照合で、絞り込みに使う文字列の数の上限（ビットで持つ）。</summary>
        Private Const MaxMaskedLiterals As Integer = 32

        Private ReadOnly _regex As Regex
        Private ReadOnly _literals As String()
        ''' <summary>それぞれ少なくとも 1 つを含む文字列の組（選択の枝ごとの文字列。<see cref="RegexPattern.ExtractAlternatives"/>。M3-53）。</summary>
        Private ReadOnly _alternatives As String()()
        Private ReadOnly _fullPath As Boolean

        ''' <summary>フルパス照合で、ビットで絞る文字列（区切り文字を含まないもの。<see cref="MaxMaskedLiterals"/> 個まで）と、すべてのビット。</summary>
        Private ReadOnly _maskedLiterals As String()
        Private ReadOnly _requiredMask As UInteger

        ''' <summary>フルパス照合で、フォルダの番号（パスのキャッシュの中の位置）ごとの表示用のフルパスと、含む文字列のビット（<see cref="Prepare"/> で作る）。</summary>
        Private _folderPaths As String()
        Private _folderMasks As UInteger()
        Private _index As NameIndex

        ''' <exception cref="SearchPatternException">パターンが正しくない。</exception>
        Public Sub New(pattern As String, Optional fullPath As Boolean = False)
            _regex = RegexPattern.Create(pattern)
            _literals = RegexPattern.ExtractLiterals(pattern)
            _alternatives = RegexPattern.ExtractAlternatives(pattern)
            _fullPath = fullPath
            If fullPath Then
                _maskedLiterals = _literals.Where(Function(literal) literal.IndexOf("\"c) < 0).Take(MaxMaskedLiterals).ToArray()
                _requiredMask = If(_maskedLiterals.Length = 32, UInteger.MaxValue, (1UI << _maskedLiterals.Length) - 1UI)
            End If
        End Sub

        Public Overrides Sub Prepare(index As NameIndex, cancellationToken As CancellationToken)
            If Not _fullPath Then Return
            _index = index
            Dim paths As String() = New String(index.FolderCount - 1) {}
            Dim masks As UInteger() = New UInteger(index.FolderCount - 1) {}
            Dim chars As Char() = Nothing
            Dim start As Integer
            Dim length As Integer
            For slot As Integer = 0 To index.FolderCount - 1
                If (slot And 4095) = 0 Then cancellationToken.ThrowIfCancellationRequested()
                Dim entry As Integer = index.GetFolderPath(slot, chars, start, length)
                If index.IsDeleted(entry) Then Continue For
                Dim name As String = index.GetName(entry)
                Dim parent As Integer = index.GetParent(entry)
                Dim mask As UInteger = NameMask(name.ToCharArray(), 0, name.Length)
                If parent < 0 Then
                    ' ルートの名前はルートのパス
                    paths(slot) = name
                Else
                    Dim parentSlot As Integer = index.GetFolderSlot(parent)
                    paths(slot) = Join(paths(parentSlot), name)
                    mask = mask Or masks(parentSlot)
                End If
                masks(slot) = mask
            Next
            _folderPaths = paths
            _folderMasks = masks
        End Sub

        ''' <summary>親の表示用のパスと名前をつなぐ（親が <c>\</c> で終わるなら〔ドライブの直下〕<c>\</c> を足さない。<see cref="NameIndex.GetFullPath"/> と同じ）。</summary>
        Private Shared Function Join(parentPath As String, name As String) As String
            If parentPath Is Nothing Then Return name
            If parentPath.Length > 0 AndAlso parentPath(parentPath.Length - 1) = "\"c Then Return parentPath & name
            Return parentPath & "\" & name
        End Function

        ''' <summary>chars の start から length 文字が含む、ビットで絞る文字列のビット。</summary>
        Private Function NameMask(chars As Char(), start As Integer, length As Integer) As UInteger
            Dim mask As UInteger = 0UI
            For i As Integer = 0 To _maskedLiterals.Length - 1
                If RegexPattern.ContainsIgnoreCase(chars, start, length, _maskedLiterals(i)) Then mask = mask Or (1UI << i)
            Next
            Return mask
        End Function

        Public Overrides Function Match(entry As EntryCursor) As MatchQuality
            If _fullPath Then Return MatchFullPath(entry)
            Dim chars As Char() = entry.DisplayChars
            Dim start As Integer = entry.DisplayStart
            Dim length As Integer = entry.DisplayLength
            For Each literal As String In _literals
                If Not RegexPattern.ContainsIgnoreCase(chars, start, length, literal) Then Return MatchQuality.None
            Next
            For Each alternative As String() In _alternatives
                If Not ContainsAny(chars, start, length, alternative) Then Return MatchQuality.None
            Next
            Return If(_regex.IsMatch(New String(chars, start, length)), MatchQuality.Substring, MatchQuality.None)
        End Function

        Private Function MatchFullPath(entry As EntryCursor) As MatchQuality
            If _folderPaths Is Nothing Then Throw New InvalidOperationException("Prepare を呼んでから使います。")
            Dim path As String
            If (entry.Flags And EntryFlags.Directory) <> 0 Then
                Dim slot As Integer = _index.GetFolderSlot(entry.EntryIndex)
                If (_folderMasks(slot) And _requiredMask) <> _requiredMask Then Return MatchQuality.None
                path = _folderPaths(slot)
            Else
                Dim parentSlot As Integer = entry.LoadParentPath()
                ' 親のないファイルはない（ルートはフォルダ）が、あれば名前だけ
                Dim parentPath As String = If(parentSlot < 0, Nothing, _folderPaths(parentSlot))
                Dim mask As UInteger = If(parentSlot < 0, 0UI, _folderMasks(parentSlot))
                If (mask And _requiredMask) <> _requiredMask Then
                    mask = mask Or NameMask(entry.DisplayChars, entry.DisplayStart, entry.DisplayLength)
                    If (mask And _requiredMask) <> _requiredMask Then Return MatchQuality.None
                End If
                path = Join(parentPath, New String(entry.DisplayChars, entry.DisplayStart, entry.DisplayLength))
            End If
            ' 区切り文字を含む文字列（ビットで絞っていないもの）は、組み立てたフルパスで確かめる
            For Each literal As String In _literals
                If literal.IndexOf("\"c) >= 0 AndAlso Not RegexPattern.ContainsIgnoreCase(path, literal) Then Return MatchQuality.None
            Next
            For Each alternative As String() In _alternatives
                If Not ContainsAny(path, alternative) Then Return MatchQuality.None
            Next
            Return If(_regex.IsMatch(path), MatchQuality.Substring, MatchQuality.None)
        End Function

        ''' <summary>text に、literals のどれかが含まれるか（1 件ごとに割り当てを起こさないよう、ループで見る）。</summary>
        Private Shared Function ContainsAny(text As String, literals As String()) As Boolean
            For Each literal As String In literals
                If RegexPattern.ContainsIgnoreCase(text, literal) Then Return True
            Next
            Return False
        End Function

        ''' <summary>chars の start から length 文字に、literals のどれかが含まれるか。</summary>
        Private Shared Function ContainsAny(chars As Char(), start As Integer, length As Integer, literals As String()) As Boolean
            For Each literal As String In literals
                If RegexPattern.ContainsIgnoreCase(chars, start, length, literal) Then Return True
            Next
            Return False
        End Function

    End Class

End Namespace
