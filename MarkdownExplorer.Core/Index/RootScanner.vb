Imports System.Collections
Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Rules

Namespace Index

    ''' <summary>ルート 1 つのスキャン・再スキャンの結果（M1-43・M1-45）。</summary>
    Public NotInheritable Class RootScanResult

        Friend Sub New(rootAvailable As Boolean, rootError As Exception, entryCount As Integer, updatedCount As Integer, removedCount As Integer,
                       folderCount As Integer, skippedFolders As Integer, batchError As Exception, duration As TimeSpan, Optional timedOut As Boolean = False,
                       Optional unreachableFolders As Integer = 0, Optional emptyRootKept As Boolean = False)
            Me.RootAvailable = rootAvailable
            Me.RootError = rootError
            Me.EntryCount = entryCount
            Me.UpdatedCount = updatedCount
            Me.RemovedCount = removedCount
            Me.FolderCount = folderCount
            Me.SkippedFolders = skippedFolders
            Me.BatchError = batchError
            Me.Duration = duration
            Me.TimedOut = timedOut
            Me.UnreachableFolders = unreachableFolders
            Me.EmptyRootKept = emptyRootKept
        End Sub

        ''' <summary>
        ''' ルートのフォルダ（<see cref="RootScanner.ScanFolder"/> では、そのフォルダ）を列挙できたか（False なら索引は変えていない。
        ''' 未接続などの扱いは M1-49・M1-50）。
        ''' </summary>
        Public ReadOnly Property RootAvailable As Boolean

        ''' <summary>ルートのフォルダを列挙できなかった原因。</summary>
        Public ReadOnly Property RootError As Exception

        ''' <summary>索引に実際に足した項目の数（初回スキャンではルート自身を含む。足せずに飛ばした項目は数えない）。</summary>
        Public ReadOnly Property EntryCount As Integer

        ''' <summary>再スキャンで、属性・サイズ・更新日時を書き換えた項目の数。</summary>
        Public ReadOnly Property UpdatedCount As Integer

        ''' <summary>再スキャンで、削除済みにした項目の数（フォルダの配下も含む）。</summary>
        Public ReadOnly Property RemovedCount As Integer

        ''' <summary>列挙したフォルダの数。</summary>
        Public ReadOnly Property FolderCount As Integer

        ''' <summary>列挙できずに飛ばしたフォルダの数（アクセス拒否・途中で消えた・切断など。記録してある。再スキャンでは、その配下を消さない）。</summary>
        Public ReadOnly Property SkippedFolders As Integer

        ''' <summary>飛ばしたフォルダのうち、アクセス拒否ではないもの（切断・時間切れ・途中で消えたなど）の数。多いときは、スキャンの途中でルートが外れた疑いがある（B-IX-03）。</summary>
        Public ReadOnly Property UnreachableFolders As Integer

        ''' <summary>ルートの直下が空で返ったので、何も消さずに終えた（B-IX-16。<see cref="BatchError"/> にも入っている）。</summary>
        Public ReadOnly Property EmptyRootKept As Boolean

        ''' <summary>
        ''' 索引に入れるまとまりが失敗したときの、最初の例外（なければ Nothing）。失敗したら索引は不完全なので、呼び出し側はこのルートを
        ''' スキャンし直す（再スキャンでは、消えた項目の削除もしない）。索引が使えなくなったときは、置き場所ごと作り直す（<see cref="IndexStore.Corrupted"/>）。
        ''' </summary>
        Public ReadOnly Property BatchError As Exception

        Public ReadOnly Property Duration As TimeSpan

        ''' <summary>
        ''' 列挙が時間内に応答しなかったので、スキャンを途中でやめた（02 §2.7。ルートは未接続として扱う。M1-50）。それまでに入れた項目は残り、
        ''' 再スキャンでも最後の削除はしない。ルートのフォルダの列挙で止まったときは <see cref="RootAvailable"/> も False。
        ''' </summary>
        Public ReadOnly Property TimedOut As Boolean

    End Class

    ''' <summary>
    ''' ルートを 1 つスキャンして、索引に入れる（04 §4.3）。フォルダを 1 つ列挙するたびに、その直下の項目をまとまり（<see cref="IndexStore.Submit"/>）で入れる。
    ''' 初回スキャン（<see cref="Scan"/>。M1-43）は足すだけ、再スキャン（<see cref="Rescan"/>。M1-45）はフォルダごとに差分（追加・更新）を当て、
    ''' 最後に見なかった項目を削除済みにする（索引全体の複製は作らない）。
    '''
    ''' - 項目ごとに除外ルール（<see cref="RuleSet.Evaluate"/>）で判定し、索引に入れるものだけを扱う。中を列挙するのは、
    '''   再解析ポイントでなく、判定の <see cref="RuleDecision.Descend"/> が True のフォルダだけ。
    ''' - 隠し・システムの項目は、ルートが隠しを含めないときだけ隠しとして判定する（02 §2.3）。
    ''' - ルートそのものは、明示して足したものなので、ルールで判定せずに必ず入れる。直下の扱いはルートの最大階層（<see cref="IndexRoot.TopPolicy"/>）。
    '''   ルートより上の祖先のルールも見ない（07 §1 の 19・31）。
    ''' - アクセス拒否・途中で消えた・切断などで列挙できないフォルダは、記録して飛ばす（途中まで列挙できても、その直下は足さない。
    '''   再スキャンでは、その配下の項目を消さない。切断で索引を壊さないため。01 §7.2）。
    ''' - まとまりの中では、親を、このルートのエントリからパスでたどり直す（まとまりの間に詰め直しで番号が変わることがあるため。
    '''   ほかのルートの木に足さないよう、索引全体からは引かない）。まとまりは <see cref="MaxBatchSize"/> 件まで。
    ''' - 内側のルート（サブルート。無効なものも含む）のフォルダは、索引に入れず、降りもしない（項目を二重に持たない。そのフォルダは内側のルートの
    '''   エントリが受け持つ。02 §2.2、04 §4.3、M1-44）。再スキャンで消すのも、このルートの番号の項目だけ。
    ''' - フォルダの列挙を始めた後に、ほかの経路（変更監視など）が変えた項目は、遅れて届いた列挙の結果で巻き戻さない（足し直さない・書き換えない・
    '''   消さない。<see cref="IndexStore.Journal"/>。04 §4.3、M1-46）。
    ''' - 列挙が時間内に応答しない（<see cref="EnumerationTimeoutException"/>。<see cref="WatchedDirectoryEnumerator"/> で包む）ときは、そのフォルダを
    '''   飛ばすのではなく、ルートを未接続としてスキャンをやめる（02 §2.7、M1-50）。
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
        ''' root を初回スキャンして、store の索引に足す。終わるのは、入れたまとまりがすべて適用されてから。まとまりの失敗は
        ''' <see cref="RootScanResult.BatchError"/> で返す。取り消されたら OperationCanceledException（それまでに足した項目は索引に残る）。
        ''' 索引が使えなくなった後なら InvalidOperationException（<see cref="IndexStore.Submit"/>）。
        ''' </summary>
        ''' <param name="rootFolder">ルートのパス（<see cref="RootLayout.PathOf"/> の形）。</param>
        ''' <param name="rootId">エントリに付けるルートの番号（<see cref="RootState.RootId"/>）。</param>
        ''' <exception cref="ArgumentException">rootFolder がそろえた形でない・並びのものと違う。ルートがすでに索引にある（再スキャンは <see cref="Rescan"/>）。</exception>
        ''' <param name="progress">フォルダを 1 つ列挙するたびに、スキャンのスレッドで呼ぶ（列挙したフォルダの数、列挙して索引に入れる項目の数。M1-48）。</param>
        Public Function Scan(store As IndexStore, root As IndexRoot, rootFolder As String, rootId As UShort, cancellationToken As CancellationToken,
                             Optional progress As Action(Of Integer, Integer) = Nothing) As RootScanResult
            Return Run(store, root, rootFolder, rootId, ScanMode.Initial, Nothing, Nothing, cancellationToken, progress)
        End Function

        ''' <summary>
        ''' root を再スキャンし、フォルダごとに差分を当てる（04 §4.3、M1-45）。今ある項目は (親, 名前) で引いて属性・サイズ・更新日時を書き換え、
        ''' ない項目は足し、最後に、このルートの項目のうち今回見なかったものを削除済みにする（列挙できなかったフォルダの配下は消さない）。
        ''' 取り消されたとき・まとまりが失敗したときは、削除はしない（それまでの追加・書き換えは残る。全部を列挙し終えて削除のまとまりを入れた後の
        ''' 取り消しでは、削除も当たる）。ルートが索引になければ初回スキャンをする。
        ''' 戻り値・例外は <see cref="Scan"/> と同じ（すでに索引にあっても例外にしない）。
        ''' </summary>
        Public Function Rescan(store As IndexStore, root As IndexRoot, rootFolder As String, rootId As UShort, cancellationToken As CancellationToken,
                               Optional progress As Action(Of Integer, Integer) = Nothing) As RootScanResult
            Return Run(store, root, rootFolder, rootId, ScanMode.Rescan, Nothing, Nothing, cancellationToken, progress)
        End Function

        ''' <summary>
        ''' ルートの中のフォルダ folder（索引にあること）の配下をスキャンする（変更監視で現れたフォルダ。04 §4.4、M1-53）。配下の項目は、
        ''' なければ足し、あれば書き換える（変更監視が先に入れたものがあるため。再スキャンと同じ当て方）。消えた項目の削除はしない。
        ''' children は、そのフォルダの子の扱い（<see cref="FolderToScan.Children"/>）。ルートの番号は、フォルダのエントリのものを使う。
        ''' フォルダが索引にない・列挙できないときは、索引を変えずに <see cref="RootScanResult.RootAvailable"/> を False で返す。
        ''' そのほかの戻り値・例外は <see cref="Rescan"/> と同じ。
        ''' </summary>
        ''' <param name="rootFolder">folder を含むルートのパス（<see cref="RootLayout.PathOf"/> の形）。</param>
        Public Function ScanFolder(store As IndexStore, root As IndexRoot, rootFolder As String, folder As String, children As ChildPolicy,
                                   cancellationToken As CancellationToken) As RootScanResult
            Dim normalized As String = FileSystem.FolderPath.Normalize(folder)
            If normalized Is Nothing OrElse rootFolder Is Nothing OrElse Not RootPath.IsSameOrInside(normalized, rootFolder) OrElse normalized.Length = rootFolder.Length Then
                Throw New ArgumentException("ルートの中のフォルダを渡します: " & folder, NameOf(folder))
            End If
            Return Run(store, root, rootFolder, 0US, ScanMode.Folder, normalized, children, cancellationToken, Nothing)
        End Function

        ''' <summary>
        ''' ルートの中のフォルダ folder（索引にあること）の配下を再スキャンする（右クリックの「このフォルダ以下を再スキャン」。02 §2.5。M3-26a）。
        ''' <see cref="ScanFolder"/> と同じく差分を当て、最後に、folder の配下の項目のうち今回見なかったものを削除済みにする（列挙できなかったフォルダの配下と、
        ''' スキャンの間にほかの経路が変えた項目は残す。<see cref="Rescan"/> の掃除をフォルダの配下に限ったもの）。folder 自身は消さない。
        ''' 戻り値・例外は <see cref="ScanFolder"/> と同じ。
        ''' </summary>
        Public Function RescanFolder(store As IndexStore, root As IndexRoot, rootFolder As String, folder As String, children As ChildPolicy,
                                     cancellationToken As CancellationToken) As RootScanResult
            Dim normalized As String = FileSystem.FolderPath.Normalize(folder)
            If normalized Is Nothing OrElse rootFolder Is Nothing OrElse Not RootPath.IsSameOrInside(normalized, rootFolder) OrElse normalized.Length = rootFolder.Length Then
                Throw New ArgumentException("ルートの中のフォルダを渡します: " & folder, NameOf(folder))
            End If
            Return Run(store, root, rootFolder, 0US, ScanMode.FolderRescan, normalized, children, cancellationToken, Nothing)
        End Function

        ''' <summary>スキャンの進め方。</summary>
        Private Enum ScanMode
            ''' <summary>初回スキャン（足すだけ）。</summary>
            Initial
            ''' <summary>ルートの再スキャン（差分を当て、最後に見なかった項目を消す）。</summary>
            Rescan
            ''' <summary>ルートの中のフォルダ 1 つの配下（差分を当てるが、消さない）。</summary>
            Folder
            ''' <summary>ルートの中のフォルダ 1 つの配下の再スキャン（差分を当て、最後に配下の見なかった項目を消す。M3-26a）。</summary>
            FolderRescan
        End Enum

        ''' <summary>ルートの直下が空で返ったとき、前の項目がこの数以上あれば、消さずに失敗として返す（B-IX-16）。</summary>
        Friend Const EmptyRootGuardEntries As Integer = 20

        Private Shared Function CountLive(index As NameIndex, rootId As UShort) As Integer
            Dim count As Integer = 0
            For i As Integer = 0 To index.Count - 1
                If index.GetRootId(i) = rootId AndAlso Not index.IsDeleted(i) Then count += 1
            Next
            Return count
        End Function

        Private Function Run(store As IndexStore, root As IndexRoot, rootFolder As String, rootId As UShort, mode As ScanMode, startFolder As String, startPolicy As ChildPolicy,
                             cancellationToken As CancellationToken, progress As Action(Of Integer, Integer)) As RootScanResult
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
            Dim rescan As Boolean = mode <> ScanMode.Initial
            If mode = ScanMode.Folder OrElse mode = ScanMode.FolderRescan Then
                ' フォルダが索引になければ（消えた・まだ足していない）、何もしない。ルートの番号はフォルダのエントリのもの
                ' 項目の番号は詰め直しで変わるので、1 回の読み取りの中でルートの番号まで引く（読み取りをまたいで持ち越さない。B-IX-06）
                Dim folderRootId As Integer = store.Read(Function(index)
                                                              Dim folderEntry As Integer = FindUnderRoot(index, rootFolder, startFolder)
                                                              Return If(folderEntry < 0, -1, CInt(index.GetRootId(folderEntry)))
                                                          End Function)
                If folderRootId < 0 Then Return New RootScanResult(False, New DirectoryNotFoundException("フォルダが索引にありません: " & startFolder), 0, 0, 0, 0, 0, Nothing, DateTime.UtcNow - started)
                rootId = CUShort(folderRootId)
            Else
                startFolder = rootFolder
                startPolicy = root.TopPolicy()
                Dim exists As Boolean = store.Read(Function(index) index.Find(-1, rootFolder) >= 0)
                If exists AndAlso Not rescan Then Throw New ArgumentException("ルートはすでに索引にあります: " & rootFolder, NameOf(rootFolder))
                ' 索引にないルートの再スキャンは、初回スキャンと同じ
                If Not exists Then
                    rescan = False
                    mode = ScanMode.Initial
                End If
            End If

            ' ほかの経路の変更を記録し始める（列挙の後に変えられた項目を、遅れて届いた列挙の結果で巻き戻さないため。M1-46）
            Dim journal As ChangeJournal = store.Journal
            Dim scanStart As Long = journal.BeginSession()
            Try
                ' 始めのフォルダ（ルートのフォルダ）を先に列挙する（できなければ、索引は変えない）
                Dim rootChildren As List(Of PendingEntry)
                Dim rootListed As Integer
                Dim folders As New Stack(Of PendingFolder)()
                Try
                    rootChildren = ListFolder(root, startFolder, startPolicy, folders, cancellationToken, rootListed)
                Catch ex As EnumerationTimeoutException
                    _log.Write(LogLevel.Warning, "列挙が応答しないので、未接続としてスキャンしなかった: " & startFolder, ex)
                    Return New RootScanResult(False, ex, 0, 0, 0, 0, 0, Nothing, DateTime.UtcNow - started, timedOut:=True)
                Catch ex As Exception When IsSkippable(ex)
                    _log.Write(LogLevel.Warning, "列挙できないので、スキャンしなかった: " & startFolder, ex)
                    Return New RootScanResult(False, ex, 0, 0, 0, 0, 0, Nothing, DateTime.UtcNow - started)
                End Try

                ' ルートの直下が 0 件で返ったのに、前はたくさんあった（マウント先が外れて空のフォルダに見えるなど）。消さずに、失敗として返す（B-IX-16）。
                ' 除外ルールで絞った結果ではなく、列挙できた数が 0 のときだけ
                If mode = ScanMode.Rescan AndAlso rootListed = 0 Then
                    Dim existing As Integer = store.Read(Function(index) CountLive(index, rootId))
                    If existing >= EmptyRootGuardEntries Then
                        ' 記録（警告）は、サービスがルートごとに 1 起動 1 回だけ書く
                        _log.Write(LogLevel.Debug, String.Format(Globalization.CultureInfo.InvariantCulture, "ルートの直下が空で返った（前は {0} 件）ので、項目を消さずに残した（確かめてください）: {1}", existing, startFolder))
                        Return New RootScanResult(True, Nothing, 0, 0, 0, 1, 0,
                                                  New InvalidOperationException("ルートのフォルダが空で返りました。項目は消さずに残しています（フォルダとつなぎ先を確かめて、すべて再構築してください）。"), DateTime.UtcNow - started, emptyRootKept:=True)
                    End If
                End If

                Dim state As New ScanState()
                Dim session As RescanSession = If(rescan, New RescanSession(), Nothing)
                Dim compacted As EventHandler(Of IndexCompactedEventArgs) = Nothing
                If session IsNot Nothing Then
                    ' 詰め直しで番号が変わったら、「見た」印も付け直す（書き込みのスレッドで、ロックの中で呼ばれる）
                    compacted = Sub(sender, e) session.Remap(e.Map)
                    AddHandler store.Compacted, compacted
                End If
                Dim folderCount As Integer = 1
                Dim listed As Integer = rootChildren.Count
                If progress IsNot Nothing Then progress(folderCount, listed)
                Dim skipped As Integer = 0
                Dim unreachable As Integer = 0
                Dim last As Task = Nothing
                Dim timedOut As Boolean = False
                Try
                    If session IsNot Nothing Then
                        Dim beginAt As String = startFolder
                        last = SubmitBatch(store, state, Sub(index) session.Begin(index, FindUnderRoot(index, rootFolder, beginAt)), cancellationToken)
                    Else
                        last = SubmitBatch(store, state,
                            Sub(index)
                                index.Add(-1, rootFolder, EntryFlags.Directory, rootId, 0, 0)
                                state.Added += 1
                            End Sub, cancellationToken)
                    End If
                    last = SubmitChildren(store, state, session, journal, scanStart, rootFolder, startFolder, rootChildren, rootId, cancellationToken, last)

                    While folders.Count > 0
                        cancellationToken.ThrowIfCancellationRequested()
                        ' 索引が使えなくなったら、残りを列挙しない（作り直しを待たせないため。B-IX-02）
                        If store.IsCorrupted Then Throw New InvalidOperationException("索引が使えなくなったので、スキャンをやめました。")
                        Dim folder As PendingFolder = folders.Pop()
                        ' この時刻より後にほかの経路で変えられた項目は、この列挙の結果で巻き戻さない
                        Dim since As Long = journal.Clock
                        Dim children As List(Of PendingEntry)
                        Dim folderListed As Integer
                        Try
                            children = ListFolder(root, folder.Path, folder.Children, folders, cancellationToken, folderListed)
                        Catch ex As EnumerationTimeoutException
                            ' 止まった。ルートを未接続として、ここでやめる（最後の削除もしない）
                            _log.Write(LogLevel.Warning, "列挙が応答しないので、ルートを未接続としてスキャンをやめた: " & folder.Path, ex)
                            timedOut = True
                            Exit While
                        Catch ex As Exception When IsSkippable(ex)
                            ' 想定内（アクセス拒否・切断など）。数が多くなりやすいので、スタックトレースを付けずに 1 行で記録する（04 §12）
                            _log.Write(LogLevel.Info, "フォルダを列挙できないので飛ばした: " & folder.Path & "（" & ErrorReport.Brief(ex) & "）")
                            skipped += 1
                            If Not TypeOf ex Is UnauthorizedAccessException Then unreachable += 1
                            If session IsNot Nothing Then
                                ' その配下は消さない（切断・アクセス拒否で索引を壊さない）
                                Dim failedPath As String = folder.Path
                                last = SubmitBatch(store, state, Sub(index) session.KeepUnder(FindUnderRoot(index, rootFolder, failedPath)), cancellationToken)
                            End If
                            Continue While
                        End Try
                        folderCount += 1
                        listed += children.Count
                        If progress IsNot Nothing Then progress(folderCount, listed)
                        last = SubmitChildren(store, state, session, journal, since, rootFolder, folder.Path, children, rootId, cancellationToken, last)
                    End While
                    ' 最後の削除は、ルートの再スキャン（ルート全体）と、フォルダの配下の再スキャン（その配下だけ）。現れたフォルダの配下のスキャンでは消さない
                    If mode = ScanMode.Rescan AndAlso Not timedOut Then last = SubmitBatch(store, state, Sub(index) Sweep(index, state, session, journal, scanStart, rootId, -1), cancellationToken)
                    If mode = ScanMode.FolderRescan AndAlso Not timedOut Then
                        Dim scopeFolder As String = startFolder
                        ' フォルダがスキャンの間に消されていたら、何も消さない（ルート全体の掃除にしない）
                        last = SubmitBatch(store, state,
                            Sub(index)
                                Dim scope As Integer = FindUnderRoot(index, rootFolder, scopeFolder)
                                If scope >= 0 Then Sweep(index, state, session, journal, scanStart, rootId, scope)
                            End Sub, cancellationToken)
                    End If
                    ' まとまりは入れた順に適用されるので、最後のものを待てばすべて適用されている（適用した側の失敗は state に入っている）
                    Try
                        last.GetAwaiter().GetResult()
                    Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
                        ' 最後のまとまりの失敗（索引が使えなくなって、適用されなかった場合も含む）。記録は置き場所が行っている
                        state.RecordFailure(ex)
                    End Try
                Finally
                    ' 取り消し・例外で抜けたときも、入れたまとまりが当たり終わるまで待ってから片付ける（片付けた後に残りが当たると、
                    ' 詰め直しで印がずれたり、記録帳を閉じた後でほかの経路の変更を巻き戻したりするため）
                    If last IsNot Nothing Then
                        Try
                            last.Wait()
                        Catch ex As AggregateException
                            ' 失敗は、適用した側（state）と置き場所（ログ）が記録している
                        End Try
                    End If
                    If compacted IsNot Nothing Then RemoveHandler store.Compacted, compacted
                End Try
                Dim updated As Integer = If(session Is Nothing, 0, Volatile.Read(session.Updated))
                Dim removed As Integer = If(session Is Nothing, 0, Volatile.Read(session.Removed))
                Return New RootScanResult(True, Nothing, Volatile.Read(state.Added), updated, removed, folderCount, skipped, state.Failure, DateTime.UtcNow - started, timedOut, unreachable)
            Finally
                journal.EndSession()
            End Try
        End Function

        ''' <summary>
        ''' フォルダ path の直下を列挙し、索引に入れる項目を返す。中を列挙するフォルダは folders に積む。
        ''' policy は、このフォルダの子の扱い（親の判定の <see cref="RuleDecision.Children"/>）。
        ''' listedCount は、除外ルールで絞る前の、列挙できた項目の数。
        ''' </summary>
        Private Function ListFolder(root As IndexRoot, path As String, policy As ChildPolicy, folders As Stack(Of PendingFolder), cancellationToken As CancellationToken, ByRef listedCount As Integer) As List(Of PendingEntry)
            Dim children As New List(Of PendingEntry)()
            listedCount = 0
            Dim found As New List(Of PendingFolder)()
            For Each entry As FileEntry In _enumerator.Enumerate(path, cancellationToken)
                listedCount += 1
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
        Private Function SubmitChildren(store As IndexStore, state As ScanState, session As RescanSession, journal As ChangeJournal, since As Long,
                                        rootPath As String, parentPath As String, children As List(Of PendingEntry),
                                        rootId As UShort, cancellationToken As CancellationToken, last As Task) As Task
            If children.Count = 0 Then Return last
            ' 再スキャンでは、このフォルダで列挙した名前（表記のまま）を、どのまとまりからも見られるようにする（大文字小文字だけが違う兄弟を見分けるため）
            Dim folderNames As HashSet(Of String) = Nothing
            If session IsNot Nothing Then folderNames = New HashSet(Of String)(children.Select(Function(child) child.Name), StringComparer.Ordinal)
            If children.Count <= MaxBatchSize Then
                ' 分けなくてよい（この後は誰も触らないので、そのまま渡す）
                Return SubmitBatch(store, state, Sub(index) ApplyBatch(index, state, session, journal, since, rootPath, parentPath, children, folderNames, rootId), cancellationToken)
            End If
            For start As Integer = 0 To children.Count - 1 Step MaxBatchSize
                Dim batch As List(Of PendingEntry) = children.GetRange(start, Math.Min(MaxBatchSize, children.Count - start))
                last = SubmitBatch(store, state, Sub(index) ApplyBatch(index, state, session, journal, since, rootPath, parentPath, batch, folderNames, rootId), cancellationToken)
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

        ''' <summary>テスト用: まとまりを当てる前に、親のパスを渡して呼ぶ（まとまりの失敗を起こすため）。</summary>
        Friend Property BeforeApply As Action(Of String)

        ''' <summary>
        ''' 書き込みのスレッドで、まとまりを索引に当てる。初回スキャンでは足すだけ。再スキャンでは、今ある項目（(親, 名前) を表記まで同じに引く）は
        ''' 書き換え、ない項目は足し、どちらも「見た」印を付ける。
        ''' 大文字小文字だけが違う項目は、今回の列挙にその表記がなく、まだ見ていなければ、大文字小文字だけを変えたとみなして名前を書き換える
        ''' （消して足し直さない。フォルダの配下を保つ）。そうでなければ別の項目（大文字小文字を区別するフォルダ）として足す。
        ''' フォルダとファイルが入れ替わった項目は、消して足し直す。足せない項目（名前・パスが長すぎるなど）は記録して飛ばす。
        ''' </summary>
        Private Sub ApplyBatch(index As NameIndex, state As ScanState, session As RescanSession, journal As ChangeJournal, since As Long,
                               rootPath As String, parentPath As String, batch As List(Of PendingEntry),
                               folderNames As HashSet(Of String), rootId As UShort)
            If BeforeApply IsNot Nothing Then BeforeApply.Invoke(parentPath)
            Dim parent As Integer = FindUnderRoot(index, rootPath, parentPath)
            If parent < 0 Then
                ' 親を足せなかった（パスが長すぎるなど。そのときに記録してある）
                Return
            End If
            For Each entry As PendingEntry In batch
                Try
                    If journal.Count > 0 AndAlso journal.TouchedAfter(Combine(parentPath, entry.Name), since) Then
                        ' 列挙を始めた後に、ほかの経路が変えた項目（消した・足した・書き換えた）。この列挙の結果で巻き戻さない
                        ' （再スキャンでは、今あれば見たことにして、最後の削除からも外す）
                        If session IsNot Nothing Then
                            Dim current As Integer = index.FindExact(parent, entry.Name)
                            If current >= 0 Then session.MarkSeen(current)
                        End If
                        Continue For
                    End If
                    If session Is Nothing Then
                        index.Add(parent, entry.Name, entry.Flags, rootId, entry.Size, entry.LastWriteTime)
                        state.Added += 1
                        Continue For
                    End If
                    Dim existing As Integer = index.FindExact(parent, entry.Name)
                    If existing < 0 Then
                        Dim similar As Integer = index.Find(parent, entry.Name)
                        If similar >= 0 AndAlso Not session.IsSeen(similar) AndAlso Not folderNames.Contains(index.GetName(similar)) Then
                            If index.ChangeCase(similar, entry.Name) Then
                                existing = similar
                            Else
                                session.Removed += index.Delete(similar)
                            End If
                        End If
                    End If
                    If existing >= 0 AndAlso (index.GetFlags(existing) And EntryFlags.Directory) <> (entry.Flags And EntryFlags.Directory) Then
                        session.Removed += index.Delete(existing)
                        existing = -1
                    End If
                    If existing >= 0 Then
                        If index.Update(existing, entry.Flags, entry.Size, entry.LastWriteTime) Then session.Updated += 1
                        session.MarkSeen(existing)
                    Else
                        session.MarkSeen(index.Add(parent, entry.Name, entry.Flags, rootId, entry.Size, entry.LastWriteTime))
                        state.Added += 1
                    End If
                Catch ex As ArgumentException
                    _log.Write(LogLevel.Warning, "索引に入れられない項目を飛ばした: " & Combine(parentPath, entry.Name), ex)
                End Try
            Next
        End Sub

        ''' <summary>
        ''' 再スキャンの最後に、このルートの項目のうち今回見なかったものを、まとめて削除済みにする（列挙できなかったフォルダの配下は残す）。
        ''' 途中のまとまりが失敗していたら消さない（見た印が欠けているかもしれないため）。親は子より前なので、前から 1 回なめれば、残す範囲が決まる。
        ''' scope が 0 以上なら、その項目（フォルダ）の配下だけを掃除する（その項目自身は消さない。フォルダの配下の再スキャン。M3-26a）。-1 ならルート全体。
        ''' </summary>
        Private Shared Sub Sweep(index As NameIndex, state As ScanState, session As RescanSession, journal As ChangeJournal, scanStart As Long, rootId As UShort,
                                 scope As Integer)
            If state.Failure IsNot Nothing Then Return
            Dim count As Integer = index.Count
            Dim keepTree As New BitArray(count)
            Dim inScope As BitArray = If(scope >= 0, New BitArray(count), Nothing)
            Dim doomed As New List(Of Integer)()
            For i As Integer = 0 To count - 1
                If index.GetRootId(i) <> rootId OrElse index.IsDeleted(i) Then Continue For
                Dim parent As Integer = index.GetParent(i)
                If inScope IsNot Nothing Then
                    If i = scope Then
                        inScope(i) = True
                        Continue For
                    End If
                    If parent < 0 OrElse Not inScope(parent) Then Continue For
                    inScope(i) = True
                End If
                Dim underKept As Boolean = parent >= 0 AndAlso keepTree(parent)
                ' スキャンを始めた後に、ほかの経路が変えた（足した）項目は、その配下ごと残す
                Dim touched As Boolean = Not underKept AndAlso Not session.IsSeen(i) AndAlso journal.Count > 0 AndAlso journal.TouchedAfter(index.GetFullPath(i), scanStart)
                If underKept OrElse touched OrElse session.IsKeptUnder(i) Then keepTree(i) = True
                If underKept OrElse touched OrElse session.IsSeen(i) Then Continue For
                doomed.Add(i)
            Next
            If doomed.Count > 0 Then session.Removed += index.Delete(doomed)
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

        ''' <summary>列挙した項目の、索引のフラグ（変更監視の反映でも使う。M1-52）。</summary>
        Friend Shared Function FlagsOf(entry As FileEntry) As EntryFlags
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

        ''' <summary>
        ''' 再スキャン 1 回の「見た」印と「配下を残す」印（項目の番号ごとに 1 ビット）。書き込みのスレッドだけが触る
        ''' （まとまりと、詰め直しの知らせ。どちらも書き込みのロックの中）。
        ''' </summary>
        Private NotInheritable Class RescanSession

            Private _seen As New BitArray(0)
            Private _keepUnder As New BitArray(0)

            ''' <summary>書き換えた数・削除済みにした数（書き込みのスレッドだけが増やす）。</summary>
            Public Updated As Integer
            Public Removed As Integer

            ''' <summary>再スキャンを始める（ルートのエントリは見たことにする）。</summary>
            Public Sub Begin(index As NameIndex, root As Integer)
                _seen = New BitArray(index.Count)
                _keepUnder = New BitArray(index.Count)
                If root >= 0 Then MarkSeen(root)
            End Sub

            Public Sub MarkSeen(entry As Integer)
                SetBit(_seen, entry)
            End Sub

            ''' <summary>列挙できなかったフォルダの配下を残す（フォルダが見つからなければ何もしない）。</summary>
            Public Sub KeepUnder(folder As Integer)
                If folder >= 0 Then SetBit(_keepUnder, folder)
            End Sub

            Public Function IsSeen(entry As Integer) As Boolean
                Return entry < _seen.Length AndAlso _seen(entry)
            End Function

            Public Function IsKeptUnder(entry As Integer) As Boolean
                Return entry < _keepUnder.Length AndAlso _keepUnder(entry)
            End Function

            ''' <summary>詰め直しの番号の対応に合わせて、印を付け直す。</summary>
            Public Sub Remap(map As Integer())
                _seen = RemapBits(_seen, map)
                _keepUnder = RemapBits(_keepUnder, map)
            End Sub

            Private Shared Function RemapBits(bits As BitArray, map As Integer()) As BitArray
                Dim size As Integer = 0
                For Each target As Integer In map
                    If target >= size Then size = target + 1
                Next
                Dim result As New BitArray(size)
                For j As Integer = 0 To Math.Min(bits.Length, map.Length) - 1
                    If bits(j) AndAlso map(j) >= 0 Then result(map(j)) = True
                Next
                Return result
            End Function

            Private Shared Sub SetBit(bits As BitArray, entry As Integer)
                If entry >= bits.Length Then bits.Length = Math.Max(entry + 1, bits.Length * 2)
                bits(entry) = True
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
