Imports System.Threading
Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Settings
Imports MarkdownExplorer.Platform

''' <summary>
''' 独自スタイル（02 §7.8・04 §7。M4-74）の一覧と、選んでいる独自スタイルの中身を、アプリで 1 つにまとめて覚える。プレビュー・ビューワはこれを使い、
''' ウィンドウごとには読まない。列挙と読み込みは、場所ごとの関所を通して UI スレッドの外で行う。読み直して中身が替わったら、開いているエクスプローラ
''' （プレビュー）とビューワのフォームへ当て直しを配る（PDF に出力するウィンドウには配らない。開いたときの写しのため。02 §7.6）。
''' UI スレッドで使う（結果も UI スレッドで受ける）。
''' </summary>
Friend NotInheritable Class UserStyleService

    ''' <summary>ある時点の独自スタイル（変えない）。</summary>
    Friend NotInheritable Class Snapshot

        Friend Sub New(folder As String, name As String, list As UserStyleList, listProblem As String, style As UserStyleRead)
            Me.Folder = folder
            Me.Name = name
            Me.List = list
            Me.ListProblem = listProblem
            Me.Style = style
        End Sub

        ''' <summary>スタイルのフォルダ（設定が空なら既定）。</summary>
        Friend ReadOnly Property Folder As String

        ''' <summary>選んでいる独自スタイルの名前（なし・使えない名前なら Nothing）。</summary>
        Friend ReadOnly Property Name As String

        ''' <summary>フォルダの独自スタイルの一覧（列挙できなかったら Nothing）。</summary>
        Friend ReadOnly Property List As UserStyleList

        ''' <summary>一覧を列挙できなかった理由（列挙できたら Nothing）。</summary>
        Friend ReadOnly Property ListProblem As String

        ''' <summary>選んでいる独自スタイルを読んだ結果（選んでいなければ Nothing）。</summary>
        Friend ReadOnly Property Style As UserStyleRead

        ''' <summary>当てる CSS（なし・読めなければ Nothing）。</summary>
        Friend ReadOnly Property Css As String
            Get
                Return If(Style Is Nothing, Nothing, Style.Css)
            End Get
        End Property

        ''' <summary>読めなかったときの、ビューワのステータスバーに出す知らせ（読めた・選んでいなければ Nothing）。</summary>
        Friend ReadOnly Property Notice As String
            Get
                If Style Is Nothing OrElse Style.Problem Is Nothing Then Return Nothing
                Return NoticePrefix & Name & "」を読めませんでした（" & Style.Problem & "）"
            End Get
        End Property

        ''' <summary>当てるもの（名前・CSS・読めなかった理由）が同じか。</summary>
        Friend Function SameStyleAs(other As Snapshot) As Boolean
            If other Is Nothing Then Return False
            Return String.Equals(Name, other.Name, StringComparison.Ordinal) AndAlso String.Equals(Css, other.Css, StringComparison.Ordinal) AndAlso
                   String.Equals(If(Style Is Nothing, Nothing, Style.Problem), If(other.Style Is Nothing, Nothing, other.Style.Problem), StringComparison.Ordinal)
        End Function

        ''' <summary>一覧（列挙できなかった理由を含む）が同じか。</summary>
        Friend Function SameListAs(other As Snapshot) As Boolean
            If other Is Nothing OrElse Not String.Equals(ListProblem, other.ListProblem, StringComparison.Ordinal) Then Return False
            If List Is Nothing OrElse other.List Is Nothing Then Return List Is other.List
            Return List.SameAs(other.List)
        End Function

    End Class

    ''' <summary>独自スタイルの知らせの書き出し（ステータスバーの知らせが独自スタイルのものかを見分ける）。</summary>
    Friend Const NoticePrefix As String = "独自スタイル「"

    ''' <summary>最後に読み終えたもの（まだ読んでいなければ Nothing）。</summary>
    Private _current As Snapshot

    ''' <summary>読んでいる途中のもの（なければ Nothing）と、その相手。</summary>
    Private _loading As Task(Of Snapshot)
    Private _loadingFolder As String
    Private _loadingName As String

    ''' <summary>読み込みを始めた回数（古い読み込みの結果を捨てる）。</summary>
    Private _version As Integer

    ''' <summary>一覧が替わった（[Style] のメニュー・設定のページが受ける。UI スレッド）。</summary>
    Friend Event ListChanged As EventHandler

    ''' <summary>最後に読み終えたもの（まだ読んでいなければ Nothing）。</summary>
    Friend ReadOnly Property Current As Snapshot
        Get
            Return _current
        End Get
    End Property

    ''' <summary>
    ''' 今の設定の独自スタイルを返す。読み終えていて設定と合っていれば、すぐに返す（返す Task は終わっている）。読んでいる途中ならそれを待ち、設定と
    ''' 合っていなければ読み始める。待つ間に新しい読み込みが始まったら、そちらを待つ。
    ''' </summary>
    Friend Async Function GetAsync() As Task(Of Snapshot)
        Dim folder As String = Nothing
        Dim name As String = Nothing
        Selection(folder, name)
        If _loading Is Nothing AndAlso Matches(_current, folder, name) Then Return _current
        If _loading Is Nothing OrElse Not SameSelection(_loadingFolder, _loadingName, folder, name) Then StartLoad(folder, name)
        Return Await WaitLatestAsync()
    End Function

    ''' <summary>
    ''' 読み直す（設定を替えた・フォルダを作った・確かめたいとき）。読み終えて、当てるものが前と替わっていれば、開いているウィンドウへ当て直しを配る。
    ''' </summary>
    Friend Async Function RefreshAsync() As Task(Of Snapshot)
        Dim folder As String = Nothing
        Dim name As String = Nothing
        Selection(folder, name)
        StartLoad(folder, name)
        Return Await WaitLatestAsync()
    End Function

    ''' <summary>読んでいる途中のものを、いちばん新しいものまで待つ。</summary>
    Private Async Function WaitLatestAsync() As Task(Of Snapshot)
        Do
            Dim loading As Task(Of Snapshot) = _loading
            If loading Is Nothing Then Return _current
            Dim result As Snapshot = Await loading
            If _loading Is Nothing OrElse _loading Is loading Then Return If(_current, result)
        Loop
    End Function

    Private Sub StartLoad(folder As String, name As String)
        _version += 1
        _loadingFolder = folder
        _loadingName = name
        _loading = LoadAndPublishAsync(folder, name, _version)
    End Sub

    ''' <summary>
    ''' 読み、新しい読み込みが始まっていなければ覚えて、替わったものを知らせる。想定外の例外でも、読み込み中の印（<c>_loading</c>）を戻し、独自スタイルなし
    ''' （読めなかった）として覚える（壊れた読み込みを待ち続けない。次の読み直しで試し直す）。
    ''' </summary>
    Private Async Function LoadAndPublishAsync(folder As String, name As String, version As Integer) As Task(Of Snapshot)
        Dim snapshot As Snapshot
        Try
            snapshot = Await LoadAsync(folder, name)
        Catch ex As Exception
            ' 想定外（記録して、読めなかったものとして扱う）
            AppServices.Log.Write(LogLevel.Error, "独自スタイルを読めなかった（想定外）: " & folder, ex)
            Const Problem As String = "読めませんでした（ログを確認してください）"
            snapshot = New Snapshot(folder, name, Nothing, Problem, If(name Is Nothing, Nothing, UserStyleRead.Failed(Problem)))
        End Try
        If version <> _version Then Return snapshot
        Dim previous As Snapshot = _current
        _current = snapshot
        _loading = Nothing
        If previous Is Nothing OrElse Not snapshot.SameStyleAs(previous) Then Record(snapshot)
        If previous IsNot Nothing Then
            If Not snapshot.SameListAs(previous) Then
                Try
                    RaiseEvent ListChanged(Me, EventArgs.Empty)
                Catch ex As Exception
                    ' 想定外（記録して続ける。受けた側の表示は、次に開いたときに合う）
                    AppServices.Log.Write(LogLevel.Error, "独自スタイルの一覧の変更を知らせられなかった", ex)
                End Try
            End If
            If Not snapshot.SameStyleAs(previous) Then ApplyToOpenWindows()
        End If
        Return snapshot
    End Function

    ''' <summary>フォルダを列挙し、選んでいるものを読む（どちらも関所を通して UI スレッドの外で）。想定内の失敗は理由にする。</summary>
    Private Shared Async Function LoadAsync(folder As String, name As String) As Task(Of Snapshot)
        Dim list As UserStyleList = Nothing
        Dim listProblem As String = Nothing
        Try
            Dim listed As GateResult(Of UserStyleList) = Await AppServices.PreviewReads.RunAsync(folder, Function() UserStyleCatalog.List(folder, New Win32DirectoryEnumerator(), CancellationToken.None))
            If listed.Outcome = GateOutcome.Completed Then
                list = listed.Value
                If list.Omitted > 0 Then AppServices.Log.Write(LogLevel.Warning, "独自スタイルが多いので、" & UserStyleCatalog.MaxStyles & " 個を超える " & list.Omitted & " 個は一覧に出さない: " & folder)
            Else
                listProblem = "時間内に読めませんでした"
            End If
        Catch ex As Exception When LocationChecker.IsExpected(ex)
            listProblem = DocumentReader.FailureText(ex, folder).TrimEnd("。"c)
            AppServices.Log.Write(LogLevel.Warning, "スタイルのフォルダを列挙できなかった: " & folder & "（" & ex.GetType().Name & "）")
        End Try
        Dim style As UserStyleRead = Nothing
        If name IsNot Nothing Then
            Dim path As String = UserStyleCatalog.PathFor(folder, name)
            Try
                Dim reader As New FileAttributesReader()
                Dim result As GateResult(Of UserStyleRead) = Await AppServices.PreviewReads.RunAsync(path, Function() UserStyleSheet.Read(path, reader))
                style = If(result.Outcome = GateOutcome.Completed, result.Value, UserStyleRead.Failed("時間内に読めませんでした"))
            Catch ex As Exception When LocationChecker.IsExpected(ex)
                ' 見つからない・アクセス拒否・切断など（想定内）
                style = UserStyleRead.Failed(DocumentReader.FailureText(ex, path).TrimEnd("。"c))
            End Try
        End If
        Return New Snapshot(folder, name, list, listProblem, style)
    End Function

    ''' <summary>読んだ結果を記録に残す（当てるものが替わったときだけ）。</summary>
    Private Shared Sub Record(snapshot As Snapshot)
        If snapshot.Style Is Nothing Then
            AppServices.Log.Write(LogLevel.Info, "独自スタイルなし（スタイルのフォルダ: " & snapshot.Folder & "）")
        ElseIf snapshot.Style.Problem IsNot Nothing Then
            AppServices.Log.Write(LogLevel.Warning, "独自スタイルを読まなかった（" & snapshot.Style.Problem & "）: " & UserStyleCatalog.PathFor(snapshot.Folder, snapshot.Name))
        Else
            AppServices.Log.Write(LogLevel.Info, "独自スタイルを読んだ（" & snapshot.Style.Css.Length & " 文字）: " & UserStyleCatalog.PathFor(snapshot.Folder, snapshot.Name))
        End If
    End Sub

    ''' <summary>
    ''' 開いているエクスプローラ（プレビュー）とビューワのフォームへ、独自スタイルの当て直しを配る（PDF に出力するウィンドウには配らない）。1 つのウィンドウで
    ''' 失敗しても、ほかのウィンドウには配る。
    ''' </summary>
    Private Shared Sub ApplyToOpenWindows()
        For Each window As Form In Application.OpenForms.Cast(Of Form)().ToList()
            Try
                Dim explorer As ExplorerForm = TryCast(window, ExplorerForm)
                If explorer IsNot Nothing Then explorer.UserStyleChanged()
                Dim viewer As ViewerForm = TryCast(window, ViewerForm)
                If viewer IsNot Nothing Then viewer.UserStyleChanged()
            Catch ex As Exception
                ' 想定外（記録して、ほかのウィンドウには配る。ウィンドウを開き直せば効く）
                AppServices.Log.Write(LogLevel.Error, "独自スタイルを、開いているウィンドウへ当て直せなかった", ex)
            End Try
        Next
    End Sub

    ''' <summary>今の設定のスタイルのフォルダと、選んでいる名前（なし・使えない名前なら Nothing）。</summary>
    Private Shared Sub Selection(ByRef folder As String, ByRef name As String)
        Dim viewer As ViewerSettings = AppServices.Settings.Viewer
        folder = UserStyleCatalog.ResolveFolder(viewer.StylesFolder, AppServices.Paths.StylesFolder)
        Dim selected As String = If(viewer.UserStyle, "").Trim()
        name = If(UserStyleCatalog.CheckName(selected) = UserStyleNameProblem.None, selected, Nothing)
    End Sub

    Private Shared Function Matches(snapshot As Snapshot, folder As String, name As String) As Boolean
        Return snapshot IsNot Nothing AndAlso SameSelection(snapshot.Folder, snapshot.Name, folder, name)
    End Function

    Private Shared Function SameSelection(folderA As String, nameA As String, folderB As String, nameB As String) As Boolean
        Return String.Equals(folderA, folderB, StringComparison.OrdinalIgnoreCase) AndAlso String.Equals(nameA, nameB, StringComparison.Ordinal)
    End Function

End Class
