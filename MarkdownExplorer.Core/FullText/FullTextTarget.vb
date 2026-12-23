Imports MarkdownExplorer.Core.Index

Namespace FullText

    ''' <summary>
    ''' 本文索引に取り込む文書かの判定（02 §3.9。M3-02）: Markdown の拡張子（02 §1）のファイルで、2MB 以下、本文索引が ON のルートの中、クラウドのみでない。
    ''' 名前索引の項目の値（名前・属性・大きさ・ルートの番号）だけで決める（ファイルは読まない）。設定やルートが変わったら作り直す。どのスレッドから使ってもよい
    ''' （作った後は変えない）。
    ''' </summary>
    Public NotInheritable Class FullTextTarget

        ''' <summary>取り込む文書の大きさの上限（02 §3.9 の 2MB）。</summary>
        Public Const MaxBytes As Long = 2L * 1024 * 1024

        Private ReadOnly _extensions As HashSet(Of String)
        Private ReadOnly _rootIds As HashSet(Of UShort)
        Private ReadOnly _pausedRootIds As HashSet(Of UShort)
        Private ReadOnly _unsettledRootPaths As List(Of String)

        ''' <param name="markdownExtensions">Markdown の拡張子（「.md」の形。大文字小文字は区別しない）。</param>
        ''' <param name="rootIds">
        ''' 本文索引が ON のルートの、名前索引でのルートの番号（<see cref="IndexService.GetFullTextRootIds"/>）。Nothing なら、ルートがまだ決まっていない
        ''' （起動の途中・索引の更新を止めた起動。<see cref="IsDetermined"/>）。
        ''' </param>
        ''' <param name="pausedRootIds">
        ''' 取り込みを止めるルート（未接続のルート。<see cref="IndexService.GetUnavailableRootIds"/>）の番号。Nothing なら止めない。02 §3.9。M4-180。
        ''' </param>
        ''' <param name="unsettledRootPaths">
        ''' 名前索引がそろっていないルート（まだスキャンし終えていない・スキャンしている途中）のパス。名前索引に項目がまだない文書を「消えた」と見ないため、
        ''' このルートの配下の文書は、突き合わせで消さない（B-FT-01。M4-303）。Nothing なら、なし。
        ''' </param>
        ''' <param name="scanInProgress">スキャンが走っている（突き合わせを、終わるまで延ばす。M4-303）。</param>
        Public Sub New(markdownExtensions As IEnumerable(Of String), rootIds As IEnumerable(Of UShort), Optional pausedRootIds As IEnumerable(Of UShort) = Nothing,
                       Optional unsettledRootPaths As IEnumerable(Of String) = Nothing, Optional scanInProgress As Boolean = False)
            If markdownExtensions Is Nothing Then Throw New ArgumentNullException(NameOf(markdownExtensions))
            _unsettledRootPaths = If(unsettledRootPaths Is Nothing, New List(Of String)(), unsettledRootPaths.Where(Function(path) Not String.IsNullOrEmpty(path)).ToList())
            Me.ScanInProgress = scanInProgress
            _extensions = New HashSet(Of String)(markdownExtensions.Where(Function(extension) Not String.IsNullOrEmpty(extension)), StringComparer.OrdinalIgnoreCase)
            IsDetermined = rootIds IsNot Nothing
            _rootIds = If(rootIds Is Nothing, New HashSet(Of UShort)(), New HashSet(Of UShort)(rootIds))
            _pausedRootIds = If(pausedRootIds Is Nothing, New HashSet(Of UShort)(), New HashSet(Of UShort)(pausedRootIds))
        End Sub

        ''' <summary>名前索引がそろっていないルートのパス（配下の文書は、突き合わせで消さない。M4-303）。</summary>
        Public ReadOnly Property UnsettledRootPaths As IReadOnlyList(Of String)
            Get
                Return _unsettledRootPaths
            End Get
        End Property

        ''' <summary>まだ 1 度もスキャンし終えていないルートをスキャンしている（突き合わせは、終わるまで延ばす。スキャン済みのルートの再スキャンでは延ばさない。長引いたときの上限は <see cref="FullTextService.MaxReconcileDeferral"/>）。</summary>
        Public ReadOnly Property ScanInProgress As Boolean

        ''' <summary>
        ''' ルートごとの状態（<see cref="IndexService.GetRootSummaries"/>）から、名前索引がそろっていないルートのパス（スキャンし終えていない・スキャンしている
        ''' 途中。<see cref="UnsettledRootPaths"/>）を選ぶ。scanning には、まだ 1 度もスキャンし終えていないルートをスキャンしているか（<see cref="ScanInProgress"/>）を返す。M4-303。
        ''' </summary>
        Public Shared Function UnsettledRoots(summaries As IDictionary(Of String, RootSummary), ByRef scanning As Boolean) As List(Of String)
            Dim result As New List(Of String)()
            scanning = False
            If summaries Is Nothing Then Return result
            For Each summary As RootSummary In summaries.Values
                If summary.Scanning AndAlso Not summary.Scanned Then scanning = True
                If summary.Scanning OrElse Not summary.Scanned Then result.Add(summary.Path)
            Next
            Return result
        End Function

        ''' <summary>
        ''' 本文索引が ON のルートが決まっている（M3-49）。決まっていない間は、名前索引と突き合わせない・変更を当てない（写しが空になり、取り込み済みの
        ''' 文書をすべて消してしまうため。<see cref="FullTextReconciler.Gather"/>・<see cref="FullTextChangePlanner.Plan"/> は受け付けない）。検索は、
        ''' 取り込み済みの文書をすべて対象として行う（<see cref="HasRoots"/>・<see cref="IncludesRoot"/> は True）。
        ''' </summary>
        Public ReadOnly Property IsDetermined As Boolean

        ''' <summary>本文索引が ON のルートがあるか（なければ、何も取り込まない）。ルートがまだ決まっていなければ True（検索で「ON のルートがない」と知らせない）。</summary>
        Public ReadOnly Property HasRoots As Boolean
            Get
                Return Not IsDetermined OrElse _rootIds.Count > 0
            End Get
        End Property

        ''' <summary>name が Markdown の拡張子か（名前だけで決める）。</summary>
        Public Function IsMarkdownName(name As String) As Boolean
            If String.IsNullOrEmpty(name) Then Return False
            Dim dot As Integer = name.LastIndexOf("."c)
            Return dot >= 0 AndAlso _extensions.Contains(name.Substring(dot))
        End Function

        ''' <summary>
        ''' 名前索引の項目 item の名前が Markdown の拡張子か（名前の文字列を作らずに見る。突き合わせで、すべての項目について見るため。M3-03a）。
        ''' </summary>
        Public Function IsMarkdownEntry(index As NameIndex, item As Integer) As Boolean
            For Each extension As String In _extensions
                If index.NameEndsWith(item, extension) Then Return True
            Next
            Return False
        End Function

        ''' <summary>rootId のルートの本文索引が ON か（ルートがまだ決まっていなければ True。検索の範囲の判定のため）。</summary>
        Public Function IncludesRoot(rootId As UShort) As Boolean
            Return Not IsDetermined OrElse _rootIds.Contains(rootId)
        End Function

        ''' <summary>
        ''' 名前索引の項目を取り込むか（クラウドのみかは見ない。<see cref="Includes"/> の前段）: ファイルで、Markdown の拡張子、2MB 以下、本文索引が ON のルートの中。
        ''' </summary>
        Public Function IncludesIgnoringCloud(name As String, flags As EntryFlags, size As Long, rootId As UShort) As Boolean
            If (flags And (EntryFlags.Directory Or EntryFlags.Deleted)) <> 0 Then Return False
            If size > MaxBytes OrElse Not IncludesRoot(rootId) Then Return False
            Return IsMarkdownName(name)
        End Function

        ''' <summary>名前索引の項目を取り込むか（<see cref="IncludesIgnoringCloud"/> に加えて、クラウドのみでない。勝手にダウンロードさせない。04 §9）。</summary>
        Public Function Includes(name As String, flags As EntryFlags, size As Long, rootId As UShort) As Boolean
            Return (flags And EntryFlags.CloudOnly) = 0 AndAlso IncludesIgnoringCloud(name, flags, size, rootId)
        End Function

        ''' <summary>rootId のルートの取り込みを止めているか（未接続のルート。02 §3.9。M4-180）。</summary>
        Public Function IsPaused(rootId As UShort) As Boolean
            Return _pausedRootIds.Contains(rootId)
        End Function

        ''' <summary>
        ''' 名前索引の項目を、今取り込みに積むか（<see cref="Includes"/> で、ルートの取り込みを止めていない。止めたルートの文書は、対象のまま〔取り込み済みの
        ''' 文書は残し、検索の範囲にも入れる〕読みに行かない。M4-180）。
        ''' </summary>
        Public Function ShouldIngest(name As String, flags As EntryFlags, size As Long, rootId As UShort) As Boolean
            Return Includes(name, flags, size, rootId) AndAlso Not IsPaused(rootId)
        End Function

    End Class

End Namespace
