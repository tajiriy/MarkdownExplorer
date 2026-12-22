Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports Microsoft.Data.Sqlite

Namespace FullText

    ''' <summary>名前索引のファイルの項目（本文索引の判定に使う値だけを写したもの。索引のロックの外へ持ち出す）。</summary>
    Public NotInheritable Class FullTextIndexItem

        Public Sub New(path As String, name As String, flags As EntryFlags, size As Long, lastWriteTime As Long, rootId As UShort)
            Me.Path = path
            Me.Name = name
            Me.Flags = flags
            Me.Size = size
            Me.LastWriteTime = lastWriteTime
            Me.RootId = rootId
        End Sub

        ''' <summary>パス（名前索引の表記）。</summary>
        Public ReadOnly Property Path As String
        Public ReadOnly Property Name As String
        Public ReadOnly Property Flags As EntryFlags
        Public ReadOnly Property Size As Long
        ''' <summary>更新日時（FILETIME）。</summary>
        Public ReadOnly Property LastWriteTime As Long
        Public ReadOnly Property RootId As UShort

    End Class

    ''' <summary>変わったパスの、名前索引での今の状態（<see cref="FullTextChangePlanner.Gather"/>）。</summary>
    Public NotInheritable Class FullTextChangeFacts

        Private Sub New(path As String, item As FullTextIndexItem, files As List(Of FullTextIndexItem), Optional everything As Boolean = False,
                        Optional keepUnder As IEnumerable(Of String) = Nothing)
            Me.Path = path
            Me.Item = item
            Me.Files = files
            Me.IsEverything = everything
            Me.KeepUnder = If(keepUnder Is Nothing, New List(Of String)(), keepUnder.ToList())
        End Sub

        ''' <summary>
        ''' 名前索引がそろっていないルート（スキャンし終えていない）のパス。全体の写しで、写しにない文書のうち、この配下のものは消さない
        ''' （まだ項目が入っていないだけかもしれない。B-FT-01。M4-303）。
        ''' </summary>
        Public ReadOnly Property KeepUnder As List(Of String)

        ''' <summary>索引にない（消された・移された）。</summary>
        Public Shared Function Missing(path As String) As FullTextChangeFacts
            Return New FullTextChangeFacts(path, Nothing, Nothing)
        End Function

        ''' <summary>ファイル。</summary>
        Public Shared Function File(item As FullTextIndexItem) As FullTextChangeFacts
            Return New FullTextChangeFacts(item.Path, item, Nothing)
        End Function

        ''' <summary>フォルダ（files は配下の、Markdown の拡張子のファイル）。</summary>
        Public Shared Function Folder(path As String, files As List(Of FullTextIndexItem)) As FullTextChangeFacts
            Return New FullTextChangeFacts(path, Nothing, files)
        End Function

        ''' <summary>
        ''' 名前索引の全体（突き合わせ。M3-03a。files は、本文索引が ON のルートの、Markdown の拡張子のすべてのファイル）。すべての取り込み済みの文書と比べ、
        ''' files にない文書は消す。
        ''' </summary>
        Public Shared Function Everything(files As List(Of FullTextIndexItem), Optional keepUnder As IEnumerable(Of String) = Nothing) As FullTextChangeFacts
            Return New FullTextChangeFacts(Nothing, Nothing, files, everything:=True, keepUnder:=keepUnder)
        End Function

        ''' <summary>名前索引の全体の写しか（<see cref="Everything"/>）。</summary>
        Public ReadOnly Property IsEverything As Boolean

        ''' <summary>パス（索引にあれば索引の表記、なければ知らされた表記。全体の写しでは Nothing）。</summary>
        Public ReadOnly Property Path As String

        ''' <summary>ファイルなら、その項目（ほかは Nothing）。</summary>
        Public ReadOnly Property Item As FullTextIndexItem

        ''' <summary>フォルダなら、配下の Markdown の拡張子のファイル（ほかは Nothing）。</summary>
        Public ReadOnly Property Files As List(Of FullTextIndexItem)

        Public ReadOnly Property IsMissing As Boolean
            Get
                Return Item Is Nothing AndAlso Files Is Nothing
            End Get
        End Property

    End Class

    ''' <summary>取り込む文書（M3-03 の取り込みのキューに入れる）。</summary>
    Public NotInheritable Class FullTextIngestRequest

        Public Sub New(path As String, size As Long, lastWriteTime As Long)
            Me.Path = path
            Me.Size = size
            Me.LastWriteTime = lastWriteTime
        End Sub

        ''' <summary>パス（名前索引の表記）。</summary>
        Public ReadOnly Property Path As String

        ''' <summary>名前索引での大きさ（取り込むときに、読んだ大きさと比べる）。</summary>
        Public ReadOnly Property Size As Long

        ''' <summary>名前索引での更新日時（FILETIME）。</summary>
        Public ReadOnly Property LastWriteTime As Long

    End Class

    ''' <summary>変わったパスから決めた、本文索引への当て方（<see cref="FullTextChangePlanner.Plan"/>）。</summary>
    Public NotInheritable Class FullTextPlan

        ''' <summary>消す文書（索引にない・取り込む対象でなくなった）。</summary>
        Public ReadOnly Property Deletions As New List(Of FullTextDocument)()

        ''' <summary>パスを書き換える文書と、新しいパス（フォルダの名前の変更・移動。ファイルの名前・大きさ・更新日時が同じ）。</summary>
        Public ReadOnly Property Renames As New List(Of Tuple(Of FullTextDocument, String))()

        ''' <summary>取り込む（取り込み直す）文書。</summary>
        Public ReadOnly Property Ingests As New List(Of FullTextIngestRequest)()

        ''' <summary>
        ''' 取り込む対象から外れたファイルのパス（索引にない・対象でなくなった。まだ取り込んでいない文書も含む。取り込みの待ち行列から外すのに使う）。
        ''' </summary>
        Public ReadOnly Property Excluded As New List(Of String)()

        ''' <summary>索引にない（消された・移された）フォルダのパス（配下を、取り込みの待ち行列から外すのに使う）。</summary>
        Public ReadOnly Property ExcludedFolders As New List(Of String)()

        Public ReadOnly Property IsEmpty As Boolean
            Get
                Return Deletions.Count = 0 AndAlso Renames.Count = 0 AndAlso Ingests.Count = 0
            End Get
        End Property

    End Class

    ''' <summary>
    ''' 名前索引の変更を、本文索引への当て方にする（02 §3.9、04 §6。M3-02）。名前索引で変わったパス（<see cref="ChangeJournal.Touched"/>）について、
    '''
    ''' 1. 索引の読み取りのロックの中で、今の状態を写す（<see cref="Gather"/>。ない・ファイル・フォルダ〔配下の Markdown の拡張子のファイル〕）。
    ''' 2. ロックの外で、取り込み済みの文書と突き合わせる（<see cref="Plan"/>）。取り込む対象（<see cref="FullTextTarget"/>）で、まだない・大きさか更新日時が
    '''    違う文書は取り込み、ない・対象でなくなった文書は消す。クラウドのみになった文書は、大きさと更新日時が同じなら残す（読めないので取り込み直さないが、
    '''    中身は変わっていない）。消す文書と、取り込む文書のうち、ファイルの名前（大文字小文字は区別しない）・大きさ・更新日時が同じものは、消して取り込み
    '''    直さずにパスを書き換える（フォルダの名前の変更・移動。ファイルの名前が変わったときは、全文索引の title が変わるので取り込み直す）。
    ''' 3. 消す・書き換えるを 1 つのトランザクションで当てる（<see cref="Apply"/>）。取り込みは呼び出し側がキューに入れる（M3-03）。
    ''' </summary>
    Public NotInheritable Class FullTextChangePlanner

        Private Sub New()
        End Sub

        ''' <summary>
        ''' paths の今の状態を、名前索引から写す（索引の読み取りのロックの中で呼ぶ。I/O はしない）。フォルダは、配下の Markdown の拡張子のファイルを写す
        ''' （取り込む対象かは見ない。対象でなくなった文書を消すため）。
        ''' </summary>
        Public Shared Function Gather(index As NameIndex, paths As IEnumerable(Of String), target As FullTextTarget) As List(Of FullTextChangeFacts)
            If index Is Nothing Then Throw New ArgumentNullException(NameOf(index))
            If paths Is Nothing Then Throw New ArgumentNullException(NameOf(paths))
            If target Is Nothing Then Throw New ArgumentNullException(NameOf(target))
            If Not target.IsDetermined Then Throw New InvalidOperationException("本文索引が ON のルートが、まだ決まっていません（M3-49）。")
            Dim result As New List(Of FullTextChangeFacts)()
            Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            ' 短いパスから見て、写したフォルダの配下のパスは飛ばす（スキャン中の移動・追加では、配下のすべてのパスが知らされる。フォルダごとに配下を
            ' なめると、索引の読み取りのロックの中で重くなるため。配下のファイルは、フォルダの写しに入っている）
            Dim folders As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            Dim rootPaths As List(Of Tuple(Of Integer, String)) = Nothing
            For Each path As String In paths.Select(Function(value) FolderPath.Normalize(value)).Where(Function(value) value IsNot Nothing).
                                             OrderBy(Function(value) value.Length)
                Dim normalized As String = path
                If Not seen.Add(normalized) OrElse FullTextPaths.HasAncestorIn(normalized, folders) Then Continue For
                Dim item As Integer = index.FindPath(normalized)
                If item < 0 OrElse index.IsDeleted(item) Then
                    result.Add(FullTextChangeFacts.Missing(normalized))
                ElseIf index.IsDirectory(item) Then
                    Dim files As New List(Of FullTextIndexItem)()
                    AddMarkdownFiles(index, item, target, files)
                    ' 入れ子のルート（このフォルダの中にある別のルート）の配下は、名前索引では別の木なので、配下として足す（足さないと、そのルートの文書を
                    ' 「配下にもうない」として消してしまう）
                    Dim folderPath As String = index.GetFullPath(item)
                    If rootPaths Is Nothing Then
                        rootPaths = New List(Of Tuple(Of Integer, String))()
                        For Each root As Integer In index.Roots
                            If Not index.IsDeleted(root) Then rootPaths.Add(Tuple.Create(root, index.GetFullPath(root)))
                        Next
                    End If
                    For Each root As Tuple(Of Integer, String) In rootPaths
                        If root.Item1 <> item AndAlso IsUnder(root.Item2, folderPath) Then AddMarkdownFiles(index, root.Item1, target, files)
                    Next
                    ' 同じパスを 2 回入れない（入れ子のルートの項目が外側の木にもあると、同じ文書を 2 回決めて、取り込み直してしまうため）
                    Dim unique As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
                    files.RemoveAll(Function(file) Not unique.Add(file.Path))
                    result.Add(FullTextChangeFacts.Folder(folderPath, files))
                    folders.Add(normalized)
                Else
                    result.Add(FullTextChangeFacts.File(ItemOf(index, item, index.GetName(item))))
                End If
            Next
            Return result
        End Function

        ''' <summary>folder の配下の、Markdown の拡張子のファイルを files に足す。</summary>
        Private Shared Sub AddMarkdownFiles(index As NameIndex, folder As Integer, target As FullTextTarget, files As List(Of FullTextIndexItem))
            For Each descendant As Integer In index.GetDescendants(folder)
                If index.IsDeleted(descendant) OrElse index.IsDirectory(descendant) Then Continue For
                Dim name As String = index.GetName(descendant)
                If target.IsMarkdownName(name) Then files.Add(ItemOf(index, descendant, name))
            Next
        End Sub

        ''' <summary>path が folder の配下か（区切り文字まで含めて比べる。大文字小文字は区別しない）。</summary>
        Private Shared Function IsUnder(path As String, folder As String) As Boolean
            Dim prefix As String = If(folder.EndsWith("\", StringComparison.Ordinal), folder, folder & "\")
            Return path.Length > prefix.Length AndAlso path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
        End Function

        Friend Shared Function ItemOf(index As NameIndex, item As Integer, name As String) As FullTextIndexItem
            Return New FullTextIndexItem(index.GetFullPath(item), name, index.GetFlags(item), index.GetSize(item), index.GetLastWriteTime(item), index.GetRootId(item))
        End Function

        ''' <summary>写した状態と、取り込み済みの文書を突き合わせて、当て方を決める（読むだけ。書き換えは <see cref="Apply"/>）。</summary>
        Public Shared Function Plan(connection As SqliteConnection, facts As IEnumerable(Of FullTextChangeFacts), target As FullTextTarget) As FullTextPlan
            If connection Is Nothing Then Throw New ArgumentNullException(NameOf(connection))
            If facts Is Nothing Then Throw New ArgumentNullException(NameOf(facts))
            If target Is Nothing Then Throw New ArgumentNullException(NameOf(target))
            If Not target.IsDetermined Then Throw New InvalidOperationException("本文索引が ON のルートが、まだ決まっていません（M3-49）。")
            ' 消す文書（番号で重ねない）と、取り込む候補（パスで重ねない。ある文書が違うなら、その文書も持つ）
            Dim removed As New Dictionary(Of Long, FullTextDocument)()
            Dim candidates As New Dictionary(Of String, Tuple(Of FullTextIndexItem, FullTextDocument))(StringComparer.OrdinalIgnoreCase)
            ' 残す文書（同じまとまりの別のパスの知らせで、消す側に入れない）
            Dim kept As New HashSet(Of Long)()
            Dim result As New FullTextPlan()
            For Each fact As FullTextChangeFacts In facts
                If fact.IsMissing Then
                    result.Excluded.Add(fact.Path)
                    result.ExcludedFolders.Add(fact.Path)
                    Dim document As FullTextDocument = FullTextDocuments.Find(connection, fact.Path)
                    If document IsNot Nothing Then removed(document.Id) = document
                    For Each under As FullTextDocument In FullTextDocuments.FindUnder(connection, fact.Path)
                        removed(under.Id) = under
                    Next
                ElseIf fact.Item IsNot Nothing Then
                    Decide(fact.Item, FullTextDocuments.Find(connection, fact.Item.Path), target, removed, candidates, kept, result)
                Else
                    Dim documents As New Dictionary(Of String, FullTextDocument)(StringComparer.OrdinalIgnoreCase)
                    For Each under As FullTextDocument In If(fact.IsEverything, FullTextDocuments.FindAll(connection), FullTextDocuments.FindUnder(connection, fact.Path))
                        documents(under.Path) = under
                    Next
                    ' 大文字小文字だけが違う 2 つの項目は、1 つだけ決める（同じ文書の行を取り合って、突き合わせのたびに入れ替わらないように。B-FT-12）
                    Dim handled As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
                    For Each file As FullTextIndexItem In fact.Files
                        If Not handled.Add(file.Path) Then Continue For
                        Dim document As FullTextDocument = Nothing
                        documents.TryGetValue(file.Path, document)
                        If document IsNot Nothing Then documents.Remove(file.Path)
                        Decide(file, document, target, removed, candidates, kept, result)
                    Next
                    ' 配下にもうない文書（ほかのフォルダへ移した・Markdown の拡張子でなくなった・消した）。名前索引がそろっていないルートの配下は、まだ項目が
                    ' 入っていないだけかもしれないので消さない（B-FT-01）
                    For Each document As FullTextDocument In documents.Values
                        If fact.KeepUnder.Count > 0 AndAlso fact.KeepUnder.Any(Function(root) IsUnder(document.Path, root)) Then Continue For
                        removed(document.Id) = document
                    Next
                End If
            Next
            For Each id As Long In kept
                removed.Remove(id)
            Next
            ' 消す文書のうち、同じファイルの名前・大きさ・更新日時の、まだない文書へ移ったものは、パスを書き換える
            Dim movable As New Dictionary(Of String, List(Of FullTextDocument))(StringComparer.OrdinalIgnoreCase)
            For Each document As FullTextDocument In removed.Values
                Dim key As String = MoveKey(FolderPath.GetName(document.Path), document.Size, document.LastWriteTime)
                Dim list As List(Of FullTextDocument) = Nothing
                If Not movable.TryGetValue(key, list) Then
                    list = New List(Of FullTextDocument)()
                    movable(key) = list
                End If
                list.Add(document)
            Next
            For Each candidate As Tuple(Of FullTextIndexItem, FullTextDocument) In candidates.Values
                Dim file As FullTextIndexItem = candidate.Item1
                If candidate.Item2 Is Nothing Then
                    Dim list As List(Of FullTextDocument) = Nothing
                    If movable.TryGetValue(MoveKey(file.Name, file.Size, file.LastWriteTime), list) AndAlso list.Count > 0 Then
                        Dim moved As FullTextDocument = list(0)
                        list.RemoveAt(0)
                        removed.Remove(moved.Id)
                        result.Renames.Add(Tuple.Create(moved, file.Path))
                        Continue For
                    End If
                End If
                result.Ingests.Add(New FullTextIngestRequest(file.Path, file.Size, file.LastWriteTime))
            Next
            result.Deletions.AddRange(removed.Values)
            Return result
        End Function

        ''' <summary>ファイル 1 つの当て方を決める。</summary>
        Private Shared Sub Decide(file As FullTextIndexItem, document As FullTextDocument, target As FullTextTarget, removed As Dictionary(Of Long, FullTextDocument),
                                  candidates As Dictionary(Of String, Tuple(Of FullTextIndexItem, FullTextDocument)), kept As HashSet(Of Long), plan As FullTextPlan)
            Dim same As Boolean = document IsNot Nothing AndAlso document.Size = file.Size AndAlso document.LastWriteTime = file.LastWriteTime
            ' 取り込む対象か（対象なら、ルートの取り込みを止めているかで分ける。<see cref="FullTextTarget.ShouldIngest"/> と同じ分け方）
            Dim included As Boolean = target.Includes(file.Name, file.Flags, file.Size, file.RootId)
            If included AndAlso target.IsPaused(file.RootId) Then
                ' 未接続のルート（取り込みを止めた）: 取り込み済みの文書は、変わっていても残し、読みに行かない（待ち行列からも外す。つながったら突き合わせで
                ' 取り込む。02 §3.9。M4-180）
                plan.Excluded.Add(file.Path)
                If document IsNot Nothing Then
                    kept.Add(document.Id)
                    If same AndAlso Not String.Equals(document.Path, file.Path, StringComparison.Ordinal) Then plan.Renames.Add(Tuple.Create(document, file.Path))
                End If
                Return
            End If
            If included Then
                If same Then
                    kept.Add(document.Id)
                    ' 大文字小文字だけが変わった（照合用のキーは同じ）なら、表記を名前索引に合わせる
                    If Not String.Equals(document.Path, file.Path, StringComparison.Ordinal) Then plan.Renames.Add(Tuple.Create(document, file.Path))
                Else
                    candidates(file.Path) = Tuple.Create(file, document)
                    ' 違う文書は、取り込み直すときに置き換える（ここでは消さない）
                    If document IsNot Nothing Then kept.Add(document.Id)
                End If
                Return
            End If
            ' 取り込む対象でない（取り込みの待ち行列からも外す）
            plan.Excluded.Add(file.Path)
            ' クラウドのみになったが、中身は変わっていない（大きさと更新日時が同じ）なら残す
            If same AndAlso target.IncludesIgnoringCloud(file.Name, file.Flags, file.Size, file.RootId) Then
                kept.Add(document.Id)
                If Not String.Equals(document.Path, file.Path, StringComparison.Ordinal) Then plan.Renames.Add(Tuple.Create(document, file.Path))
                Return
            End If
            If document IsNot Nothing Then removed(document.Id) = document
        End Sub

        Private Shared Function MoveKey(name As String, size As Long, lastWriteTime As Long) As String
            Return If(name, String.Empty) & "|" & size.ToString(Globalization.CultureInfo.InvariantCulture) & "|" & lastWriteTime.ToString(Globalization.CultureInfo.InvariantCulture)
        End Function

        ''' <summary>1 つのトランザクションで消す文書の数の上限（大量の削除を、書き込みのロックを長く持たない・取り消しを見られる単位に分ける。B-FT-07）。</summary>
        Public Const DeleteChunkSize As Integer = 500

        ''' <summary>
        ''' 消す・書き換えるを当てる（消すのが先。取り込みは当てない）。消すのは <see cref="DeleteChunkSize"/> 件ごとにコミットし、間で取り消しを見る（途中で
        ''' 取り消すと、残りは次の突き合わせで拾い直す）。書き換えは 1 つのトランザクション。
        ''' </summary>
        Public Shared Sub Apply(connection As SqliteConnection, plan As FullTextPlan, Optional cancellation As Threading.CancellationToken = Nothing)
            If connection Is Nothing Then Throw New ArgumentNullException(NameOf(connection))
            If plan Is Nothing Then Throw New ArgumentNullException(NameOf(plan))
            If plan.Deletions.Count = 0 AndAlso plan.Renames.Count = 0 Then Return
            For start As Integer = 0 To plan.Deletions.Count - 1 Step DeleteChunkSize
                cancellation.ThrowIfCancellationRequested()
                Using transaction As SqliteTransaction = connection.BeginTransaction()
                    FullTextDocuments.Delete(connection, transaction, plan.Deletions.Skip(start).Take(DeleteChunkSize).Select(Function(document) document.Id))
                    transaction.Commit()
                End Using
            Next
            If plan.Renames.Count = 0 Then Return
            cancellation.ThrowIfCancellationRequested()
            Using transaction As SqliteTransaction = connection.BeginTransaction()
                For Each rename As Tuple(Of FullTextDocument, String) In plan.Renames
                    FullTextDocuments.Rename(connection, transaction, rename.Item1.Id, rename.Item2)
                Next
                transaction.Commit()
            End Using
        End Sub

    End Class

End Namespace
