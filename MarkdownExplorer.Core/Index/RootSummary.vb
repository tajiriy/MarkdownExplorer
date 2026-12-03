Namespace Index

    ''' <summary>ルート 1 つの今の状態（設定ウィンドウの状態の列。<see cref="IndexService.GetRootSummaries"/>。M1-100a）。</summary>
    Public NotInheritable Class RootSummary

        Public Sub New(path As String, connection As RootConnectionState, entryCount As Integer, scanned As Boolean, scanning As Boolean, deferred As Boolean)
            Me.Path = path
            Me.Connection = connection
            Me.EntryCount = entryCount
            Me.Scanned = scanned
            Me.Scanning = scanning
            Me.Deferred = deferred
        End Sub

        Public ReadOnly Property Path As String

        ''' <summary>接続の状態（つながっている・未接続・フォルダがない）。</summary>
        Public ReadOnly Property Connection As RootConnectionState

        ''' <summary>最後にスキャンし終えたときの件数。</summary>
        Public ReadOnly Property EntryCount As Integer

        ''' <summary>今の設定でスキャンし終えている（設定を変えた・新しいルートで、まだなら False）。</summary>
        Public ReadOnly Property Scanned As Boolean

        ''' <summary>スキャンしている途中か、予約している。</summary>
        Public ReadOnly Property Scanning As Boolean

        ''' <summary>設定の差し替えで「次の起動時」を選び、この起動の間はスキャンしない（索引には前の設定の項目が残っている）。</summary>
        Public ReadOnly Property Deferred As Boolean

        ''' <summary>状態の列に出す文字（例: 「1,234 件」「スキャン中」「次の起動でスキャン」「未接続」「フォルダがない」「未スキャン」）。</summary>
        Public ReadOnly Property Text As String
            Get
                Select Case Connection
                    Case RootConnectionState.Disconnected
                        Return "未接続"
                    Case RootConnectionState.Missing
                        Return "フォルダがない"
                End Select
                If Scanning Then Return "スキャン中"
                If Deferred Then Return "次の起動でスキャン"
                If Not Scanned Then Return "未スキャン"
                Return EntryCount.ToString("N0", Globalization.CultureInfo.CurrentCulture) & " 件"
            End Get
        End Property

    End Class

End Namespace
