Imports MarkdownExplorer.Core.Index

Namespace Settings

    ''' <summary>ルートにしたいパスの出どころ（検査の厳しさが違う）。</summary>
    Public Enum RootCandidateSource
        ''' <summary>利用者が入力欄に打った・フォルダの選択で選んだ（環境変数は呼び出し側が展開済み）。つながらない共有は、確かめて未接続のまま足せる。</summary>
        Typed
        ''' <summary>設定のファイルから取り込む（信用しない。環境変数を展開せず、UNC には問い合わせない。S-03）。</summary>
        Imported
    End Enum

    ''' <summary>ルートにするパスの検査の結果（02 §2.2）。</summary>
    Public Enum RootCandidateProblem
        ''' <summary>足せる。</summary>
        None
        ''' <summary>ルートにできない形（<c>\\?\</c>・相対パス・ワイルドカードなど）、取り込みでは <c>%</c> を含む形。</summary>
        BadForm
        ''' <summary>リムーバブル・光学・種類の分からないドライブ。</summary>
        UnsupportedKind
        ''' <summary>ローカルでフォルダが見つからない。</summary>
        NotFound
        ''' <summary>ローカルの場所が時間内に応えなかった（種類は分からない）。</summary>
        TimedOut
        ''' <summary>ネットワークの場所につながらない（未接続のまま足すかを、利用者に確かめる）。</summary>
        NetworkUnreachable
    End Enum

    ''' <summary>検査の結果。</summary>
    Public NotInheritable Class RootCandidateResult

        ''' <summary>そろえたパス（形が悪ければ Nothing）。</summary>
        Public ReadOnly Property Path As String
        Public ReadOnly Property Kind As RootKind?
        Public ReadOnly Property Problem As RootCandidateProblem

        Public Sub New(path As String, kind As RootKind?, problem As RootCandidateProblem)
            Me.Path = path
            Me.Kind = kind
            Me.Problem = problem
        End Sub

        ''' <summary>そのまま足せる（ネットワークでつながらない場合は、確かめてから足す）。</summary>
        Public ReadOnly Property IsAccepted As Boolean
            Get
                Return Problem = RootCandidateProblem.None
            End Get
        End Property

    End Class

    ''' <summary>
    ''' ルートを足すときの検査（02 §2.2）を 1 か所にそろえる。種類の判定とフォルダがあるかの問い合わせは、引数の関数で受ける（OS に依存しない。
    ''' 本体は <c>RootKinds.Classify</c> と属性の読み取りを渡し、テストは偽物を渡す）。問い合わせは止まることがあるので、呼び出し側が UI スレッドの外で、
    ''' 時間を区切って呼ぶ。区切りを超えたら <see cref="OnTimeout"/> で結果にする。
    ''' </summary>
    Public NotInheritable Class RootCandidateCheck

        Private Sub New()
        End Sub

        ''' <summary>
        ''' path を検査する。取り込み（<see cref="RootCandidateSource.Imported"/>）は、<c>%</c> を含むパスを拒み（展開しない）、UNC は形だけで通す
        ''' （問い合わせの関数を呼ばない）。ネットワークでつながらないとき、取り込みは足せる扱い、手で足すときは <see cref="RootCandidateProblem.NetworkUnreachable"/>。
        ''' </summary>
        ''' <param name="classify">種類の判定（ルートにできなければ Nothing）。</param>
        ''' <param name="isFolder">フォルダとしてあるか。</param>
        Public Shared Function Check(path As String, source As RootCandidateSource, classify As Func(Of String, RootKind?), isFolder As Func(Of String, Boolean)) As RootCandidateResult
            If classify Is Nothing Then Throw New ArgumentNullException(NameOf(classify))
            If isFolder Is Nothing Then Throw New ArgumentNullException(NameOf(isFolder))
            Dim input As String = If(path, "").Trim()
            ' \\?\・\\.\ の形は受け付けない（02 §2.2。ふつうの形で入力してもらう）
            If input.StartsWith("\\?\", StringComparison.Ordinal) OrElse input.StartsWith("\\.\", StringComparison.Ordinal) Then
                Return New RootCandidateResult(Nothing, Nothing, RootCandidateProblem.BadForm)
            End If
            If source = RootCandidateSource.Imported AndAlso input.IndexOf("%"c) >= 0 Then
                Return New RootCandidateResult(Nothing, Nothing, RootCandidateProblem.BadForm)
            End If
            Dim normalized As String = RootPath.Normalize(input)
            If normalized Is Nothing Then Return New RootCandidateResult(Nothing, Nothing, RootCandidateProblem.BadForm)
            If source = RootCandidateSource.Imported AndAlso RootPath.IsUnc(normalized) Then
                Return New RootCandidateResult(normalized, RootKind.Network, RootCandidateProblem.None)
            End If
            Dim kind As RootKind? = classify(normalized)
            If Not kind.HasValue Then Return New RootCandidateResult(normalized, Nothing, RootCandidateProblem.UnsupportedKind)
            If isFolder(normalized) Then Return New RootCandidateResult(normalized, kind, RootCandidateProblem.None)
            If kind.Value <> RootKind.Network Then Return New RootCandidateResult(normalized, kind, RootCandidateProblem.NotFound)
            Return New RootCandidateResult(normalized, kind, If(source = RootCandidateSource.Imported, RootCandidateProblem.None, RootCandidateProblem.NetworkUnreachable))
        End Function

        ''' <summary>
        ''' 時間内に確かめられなかったときの結果。共有は未接続として扱い（取り込みは足せる、手で足すときは確かめる）、ローカルは「応えない」
        ''' （リムーバブルなどとは言わない。B-ST-02）。normalizedPath は <see cref="Check"/> の結果の <see cref="RootCandidateResult.Path"/>。
        ''' </summary>
        Public Shared Function OnTimeout(normalizedPath As String, source As RootCandidateSource) As RootCandidateResult
            If RootPath.IsUnc(normalizedPath) Then
                Return New RootCandidateResult(normalizedPath, RootKind.Network, If(source = RootCandidateSource.Imported, RootCandidateProblem.None, RootCandidateProblem.NetworkUnreachable))
            End If
            Return New RootCandidateResult(normalizedPath, Nothing, RootCandidateProblem.TimedOut)
        End Function

        ''' <summary>
        ''' 形の検査だけをして、そろえたパスを返す（時間切れのときに、どのパスを検査していたかを知るため。形が悪ければ Nothing）。
        ''' </summary>
        Public Shared Function ShapeOf(path As String, source As RootCandidateSource) As String
            Dim input As String = If(path, "").Trim()
            If input.StartsWith("\\?\", StringComparison.Ordinal) OrElse input.StartsWith("\\.\", StringComparison.Ordinal) Then Return Nothing
            If source = RootCandidateSource.Imported AndAlso input.IndexOf("%"c) >= 0 Then Return Nothing
            Return RootPath.Normalize(input)
        End Function

        ''' <summary>結果を、利用者に見せる理由の文にする（足せるものは Nothing）。</summary>
        Public Shared Function Describe(result As RootCandidateResult) As String
            If result Is Nothing Then Throw New ArgumentNullException(NameOf(result))
            Select Case result.Problem
                Case RootCandidateProblem.BadForm
                    Return "ルートにできないパス"
                Case RootCandidateProblem.UnsupportedKind
                    Return "リムーバブル・光学・種類の分からないドライブ"
                Case RootCandidateProblem.NotFound
                    Return "フォルダが見つかりません"
                Case RootCandidateProblem.TimedOut
                    Return "応答しません"
                Case RootCandidateProblem.NetworkUnreachable
                    Return "つながりません"
                Case Else
                    Return Nothing
            End Select
        End Function

    End Class

    ''' <summary>
    ''' ピンの取り込みの確かめに出す、「今のルート・ピン・割り当て済みの共有にないサーバー名」の一覧（S-04）。取り込んだ後にサイドバーが
    ''' 勝手に接続しに行く先を、利用者が先に見られるようにする。
    ''' </summary>
    Public NotInheritable Class UnknownServers

        Private Sub New()
        End Sub

        ''' <summary>
        ''' importedPaths の UNC のパス（<c>\\server\share\…</c>）のサーバー名のうち、known のパスのサーバー名にないものを、並べて返す
        ''' （大文字小文字を区別しない・重複なし・先に出た順）。known には、今のルート・今のピン・割り当て済みのネットワークドライブの共有を渡す。
        ''' </summary>
        Public Shared Function Find(importedPaths As IEnumerable(Of String), known As IEnumerable(Of String)) As List(Of String)
            If importedPaths Is Nothing Then Throw New ArgumentNullException(NameOf(importedPaths))
            Dim knownNames As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            If known IsNot Nothing Then
                For Each path As String In known
                    Dim name As String = ServerOf(path)
                    If name IsNot Nothing Then knownNames.Add(name)
                Next
            End If
            Dim result As New List(Of String)()
            Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            For Each path As String In importedPaths
                Dim name As String = ServerOf(path)
                If name IsNot Nothing AndAlso Not knownNames.Contains(name) AndAlso seen.Add(name) Then result.Add(name)
            Next
            Return result
        End Function

        ''' <summary>UNC のパスのサーバー名（UNC でなければ Nothing）。<c>\\?\UNC\server\…</c> の形も扱う。</summary>
        Public Shared Function ServerOf(path As String) As String
            If String.IsNullOrEmpty(path) Then Return Nothing
            Dim rest As String = path
            If rest.StartsWith("\\?\UNC\", StringComparison.OrdinalIgnoreCase) Then
                rest = rest.Substring(8)
            ElseIf rest.StartsWith("\\", StringComparison.Ordinal) AndAlso Not rest.StartsWith("\\?\", StringComparison.Ordinal) AndAlso Not rest.StartsWith("\\.\", StringComparison.Ordinal) Then
                rest = rest.Substring(2)
            Else
                Return Nothing
            End If
            Dim slash As Integer = rest.IndexOf("\"c)
            Dim name As String = If(slash < 0, rest, rest.Substring(0, slash)).Trim()
            Return If(name.Length = 0, Nothing, name)
        End Function

    End Class

End Namespace
