Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.Logging

Namespace Index

    ''' <summary>
    ''' 索引のスナップショット（<c>index.bin</c>）を書く部分と、「前に保存した後に変わったか」の判定（04 §4.5、M1-58。M4-356b で
    ''' <see cref="IndexService"/> から出した）。
    '''
    ''' 排他: 保存は 1 本ずつ（<c>_saveGate</c>。定期の保存と終了時の保存が、同じ一時ファイルを書かないように）。書く中身は、索引の読み取りのロックの中で
    ''' 取る（版・ルートの情報の台帳の写し・一時ファイルへの書き出し）。台帳の写しは <c>copyRoots</c>（呼び出し側が台帳のロックを取って写す）で渡し、
    ''' 台帳のロックの中では索引に触れない決まり（台帳のロックは索引のロックの内側）を保つ。版の印（<c>_savedVersion</c> など）は Interlocked / Volatile で読み書きする。
    ''' </summary>
    Friend NotInheritable Class SnapshotSaver

        Private ReadOnly _snapshotPath As String
        Private ReadOnly _clock As Func(Of DateTime)
        Private ReadOnly _log As ILog
        Private ReadOnly _getStore As Func(Of IndexStore)
        Private ReadOnly _isSavingAllowed As Func(Of Boolean)
        Private ReadOnly _copyRoots As Func(Of List(Of SnapshotRoot))
        Private ReadOnly _getRootsRevision As Func(Of Long)
        ' 保存は 1 本ずつ。前に保存した索引の版（-1 はまだ）
        Private ReadOnly _saveGate As New Object()
        Private _savedVersion As Long = -1
        ' 保存した時点の、ルートの情報の台帳を変えた回数
        Private _savedRootsRevision As Long
        ' 読み込んだとき本体を捨てた（壊れていた）か、前の世代から始めたなら、最初の保存では壊れた本体を .bak に写さない（B-IX-15）
        Private _mainSnapshotBroken As Integer

        ''' <param name="isSavingAllowed">更新を止めている間・読み込むだけにしている間は False（上書きしない）。</param>
        ''' <param name="copyRoots">ルートの情報の台帳の写し（台帳のロックを取って写す）。</param>
        ''' <param name="getRootsRevision">ルートの情報の台帳を変えた回数。</param>
        Public Sub New(snapshotPath As String, clock As Func(Of DateTime), log As ILog, getStore As Func(Of IndexStore), isSavingAllowed As Func(Of Boolean),
                       copyRoots As Func(Of List(Of SnapshotRoot)), getRootsRevision As Func(Of Long))
            _snapshotPath = snapshotPath
            _clock = clock
            _log = log
            _getStore = getStore
            _isSavingAllowed = isSavingAllowed
            _copyRoots = copyRoots
            _getRootsRevision = getRootsRevision
        End Sub

        ''' <summary>読み込んだスナップショットのままなら、保存しなくてよい。読み込んだ版を覚える（前の世代から読んだなら -1 にして、変わったものとして扱う）。</summary>
        Public Sub MarkLoaded(version As Long)
            Interlocked.Exchange(_savedVersion, version)
        End Sub

        ''' <summary>保存した版を忘れる（次の判定で、変わったものとして扱う）。</summary>
        Public Sub ForgetSavedVersion()
            Interlocked.Exchange(_savedVersion, -1)
        End Sub

        ''' <summary>読み込んだとき本体を捨てた・前の世代から始めた。最初の保存では、壊れた本体を .bak に写さない。</summary>
        Public Sub MarkMainBroken()
            Volatile.Write(_mainSnapshotBroken, 1)
        End Sub

        ''' <summary>前に保存した後に、索引が変わったか（読み込んだスナップショットのままなら False）。</summary>
        Public ReadOnly Property HasUnsavedChanges As Boolean
            Get
                Dim store As IndexStore = _getStore()
                ' 中身が変わったときと、ルートの情報（最終スキャン日時・設定のハッシュ）が変わったときだけ書く。変わらなかったまとまり（差分のない再スキャンなど）では書かない（B-IX-11）
                Return store IsNot Nothing AndAlso (store.ContentVersion <> Interlocked.Read(_savedVersion) OrElse _getRootsRevision() <> Interlocked.Read(_savedRootsRevision))
            End Get
        End Property

        ''' <summary>
        ''' スナップショットを書く。索引の読み取りのロックの中では一時ファイルへの書き出しまでにし、ディスクへの書き出しと置き換えはロックの外で行う
        ''' （スキャン・変更監視の書き込みを長く待たせない）。保存は 1 本ずつ。書けなければ記録して False を返す。
        ''' </summary>
        Public Function Save() As Boolean
            Dim store As IndexStore = _getStore()
            If store Is Nothing Then Return False
            ' 更新を止めている間は、読み込んだスナップショット（ルートの情報を含む）を上書きしない（M1-99a）
            ' 読み込むだけにしている間も上書きしない（ルートの情報をまだ持っていない。M2-57）
            If Not _isSavingAllowed() Then Return False
            ' 使えなくなった索引は書かない（作り直しを待つ。B-IX-02）
            If store.IsCorrupted Then Return False
            SyncLock _saveGate
                Dim roots As List(Of SnapshotRoot) = Nothing
                Dim watch As Diagnostics.Stopwatch = Diagnostics.Stopwatch.StartNew()
                Dim version As Long
                Dim rootsRevision As Long
                Dim locked As TimeSpan
                Try
                    store.ReadLong(
                        Function(index)
                            ' 版は書き込みのロックの中で進むので、読み取りのロックの中で取れば、書く中身と一致する
                            version = store.ContentVersion
                            rootsRevision = _getRootsRevision()
                            ' ルートの情報も、読み取りのロックの中で写す（外で写すと、ロックを待つ間に更新されて、索引の中身と食い違ったスナップショットができる。
                            ' 食い違うと、次の起動で全体を捨てることになる。B-IX-08）。台帳のロックの中では索引に触れないので、この順で取ってよい
                            roots = _copyRoots()
                            IndexSnapshot.WriteTemporary(index, roots, _snapshotPath, _clock.Invoke())
                            Return True
                        End Function)
                    locked = watch.Elapsed
                    IndexSnapshot.Commit(_snapshotPath, keepPreviousGeneration:=Volatile.Read(_mainSnapshotBroken) = 0)
                Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                    _log.Write(LogLevel.Error, "索引のスナップショットを書けなかった: " & _snapshotPath, ex)
                    Return False
                End Try
                Interlocked.Exchange(_savedVersion, version)
                Interlocked.Exchange(_savedRootsRevision, rootsRevision)
                Volatile.Write(_mainSnapshotBroken, 0)
                _log.Write(LogLevel.Info, String.Format(Globalization.CultureInfo.InvariantCulture, "索引のスナップショットを書いた: {0}（全体 {1:F0} ms、うちロックの中 {2:F0} ms）",
                                                        _snapshotPath, watch.Elapsed.TotalMilliseconds, locked.TotalMilliseconds))
                Return True
            End SyncLock
        End Function

        ''' <summary>前に保存した後に索引が変わっていれば、スナップショットを書く（定期の保存・終了時の保存。M1-58）。書いたら True。</summary>
        Public Function SaveIfChanged() As Boolean
            If Not HasUnsavedChanges Then Return False
            Return Save()
        End Function

    End Class

End Namespace
