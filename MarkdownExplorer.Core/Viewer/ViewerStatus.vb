Imports System.Globalization
Imports MarkdownExplorer.Core.FileSystem

Namespace Viewer

    ''' <summary>
    ''' ビューワのステータスバーに出す文字（03 §2 の (5)「文字コード、サイズ、更新日時、自動リロードの状態」。M2-39a）。読んだ文書の値から作る。
    ''' 自動リロードの状態は、自動リロード（M2-44）が出す。
    ''' </summary>
    Public NotInheritable Class ViewerStatus

        Private Sub New(encodingText As String, sizeText As String, modifiedText As String)
            Me.EncodingText = encodingText
            Me.SizeText = sizeText
            Me.ModifiedText = modifiedText
        End Sub

        ''' <summary>何も出さない（文書を出していない・読めなかった）。</summary>
        Public Shared ReadOnly Property Empty As New ViewerStatus("", "", "")

        ''' <summary>文字コード（判定したもの。わからなければ空）。</summary>
        Public ReadOnly Property EncodingText As String

        ''' <summary>ファイルの大きさ（「12.3 KB」など）。</summary>
        Public ReadOnly Property SizeText As String

        ''' <summary>更新日時（「更新 2026/12/02 10:20」。地方時。わからなければ空）。</summary>
        Public ReadOnly Property ModifiedText As String

        ''' <summary>読んだ文書の値から作る（lastWriteTimeUtc は UTC。わからなければ <see cref="DateTime.MinValue"/>）。</summary>
        Public Shared Function [For](encodingName As String, size As Long, lastWriteTimeUtc As DateTime) As ViewerStatus
            Dim modified As String = If(lastWriteTimeUtc > DateTime.MinValue,
                "更新 " & DateTime.SpecifyKind(lastWriteTimeUtc, DateTimeKind.Utc).ToLocalTime().ToString("yyyy/MM/dd HH:mm", CultureInfo.InvariantCulture), "")
            Return New ViewerStatus(If(encodingName, ""), FileSystem.SizeText.FormatTotal(Math.Max(0L, size)), modified)
        End Function

    End Class

End Namespace
