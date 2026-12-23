Imports System.IO
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging

Namespace Archives

    ''' <summary>
    ''' zip の処理 1 つ（圧縮・すべて展開・コピー・開く・中の変更）の、失敗・取り消しの記録と知らせの文（RF-14。M4-359d）。操作ごとに違うのは、ここに持つ
    ''' 文だけで、例外の種類の見分けと文の組み立ては <see cref="ZipFailureReport.Describe"/> が行う。
    ''' </summary>
    Public NotInheritable Class ZipFailureTexts

        ''' <summary>取り消したときの記録（Info）。</summary>
        Public Property CanceledLog As String

        ''' <summary>取り消したときの知らせ。</summary>
        Public Property CanceledNotice As String

        ''' <summary>失敗の知らせの前の部分（後ろに「（わけ）」を付ける）。</summary>
        Public Property FailedNotice As String

        ''' <summary>zip を変えなかった（<see cref="ZipRewriteException"/>）ときの記録（Info）。Nothing ならこの種類を見分けない。</summary>
        Public Property RewriteLog As String

        ''' <summary>zip に入れる項目を読めなかった（<see cref="ZipSourceException"/>）を見分けるか。</summary>
        Public Property HandlesSource As Boolean

        ''' <summary>zip が壊れている（<see cref="InvalidDataException"/>）ときの記録（Warning）。Nothing ならこの種類を見分けない。</summary>
        Public Property CorruptLog As String

        ''' <summary>入出力・アクセス拒否で失敗したときの記録（Warning）。</summary>
        Public Property IoLog As String

        ''' <summary>想定外の例外のときの記録（Error）。</summary>
        Public Property UnexpectedLog As String

    End Class

    ''' <summary>記録（ログの段階・文・例外）と、画面に出す知らせ。</summary>
    Public NotInheritable Class ZipFailure

        Friend Sub New(level As LogLevel, logMessage As String, exception As Exception, notice As String)
            Me.Level = level
            Me.LogMessage = logMessage
            Me.Exception = exception
            Me.Notice = notice
        End Sub

        ''' <summary>記録の段階。</summary>
        Public ReadOnly Property Level As LogLevel

        ''' <summary>記録の文。</summary>
        Public ReadOnly Property LogMessage As String

        ''' <summary>記録に添える例外（取り消しは Nothing）。</summary>
        Public ReadOnly Property Exception As Exception

        ''' <summary>画面に出す知らせ。</summary>
        Public ReadOnly Property Notice As String

    End Class

    ''' <summary>zip の処理の例外を、記録と知らせに直す（RF-14。M4-359d）。</summary>
    Public NotInheritable Class ZipFailureReport

        Private Sub New()
        End Sub

        ''' <summary>
        ''' ex を、記録と知らせにする。見分ける順は、取り消し・書き直さなかった・項目を読めなかった・zip が壊れている・入出力の失敗・想定外（texts が
        ''' 見分けないと決めた種類は、後ろの種類として扱う）。
        ''' </summary>
        Public Shared Function Describe(ex As Exception, texts As ZipFailureTexts) As ZipFailure
            If texts Is Nothing Then Throw New ArgumentNullException(NameOf(texts))
            If ex Is Nothing Then Throw New ArgumentNullException(NameOf(ex))
            If TypeOf ex Is OperationCanceledException Then
                Return New ZipFailure(LogLevel.Info, texts.CanceledLog, Nothing, texts.CanceledNotice)
            End If
            Dim rewrite As ZipRewriteException = TryCast(ex, ZipRewriteException)
            If rewrite IsNot Nothing AndAlso texts.RewriteLog IsNot Nothing Then
                Return New ZipFailure(LogLevel.Info, texts.RewriteLog, ex, texts.FailedNotice & "（" & EditReason(rewrite) & "）")
            End If
            Dim source As ZipSourceException = TryCast(ex, ZipSourceException)
            If source IsNot Nothing AndAlso texts.HandlesSource Then
                Return New ZipFailure(LogLevel.Warning, "zip に入れる項目を読めなかった: " & source.SourcePath, ex,
                                      texts.FailedNotice & "（「" & If(FolderPath.GetName(source.SourcePath), source.SourcePath) & "」を読めません: " & ex.Message & "）")
            End If
            If TypeOf ex Is InvalidDataException AndAlso texts.CorruptLog IsNot Nothing Then
                Return New ZipFailure(LogLevel.Warning, texts.CorruptLog, ex, texts.FailedNotice & "（zip が壊れています）")
            End If
            If TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException Then
                Return New ZipFailure(LogLevel.Warning, texts.IoLog, ex, texts.FailedNotice & "（" & ex.Message & "）")
            End If
            Return New ZipFailure(LogLevel.Error, texts.UnexpectedLog, ex, texts.FailedNotice & "（ログを確認してください）")
        End Function

        ''' <summary>書き直さなかったわけ（知らせに使う）。項目にかかわるわけ（見つからない・名前がある）には、その項目の zip の中のパスを添える。</summary>
        Public Shared Function EditReason(ex As ZipRewriteException) As String
            Dim reason As String = ZipRewriteException.ReasonOf(ex.Problem)
            If (ex.Problem = ZipRewriteProblem.NotFound OrElse ex.Problem = ZipRewriteProblem.NameExists) AndAlso Not String.IsNullOrEmpty(ex.ItemPath) Then
                reason &= ": " & ex.ItemPath.Replace("/"c, "\"c)
            End If
            Return reason
        End Function

    End Class

End Namespace
