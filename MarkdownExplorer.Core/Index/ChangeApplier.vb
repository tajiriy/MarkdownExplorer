Imports System.IO
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Rules

Namespace Index

    ''' <summary>新しく索引に入ったフォルダで、配下をスキャンするもの（M1-53）。</summary>
    Public NotInheritable Class FolderToScan

        Friend Sub New(root As IndexRoot, path As String, children As ChildPolicy, rules As RuleSet)
            Me.Root = root
            Me.Path = path
            Me.Children = children
            Me.Rules = rules
        End Sub

        Public ReadOnly Property Root As IndexRoot

        ''' <summary>フォルダのフルパス。</summary>
        Public ReadOnly Property Path As String

        ''' <summary>このフォルダの子の扱い（配下を判定するときの親）。</summary>
        Public ReadOnly Property Children As ChildPolicy

        Public ReadOnly Property Rules As RuleSet

    End Class

    ''' <summary>変更監視の反映の結果（<see cref="ChangeApplier.Apply"/>）。</summary>
    Public NotInheritable Class ChangeApplyResult

        Public Property Added As Integer
        Public Property Updated As Integer

        ''' <summary>削除済みにした項目の数（フォルダの配下を含む）。</summary>
        Public Property Removed As Integer

        ''' <summary>名前を変えた・移した項目の数（フォルダの配下は数えない）。</summary>
        Public Property Moved As Integer

        ''' <summary>新しく入ったフォルダ（配下をスキャンする。M1-53）。</summary>
        Public ReadOnly Property NewFolders As New List(Of FolderToScan)()

        ''' <summary>監視のエラー（そのまま渡す。M1-54）。</summary>
        Public ReadOnly Property Errors As New List(Of PendingChange)()

        ''' <summary>実物を確かめられなかった変更（アクセス拒否・切断など。索引は変えていない。記録済み）。</summary>
        Public ReadOnly Property Unreadable As New List(Of PendingChange)()

        ''' <summary>実物の確かめが時間切れ（止まった場所の項目も含む）で、索引を変えずに見送った変更。呼び出し側は、そのルートの再スキャンを予約して取り直す（B-IX-05）。<see cref="Unreadable"/> にも入っている。</summary>
        Public ReadOnly Property Stalled As New List(Of PendingChange)()

    End Class

    ''' <summary>
    ''' 変更監視のまとめた変更（<see cref="PendingChange"/>）を、実在と属性を確かめてから索引に反映する（04 §4.4、M1-52）。
    '''
    ''' - 実物を確かめる（<see cref="IFileEntryReader"/>）のは、呼び出し側のスレッドで、索引のロックの外。索引を書き換えるのは書き込みのスレッドで、
    '''   終わるまで待つ（次のまとまりが、書き換えた後の索引で判定するため）。
    ''' - 当てる順: 名前の変更（起きた順）→ 消えた項目の削除（まとめて 1 回。フォルダの配下も消える）→ 書き換えと追加（親から先）。
    ''' - 合わせ直し: あれば、項目の隠し・システムの属性を見て、渡された親の子の扱いで判定し直す（まとめる段階では、隠しでないとして判定している）。
    '''   入らないなら消す。フォルダとファイルが入れ替わったら、消して足し直す。大文字小文字だけの違いは名前を書き換える。新しいフォルダは、
    '''   中に降りるものを <see cref="ChangeApplyResult.NewFolders"/> で返す（配下のスキャンは M1-53）。親が索引にない項目は足さない。
    ''' - 名前の変更: 索引の名前の差し替え（<see cref="NameIndex.Move"/>）で済ませる（フォルダの配下はそのまま）。変更前が索引にない・
    '''   変更後の親が索引にないなら、両方を合わせ直す。変更後に別の項目があれば先に消す。差し替えられない（新しい親が後の番号）なら、消して足し直す。
    ''' - 書き換えた項目（足した・消した・書き換えた・名前を変えた）のパスを、<see cref="IndexStore.Journal"/> に記録する（スキャンが、遅れて
    '''   届いた列挙の結果で巻き戻さないように。M1-46）。フォルダの削除・名前の変更では、スキャン中なら配下の項目も記録する。
    ''' - 実物を確かめられない（アクセス拒否・切断など）変更は、索引を変えずに記録して <see cref="ChangeApplyResult.Unreadable"/> で返す。
    ''' - 実物の確かめは時間を区切る（止まった NAS で、ほかのルートの反映と終了が待たされないように。M2-00d）。時間内に返らなければ、確かめられない
    '''   ものとして扱い、その読み取りが裏で返るまでは、同じボリューム（ドライブ・共有）の項目を読みに行かない（次のまとまりでも。止まった場所で
    '''   待ちとスレッドを重ねない）。待っている間も終了の取り消しを見る。
    ''' </summary>
    Public NotInheritable Class ChangeApplier

        ''' <summary>実物の確かめを待つ上限の既定（接続の確認と同じ 5 秒）。</summary>
        Public Shared ReadOnly DefaultReadTimeout As TimeSpan = TimeSpan.FromSeconds(5)

        Private ReadOnly _store As IndexStore
        Private ReadOnly _reader As IFileEntryReader
        Private ReadOnly _log As ILog
        Private ReadOnly _readTimeout As TimeSpan

        ''' <summary>時間内に返らなかった読み取り（ボリューム → その読み取り）。返るまでは、そのボリュームの項目を読みに行かない。</summary>
        Private ReadOnly _stalledReads As New Concurrent.ConcurrentDictionary(Of String, Task)(StringComparer.OrdinalIgnoreCase)

        Public Sub New(store As IndexStore, reader As IFileEntryReader, Optional log As ILog = Nothing, Optional readTimeout As TimeSpan? = Nothing)
            If store Is Nothing Then Throw New ArgumentNullException(NameOf(store))
            If reader Is Nothing Then Throw New ArgumentNullException(NameOf(reader))
            _store = store
            _reader = reader
            _log = If(log, DirectCast(NullLog.Instance, ILog))
            _readTimeout = If(readTimeout, DefaultReadTimeout)
        End Sub

        ''' <summary>実物を確かめた結果。</summary>
        Private Enum ProbeState
            Missing
            Exists
            Unknown
            ''' <summary>時間切れ（応答がない）で確かめられなかった。</summary>
            Stalled
        End Enum

        Private NotInheritable Class Probe

            Public Sub New(state As ProbeState, entry As FileEntry)
                Me.State = state
                Me.Entry = entry
            End Sub

            Public ReadOnly Property State As ProbeState
            Public ReadOnly Property Entry As FileEntry

        End Class

        ''' <summary>changes（<see cref="ChangeBatcher"/> が渡した順）を反映する。UI スレッドでは呼ばない。</summary>
        Public Function Apply(changes As IReadOnlyList(Of PendingChange), Optional cancellationToken As CancellationToken = Nothing) As ChangeApplyResult
            If changes Is Nothing Then Throw New ArgumentNullException(NameOf(changes))
            Dim result As New ChangeApplyResult()
            ' 実物を先に確かめる（索引のロックの外で）
            Dim probes As New Dictionary(Of String, Probe)(StringComparer.OrdinalIgnoreCase)
            ' このまとまりで、確かめが時間内に返らなかったボリューム（ドライブ・共有）
            Dim stalled As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            Dim work As New List(Of PendingChange)()
            For Each change As PendingChange In changes
                cancellationToken.ThrowIfCancellationRequested()
                Select Case change.Action
                    Case ChangeAction.WatchError
                        result.Errors.Add(change)
                        Continue For
                    Case ChangeAction.Rename
                        ProbeInto(probes, change.OldPath, stalled, cancellationToken)
                End Select
                ProbeInto(probes, change.Path, stalled, cancellationToken)
                work.Add(change)
            Next
            If work.Count = 0 Then Return result
            _store.Submit(Sub(index) ApplyCore(index, work, probes, result), cancellationToken).GetAwaiter().GetResult()
            Return result
        End Function

        Private Sub ProbeInto(probes As Dictionary(Of String, Probe), path As String, stalled As HashSet(Of String), cancellationToken As CancellationToken)
            If probes.ContainsKey(path) Then Return
            Dim volume As String = VolumeOf(path)
            If volume IsNot Nothing Then
                ' 前のまとまりで止まった読み取りが、まだ返っていなければ読みに行かない
                Dim pending As Task = Nothing
                If _stalledReads.TryGetValue(volume, pending) AndAlso Not pending.IsCompleted Then stalled.Add(volume)
                If stalled.Contains(volume) Then
                    probes.Add(path, New Probe(ProbeState.Stalled, Nothing))
                    Return
                End If
            End If
            Dim probe As Probe
            Try
                ' 別のスレッドで読み、時間を区切って待つ（終了の取り消しも見る。返らなければ、裏で終わるのを待たずに先へ進む。後から失敗しても、
                ' その例外は見たことにする）
                Dim read As Task(Of FileEntry) = Task.Run(Function() _reader.GetEntry(path))
                If Task.WaitAny(New Task() {read}, CInt(Math.Min(Integer.MaxValue, _readTimeout.TotalMilliseconds)), cancellationToken) <> 0 Then
                    read.ContinueWith(Function(done) done.Exception, TaskContinuationOptions.OnlyOnFaulted)
                    _log.Write(LogLevel.Info, "変更のあった項目の確かめが応答しないので、索引を変えなかった（同じ場所のほかの変更も、返るまで見送る）: " & path)
                    If volume IsNot Nothing Then
                        stalled.Add(volume)
                        _stalledReads(volume) = read
                    End If
                    probes.Add(path, New Probe(ProbeState.Stalled, Nothing))
                    Return
                End If
                probe = New Probe(ProbeState.Exists, read.GetAwaiter().GetResult())
            Catch ex As FileNotFoundException
                probe = New Probe(ProbeState.Missing, Nothing)
            Catch ex As DirectoryNotFoundException
                probe = New Probe(ProbeState.Missing, Nothing)
            Catch ex As Exception When TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is ArgumentException
                ' アクセス拒否・切断・使えない文字のパスなど（1 件のためにまとまり全体を失敗させない）
                ' 数が多くなりやすいので、スタックトレースを付けずに 1 行で記録する（04 §12）
                _log.Write(LogLevel.Info, "変更のあった項目を確かめられないので、索引を変えなかった: " & path & "（" & ErrorReport.Brief(ex) & "）")
                probe = New Probe(ProbeState.Unknown, Nothing)
            End Try
            probes.Add(path, probe)
        End Sub

        ''' <summary>ドライブの直下（<c>C:\</c>）か共有（<c>\\server\share</c>）。分からなければ Nothing。</summary>
        Private Shared Function VolumeOf(path As String) As String
            Try
                Dim root As String = IO.Path.GetPathRoot(path)
                Return If(String.IsNullOrEmpty(root), Nothing, root)
            Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is NotSupportedException
                ' 使えない形のパス（1 件のために、まとまり全体を失敗させない）
                Return Nothing
            End Try
        End Function

        ''' <summary>書き込みのスレッドで、索引を書き換える。</summary>
        Private Sub ApplyCore(index As NameIndex, work As List(Of PendingChange), probes As Dictionary(Of String, Probe), result As ChangeApplyResult)
            Dim context As New ApplyContext(Me, index, probes, result)
            For Each change As PendingChange In work
                If change.Action = ChangeAction.Rename Then context.ApplyRename(change)
            Next
            ' 合わせ直し: 先に、消すものと足すものを決める
            Dim deletions As New List(Of Integer)()
            Dim additions As New List(Of Tuple(Of PendingChange, FileEntry, RuleDecision))()
            For Each change As PendingChange In work
                If change.Action = ChangeAction.Refresh Then context.Plan(change, change.Path, deletions, additions)
            Next
            context.Delete(deletions)
            ' 親から先に足す（同じまとまりで、フォルダとその中の項目が同時にできたとき）
            For Each addition As Tuple(Of PendingChange, FileEntry, RuleDecision) In additions.OrderBy(Function(item) Depth(item.Item1.Path))
                context.Add(addition.Item1, addition.Item1.Path, addition.Item2, addition.Item3)
            Next
        End Sub

        Private Shared Function Depth(path As String) As Integer
            Dim count As Integer = 0
            For Each c As Char In path
                If c = "\"c Then count += 1
            Next
            Return count
        End Function

        ''' <summary>1 回の反映の中の状態（書き込みのスレッドだけが使う）。</summary>
        Private NotInheritable Class ApplyContext

            Private ReadOnly _owner As ChangeApplier
            Private ReadOnly _index As NameIndex
            Private ReadOnly _probes As Dictionary(Of String, Probe)
            Private ReadOnly _result As ChangeApplyResult
            Private ReadOnly _journal As ChangeJournal
            Private ReadOnly _rootIds As New Dictionary(Of IndexRoot, Integer)()

            Public Sub New(owner As ChangeApplier, index As NameIndex, probes As Dictionary(Of String, Probe), result As ChangeApplyResult)
                _owner = owner
                _index = index
                _probes = probes
                _result = result
                _journal = owner._store.Journal
            End Sub

            ''' <summary>ルートのエントリの番号（索引になければ -1。まだスキャンしていないルート）。</summary>
            Private Function RootEntryOf(root As IndexRoot) As Integer
                Dim entry As Integer
                If Not _rootIds.TryGetValue(root, entry) Then
                    entry = _index.FindPath(RootPath.Normalize(root.Path))
                    If entry >= 0 AndAlso _index.GetParent(entry) <> -1 Then entry = -1
                    _rootIds.Add(root, entry)
                End If
                Return entry
            End Function

            ''' <summary>名前の変更を当てる。差し替えられなければ、変更前と変更後を合わせ直す（すぐに当てる。後の名前の変更が、これに続くことがあるため）。</summary>
            Public Sub ApplyRename(change As PendingChange)
                If RootEntryOf(change.Root) < 0 Then Return
                Dim item As Integer = _index.FindPath(change.OldPath)
                Dim newParent As Integer = _index.FindPath(FolderPath.GetParent(change.Path))
                If item < 0 OrElse newParent < 0 OrElse Not _index.IsDirectory(newParent) Then
                    ' 変更前は、なければ消すだけ（親の子の扱いは変更後のもの。変更前に新しくできた項目は、その項目の合わせ直しで届く）
                    RemoveIfMissing(change.OldPath)
                    RefreshNow(change, change.Path)
                    Return
                End If
                Dim newName As String = FolderPath.GetName(change.Path)
                ' 項目の隠し・システムは索引のフラグで判定し直す（名前の変更では属性は変わらない）
                Dim flags As EntryFlags = _index.GetFlags(item)
                Dim hidden As Boolean = (flags And (EntryFlags.Hidden Or EntryFlags.System)) <> 0 AndAlso Not change.Root.IncludeHidden
                If Not change.Rules.Evaluate(change.ParentPolicy, change.Path, newName, hidden).Included Then
                    Delete(New List(Of Integer) From {item})
                    Return
                End If
                ' 変更後に別の項目があれば、置き換えられたので消す
                Dim existing As Integer = _index.Find(newParent, newName)
                If existing >= 0 AndAlso existing <> item Then Delete(New List(Of Integer) From {existing})
                Dim oldPaths As List(Of String) = PathsOf(item)
                Dim moved As Boolean
                Try
                    ' フォルダのパスのキャッシュの作り直しは、まとまりの終わりに 1 回だけ（IndexStore が済ませる）
                    moved = _index.Move(item, newParent, newName, deferFolderPaths:=True)
                Catch ex As ArgumentException
                    ' 移した後のパスが長すぎる。索引には置けないので消す
                    _owner._log.Write(LogLevel.Warning, "名前を変えた項目を索引に置けないので消した: " & change.Path, ex)
                    Delete(New List(Of Integer) From {item})
                    Return
                End Try
                If Not moved Then
                    ' 新しい親が後の番号（後からできたフォルダへの移動）。消して足し直し、フォルダなら配下をスキャンする
                    Delete(New List(Of Integer) From {item})
                    RefreshNow(change, change.Path)
                    Return
                End If
                _result.Moved += 1
                For Each path As String In oldPaths
                    _journal.Touch(path)
                Next
                For Each path As String In PathsOf(item)
                    _journal.Touch(path)
                Next
            End Sub

            ''' <summary>path が実物になく、索引にあれば消す。</summary>
            Private Sub RemoveIfMissing(path As String)
                Dim probe As Probe = Nothing
                If Not _probes.TryGetValue(path, probe) OrElse probe.State <> ProbeState.Missing Then Return
                Dim item As Integer = _index.FindPath(path)
                If item >= 0 Then Delete(New List(Of Integer) From {item})
            End Sub

            ''' <summary>path を合わせ直す（すぐに当てる）。</summary>
            Private Sub RefreshNow(change As PendingChange, path As String)
                Dim deletions As New List(Of Integer)()
                Dim additions As New List(Of Tuple(Of PendingChange, FileEntry, RuleDecision))()
                Plan(change, path, deletions, additions)
                Delete(deletions)
                For Each addition As Tuple(Of PendingChange, FileEntry, RuleDecision) In additions
                    Add(addition.Item1, path, addition.Item2, addition.Item3)
                Next
            End Sub

            ''' <summary>確かめられなかった変更を、索引を変えずに見送る（時間切れなら、再スキャンで取り直す印も付ける）。</summary>
            Private Sub Defer(change As PendingChange, probe As Probe)
                _result.Unreadable.Add(change)
                If probe.State = ProbeState.Stalled Then _result.Stalled.Add(change)
            End Sub

            ''' <summary>
            ''' path の合わせ直しを決める。書き換え（属性・サイズ・更新日時、大文字小文字）はここで当て、消すものと足すものは渡されたリストに入れる。
            ''' </summary>
            Public Sub Plan(change As PendingChange, path As String, deletions As List(Of Integer), additions As List(Of Tuple(Of PendingChange, FileEntry, RuleDecision)))
                If RootEntryOf(change.Root) < 0 Then Return
                Dim probe As Probe = Nothing
                If Not _probes.TryGetValue(path, probe) Then Return
                Dim item As Integer = _index.FindPath(path)
                ' ルートそのものは消さない（ないなら未接続として扱う。02 §2.7。M1-54・M1-56）
                If item >= 0 AndAlso _index.GetParent(item) = -1 Then
                    If probe.State <> ProbeState.Exists Then Defer(change, probe)
                    Return
                End If
                Select Case probe.State
                    Case ProbeState.Unknown, ProbeState.Stalled
                        Defer(change, probe)
                        Return
                    Case ProbeState.Missing
                        If item >= 0 Then deletions.Add(item)
                        Return
                End Select
                Dim entry As FileEntry = probe.Entry
                Dim hidden As Boolean = (entry.IsHidden OrElse entry.IsSystem) AndAlso Not change.Root.IncludeHidden
                Dim decision As RuleDecision = change.Rules.Evaluate(change.ParentPolicy, path, entry.Name, hidden)
                If Not decision.Included Then
                    ' 入らなくなった（隠しになった・除外の名前になったなど）
                    If item >= 0 Then deletions.Add(item)
                    Return
                End If
                If item >= 0 AndAlso _index.IsDirectory(item) <> entry.IsDirectory Then
                    ' フォルダとファイルが入れ替わった。消して足し直す
                    deletions.Add(item)
                    additions.Add(Tuple.Create(change, entry, decision))
                    Return
                End If
                If item < 0 Then
                    additions.Add(Tuple.Create(change, entry, decision))
                    Return
                End If
                Dim changed As Boolean = False
                If Not String.Equals(_index.GetName(item), entry.Name, StringComparison.Ordinal) Then
                    If _index.ChangeCase(item, entry.Name) Then
                        changed = True
                    Else
                        ' 検索用の名前の長さが変わる大文字小文字の変更（まれ）。消して足し直す
                        deletions.Add(item)
                        additions.Add(Tuple.Create(change, entry, decision))
                        Return
                    End If
                End If
                If _index.Update(item, RootScanner.FlagsOf(entry), entry.Size, RootScanner.FileTimeOf(entry.LastWriteTimeUtc)) Then changed = True
                If changed Then
                    _result.Updated += 1
                    _journal.Touch(path)
                End If
            End Sub

            ''' <summary>まとめて消す（フォルダの配下も）。スキャン中なら、配下を含めたパスを記録する。</summary>
            Public Sub Delete(items As List(Of Integer))
                If items.Count = 0 Then Return
                Dim paths As New List(Of String)()
                If _journal.IsRecording Then
                    ' 親は子より前なので、番号の小さい順に見れば、配下として数えた項目を重ねて数えない
                    Dim covered As New HashSet(Of Integer)()
                    For Each item As Integer In items.Distinct().OrderBy(Function(value) value)
                        If _index.IsDeleted(item) OrElse covered.Contains(item) Then Continue For
                        covered.Add(item)
                        paths.Add(_index.GetFullPath(item))
                        If _index.IsDirectory(item) Then
                            For Each descendant As Integer In _index.GetDescendants(item)
                                If covered.Add(descendant) Then paths.Add(_index.GetFullPath(descendant))
                            Next
                        End If
                    Next
                Else
                    For Each item As Integer In items
                        If Not _index.IsDeleted(item) Then paths.Add(_index.GetFullPath(item))
                    Next
                End If
                _result.Removed += _index.Delete(items)
                For Each path As String In paths
                    _journal.Touch(path)
                Next
            End Sub

            ''' <summary>足す。親が索引にない（まだできていない・除外されている）なら足さない。</summary>
            Public Sub Add(change As PendingChange, path As String, entry As FileEntry, decision As RuleDecision)
                Dim rootEntry As Integer = RootEntryOf(change.Root)
                If rootEntry < 0 Then Return
                Dim parent As Integer = _index.FindPath(FolderPath.GetParent(path))
                If parent < 0 OrElse Not _index.IsDirectory(parent) Then
                    _owner._log.Write(LogLevel.Debug, "親が索引にないので、変更のあった項目を足さなかった: " & path)
                    Return
                End If
                Dim flags As EntryFlags = RootScanner.FlagsOf(entry)
                Dim existing As Integer = _index.Find(parent, entry.Name)
                Try
                    If existing >= 0 Then
                        ' 同じまとまりの名前の変更で、もう入っている
                        If _index.IsDirectory(existing) = entry.IsDirectory AndAlso _index.Update(existing, flags, entry.Size, RootScanner.FileTimeOf(entry.LastWriteTimeUtc)) Then
                            _result.Updated += 1
                            _journal.Touch(path)
                        End If
                        Return
                    End If
                    _index.Add(parent, entry.Name, flags, _index.GetRootId(rootEntry), entry.Size, RootScanner.FileTimeOf(entry.LastWriteTimeUtc))
                Catch ex As ArgumentException
                    ' 名前・パスが長すぎるなど（スキャンと同じく、記録して飛ばす）
                    _owner._log.Write(LogLevel.Warning, "変更のあった項目を索引に入れられないので飛ばした: " & path, ex)
                    Return
                End Try
                _result.Added += 1
                _journal.Touch(path)
                If entry.IsDirectory AndAlso Not entry.IsReparsePoint AndAlso decision.Descend Then
                    _result.NewFolders.Add(New FolderToScan(change.Root, path, decision.Children, change.Rules))
                End If
            End Sub

            ''' <summary>項目のパス（スキャン中なら、フォルダの配下も）。</summary>
            Private Function PathsOf(item As Integer) As List(Of String)
                Dim paths As New List(Of String) From {_index.GetFullPath(item)}
                If _journal.IsRecording AndAlso _index.IsDirectory(item) Then
                    For Each descendant As Integer In _index.GetDescendants(item)
                        paths.Add(_index.GetFullPath(descendant))
                    Next
                End If
                Return paths
            End Function

        End Class

    End Class

End Namespace
