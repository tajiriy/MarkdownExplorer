Namespace FileSystem

    ''' <summary>
    ''' フォルダのパスの親と名前（「上へ」で使う。M1-16）。表示用の形（<c>\\?\</c> なし）を扱う。<c>\\?\</c> 付きのものは外してから扱う。
    ''' ドライブの直下（<c>C:\</c>）と、UNC の共有（<c>\\server\share</c>）より上には上がらない（サーバーの共有の一覧は扱わない）。
    ''' </summary>
    Public NotInheritable Class FolderPath

        Private Sub New()
        End Sub

        ''' <summary>
        ''' 親フォルダ。<c>C:\a\b</c> → <c>C:\a</c>、<c>C:\a</c> → <c>C:\</c>、<c>\\server\share\a</c> → <c>\\server\share</c>。
        ''' これより上がない（<c>C:\</c>、<c>\\server\share</c>）、または絶対パスでないときは Nothing。
        ''' </summary>
        Public Shared Function GetParent(path As String) As String
            Dim rootLength As Integer
            Dim trimmed As String = Normalize(path, rootLength)
            If trimmed Is Nothing OrElse trimmed.Length <= rootLength Then Return Nothing
            Dim separator As Integer = trimmed.LastIndexOf("\"c)
            ' 親が上がれない部分なら、その形で返す（ドライブの直下は区切りを残して「C:\」、UNC の共有は「\\server\share」）
            If separator < rootLength Then Return trimmed.Substring(0, rootLength)
            Return trimmed.Substring(0, separator)
        End Function

        ''' <summary>最後のフォルダの名前（<c>C:\a\b</c> → <c>b</c>）。ドライブの直下・UNC の共有・絶対パスでないときは Nothing。</summary>
        Public Shared Function GetName(path As String) As String
            Dim rootLength As Integer
            Dim trimmed As String = Normalize(path, rootLength)
            If trimmed Is Nothing OrElse trimmed.Length <= rootLength Then Return Nothing
            Return trimmed.Substring(trimmed.LastIndexOf("\"c) + 1)
        End Function

        ''' <summary>
        ''' ancestor の直下のうち、descendant へ向かう道にあるものの名前（<c>C:\a</c> と <c>C:\a\b\c</c> → <c>b</c>。名前の形は descendant のもの）。
        ''' 上のフォルダ（祖先）へ移ったときに、来た道のフォルダを選ぶのに使う（標準エクスプローラと同じ。02 §5.1。M4-59）。descendant が ancestor の
        ''' 配下でない（同じパス・別の場所・名前が前方一致するだけ・絶対パスでない）ときは Nothing。大文字小文字は区別しない。
        ''' </summary>
        Public Shared Function GetChildToward(ancestor As String, descendant As String) As String
            Dim top As String = Normalize(ancestor)
            Dim bottom As String = Normalize(descendant)
            If top Is Nothing OrElse bottom Is Nothing OrElse bottom.Length <= top.Length Then Return Nothing
            If Not bottom.StartsWith(top, StringComparison.OrdinalIgnoreCase) Then Return Nothing
            ' 区切りの位置まで見る（C:\a と C:\ab は別の場所）。ドライブの直下（C:\）は区切りで終わっている
            Dim start As Integer = top.Length
            If Not top.EndsWith("\", StringComparison.Ordinal) Then
                If bottom(start) <> "\"c Then Return Nothing
                start += 1
            End If
            Dim separator As Integer = bottom.IndexOf("\"c, start)
            Dim name As String = If(separator < 0, bottom.Substring(start), bottom.Substring(start, separator - start))
            Return If(name.Length = 0, Nothing, name)
        End Function

        ''' <summary>
        ''' path が folder そのものか、その配下か（<c>C:\ab</c> は <c>C:\a</c> の配下ではない。大文字小文字は区別しない）。どちらかが絶対パスでなければ False。
        ''' </summary>
        Public Shared Function IsSameOrUnder(path As String, folder As String) As Boolean
            Dim source As String = Normalize(path)
            Dim top As String = Normalize(folder)
            If source Is Nothing OrElse top Is Nothing Then Return False
            Return String.Equals(source, top, StringComparison.OrdinalIgnoreCase) OrElse GetChildToward(top, source) IsNot Nothing
        End Function

        ''' <summary>
        ''' path が folder そのものか、その配下なら、folder を newFolder に置き換えたパス（<c>C:\a\b\c</c> の <c>C:\a\b</c> を <c>C:\x\y</c> に → <c>C:\x\y\c</c>）。
        ''' 名前を変えた・移したフォルダの中を表示していたときに、表示を移す先（標準エクスプローラと同じ。02 §4.1。M4-159）。配下でない（別の場所・名前が
        ''' 前方一致するだけ）・どれかが絶対パスでないときは Nothing。返す形は <see cref="Normalize(String)"/> と同じ。
        ''' </summary>
        Public Shared Function Relocate(path As String, folder As String, newFolder As String) As String
            Dim source As String = Normalize(path)
            Dim top As String = Normalize(folder)
            Dim destination As String = Normalize(newFolder)
            If source Is Nothing OrElse top Is Nothing OrElse destination Is Nothing Then Return Nothing
            If String.Equals(source, top, StringComparison.OrdinalIgnoreCase) Then Return destination
            If GetChildToward(top, source) Is Nothing Then Return Nothing
            Dim rest As String = source.Substring(top.Length).TrimStart("\"c)
            Return If(destination.EndsWith("\", StringComparison.Ordinal), destination & rest, destination & "\" & rest)
        End Function

        ''' <summary>
        ''' paths から、同じパスの重なりと、ほかの項目の配下にあるパスを除く（元の順と形を保つ。大文字小文字は区別しない）。フォルダとその中の項目を
        ''' 一緒に選んで操作するとき、フォルダへの操作だけにする（中の項目も積むと、フォルダを先に消した後で見つからずに失敗するため。M3-13）。
        ''' 絶対パスでないものは、比べずにそのまま残す。
        ''' </summary>
        Public Shared Function RemoveNested(paths As IEnumerable(Of String)) As List(Of String)
            If paths Is Nothing Then Throw New ArgumentNullException(NameOf(paths))
            Dim items As New List(Of String)(paths)
            Dim selected As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            For Each path As String In items
                Dim normalized As String = Normalize(path)
                If normalized IsNot Nothing Then selected.Add(normalized)
            Next
            Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            Dim result As New List(Of String)()
            For Each path As String In items
                Dim normalized As String = Normalize(path)
                If normalized IsNot Nothing Then
                    If Not seen.Add(normalized) Then Continue For
                    ' 親をたどって、選んだ項目に当たれば配下（選んだ数ではなく、深さの分だけ調べる）
                    Dim parent As String = GetParent(normalized)
                    Dim nested As Boolean = False
                    While parent IsNot Nothing AndAlso Not nested
                        nested = selected.Contains(parent)
                        parent = GetParent(parent)
                    End While
                    If nested Then Continue For
                End If
                result.Add(path)
            Next
            Return result
        End Function

        ''' <summary>text の末尾 count 文字（サロゲートペアの途中で切らない。途中になるときは 1 文字短くする）。</summary>
        Private Shared Function TailOf(text As String, count As Integer) As String
            Dim start As Integer = Math.Max(0, text.Length - count)
            If start > 0 AndAlso start < text.Length AndAlso Char.IsLowSurrogate(text(start)) Then start += 1
            Return text.Substring(start)
        End Function

        ''' <summary>
        ''' 表示用に縮めたパス（ステータスバーなど、幅の限られた所に出すとき）。maxLength 文字以下なら、そのまま（区切りをそろえた形）。長ければ、上がれない部分
        ''' （<c>C:\</c>・<c>\\server\share\</c>）と、末尾から入るだけのフォルダ名を残し、間を「…」にする（<c>C:\…\docs\notes</c>）。最後の名前だけでも入らなければ、
        ''' 名前の頭を「…」にする。絶対パスでない・上がれない部分だけで入らないときは、末尾を残して頭を「…」にする。Nothing なら Nothing。
        ''' </summary>
        Public Shared Function ShortForDisplay(path As String, maxLength As Integer) As String
            If path Is Nothing Then Return Nothing
            If maxLength < MinDisplayLength Then Throw New ArgumentOutOfRangeException(NameOf(maxLength), MinDisplayLength.ToString(Globalization.CultureInfo.InvariantCulture) & " 文字以上にします。")
            Dim rootLength As Integer
            Dim normalized As String = Normalize(path, rootLength)
            Dim text As String = If(normalized, path)
            If text.Length <= maxLength Then Return text
            If normalized Is Nothing OrElse rootLength >= normalized.Length Then Return "…" & TailOf(text, maxLength - 1)
            Dim root As String = normalized.Substring(0, rootLength).TrimEnd("\"c) & "\"
            ' 「…\」の 2 文字を除いた、名前を入れられる長さ
            Dim room As Integer = maxLength - root.Length - 2
            If room < 2 Then Return "…" & TailOf(text, maxLength - 1)
            Dim names As String() = normalized.Substring(rootLength).TrimStart("\"c).Split("\"c)
            Dim tail As String = names(names.Length - 1)
            If tail.Length > room Then Return root & "…" & TailOf(tail, room + 1)
            For index As Integer = names.Length - 2 To 0 Step -1
                If tail.Length + 1 + names(index).Length > room Then Exit For
                tail = names(index) & "\" & tail
            Next
            Return root & "…\" & tail
        End Function

        ''' <summary><see cref="ShortForDisplay"/> の最も短い長さ。</summary>
        Private Const MinDisplayLength As Integer = 8

        ''' <summary>
        ''' 表示の幅に入るように縮めたパス（ペインの見出しなど、画素の幅が限られた所。fits は、渡した文字が幅に入るか。02 §5.1。M4-235）。縮めなくても入れば、
        ''' 区切りをそろえた形のまま。入らなければ、<see cref="ShortForDisplay"/> の長さを、入る最も長いものに選ぶ（幅は長さとともにおおむね増えるので、
        ''' 二分探索。fits を呼ぶのは長さの対数の回数。「…」が置き換えた文字より広いと、長い方が狭いこともあるが、返すのはいつも入る形）。最も短い形（8 文字）
        ''' でも入らなければ、それを返す（はみ出す分は表示する側が切る）。Nothing なら Nothing。
        ''' </summary>
        Public Shared Function FitForDisplay(path As String, fits As Func(Of String, Boolean)) As String
            If path Is Nothing Then Return Nothing
            If fits Is Nothing Then Throw New ArgumentNullException(NameOf(fits))
            Dim full As String = ShortForDisplay(path, Integer.MaxValue)
            If full.Length <= MinDisplayLength OrElse fits(full) Then Return full
            Dim best As String = ShortForDisplay(path, MinDisplayLength)
            If Not fits(best) Then Return best
            ' low の長さは入る、high の長さ（初めは縮めない長さ）は入らない
            Dim low As Integer = MinDisplayLength
            Dim high As Integer = full.Length
            While high - low > 1
                Dim middle As Integer = low + (high - low) \ 2
                Dim candidate As String = ShortForDisplay(path, middle)
                If fits(candidate) Then
                    low = middle
                    best = candidate
                Else
                    high = middle
                End If
            End While
            Return best
        End Function

        ''' <summary>
        ''' 文字の上だけで <c>.</c>・<c>..</c>・重なった区切りを解いた絶対パス（<c>Path.GetFullPath</c> の代わり。ファイルシステムにも、ネットワークにも触れない）。
        ''' <c>Path.GetFullPath</c> は、<c>~</c> を含む短い名前があると <c>GetLongPathName</c> で相手に問い合わせるので、文書に書かれた UNC へ接続が出る（M4-283）。
        ''' ドライブの絶対パス（<c>X:\…</c>）と UNC（<c>\\server\share\…</c>）だけを受ける。区切りは「\」にそろえる。根（<c>X:\</c>・<c>\\server\share</c>）より上へ
        ''' 出るもの、<c>\\?\</c>・<c>\\.\</c> で始まるもの、相対パス、パスに使えない文字や途中の「:」を含むものは Nothing。入力が区切りで終わるときは、
        ''' 結果も区切りで終わる（<c>X:\</c> はそのまま）。
        ''' </summary>
        Public Shared Function Canonicalize(path As String) As String
            Return Canonicalize(path, clampAtRoot:=False)
        End Function

        ''' <summary>
        ''' <see cref="Canonicalize(String)"/> の、根より上へ出る <c>..</c> の扱いを選べる形。clampAtRoot が True なら、根より上へは出ずに根で止める
        ''' （ブラウザの URL と同じ。Markdown のリンクの <c>../../x.png</c>）。False なら Nothing。
        ''' </summary>
        Public Shared Function Canonicalize(path As String, clampAtRoot As Boolean) As String
            If String.IsNullOrEmpty(path) OrElse path.IndexOfAny(System.IO.Path.GetInvalidPathChars()) >= 0 Then Return Nothing
            Dim text As String = path.Replace("/"c, "\"c)
            Dim root As String
            Dim restStart As Integer
            If text.Length >= 3 AndAlso Char.IsLetter(text(0)) AndAlso text(1) = ":"c AndAlso text(2) = "\"c Then
                root = text.Substring(0, 3)
                restStart = 3
            ElseIf text.StartsWith("\\", StringComparison.Ordinal) AndAlso text.Length > 2 AndAlso text(2) <> "\"c AndAlso text(2) <> "?"c AndAlso text(2) <> "."c Then
                Dim shareStart As Integer = text.IndexOf("\"c, 2) + 1
                If shareStart = 0 Then Return Nothing
                Dim shareEnd As Integer = text.IndexOf("\"c, shareStart)
                If shareEnd < 0 Then shareEnd = text.Length
                If shareEnd = shareStart Then Return Nothing
                root = text.Substring(0, shareEnd)
                restStart = shareEnd
                If root.IndexOf(":"c) >= 0 Then Return Nothing
            Else
                Return Nothing
            End If
            Dim names As New List(Of String)()
            For Each part As String In text.Substring(restStart).Split("\"c)
                If part.Length = 0 OrElse part = "." Then Continue For
                If part = ".." Then
                    If names.Count > 0 Then
                        names.RemoveAt(names.Count - 1)
                    ElseIf Not clampAtRoot Then
                        Return Nothing
                    End If
                    Continue For
                End If
                ' 名前の末尾の「.」と空白は、Windows のパスの規則どおり落とす（Path.GetFullPath と同じ）
                part = part.TrimEnd("."c, " "c)
                If part.Length = 0 Then Continue For
                ' 途中の「:」（代替データストリームなど）は受けない
                If part.IndexOf(":"c) >= 0 Then Return Nothing
                names.Add(part)
            Next
            Dim trailing As Boolean = text.EndsWith("\", StringComparison.Ordinal)
            If names.Count = 0 Then
                ' 根だけ。ドライブの直下は「C:\」、UNC の共有は入力が区切りで終わるときだけ区切りを付ける
                Return If(root.Length = 3 AndAlso root(1) = ":"c, root, If(trailing, root & "\", root))
            End If
            Dim result As String = root.TrimEnd("\"c) & "\" & String.Join("\", names)
            Return If(trailing, result & "\", result)
        End Function

        ''' <summary>path のドライブ（<c>C:</c>）か共有（<c>\\server\share</c>）。絶対パスでなければ Nothing。大文字小文字は path のまま（比べるときは大文字小文字を区別しない）。</summary>
        Public Shared Function VolumeOf(path As String) As String
            Dim normalized As String = Normalize(path)
            If normalized Is Nothing Then Return Nothing
            If normalized.Length >= 2 AndAlso normalized(1) = ":"c Then Return normalized.Substring(0, 2)
            ' \\server\share\...
            Dim serverEnd As Integer = normalized.IndexOf("\"c, 2)
            If serverEnd < 0 Then Return Nothing
            Dim shareEnd As Integer = normalized.IndexOf("\"c, serverEnd + 1)
            Return If(shareEnd < 0, normalized, normalized.Substring(0, shareEnd))
        End Function

        ''' <summary>
        ''' path が根（ドライブの直下 <c>C:\</c>、UNC の共有 <c>\\server\share</c>。末尾の区切り・<c>\\?\</c> は問わない）そのものなら、その形
        ''' （ドライブは大文字の <c>C:\</c>、共有は <c>\\server\share</c>）。根でない・絶対パスでないときは Nothing。
        ''' </summary>
        Public Shared Function RootOf(path As String) As String
            Dim rootLength As Integer
            Dim normalized As String = Normalize(path, rootLength)
            If normalized Is Nothing OrElse normalized.Length > rootLength Then Return Nothing
            Return If(rootLength = 3 AndAlso normalized(1) = ":"c, normalized.Substring(0, 2).ToUpperInvariant() & "\", normalized)
        End Function

        ''' <summary>path が根（<c>C:\</c>・<c>\\server\share</c>）そのものか。絶対パスでなければ False。</summary>
        Public Shared Function IsRoot(path As String) As Boolean
            Return RootOf(path) IsNot Nothing
        End Function

        ''' <summary>区切りを「\」にそろえ、<c>\\?\</c> と末尾の区切りを除いた形（ドライブの直下は <c>C:\</c>）。絶対パスでなければ Nothing。<c>..</c>・重なった区切りは解かない（解くなら <see cref="Canonicalize(String)"/>）。</summary>
        Public Shared Function Normalize(path As String) As String
            Dim rootLength As Integer
            Return Normalize(path, rootLength)
        End Function

        ''' <summary>
        ''' 区切りを「\」にそろえ、末尾の区切りを除く（ドライブの直下は「C:\」のまま）。rootLength は上がれない部分の長さ
        ''' （<c>C:\</c> は 3、<c>\\server\share</c> はその長さ）。絶対パスでなければ Nothing。
        ''' </summary>
        Private Shared Function Normalize(path As String, ByRef rootLength As Integer) As String
            rootLength = 0
            If String.IsNullOrEmpty(path) Then Return Nothing
            Dim normalized As String = LongPath.ToNormal(path).Replace("/"c, "\"c)
            If normalized.Length >= 2 AndAlso Char.IsLetter(normalized(0)) AndAlso normalized(1) = ":"c Then
                If normalized.Length = 2 Then normalized &= "\"
                If normalized(2) <> "\"c Then Return Nothing
                rootLength = 3
                Return normalized.TrimEnd("\"c).PadRight(3, "\"c)
            End If
            ' UNC（\\server\share）。デバイスのパス（\\.\）は扱わない
            If normalized.StartsWith("\\", StringComparison.Ordinal) AndAlso normalized.Length > 2 AndAlso normalized(2) <> "\"c AndAlso
               Not normalized.StartsWith("\\.\", StringComparison.Ordinal) Then
                Dim trimmed As String = normalized.TrimEnd("\"c)
                Dim serverEnd As Integer = trimmed.IndexOf("\"c, 2)
                If serverEnd < 0 OrElse serverEnd = trimmed.Length - 1 Then Return Nothing
                Dim shareEnd As Integer = trimmed.IndexOf("\"c, serverEnd + 1)
                rootLength = If(shareEnd < 0, trimmed.Length, shareEnd)
                Return trimmed
            End If
            Return Nothing
        End Function

    End Class

End Namespace
