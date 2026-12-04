Imports System.IO
Imports MarkdownExplorer.Core.FileSystem

Namespace Documents

    ''' <summary>独自 CSS を読んだ結果（M2-46）。読めたら <see cref="Css"/>、読まなかったら <see cref="Problem"/>（画面に出す短い理由）。</summary>
    Public NotInheritable Class UserStyleRead

        Private Sub New(css As String, problem As String)
            Me.Css = css
            Me.Problem = problem
        End Sub

        ''' <summary>読めた CSS（読まなかったら Nothing）。</summary>
        Public ReadOnly Property Css As String

        ''' <summary>読まなかった理由（読めたら Nothing）。</summary>
        Public ReadOnly Property Problem As String

        Public Shared Function Loaded(css As String) As UserStyleRead
            If css Is Nothing Then Throw New ArgumentNullException(NameOf(css))
            Return New UserStyleRead(css, Nothing)
        End Function

        Public Shared Function Failed(problem As String) As UserStyleRead
            If String.IsNullOrEmpty(problem) Then Throw New ArgumentException("理由が空です。", NameOf(problem))
            Return New UserStyleRead(Nothing, problem)
        End Function

    End Class

    ''' <summary>
    ''' 独自 CSS のファイルを読む（02 §7.4。M2-46）。設定に書いた絶対パスのファイルを、文書と同じく文字コードを判定して読む（1MB まで）。利用者が指定した
    ''' ファイルなので、クラウドのみでも読む。呼んだスレッドで読むので、UI スレッドからは呼ばず、場所ごとの関所を通して呼ぶ。
    ''' </summary>
    Public NotInheritable Class UserStyleSheet

        Private Sub New()
        End Sub

        ''' <summary>読む大きさの上限（1MB）。</summary>
        Public Const MaxBytes As Long = 1024L * 1024

        ''' <summary>
        ''' 設定の画面に入力した独自 CSS のパスをそろえる（M3-39）。前後の空白と引用符（"）を除く。空なら空の文字列。絶対パスでない・<c>\\?\</c>・
        ''' <c>\\.\</c> の形なら Nothing（ふつうの形で入力してもらう）。ファイルがあるかは確かめない（読むときに確かめ、読めなければ知らせる）。
        ''' </summary>
        Public Shared Function NormalizeSettingPath(text As String) As String
            Dim path As String = If(text, "").Trim().Trim(""""c).Trim()
            If path.Length = 0 Then Return ""
            If path.StartsWith("\\?\", StringComparison.Ordinal) OrElse path.StartsWith("\\.\", StringComparison.Ordinal) Then Return Nothing
            Return If(FolderPath.Normalize(path) Is Nothing, Nothing, path)
        End Function

        ''' <summary>
        ''' path を読む。絶対パスでない・大きすぎる・文字でない・ファイルでないときは、理由を返す。見つからない・アクセス拒否・切断などは、その例外を投げる。
        ''' </summary>
        Public Shared Function Read(path As String, entries As IFileEntryReader, Optional maxBytes As Long = MaxBytes) As UserStyleRead
            If String.IsNullOrWhiteSpace(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            If entries Is Nothing Then Throw New ArgumentNullException(NameOf(entries))
            Dim trimmed As String = path.Trim()
            If Not IsAbsolute(trimmed) Then Return UserStyleRead.Failed("絶対パスで指定してください: " & trimmed)
            Dim document As DocumentRead = DocumentReader.Read(trimmed, entries, maxBytes, allowCloudDownload:=True)
            Select Case document.Kind
                Case DocumentReadKind.Read
                    Return UserStyleRead.Loaded(document.Text)
                Case DocumentReadKind.TooLarge
                    Return UserStyleRead.Failed("大きすぎます。" & SizeText.FormatTotal(maxBytes) & " までです")
                Case DocumentReadKind.NotText
                    Return UserStyleRead.Failed("文字のファイルではありません")
                Case Else
                    Return UserStyleRead.Failed("ファイルではありません")
            End Select
        End Function

        ''' <summary>ドライブ文字から始まる・UNC の絶対パスか（「\a.css」のようにドライブのない形・相対パスは使わない）。</summary>
        Private Shared Function IsAbsolute(path As String) As Boolean
            If path.StartsWith("\\", StringComparison.Ordinal) Then Return path.Length > 2
            Return path.Length >= 3 AndAlso Char.IsLetter(path(0)) AndAlso path(1) = ":"c AndAlso (path(2) = "\"c OrElse path(2) = "/"c)
        End Function

    End Class

End Namespace
