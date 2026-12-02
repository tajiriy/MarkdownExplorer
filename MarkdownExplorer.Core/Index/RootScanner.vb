Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Rules

Namespace Index

    ''' <summary>ルート 1 つのスキャンの結果（M1-43）。</summary>
    Public NotInheritable Class RootScanResult

        Friend Sub New(rootAvailable As Boolean, rootError As Exception, entryCount As Integer, folderCount As Integer, skippedFolders As Integer, batchError As Exception, duration As TimeSpan)
            Me.RootAvailable = rootAvailable
            Me.RootError = rootError
            Me.EntryCount = entryCount
            Me.FolderCount = folderCount
            Me.SkippedFolders = skippedFolders
            Me.BatchError = batchError
            Me.Duration = duration
        End Sub

        ''' <summary>ルートのフォルダを列挙できたか（False なら索引には何も足していない。未接続などの扱いは M1-49・M1-50）。</summary>
        Public ReadOnly Property RootAvailable As Boolean

        ''' <summary>ルートのフォルダを列挙できなかった原因。</summary>
        Public ReadOnly Property RootError As Exception

        ''' <summary>索引に実際に足した項目の数（ルート自身を含む。足せずに飛ばした項目は数えない）。</summary>
        Public ReadOnly Property EntryCount As Integer

        ''' <summary>列挙したフォルダの数。</summary>
        Public ReadOnly Property FolderCount As Integer

        ''' <summary>列挙できずに飛ばしたフォルダの数（アクセス拒否・途中で消えた・切断など。記録してある）。</summary>
        Public ReadOnly Property SkippedFolders As Integer

        ''' <summary>
        ''' 索引に足すまとまりが失敗したときの、最初の例外（なければ Nothing）。失敗したら索引は不完全なので、呼び出し側はこのルートを
        ''' スキャンし直す（索引が使えなくなったときは、置き場所ごと作り直す。<see cref="IndexStore.Corrupted"/>）。
        ''' </summary>
        Public ReadOnly Property BatchError As Exception

        Public ReadOnly Property Duration As TimeSpan

    End Class

    ''' <summary>
    ''' ルートを 1 つ初回スキャンして、索引に足す（04 §4.3、M1-43）。フォルダを 1 つ列挙するたびに、その直下の項目をまとまり（<see cref="IndexStore.Submit"/>）で入れる。
    '''
    ''' - 項目ごとに除外ルール（<see cref="RuleSet.Evaluate"/>）で判定し、索引に入れるものだけを足す。中を列挙するのは、
    '''   再解析ポイントでなく、判定の <see cref="RuleDecision.Descend"/> が True のフォルダだけ。
    ''' - 隠し・システムの項目は、ルートが隠しを含めないときだけ隠しとして判定する（02 §2.3）。
    ''' - ルートそのものは、明示して足したものなので、ルールで判定せずに必ず入れる。直下の扱いはルートの最大階層（<see cref="IndexRoot.TopPolicy"/>）。
    '''   ルートより上の祖先のルールも見ない（07 §1 の 19・31）。
    ''' - アクセス拒否・途中で消えた・切断などで列挙できないフォルダは、記録して飛ばす（途中まで列挙できても、その直下は足さない）。
    ''' - まとまりの中では、親を、このルートのエントリからパスでたどり直す（まとまりの間に詰め直しで番号が変わることがあるため。
    '''   ほかのルートの木に足さないよう、索引全体からは引かない）。まとまりは <see cref="MaxBatchSize"/> 件まで。
    ''' - 内側のルート（サブルート。無効なものも含む）のフォルダは、索引に入れず、降りもしない（項目を二重に持たない。そのフォルダは内側のルートの
    '''   エントリが受け持つ。02 §2.2、04 §4.3、M1-44）。
    ''' - 呼ぶのは UI スレッドの外（列挙は止まることがあり、列が満ちると待つ）。並列化と優先度は M1-47。
    ''' </summary>
    Public NotInheritable Class RootScanner

        ''' <summary>1 つのまとまりに入れる項目の上限（まとまりの間は書き込みのロックを持つので、小さくする。04 §4.1）。</summary>
        Public Const MaxBatchSize As Integer = 4096

        Private ReadOnly _enumerator As IDirectoryEnumerator
        Private ReadOnly _rules As RuleSet
        Private ReadOnly _log As ILog
        Private ReadOnly _layout As RootLayout

        ''' <param name="layout">ルートの並び（内側のルートの手前で止めるため。省略すると止めない）。スキャンするルートは、この並びにあるものを渡す。</param>
        Public Sub New(enumerator As IDirectoryEnumerator, rules As RuleSet, Optional layout As RootLayout = Nothing, Optional log As ILog = Nothing)
            If enumerator Is Nothing Then Throw New ArgumentNullException(NameOf(enumerator))
            If rules Is Nothing Then Throw New ArgumentNullException(NameOf(rules))
            _enumerator = enumerator
            _rules = rules
            _layout = layout
            _log = If(log, DirectCast(NullLog.Instance, ILog))
        End Sub

        ''' <summary>
        ''' root をスキャンして、store の索引に足す。終わるのは、足したまとまりがすべて適用されてから。まとまりの失敗は
        ''' <see cref="RootScanResult.BatchError"/> で返す。取り消されたら OperationCanceledException（それまでに足した項目は索引に残る）。
        ''' 索引が使えなくなった後なら InvalidOperationException（<see cref="IndexStore.Submit"/>）。
        ''' </summary>
        ''' <param name="rootFolder">ルートのパス（<see cref="RootLayout.PathOf"/> の形）。</param>
        ''' <param name="rootId">エントリに付けるルートの番号（<see cref="RootState.RootId"/>）。</param>
        ''' <exception cref="ArgumentException">rootFolder がそろえた形でない。ルートがすでに索引にある（初回スキャン用。再スキャンは M1-45）。</exception>
        Public Function Scan(store As IndexStore, root As IndexRoot, rootFolder As String, rootId As UShort, cancellationToken As CancellationToken) As RootScanResult
            If store Is Nothing Then Throw New ArgumentNullException(NameOf(store))
            If root Is Nothing Then Throw New ArgumentNullException(NameOf(root))
            If String.IsNullOrEmpty(rootFolder) OrElse Not String.Equals(RootPath.Normalize(rootFolder), rootFolder, StringComparison.Ordinal) Then
                Throw New ArgumentException("ルートのパスは、そろえた形にします: " & rootFolder, NameOf(rootFolder))
            End If
            ' 内側のルートの判定は、並びの中のルートと参照で比べるので、並びにあるルートを渡すこと（並びにないなら PathOf が ArgumentException）
            If _layout IsNot Nothing AndAlso Not String.Equals(_layout.PathOf(root), rootFolder, StringComparison.OrdinalIgnoreCase) Then
                Throw New ArgumentException("ルートのパスが、並びの中のものと違います: " & rootFolder, NameOf(rootFolder))
            End If
            Dim started As DateTime = DateTime.UtcNow
            If store.Read(Function(index) index.Find(-1, rootFolder)) >= 0 Then Throw New ArgumentException("ルートはすでに索引にあります: " & rootFolder, NameOf(rootFolder))

            ' ルートのフォルダを先に列挙する（できなければ、索引には何も足さない）
            Dim rootChildren As List(Of PendingEntry)
            Dim folders As New Stack(Of PendingFolder)()
            Try
                rootChildren = ListFolder(root, rootFolder, root.TopPolicy(), folders, cancellationToken)
            Catch ex As Exception When IsSkippable(ex)
                _log.Write(LogLevel.Warning, "ルートを列挙できないので、スキャンしなかった: " & rootFolder, ex)
                Return New RootScanResult(False, ex, 0, 0, 0, Nothing, DateTime.UtcNow - started)
            End Try

            Dim state As New ScanState()
            Dim folderCount As Integer = 1
            Dim skipped As Integer = 0
            Dim last As Task = SubmitBatch(store, state,
                Sub(index)
                    index.Add(-1, rootFolder, EntryFlags.Directory, rootId, 0, 0)
                    state.Added += 1
                End Sub, cancellationToken)
            last = SubmitChildren(store, state, rootFolder, rootFolder, rootChildren, rootId, cancellationToken, last)

            While folders.Count > 0
                cancellationToken.ThrowIfCancellationRequested()
                Dim folder As PendingFolder = folders.Pop()
                Dim children As List(Of PendingEntry)
                Try
                    children = ListFolder(root, folder.Path, folder.Children, folders, cancellationToken)
                Catch ex As Exception When IsSkippable(ex)
                    _log.Write(LogLevel.Info, "フォルダを列挙できないので飛ばした: " & folder.Path, ex)
                    skipped += 1
                    Continue While
                End Try
                folderCount += 1
                last = SubmitChildren(store, state, rootFolder, folder.Path, children, rootId, cancellationToken, last)
            End While
            ' まとまりは入れた順に適用されるので、最後のものを待てばすべて適用されている（適用した側の失敗は state に入っている）
            Try
                last.GetAwaiter().GetResult()
            Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
                ' 最後のまとまりの失敗（索引が使えなくなって、適用されなかった場合も含む）。記録は置き場所が行っている
                state.RecordFailure(ex)
            End Try
            Return New RootScanResult(True, Nothing, Volatile.Read(state.Added), folderCount, skipped, state.Failure, DateTime.UtcNow - started)
        End Function

        ''' <summary>
        ''' フォルダ path の直下を列挙し、索引に入れる項目を返す。中を列挙するフォルダは folders に積む。
        ''' policy は、このフォルダの子の扱い（親の判定の <see cref="RuleDecision.Children"/>）。
        ''' </summary>
        Private Function ListFolder(root As IndexRoot, path As String, policy As ChildPolicy, folders As Stack(Of PendingFolder), cancellationToken As CancellationToken) As List(Of PendingEntry)
            Dim children As New List(Of PendingEntry)()
            Dim found As New List(Of PendingFolder)()
            For Each entry As FileEntry In _enumerator.Enumerate(path, cancellationToken)
                Dim childPath As String = Combine(path, entry.Name)
                ' 内側のルートは、そのルートのスキャンが受け持つ
                If entry.IsDirectory AndAlso _layout IsNot Nothing AndAlso _layout.IsOtherRoot(root, childPath) Then Continue For
                Dim hidden As Boolean = (entry.IsHidden OrElse entry.IsSystem) AndAlso Not root.IncludeHidden
                Dim decision As RuleDecision = _rules.Evaluate(policy, childPath, entry.Name, hidden:=hidden)
                If Not decision.Included Then Continue For
                children.Add(New PendingEntry(entry.Name, FlagsOf(entry), entry.Size, FileTimeOf(entry.LastWriteTimeUtc)))
                ' 再解析ポイント（ジャンクション・シンボリックリンク）には降りない（ループ・二重登録を防ぐ。02 §2.3）
                If entry.IsDirectory AndAlso Not entry.IsReparsePoint AndAlso decision.Descend Then found.Add(New PendingFolder(childPath, decision.Children))
            Next
            ' 列挙が最後までできてから積む（途中で失敗したフォルダの配下は積まない）。見つけた順に降りるよう、逆に積む
            For i As Integer = found.Count - 1 To 0 Step -1
                folders.Push(found(i))
            Next
            Return children
        End Function

        ''' <summary>フォルダ parentPath の直下の項目を、まとまりに分けて入れる。親はまとまりの中でパスから引き直す。</summary>
        Private Function SubmitChildren(store As IndexStore, state As ScanState, rootPath As String, parentPath As String, children As List(Of PendingEntry), rootId As UShort, cancellationToken As CancellationToken, last As Task) As Task
            If children.Count = 0 Then Return last
            If children.Count <= MaxBatchSize Then
                ' 分けなくてよい（この後は誰も触らないので、そのまま渡す）
                Return SubmitBatch(store, state, Sub(index) AddBatch(index, state, rootPath, parentPath, children, rootId), cancellationToken)
            End If
            For start As Integer = 0 To children.Count - 1 Step MaxBatchSize
                Dim batch As List(Of PendingEntry) = children.GetRange(start, Math.Min(MaxBatchSize, children.Count - start))
                last = SubmitBatch(store, state, Sub(index) AddBatch(index, state, rootPath, parentPath, batch, rootId), cancellationToken)
            Next
            Return last
        End Function

        ''' <summary>まとまりを入れる。適用した側で起きた失敗は state に残す（途中のまとまりの失敗も見逃さないため）。</summary>
        Private Shared Function SubmitBatch(store As IndexStore, state As ScanState, apply As Action(Of NameIndex), cancellationToken As CancellationToken) As Task
            Return store.Submit(
                Sub(index)
                    Try
                        apply(index)
                    Catch ex As Exception
                        state.RecordFailure(ex)
                        Throw
                    End Try
                End Sub, cancellationToken)
        End Function

        ''' <summary>書き込みのスレッドで、まとまりを索引に足す。足せない項目（名前・パスが長すぎるなど）は記録して飛ばす。</summary>
        Private Sub AddBatch(index As NameIndex, state As ScanState, rootPath As String, parentPath As String, batch As List(Of PendingEntry), rootId As UShort)
            Dim parent As Integer = FindUnderRoot(index, rootPath, parentPath)
            If parent < 0 Then
                ' 親を足せなかった（パスが長すぎるなど。そのときに記録してある）
                Return
            End If
            For Each entry As PendingEntry In batch
                Try
                    index.Add(parent, entry.Name, entry.Flags, rootId, entry.Size, entry.LastWriteTime)
                    state.Added += 1
                Catch ex As ArgumentException
                    _log.Write(LogLevel.Warning, "索引に入れられない項目を飛ばした: " & Combine(parentPath, entry.Name), ex)
                End Try
            Next
        End Sub

        ''' <summary>このルートのエントリから、path（rootPath の下。Combine で作ったもの）を名前で 1 つずつたどる。なければ -1。</summary>
        Private Shared Function FindUnderRoot(index As NameIndex, rootPath As String, path As String) As Integer
            Dim current As Integer = index.Find(-1, rootPath)
            If current < 0 OrElse path.Length = rootPath.Length Then Return current
            For Each part As String In path.Substring(rootPath.Length).TrimStart("\"c).Split("\"c)
                current = index.Find(current, part)
                If current < 0 Then Return -1
            Next
            Return current
        End Function

        ''' <summary>列挙で起きても、記録して飛ばせばよい失敗か（アクセス拒否・ない・切断など。04 §12）。</summary>
        Private Shared Function IsSkippable(ex As Exception) As Boolean
            Return TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is IOException
        End Function

        Private Shared Function Combine(folder As String, name As String) As String
            Return If(folder.EndsWith("\", StringComparison.Ordinal), folder & name, folder & "\" & name)
        End Function

        Private Shared Function FlagsOf(entry As FileEntry) As EntryFlags
            Dim flags As EntryFlags = EntryFlags.None
            If entry.IsDirectory Then flags = flags Or EntryFlags.Directory
            If entry.IsHidden Then flags = flags Or EntryFlags.Hidden
            If entry.IsSystem Then flags = flags Or EntryFlags.System
            If entry.IsReparsePoint Then flags = flags Or EntryFlags.ReparsePoint
            If entry.IsCloudOnly Then flags = flags Or EntryFlags.CloudOnly
            Return flags
        End Function

        ''' <summary>更新日時を FILETIME（UTC）にする。表せない日時（1601 年より前）は 0。</summary>
        Friend Shared Function FileTimeOf(lastWriteTimeUtc As DateTime) As Long
            If lastWriteTimeUtc < FileTimeMinimum Then Return 0
            Return lastWriteTimeUtc.ToFileTimeUtc()
        End Function

        Private Shared ReadOnly FileTimeMinimum As New DateTime(1601, 1, 1, 0, 0, 0, DateTimeKind.Utc)

        ''' <summary>1 回のスキャンの、書き込みのスレッドで数えるもの（足した数と、最初の失敗）。</summary>
        Private NotInheritable Class ScanState

            ''' <summary>足した数（書き込みのスレッドだけが増やす。読むのは、最後のまとまりの完了を待った後）。</summary>
            Public Added As Integer

            Private _failure As Exception

            Public ReadOnly Property Failure As Exception
                Get
                    Return Volatile.Read(_failure)
                End Get
            End Property

            ''' <summary>最初の失敗だけを残す。</summary>
            Public Sub RecordFailure(ex As Exception)
                Interlocked.CompareExchange(_failure, ex, Nothing)
            End Sub

        End Class

        ''' <summary>列挙して見つけた、索引に入れる項目（書き込みのスレッドへ渡す）。</summary>
        Private NotInheritable Class PendingEntry

            Public Sub New(name As String, flags As EntryFlags, size As Long, lastWriteTime As Long)
                Me.Name = name
                Me.Flags = flags
                Me.Size = size
                Me.LastWriteTime = lastWriteTime
            End Sub

            Public ReadOnly Property Name As String
            Public ReadOnly Property Flags As EntryFlags
            Public ReadOnly Property Size As Long
            Public ReadOnly Property LastWriteTime As Long

        End Class

        ''' <summary>これから中を列挙するフォルダと、その子の扱い。</summary>
        Private NotInheritable Class PendingFolder

            Public Sub New(path As String, children As ChildPolicy)
                Me.Path = path
                Me.Children = children
            End Sub

            Public ReadOnly Property Path As String
            Public ReadOnly Property Children As ChildPolicy

        End Class

    End Class

End Namespace
