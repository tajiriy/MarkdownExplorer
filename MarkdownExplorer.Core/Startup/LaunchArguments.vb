Imports System.IO
Imports MarkdownExplorer.Core.FileSystem

Namespace Startup

    ''' <summary>起動の引数で開くものの種類（02 §1・§9。M2-56）。</summary>
    Public Enum LaunchTargetKind
        ''' <summary>開くものの指定がない（引数なし・オプションだけ・診断用のコマンド）。</summary>
        None
        ''' <summary>Markdown のファイル（ビューワで開く）。</summary>
        Markdown
        ''' <summary>フォルダか、Markdown でないファイル（エクスプローラで開く。ファイルなら、その場所で選ぶ）。</summary>
        Location
        ''' <summary>開かない（相対パス・使えない形）。<see cref="LaunchRequest.Problem"/> に理由。</summary>
        Rejected
    End Enum

    ''' <summary>起動の引数を解釈した結果。</summary>
    Public NotInheritable Class LaunchRequest

        Friend Sub New(kind As LaunchTargetKind, path As String, newWindow As Boolean, problem As String, ignored As List(Of String), isDiagnostics As Boolean,
                       Optional updatedFrom As String = Nothing, Optional updateFailed As Boolean = False)
            Me.Kind = kind
            Me.Path = path
            Me.NewWindow = newWindow
            Me.Problem = problem
            IgnoredArguments = ignored.AsReadOnly()
            Me.IsDiagnostics = isDiagnostics
            Me.UpdatedFrom = updatedFrom
            Me.UpdateFailed = updateFailed
        End Sub

        ''' <summary><c>--updated-from=X.Y.Z</c>（更新用の exe が、更新した新しい版を起動するときに付ける。02 §11.3 の 10）の版。なければ Nothing。</summary>
        Public ReadOnly Property UpdatedFrom As String

        ''' <summary><c>--update-failed</c>（更新用の exe が、置き換えに失敗して元の版を起動するときに付ける。02 §11.3 の 11）。</summary>
        Public ReadOnly Property UpdateFailed As Boolean

        Public ReadOnly Property Kind As LaunchTargetKind

        ''' <summary>開くパス（フルパス。末尾の区切りは除く）。Rejected なら、指定されたままの文字。</summary>
        Public ReadOnly Property Path As String

        ''' <summary><c>--new-window</c>（既存のウィンドウを使い回さず、新しいウィンドウで開く）。</summary>
        Public ReadOnly Property NewWindow As Boolean

        ''' <summary>開かない理由（画面に出す文。Rejected のときだけ）。</summary>
        Public ReadOnly Property Problem As String

        ''' <summary>使わなかった引数（知らないオプション・2 つ目以降のパス・診断用のコマンド）。記録に残す。</summary>
        Public ReadOnly Property IgnoredArguments As IReadOnlyList(Of String)

        ''' <summary>診断用のコマンド（<c>--diag-</c> で始まる引数）を含んでいた（何も開かない。M2-56）。</summary>
        Public ReadOnly Property IsDiagnostics As Boolean

    End Class

    ''' <summary>
    ''' 起動の引数（02 §9。M2-56）を解釈する。Markdown の拡張子のファイルはビューワ、それ以外（フォルダ・ほかのファイル）はエクスプローラで開く。<c>--new-window</c>
    ''' で新しいウィンドウにする。パスはフルパスにし（<c>..</c> を除く。ディスクは見ない）、相対パスは、基準のフォルダ（1 つ目の起動の今のフォルダ）があるときだけ解く
    ''' （2 つ目の起動から届いた相対パスは、2 つ目の今のフォルダが渡らないので開かない。技術検証 T8）。<c>--diag-</c> で始まる引数があれば、何も開かずに記録だけする
    ''' （2 つ目の起動の <c>--diag-scan C:\</c> で C:\ を開かないように。先頭が <c>--diag-</c> の起動は単一インスタンスの判定を通らないので、ここへ来るのは、
    ''' 先頭以外に <c>--diag-</c> がある起動と、判定を通していた古い版の exe から渡ってきた起動）。
    ''' </summary>
    Public NotInheritable Class LaunchArguments

        Private Sub New()
        End Sub

        ''' <summary>新しいウィンドウで開くオプション。</summary>
        Public Const NewWindowOption As String = "--new-window"

        ''' <summary>診断用のコマンドの頭。</summary>
        Public Const DiagnosticsPrefix As String = "--diag-"

        ''' <summary>更新した新しい版を起動するときのオプションの頭（<c>--updated-from=X.Y.Z</c>。1 語の形。02 §9・§11.3）。</summary>
        Public Const UpdatedFromPrefix As String = "--updated-from="

        ''' <summary>置き換えに失敗して元の版を起動するときのオプション（02 §9・§11.3）。</summary>
        Public Const UpdateFailedOption As String = "--update-failed"

        Private Const ExtendedPrefix As String = "\\?\"
        Private Const DevicePrefix As String = "\\.\"

        ''' <summary>
        ''' arguments（実行ファイルを除いた引数）を解釈する。currentFolder は相対パスを解く基準（2 つ目の起動から届いた引数では Nothing）。markdownExtensions は
        ''' Markdown の拡張子（設定）。
        ''' </summary>
        Public Shared Function Parse(arguments As IEnumerable(Of String), currentFolder As String, markdownExtensions As IEnumerable(Of String)) As LaunchRequest
            Dim newWindow As Boolean = False
            Dim target As String = Nothing
            Dim targetPosition As Integer = 0
            Dim ignored As New List(Of String)()
            Dim diagnostics As Boolean = False
            Dim updatedFrom As String = Nothing
            Dim updateFailed As Boolean = False
            For Each argument As String In If(arguments, Enumerable.Empty(Of String)())
                If argument Is Nothing Then Continue For
                Dim text As String = argument.Trim()
                If text.Length = 0 Then Continue For
                If text.StartsWith(DiagnosticsPrefix, StringComparison.OrdinalIgnoreCase) Then diagnostics = True
                If String.Equals(text, NewWindowOption, StringComparison.OrdinalIgnoreCase) Then
                    newWindow = True
                ElseIf text.StartsWith(UpdatedFromPrefix, StringComparison.OrdinalIgnoreCase) AndAlso
                       Update.ReleaseInfo.ParseTag("v" & text.Substring(UpdatedFromPrefix.Length).Trim().Trim(""""c)) IsNot Nothing Then
                    ' 版は X.Y.Z の形だけを受ける（画面に出すため。形の違うものは、知らないオプションとして記録だけする）
                    updatedFrom = text.Substring(UpdatedFromPrefix.Length).Trim().Trim(""""c)
                ElseIf String.Equals(text, UpdateFailedOption, StringComparison.OrdinalIgnoreCase) Then
                    updateFailed = True
                ElseIf text.StartsWith("--", StringComparison.Ordinal) OrElse target IsNot Nothing Then
                    ignored.Add(text)
                Else
                    target = text
                    targetPosition = ignored.Count
                End If
            Next
            If diagnostics Then
                ' 診断用のコマンドの引数（パスを含む）は、何も解釈しない（記録には元の順で残す）
                If target IsNot Nothing Then ignored.Insert(targetPosition, target)
                Return New LaunchRequest(LaunchTargetKind.None, Nothing, newWindow, Nothing, ignored, isDiagnostics:=True)
            End If
            If target Is Nothing Then Return New LaunchRequest(LaunchTargetKind.None, Nothing, newWindow, Nothing, ignored, False, updatedFrom, updateFailed)
            Dim unquoted As String = target.Trim(""""c).Trim()
            ' 引用符で囲んだドライブの直下（"C:\"）は、末尾の \" が引用符の印として読まれ、C:" で届く。ドライブの文字と : だけなら、直下として扱う（B-QA-04）
            If unquoted.Length = 2 AndAlso unquoted(1) = ":"c AndAlso Char.IsLetter(unquoted(0)) AndAlso target.TrimEnd().EndsWith("""", StringComparison.Ordinal) Then unquoted &= "\"
            Dim full As String = Nothing
            Dim problem As String = Resolve(unquoted, currentFolder, full)
            If problem IsNot Nothing Then Return New LaunchRequest(LaunchTargetKind.Rejected, unquoted, newWindow, problem, ignored, False, updatedFrom, updateFailed)
            Dim kind As LaunchTargetKind = If(IsMarkdown(full, markdownExtensions), LaunchTargetKind.Markdown, LaunchTargetKind.Location)
            Return New LaunchRequest(kind, full, newWindow, Nothing, ignored, False, updatedFrom, updateFailed)
        End Function

        ''' <summary>path をフルパスにする（できなければ、理由を返す）。</summary>
        Private Shared Function Resolve(path As String, currentFolder As String, ByRef full As String) As String
            If path.Length = 0 Then Return "開くパスが空です"
            If path.StartsWith(ExtendedPrefix, StringComparison.Ordinal) OrElse path.StartsWith(DevicePrefix, StringComparison.Ordinal) Then
                ' 長いパスの形（\\?\C:\…・\\?\UNC\…）は、通常の形に戻す。デバイスのパス（\\.\）・ボリュームの GUID の形などは開かない
                Dim normal As String = If(path.StartsWith(ExtendedPrefix, StringComparison.Ordinal), LongPath.ToNormal(path), path)
                If normal.StartsWith(ExtendedPrefix, StringComparison.Ordinal) OrElse normal.StartsWith(DevicePrefix, StringComparison.Ordinal) OrElse
                   Not IsFullyQualified(normal) Then
                    Return "開けないパスです: " & path
                End If
                path = normal
            End If
            Try
                Dim combined As String
                If IsFullyQualified(path) Then
                    combined = path
                ElseIf currentFolder Is Nothing OrElse Not IsFullyQualified(currentFolder) Then
                    Return "相対パスは開けません。フルパスで指定してください: " & path
                Else
                    combined = System.IO.Path.Combine(currentFolder, path)
                End If
                ' ..・. を除く（ディスクは見ない）。末尾の区切りは除く（ドライブの直下は C:\ のまま）
                ' 文字の上だけで解く（Path.GetFullPath は、~ を含む UNC へ問い合わせて接続を出す。S-01）
                Dim normalized As String = FolderPath.Normalize(FolderPath.Canonicalize(combined))
                If String.IsNullOrEmpty(normalized) Then Return "開けないパスです: " & path
                full = normalized
                Return Nothing
            Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException OrElse TypeOf ex Is PathTooLongException OrElse
                                       TypeOf ex Is Security.SecurityException
                Return "開けないパスです: " & path
            End Try
        End Function

        ''' <summary>
        ''' ドライブ文字からの絶対パス（<c>C:\…</c>）か UNC（<c>\\server\share…</c>）か。<c>C:a</c>・<c>\a</c> のように、今のフォルダ・ドライブで意味が変わる形は含めない。
        ''' </summary>
        Public Shared Function IsFullyQualified(path As String) As Boolean
            If String.IsNullOrEmpty(path) Then Return False
            If path.StartsWith("\\", StringComparison.Ordinal) Then Return path.Length > 2
            Return path.Length >= 3 AndAlso Char.IsLetter(path(0)) AndAlso path(1) = ":"c AndAlso (path(2) = "\"c OrElse path(2) = "/"c)
        End Function

        Private Shared Function IsMarkdown(path As String, extensions As IEnumerable(Of String)) As Boolean
            If extensions Is Nothing Then Return False
            Return MarkdownExtensionRules.EndsWithAny(path, extensions)
        End Function

    End Class

End Namespace
