Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem

Namespace Index

    ''' <summary>
    ''' ほかの経路（変更監視・閲覧時補正・アプリ内のファイル操作）で索引の項目を変えた時刻の記録（04 §4.3、M1-46）。
    ''' スキャンは、フォルダの列挙を始めた時刻（<see cref="Clock"/>）を覚えておき、それより後に変えられた項目は、遅れて届いた列挙の結果で
    ''' 巻き戻さない（足し直さない・書き換えない・消さない）。
    '''
    ''' - 時刻は、変更を記録するたびに 1 進む番号（実際の時刻は使わない）。
    ''' - 記録は、スキャンをしている間（<see cref="BeginSession"/> から <see cref="EndSession"/> まで）だけためる。最後のスキャンが終わったら捨てる。
    ''' - 項目はパスで記録する（番号は詰め直しで変わり、削除した項目には番号がないため）。大文字小文字・<c>\\?\</c>・末尾の区切りの違いは同じに扱う。
    ''' - どのスレッドから呼んでもよい（変更を当てる側は、索引を書き換えるまとまりの中で <see cref="Touch"/> を呼ぶ）。
    ''' </summary>
    Public NotInheritable Class ChangeJournal

        Private ReadOnly _gate As New Object()
        Private ReadOnly _touched As New Dictionary(Of String, Long)(StringComparer.OrdinalIgnoreCase)
        Private _clock As Long
        Private _sessions As Integer
        Private _count As Integer

        ''' <summary>今の時刻（変更を記録するたびに 1 進む）。</summary>
        Public ReadOnly Property Clock As Long
            Get
                Return Interlocked.Read(_clock)
            End Get
        End Property

        ''' <summary>
        ''' スキャンをしていて、記録をためているか（False なら、記録する側は配下の項目のパスを作るまでもない。<see cref="Touch"/> は時刻を進めるだけ）。
        ''' </summary>
        Public ReadOnly Property IsRecording As Boolean
            Get
                SyncLock _gate
                    Return _sessions > 0
                End SyncLock
            End Get
        End Property

        ''' <summary>ためている記録の数（0 なら、パスを作って調べるまでもない）。</summary>
        Public ReadOnly Property Count As Integer
            Get
                Return Volatile.Read(_count)
            End Get
        End Property

        ''' <summary>
        ''' 項目を変えた（<see cref="Touch"/>）知らせ（本文索引が、変わった Markdown を取り込み直すのに使う。M3-02）。索引を書き換えるまとまりの中から
        ''' 起きるので、受ける側はパスを覚えるだけにする（索引を読まない・I/O をしない）。パスは索引の表記。
        ''' </summary>
        Public Event Touched As Action(Of String)

        ''' <summary>path の項目を変えた（足した・消した・書き換えた）と記録する。スキャンをしていなければ、時刻を進めるだけ。</summary>
        Public Sub Touch(path As String)
            Dim key As String = KeyOf(path)
            SyncLock _gate
                Interlocked.Increment(_clock)
                If _sessions > 0 AndAlso key IsNot Nothing Then
                    _touched(key) = _clock
                    Volatile.Write(_count, _touched.Count)
                End If
            End SyncLock
            If key IsNot Nothing Then RaiseEvent Touched(key)
        End Sub

        ''' <summary>スキャンを始める（記録をため始める）。今の時刻を返す。</summary>
        Public Function BeginSession() As Long
            SyncLock _gate
                _sessions += 1
                Return _clock
            End SyncLock
        End Function

        ''' <summary>スキャンを終える。どのスキャンもしていなくなったら、記録を捨てる。</summary>
        Public Sub EndSession()
            SyncLock _gate
                If _sessions = 0 Then Throw New InvalidOperationException("BeginSession の後に呼びます。")
                _sessions -= 1
                If _sessions = 0 Then
                    _touched.Clear()
                    Volatile.Write(_count, 0)
                End If
            End SyncLock
        End Sub

        ''' <summary>path の項目が、時刻 since より後に変えられたか。</summary>
        Public Function TouchedAfter(path As String, since As Long) As Boolean
            If Volatile.Read(_count) = 0 Then Return False
            Dim key As String = KeyOf(path)
            If key Is Nothing Then Return False
            SyncLock _gate
                Dim time As Long
                Return _touched.TryGetValue(key, time) AndAlso time > since
            End SyncLock
        End Function

        Private Shared Function KeyOf(path As String) As String
            Return FolderPath.Normalize(path)
        End Function

    End Class

End Namespace
