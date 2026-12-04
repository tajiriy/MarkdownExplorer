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

        ''' <summary>状態（つながり・スキャンの進み。取れなければ Nothing）。</summary>
        Public ReadOnly Property Summary As RootSummary

        ''' <summary>変更を監視するルートか（ルートの設定。統計の状態の文に使う）。</summary>
        Public ReadOnly Property Watching As Boolean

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
                If Summary.Scanning Then Return "スキャン中"
                If Summary.Deferred Then Return "次の起動でスキャン"
                If Not Summary.Scanned Then Return "未スキャン"
                Return If(Watching, "監視中", "つながっている")
            End Get
        End Property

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
