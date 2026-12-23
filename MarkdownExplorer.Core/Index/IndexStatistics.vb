Namespace Index

    ''' <summary>ルートごとの統計の 1 行（設定ウィンドウの索引のページの「統計」。02 §2.6。M3-43）。</summary>
    Public NotInheritable Class RootStatistics

        Public Sub New(path As String, folderCount As Integer, fileCount As Integer, lastScanUtc As DateTime?, scanDuration As TimeSpan?,
                       skippedFolders As Integer?, summary As RootSummary, Optional watching As Boolean = False)
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            Me.Path = path
            Me.FolderCount = folderCount
            Me.FileCount = fileCount
            Me.LastScanUtc = lastScanUtc
            Me.ScanDuration = scanDuration
            Me.SkippedFolders = skippedFolders
            Me.Summary = summary
            Me.Watching = watching
        End Sub

        ''' <summary>ルートのパス（そろえた形）。</summary>
        Public ReadOnly Property Path As String

        ''' <summary>索引にあるフォルダの数（ルート自体は数えない）。</summary>
        Public ReadOnly Property FolderCount As Integer

        ''' <summary>索引にあるファイルの数。</summary>
        Public ReadOnly Property FileCount As Integer

        ''' <summary>最後にスキャンを終えた日時（UTC。まだスキャンしていなければ Nothing）。</summary>
        Public ReadOnly Property LastScanUtc As DateTime?

        ''' <summary>最後のスキャンにかかった時間（まだスキャンしていなければ Nothing）。</summary>
        Public ReadOnly Property ScanDuration As TimeSpan?

        ''' <summary>
        ''' 最後のスキャンで、列挙できずに飛ばしたフォルダの数（アクセス拒否・途中で消えた・切断など）。この起動でスキャンしていなければ Nothing
        ''' （スナップショットには残さない）。
        ''' </summary>
        Public ReadOnly Property SkippedFolders As Integer?

        ''' <summary>ルートが空で返ったので項目を残しているときの、状態の文。</summary>
        Public Const EmptyKeptText As String = "空で返ったので、項目を残しています（本当に空にしたなら「すべて再構築」）"

        ''' <summary>状態（つながり・スキャンの進み。取れなければ Nothing）。</summary>
        Public ReadOnly Property Summary As RootSummary

        ''' <summary>変更を監視するルートか（ルートの設定。統計の状態の文に使う）。</summary>
        Public ReadOnly Property Watching As Boolean

        ''' <summary>最後の再スキャンで、ルートの直下が空で返ったので、項目を消さずに残しているか（B-IX-16。<see cref="StateText"/> に出る）。</summary>
        Public Property EmptyKept As Boolean

        ''' <summary>
        ''' 統計の状態の列の文（02 §2.6 の「監視中・未接続など」）: 未接続・フォルダがない・スキャン中・次の起動でスキャン・未スキャン。スキャンを終えてつながっていれば、
        ''' 監視するルートは「監視中」、しないルートは「つながっている」（件数は別の列に出すので、ここには書かない）。状態を取れなければ「—」。
        ''' </summary>
        Public ReadOnly Property StateText As String
            Get
                If Summary Is Nothing Then Return "—"
                Select Case Summary.Connection
                    Case RootConnectionState.Disconnected
                        Return "未接続"
                    Case RootConnectionState.Missing
                        Return "フォルダがない"
                End Select
                If EmptyKept Then Return EmptyKeptText
                If Summary.Scanning Then Return "スキャン中"
                If Summary.Deferred Then Return "次の起動でスキャン"
                If Not Summary.Scanned Then Return "未スキャン"
                Return If(Watching, "監視中", "つながっている")
            End Get
        End Property

    End Class

    ''' <summary>件数の多いフォルダの 1 行（02 §2.6 の TOP 20。M3-44）。</summary>
    Public NotInheritable Class FolderWeight

        Public Sub New(path As String, descendantCount As Integer, childCount As Integer)
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            Me.Path = path
            Me.DescendantCount = descendantCount
            Me.ChildCount = childCount
        End Sub

        ''' <summary>フォルダのパス。</summary>
        Public ReadOnly Property Path As String

        ''' <summary>配下（孫以下も）の項目の数。</summary>
        Public ReadOnly Property DescendantCount As Integer

        ''' <summary>直下の項目の数。</summary>
        Public ReadOnly Property ChildCount As Integer

    End Class

    ''' <summary>索引の統計（02 §2.6。M3-43）。索引の読み取りのロックの中で呼ぶ。</summary>
    Public NotInheritable Class IndexStatistics

        Private Sub New()
        End Sub

        ''' <summary>
        ''' ルートの番号ごとの、フォルダとファイルの数（<c>(0)</c> がフォルダ、<c>(1)</c> がファイル）。消した項目と、ルートの項目自体（親のない項目と、入れ子の
        ''' ルートの一番上の項目〔親が別のルートの番号〕）は数えない。
        ''' 全項目を 1 度なめる（100 万件で数十ミリ秒）。
        ''' </summary>
        Public Shared Function CountByRoot(index As NameIndex) As Dictionary(Of UShort, Integer())
            If index Is Nothing Then Throw New ArgumentNullException(NameOf(index))
            Dim counts As New Dictionary(Of UShort, Integer())()
            For i As Integer = 0 To index.Count - 1
                If index.IsDeleted(i) Then Continue For
                Dim parent As Integer = index.GetParent(i)
                Dim rootId As UShort = index.GetRootId(i)
                If parent < 0 OrElse index.GetRootId(parent) <> rootId Then Continue For
                Dim pair As Integer() = Nothing
                If Not counts.TryGetValue(rootId, pair) Then
                    pair = New Integer(1) {}
                    counts(rootId) = pair
                End If
                pair(If(index.IsDirectory(i), 0, 1)) += 1
            Next
            Return counts
        End Function

        ''' <summary>
        ''' 配下の項目が多いフォルダの上位 count 件（02 §2.6 の TOP 20。索引のダイエットの手がかり。M3-44）。配下の数（孫以下も）の多い順に選ぶ（同じ数なら索引の
        ''' 並び〔スキャンした順〕で選ぶ。パスを作るのは選んだ count 件だけ）。返す並びは、配下の多い順、同じならパスの順。
        ''' ルートの項目自体（親のない項目と、入れ子のルートの一番上の項目）は除く（ルートそのものは除外のルールにできないため）。消した項目は数えない。
        ''' 入れ子のルートの項目は、外側のルートのフォルダの数には入れない（外側のルートのルールは、内側のルートに効かないため）。
        ''' 全項目について親をたどって数える（100 万件・深さ 10 で 1,000 万回ほど）。
        ''' </summary>
        Public Shared Function TopFolders(index As NameIndex, count As Integer) As List(Of FolderWeight)
            If index Is Nothing Then Throw New ArgumentNullException(NameOf(index))
            If count < 0 Then Throw New ArgumentOutOfRangeException(NameOf(count))
            Dim total As Integer = index.Count
            Dim descendants As Integer() = New Integer(Math.Max(0, total - 1)) {}
            Dim children As Integer() = New Integer(Math.Max(0, total - 1)) {}
            For i As Integer = 0 To total - 1
                If index.IsDeleted(i) Then Continue For
                Dim parent As Integer = index.GetParent(i)
                If parent < 0 Then Continue For
                Dim rootId As UShort = index.GetRootId(i)
                If index.GetRootId(parent) <> rootId Then Continue For
                children(parent) += 1
                Dim ancestor As Integer = parent
                While ancestor >= 0 AndAlso index.GetRootId(ancestor) = rootId
                    descendants(ancestor) += 1
                    ancestor = index.GetParent(ancestor)
                End While
            Next
            Dim candidates As New List(Of Integer)()
            For i As Integer = 0 To total - 1
                If index.IsDeleted(i) OrElse Not index.IsDirectory(i) OrElse descendants(i) = 0 Then Continue For
                Dim parent As Integer = index.GetParent(i)
                If parent < 0 OrElse index.GetRootId(parent) <> index.GetRootId(i) Then Continue For
                candidates.Add(i)
            Next
            ' 配下の多い順（同じなら索引の並び）に count 件を選んでから、パスを作る（同じ数のフォルダが何万あっても、パスを作るのは選んだものだけ）
            candidates.Sort(Function(x, y)
                                Dim byCount As Integer = descendants(y).CompareTo(descendants(x))
                                Return If(byCount <> 0, byCount, x.CompareTo(y))
                            End Function)
            Dim result As New List(Of FolderWeight)()
            For Each i As Integer In candidates.Take(count)
                result.Add(New FolderWeight(index.GetFullPath(i), descendants(i), children(i)))
            Next
            ' 出す並び: 配下の多い順、同じならパスの順
            result.Sort(Function(x, y)
                            Dim compared As Integer = y.DescendantCount.CompareTo(x.DescendantCount)
                            Return If(compared <> 0, compared, String.CompareOrdinal(x.Path, y.Path))
                        End Function)
            Return result
        End Function

        ''' <summary>所要時間の文（1 分未満は「12.3 秒」、それ以上は「3 分 5 秒」、1 時間以上は「1 時間 2 分」。負なら 0 秒）。</summary>
        Public Shared Function DurationText(duration As TimeSpan) As String
            Dim culture As Globalization.CultureInfo = Globalization.CultureInfo.InvariantCulture
            If duration < TimeSpan.Zero Then duration = TimeSpan.Zero
            If duration.TotalMinutes < 1 Then Return (Math.Floor(duration.TotalSeconds * 10) / 10).ToString("0.0", culture) & " 秒"
            If duration.TotalHours < 1 Then Return CInt(Math.Floor(duration.TotalMinutes)).ToString(culture) & " 分 " & duration.Seconds.ToString(culture) & " 秒"
            Return CInt(Math.Floor(duration.TotalHours)).ToString(culture) & " 時間 " & duration.Minutes.ToString(culture) & " 分"
        End Function

    End Class

End Namespace
