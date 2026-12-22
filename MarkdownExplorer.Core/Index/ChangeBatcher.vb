Imports System.Collections.Concurrent
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Rules

Namespace Index

    ''' <summary>
    ''' 変更監視のイベントを 200ms ごとにまとめ、除外ルールに該当するものを捨てて、反映する側に渡す（04 §4.4、M1-51a）。
    '''
    ''' - まとめ方: 監視ごとに、知らされた順に処理する。作成・変更・削除は「パスを実物に合わせ直す」1 件にまとめ（反映する側が実在を確かめるので、
    '''   種類は要らない）、名前の変更は起きた順に残す。名前の変更より前に知らされた合わせ直しのパスは、変更後のパスに付け替える
    '''   （反映する側は、名前の変更を先に当てるため）。
    ''' - 絞り方: ルートから順に <see cref="RuleSet.Evaluate"/> をつないで判定する。途中のフォルダの隠し・システムの属性は、ディスクではなく
    '''   索引から引く（I/O をしない）。索引は、このまとまりを当てる前の状態なので、それまでに残した名前の変更を逆にたどって、索引の中の名前に
    '''   戻してから引く。途中のフォルダが索引にない（除外されている・まだ索引に入っていない）なら捨てる（新しいフォルダは、その作成を受けて配下を
    '''   スキャンするので、取りこぼさない。M1-53）。項目そのものは属性を見ずに隠しでないとして判定する（隠しは除外を増やすだけなので、
    '''   ここで捨てるものは、隠しでも捨ててよい。属性は反映する側が確かめて判定し直す）。
    ''' - 内側のルート（サブルート）の範囲の変更は、外側の監視からのものを捨てる（内側の監視が受け持つ。内側が監視しない設定でも、外側では扱わない）。
    ''' - 名前の変更は、その時点の名前で、変更前と変更後の判定が同じときだけ名前の変更として残す。違えば（除外の範囲への出入り、階層制限の違いなど）、
    '''   索引に入りうる側だけを合わせ直しにする。
    ''' - エラーは、まとまりごと・監視ごとに 1 件にまとめる（最初のもの）。登録していない監視（破棄した監視）の変更は、エラーも含めて捨てる
    '''   （監視を始めてから登録するまでに届いたものは、監視が動いていれば次のまとまりまで待つ）。
    ''' - まとまりの処理か handler が失敗したら、記録して、関係するルートのエラー（<see cref="ChangeAction.WatchError"/>）を handler に渡し直す
    '''   （取りこぼしたので、再スキャンで取り直す。M1-54）。
    ''' - handler は、この専用のスレッドから呼ばれる。UI スレッドを同期で待たない（<see cref="Dispose"/> は handler が終わるのを待つので、
    '''   UI スレッドから破棄すると止まる）。
    ''' </summary>
    Public NotInheritable Class ChangeBatcher
        Implements IDisposable

        ''' <summary>まとめる間隔（04 §4.4）。</summary>
        Public Shared ReadOnly DefaultInterval As TimeSpan = TimeSpan.FromMilliseconds(200)

        ''' <summary>ルートの並びと除外ルール（設定を変えたら丸ごと差し替える）。</summary>
        Private NotInheritable Class Configuration

            Public Sub New(layout As RootLayout, rules As RuleSet)
                Me.Layout = layout
                Me.Rules = rules
            End Sub

            Public ReadOnly Property Layout As RootLayout
            Public ReadOnly Property Rules As RuleSet

        End Class

        Private ReadOnly _queue As FileChangeQueue
        Private ReadOnly _indexedFolder As Func(Of String, EntryFlags?)
        Private ReadOnly _handler As Action(Of IReadOnlyList(Of PendingChange))
        Private ReadOnly _interval As TimeSpan
        Private ReadOnly _log As ILog
        ' 監視 → 受け持つルートのパス（そろえた形）
        Private ReadOnly _watchers As New ConcurrentDictionary(Of IFileWatcher, String)()
        Private ReadOnly _stopping As New ManualResetEventSlim(False)
        Private _config As Configuration
        Private _thread As Thread
        Private _disposed As Integer
        ' 登録の前に届いた変更（監視を始めてから Register するまでの間）。次のまとまりへ 1 回だけ持ち越す（まとめるスレッドだけが使う）
        Private _carried As New List(Of FileChange)()

        ''' <summary>
        ''' indexedFolder は、索引にあるフォルダのフラグを返す（なければ Nothing。パスは通常の形のフルパス）。まとまりごとに、途中のフォルダ 1 つに
        ''' つき 1 回（名前の変更があれば、その後でもう 1 回）呼ぶ。handler は、まとめた反映を受け取る（空のまとまりでは呼ばない）。
        ''' </summary>
        Public Sub New(queue As FileChangeQueue, layout As RootLayout, rules As RuleSet, indexedFolder As Func(Of String, EntryFlags?),
                       handler As Action(Of IReadOnlyList(Of PendingChange)), Optional interval As TimeSpan? = Nothing, Optional log As ILog = Nothing)
            If queue Is Nothing Then Throw New ArgumentNullException(NameOf(queue))
            If indexedFolder Is Nothing Then Throw New ArgumentNullException(NameOf(indexedFolder))
            If handler Is Nothing Then Throw New ArgumentNullException(NameOf(handler))
            _queue = queue
            _indexedFolder = indexedFolder
            _handler = handler
            _interval = If(interval, DefaultInterval)
            _log = If(log, DirectCast(NullLog.Instance, ILog))
            Configure(layout, rules)
        End Sub

        ''' <summary>ルートの並びと除外ルールを差し替える（設定を変えたとき。次のまとまりから効く）。</summary>
        Public Sub Configure(layout As RootLayout, rules As RuleSet)
            If layout Is Nothing Then Throw New ArgumentNullException(NameOf(layout))
            If rules Is Nothing Then Throw New ArgumentNullException(NameOf(rules))
            Volatile.Write(_config, New Configuration(layout, rules))
        End Sub

        ''' <summary>
        ''' watcher の変更を、root（パスで突き合わせる）の変更として扱う。監視を始めたらすぐに登録する（登録の前に届いた変更は、監視が動いていれば
        ''' 次のまとまりまで待ち、それでも登録されなければ捨てる）。
        ''' </summary>
        Public Sub Register(watcher As IFileWatcher, root As IndexRoot)
            If watcher Is Nothing Then Throw New ArgumentNullException(NameOf(watcher))
            If root Is Nothing Then Throw New ArgumentNullException(NameOf(root))
            Dim path As String = RootPath.Normalize(root.Path)
            If path Is Nothing Then Throw New ArgumentException("ルートにできるパスではありません: " & root.Path, NameOf(root))
            _watchers(watcher) = path
        End Sub

        ''' <summary>アプリ内のファイル操作の変更の出どころ（ルートごとに 1 つ。監視ではないので止まらず、破棄しても何もしない。M3-18）。</summary>
        Private NotInheritable Class OperationSource
            Implements IFileWatcher

            Public Sub New(path As String)
                Me.Path = path
            End Sub

            Public ReadOnly Property Path As String Implements IFileWatcher.Path

            Public ReadOnly Property IsActive As Boolean Implements IFileWatcher.IsActive
                Get
                    Return True
                End Get
            End Property

            Public Sub Dispose() Implements IDisposable.Dispose
            End Sub

        End Class

        ''' <summary>
        ''' source が、アプリ内のファイル操作の変更の出どころか（<see cref="PostOperation"/>）。その取りこぼし（キューのあふれ・反映の失敗）のエラーは、
        ''' 監視を作り直さず、そのルートを再スキャンして取り直す（監視しないルートでも。M3-18）。
        ''' </summary>
        Public Shared Function IsOperationSource(source As IFileWatcher) As Boolean
            Return TypeOf source Is OperationSource
        End Function

        ''' <summary>ルートのパス → アプリ内のファイル操作の変更の出どころ。</summary>
        Private ReadOnly _operationSources As New ConcurrentDictionary(Of String, OperationSource)(StringComparer.OrdinalIgnoreCase)

        ''' <summary>
        ''' アプリ内のファイル操作の変更を、変更監視の変更と同じく、次のまとまりで同じ規則で絞って反映する（02 §2.5 の表の「アプリ内のファイル操作」。
        ''' M3-18）。path を受け持つルート（いちばん内側）の変更として扱う（そのルートの変更監視が OFF でも）。名前の変更（oldPath → path）で、変更前と
        ''' 変更後を受け持つルートが違えば、変更前の合わせ直し（消える）と変更後の合わせ直し（現れる）にする。どのルートにも入らないパスは捨てる。
        ''' 監視の変更と重なっても、反映する側が実物を確かめるので、同じ結果になる。
        ''' </summary>
        Public Sub PostOperation(kind As FileChangeKind, path As String, Optional oldPath As String = Nothing)
            If path Is Nothing Then Throw New ArgumentNullException(NameOf(path))
            If kind = FileChangeKind.Error Then Throw New ArgumentException("エラーは知らせられません。", NameOf(kind))
            Dim layout As RootLayout = Volatile.Read(_config).Layout
            Dim root As IndexRoot = layout.OwnerOf(path)
            If kind = FileChangeKind.Renamed Then
                If oldPath Is Nothing Then Throw New ArgumentNullException(NameOf(oldPath))
                If layout.OwnerOf(oldPath) IsNot root Then
                    PostOperation(FileChangeKind.Deleted, oldPath)
                    PostOperation(FileChangeKind.Created, path)
                    Return
                End If
            End If
            If root Is Nothing Then Return
            Dim rootPath As String = layout.PathOf(root)
            Dim source As OperationSource = _operationSources.GetOrAdd(rootPath, Function(key) New OperationSource(key))
            _watchers(source) = rootPath
            _queue.Post(New FileChange(source, kind, path, If(kind = FileChangeKind.Renamed, oldPath, Nothing)))
        End Sub

        ''' <summary>watcher の変更を、これ以降は捨てる（監視を破棄する前に呼ぶ）。</summary>
        Public Sub Unregister(watcher As IFileWatcher)
            If watcher Is Nothing Then Throw New ArgumentNullException(NameOf(watcher))
            Dim removed As String = Nothing
            _watchers.TryRemove(watcher, removed)
        End Sub

        ''' <summary>まとめる専用のスレッドを始める。</summary>
        Public Sub Start()
            If Volatile.Read(_disposed) <> 0 Then Throw New ObjectDisposedException(NameOf(ChangeBatcher))
            If _thread IsNot Nothing Then Throw New InvalidOperationException("すでに始めています。")
            _thread = New Thread(AddressOf Run) With {.IsBackground = True, .Name = "MarkdownExplorer.ChangeBatcher"}
            _thread.Start()
        End Sub

        ''' <summary>
        ''' 専用のスレッドを止め、終わるのを待つ（handler の中から呼んだときは待たない）。たまっている変更は渡さない。
        ''' handler が終わるまで返らないので、handler が UI スレッドを同期で待つなら、UI スレッドから呼ばない。
        ''' </summary>
        Public Sub Dispose() Implements IDisposable.Dispose
            If Interlocked.Exchange(_disposed, 1) <> 0 Then Return
            _stopping.Set()
            Dim running As Thread = _thread
            If running Is Thread.CurrentThread Then Return
            If running IsNot Nothing Then running.Join()
            _stopping.Dispose()
        End Sub

        Private Sub Run()
            While Not _stopping.Wait(_interval)
                Dim changes As List(Of FileChange) = _queue.TakeAll()
                If changes.Count = 0 AndAlso _carried.Count = 0 Then Continue While
                Try
                    Dim batch As List(Of PendingChange) = Build(changes)
                    If batch.Count > 0 AndAlso Not _stopping.IsSet Then _handler.Invoke(batch)
                Catch ex As Exception
                    ' 想定していない失敗（索引が使えない・反映の不具合など）。このまとまりは取りこぼすので、関係するルートを再スキャンに回す
                    _log.Write(LogLevel.Error, "変更監視のまとまりを反映できなかったので、関係するルートを再スキャンに回す", ex)
                    ReportLost(changes, ex)
                End Try
            End While
        End Sub

        ''' <summary>取りこぼしたまとまりに関係するルートのエラーを、handler に渡し直す。</summary>
        Private Sub ReportLost(changes As List(Of FileChange), failure As Exception)
            Try
                Dim config As Configuration = Volatile.Read(_config)
                Dim errors As New List(Of PendingChange)()
                Dim seen As New HashSet(Of IFileWatcher)()
                For Each change As FileChange In changes
                    If Not seen.Add(change.Source) Then Continue For
                    Dim root As IndexRoot = Nothing
                    Dim rootPath As String = Nothing
                    If RootOf(change.Source, config, root, rootPath) Then
                        errors.Add(New PendingChange(root, change.Source, ChangeAction.WatchError, rootPath, Nothing, Nothing, failure, config.Rules))
                    End If
                Next
                If errors.Count > 0 AndAlso Not _stopping.IsSet Then _handler.Invoke(errors)
            Catch ex As Exception
                _log.Write(LogLevel.Error, "取りこぼしたまとまりのルートを、再スキャンに回せなかった", ex)
            End Try
        End Sub

        ''' <summary>たまっている変更を取り出し、まとめて絞る（テストから呼ぶ）。</summary>
        Friend Function ProcessPending() As List(Of PendingChange)
            Return Build(_queue.TakeAll())
        End Function

        ''' <summary>取り出した変更を、監視ごとにまとめて絞る。</summary>
        Private Function Build(changes As List(Of FileChange)) As List(Of PendingChange)
            Dim result As New List(Of PendingChange)()
            ' 前のまとまりから持ち越した変更（先に届いたので前に置く）
            Dim carried As New HashSet(Of FileChange)(_carried)
            If _carried.Count > 0 Then
                changes.InsertRange(0, _carried)
                _carried = New List(Of FileChange)()
            End If
            If changes.Count = 0 Then Return result
            Dim config As Configuration = Volatile.Read(_config)
            ' 監視ごとに分ける（知らされた順を保つ）
            Dim groups As New List(Of List(Of FileChange))()
            Dim bySource As New Dictionary(Of IFileWatcher, List(Of FileChange))()
            For Each change As FileChange In changes
                Dim group As List(Of FileChange) = Nothing
                If Not bySource.TryGetValue(change.Source, group) Then
                    group = New List(Of FileChange)()
                    bySource.Add(change.Source, group)
                    groups.Add(group)
                End If
                group.Add(change)
            Next
            For Each group As List(Of FileChange) In groups
                Dim root As IndexRoot = Nothing
                Dim rootPath As String = Nothing
                Dim source As IFileWatcher = group(0).Source
                If RootOf(source, config, root, rootPath) Then
                    Resolve(group, root, rootPath, config, result)
                ElseIf Not _watchers.ContainsKey(source) AndAlso source.IsActive Then
                    ' まだ登録されていない（監視を始めた直後）。持ち越していないものだけを、次のまとまりへ持ち越す
                    _carried.AddRange(group.Where(Function(change) Not carried.Contains(change)))
                End If
            Next
            Return result
        End Function

        ''' <summary>登録した監視が受け持つルート（今の並びの中のもの）。登録していない・並びからなくなった・別のルートの内側に入ったなら False。</summary>
        Private Function RootOf(source As IFileWatcher, config As Configuration, ByRef root As IndexRoot, ByRef rootPath As String) As Boolean
            If Not _watchers.TryGetValue(source, rootPath) Then Return False
            root = config.Layout.OwnerOf(rootPath)
            Return root IsNot Nothing AndAlso String.Equals(config.Layout.PathOf(root), rootPath, StringComparison.OrdinalIgnoreCase)
        End Function

        ''' <summary>1 つの監視のまとまりの中で、名前の変更を 1 件ずつ扱う上限。超えたら、そのルートを再スキャンして取り直す。</summary>
        Friend Const MaxRenamesPerBatch As Integer = 2000

        ''' <summary>1 つの監視の変更を、知らされた順に処理して、反映の形にする。</summary>
        Private Sub Resolve(changes As List(Of FileChange), root As IndexRoot, rootPath As String, config As Configuration, result As List(Of PendingChange))
            Dim source As IFileWatcher = changes(0).Source
            ' 名前の変更が多すぎるまとまりは、1 件ずつ付け替えると処理が件数の 2 乗になる（B-IX-12）。細かく扱わずに、そのルートの再スキャンで取り直す
            Dim renameCount As Integer = 0
            For Each change As FileChange In changes
                If change.Kind = FileChangeKind.Renamed Then renameCount += 1
            Next
            If renameCount > MaxRenamesPerBatch Then
                _log.Write(LogLevel.Info, String.Format(Globalization.CultureInfo.InvariantCulture, "名前の変更が {0} 件と多いので、細かく反映せずに再スキャンで取り直す: {1}", renameCount, rootPath))
                result.Add(New PendingChange(root, source, ChangeAction.WatchError, rootPath, Nothing, Nothing,
                                             New InvalidOperationException("名前の変更が多すぎるので、再スキャンで取り直します。"), config.Rules))
                Return
            End If
            Dim state As New ResolveState(Me, root, rootPath, config)
            Dim renames As New List(Of PendingChange)()
            Dim dirty As New List(Of String)()
            Dim dirtySet As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            Dim firstError As FileChange = Nothing
            For Each change As FileChange In changes
                Select Case change.Kind
                    Case FileChangeKind.Error
                        If firstError Is Nothing Then firstError = change
                    Case FileChangeKind.Renamed
                        ' 付け替えと逆たどりで前方の一致を使うので、形をそろえる
                        Dim oldPath As String = FolderPath.Normalize(change.OldPath)
                        Dim newPath As String = FolderPath.Normalize(change.Path)
                        If oldPath Is Nothing OrElse newPath Is Nothing Then
                            MarkDirty(dirty, dirtySet, change.Path)
                            Continue For
                        End If
                        ' その時点の名前で判定する（それまでに残した名前の変更は、当てた後として扱う）
                        Dim oldTarget As Target = state.Evaluate(oldPath)
                        Dim newTarget As Target = state.Evaluate(newPath)
                        If oldTarget.Included AndAlso newTarget.Included AndAlso SameDecision(oldTarget.Decision, newTarget.Decision) Then
                            renames.Add(New PendingChange(root, source, ChangeAction.Rename, newPath, oldPath, newTarget.ParentPolicy, Nothing, config.Rules))
                            MoveDirty(dirty, dirtySet, oldPath, newPath)
                            state.AddRename(oldPath, newPath)
                        Else
                            ' 判定が変わった（除外の範囲への出入りなど）。索引に入りうる側だけを合わせ直す（後の名前の変更では、これも付け替える）。
                            ' フォルダが消えた・現れたので、覚えた判定は捨てる
                            If oldTarget.Included Then MarkDirty(dirty, dirtySet, oldPath)
                            If newTarget.Included Then MarkDirty(dirty, dirtySet, newPath)
                            state.Forget()
                        End If
                    Case Else
                        MarkDirty(dirty, dirtySet, change.Path)
                End Select
            Next
            result.AddRange(renames)
            ' 合わせ直しは、名前の変更をすべて当てた後として判定する
            For Each path As String In dirty
                Dim target As Target = state.Evaluate(path)
                If target.Included Then result.Add(New PendingChange(root, source, ChangeAction.Refresh, path, Nothing, target.ParentPolicy, Nothing, config.Rules))
            Next
            If firstError IsNot Nothing Then result.Add(New PendingChange(root, source, ChangeAction.WatchError, rootPath, Nothing, Nothing, firstError.Failure, config.Rules))
        End Sub

        Private Shared Sub MarkDirty(dirty As List(Of String), dirtySet As HashSet(Of String), path As String)
            If dirtySet.Add(path) Then dirty.Add(path)
        End Sub

        ''' <summary>それまでの合わせ直しのうち、変更前のパス（とその配下）のものを、変更後のパスに付け替える（重なったら先のものを残す）。</summary>
        Private Shared Sub MoveDirty(dirty As List(Of String), dirtySet As HashSet(Of String), oldPath As String, newPath As String)
            Dim moved As Boolean = False
            For i As Integer = 0 To dirty.Count - 1
                If RootPath.IsSameOrInside(dirty(i), oldPath) Then
                    dirty(i) = newPath & dirty(i).Substring(oldPath.Length)
                    moved = True
                End If
            Next
            If Not moved Then Return
            Dim unique As List(Of String) = dirty.Distinct(StringComparer.OrdinalIgnoreCase).ToList()
            dirty.Clear()
            dirty.AddRange(unique)
            dirtySet.Clear()
            dirtySet.UnionWith(unique)
        End Sub

        Private Shared Function SameDecision(a As RuleDecision, b As RuleDecision) As Boolean
            Return a.Included = b.Included AndAlso a.Descend = b.Descend AndAlso a.Children.Mode = b.Children.Mode AndAlso a.Children.Remaining = b.Children.Remaining
        End Function

        ''' <summary>項目 1 つの判定（索引に入りうるか、その判定、親の子の扱い）。</summary>
        Private Structure Target
            Public Included As Boolean
            Public Decision As RuleDecision
            Public ParentPolicy As ChildPolicy
        End Structure

        ''' <summary>
        ''' 1 つの監視のまとまりを処理している間の状態。残した名前の変更と、フォルダの子の扱いの覚え（名前の変更を残したら忘れる）を持つ。
        ''' </summary>
        Private NotInheritable Class ResolveState

            Private ReadOnly _owner As ChangeBatcher
            Private ReadOnly _root As IndexRoot
            Private ReadOnly _rootPath As String
            Private ReadOnly _layout As RootLayout
            Private ReadOnly _rules As RuleSet
            Private ReadOnly _renames As New List(Of Tuple(Of String, String))()
            Private ReadOnly _known As New Dictionary(Of String, ChildPolicy?)(StringComparer.OrdinalIgnoreCase)

            Public Sub New(owner As ChangeBatcher, root As IndexRoot, rootPath As String, config As Configuration)
                _owner = owner
                _root = root
                _rootPath = rootPath
                _layout = config.Layout
                _rules = config.Rules
                _known.Add(rootPath, root.TopPolicy())
            End Sub

            ''' <summary>名前の変更を残した（これより後の判定では、当てた後の名前で考える）。</summary>
            Public Sub AddRename(oldPath As String, newPath As String)
                _renames.Add(Tuple.Create(oldPath, newPath))
                Forget()
            End Sub

            ''' <summary>覚えたフォルダの判定を捨てる（フォルダの名前が変わった・消えた・現れたとき）。</summary>
            Public Sub Forget()
                _known.Clear()
                _known.Add(_rootPath, _root.TopPolicy())
            End Sub

            Public Function Evaluate(path As String) As Target
                Dim result As New Target()
                Dim normalized As String = FolderPath.Normalize(path)
                If normalized Is Nothing Then Return result
                ' ルートそのものと、ルートの外・内側のルートの範囲は扱わない
                If String.Equals(normalized, _rootPath, StringComparison.OrdinalIgnoreCase) Then Return result
                If _layout.OwnerOf(normalized) IsNot _root Then Return result
                Dim parentPolicy As ChildPolicy? = ChildrenOf(FolderPath.GetParent(normalized))
                If Not parentPolicy.HasValue Then Return result
                Dim decision As RuleDecision = _rules.Evaluate(parentPolicy.Value, normalized, FolderPath.GetName(normalized), hidden:=False)
                result.Included = decision.Included
                result.Decision = decision
                result.ParentPolicy = parentPolicy.Value
                Return result
            End Function

            ''' <summary>
            ''' フォルダの子の扱いを、ルートから順に判定をつないで求める。途中のフォルダが索引にない・除外されている・中に降りないなら Nothing。
            ''' </summary>
            Private Function ChildrenOf(folder As String) As ChildPolicy?
                ' 覚えている祖先まで上がり（深いパスでも再帰しない）、そこから順に判定する
                Dim pending As New Stack(Of String)()
                Dim current As String = folder
                Dim policy As ChildPolicy? = Nothing
                While True
                    If current Is Nothing Then Return Nothing
                    If _known.TryGetValue(current, policy) Then Exit While
                    pending.Push(current)
                    current = FolderPath.GetParent(current)
                End While
                While pending.Count > 0
                    Dim path As String = pending.Pop()
                    If policy.HasValue Then policy = Decide(policy.Value, path)
                    _known(path) = policy
                End While
                Return policy
            End Function

            Private Function Decide(parent As ChildPolicy, folder As String) As ChildPolicy?
                Dim indexed As String = ToIndexPath(folder)
                If indexed Is Nothing Then Return Nothing
                Dim flags As EntryFlags? = _owner._indexedFolder.Invoke(indexed)
                If Not flags.HasValue Then Return Nothing
                Dim value As EntryFlags = flags.Value
                If (value And EntryFlags.Directory) = 0 OrElse (value And EntryFlags.ReparsePoint) <> 0 Then Return Nothing
                Dim hidden As Boolean = (value And (EntryFlags.Hidden Or EntryFlags.System)) <> 0 AndAlso Not _root.IncludeHidden
                Dim decision As RuleDecision = _rules.Evaluate(parent, folder, FolderPath.GetName(folder), hidden)
                If Not decision.Included OrElse Not decision.Descend Then Return Nothing
                Return decision.Children
            End Function

            ''' <summary>
            ''' 残した名前の変更を当てた後のパスを、索引の中（このまとまりを当てる前）のパスに戻す。名前の変更で空いた名前に、後から別の項目が
            ''' できたもの（索引にはまだない）なら Nothing。
            ''' </summary>
            Private Function ToIndexPath(path As String) As String
                Dim current As String = path
                For i As Integer = _renames.Count - 1 To 0 Step -1
                    Dim oldPath As String = _renames(i).Item1
                    Dim newPath As String = _renames(i).Item2
                    If RootPath.IsSameOrInside(current, newPath) Then
                        current = oldPath & current.Substring(newPath.Length)
                    ElseIf RootPath.IsSameOrInside(current, oldPath) Then
                        Return Nothing
                    End If
                Next
                Return current
            End Function

        End Class

    End Class

End Namespace
