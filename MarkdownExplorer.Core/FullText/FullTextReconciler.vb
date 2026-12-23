Imports MarkdownExplorer.Core.Index

Namespace FullText

    ''' <summary>
    ''' 本文索引と名前索引の突き合わせ（02 §3.9。M3-03a）。起動時（fulltext.db を作り直したときも）・ルートの本文索引の ON／OFF などルートの設定を変えた
    ''' とき・Markdown の拡張子を変えたとき・スキャンを終えたとき（スキャンで変わった項目は、変更の知らせが来ないため）に、名前索引の今の状態と取り込み済みの
    ''' 文書の差分だけを当てる。
    '''
    ''' 名前索引を 1 回なめて、本文索引が ON のルートの Markdown の拡張子のファイルを写し（<see cref="Gather"/>。索引の読み取りのロックの中で）、全体の写し
    ''' （<see cref="FullTextChangeFacts.Everything"/>）として、変更の当て方と同じ規則（<see cref="FullTextChangePlanner.Plan"/>）で、すべての取り込み済みの
    ''' 文書と比べる。対象で、まだない・大きさか更新日時が違う文書は取り込み、写しにない文書（消えた・ルートを外した・本文索引を OFF にした・Markdown の
    ''' 拡張子でなくなった）は消す。
    ''' </summary>
    Public NotInheritable Class FullTextReconciler

        Private Sub New()
        End Sub

        ''' <summary>
        ''' 名前索引の全体を写す（索引の読み取りのロックの中で呼ぶ。I/O はしない）。本文索引が OFF のルートの項目は写さない（その文書は、写しにないので消える）。
        ''' </summary>
        Public Shared Function Gather(index As NameIndex, target As FullTextTarget) As List(Of FullTextChangeFacts)
            If index Is Nothing Then Throw New ArgumentNullException(NameOf(index))
            If target Is Nothing Then Throw New ArgumentNullException(NameOf(target))
            If Not target.IsDetermined Then Throw New InvalidOperationException("本文索引が ON のルートが、まだ決まっていません（M3-49）。")
            Dim files As New List(Of FullTextIndexItem)()
            If target.HasRoots Then
                ' 名前の文字列は Markdown の拡張子のものだけ作り、パスは親のフォルダのパスを使い回して作る（100 万件をなめる間、名前索引の書き換えを待たせる
                ' ので、文字列を作る数を減らす）
                Dim folderPaths As New Dictionary(Of Integer, String)()
                For item As Integer = 0 To index.Count - 1
                    Dim flags As EntryFlags = index.GetFlags(item)
                    If (flags And (EntryFlags.Deleted Or EntryFlags.Directory)) <> 0 Then Continue For
                    Dim rootId As UShort = index.GetRootId(item)
                    If Not target.IncludesRoot(rootId) OrElse Not target.IsMarkdownEntry(index, item) Then Continue For
                    Dim parent As Integer = index.GetParent(item)
                    Dim folder As String = Nothing
                    If Not folderPaths.TryGetValue(parent, folder) Then
                        folder = index.GetFullPath(parent)
                        folderPaths(parent) = folder
                    End If
                    Dim name As String = index.GetName(item)
                    Dim path As String = If(folder.EndsWith("\", StringComparison.Ordinal), folder & name, folder & "\" & name)
                    files.Add(New FullTextIndexItem(path, name, flags, index.GetSize(item), index.GetLastWriteTime(item), rootId))
                Next
            End If
            ' スキャンし終えていないルートの配下の文書は、写しになくても消さない（B-FT-01）
            Return New List(Of FullTextChangeFacts) From {FullTextChangeFacts.Everything(files, target.UnsettledRootPaths)}
        End Function

    End Class

End Namespace
