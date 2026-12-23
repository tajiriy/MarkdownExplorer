Imports System.IO

Namespace FileSystem

    ''' <summary>
    ''' エクスプローラの一覧でフォルダを選んだだけの自動のプレビュー（中身の列挙）が、リンクを通ってほかのネットワークの共有へ出ないかの確かめ
    ''' （04 §7.1。M4-365。S-11 の残り）。「文書のフォルダ」に当たるのは、選んだフォルダの親（表示中のフォルダ。検索結果の行でも親）。
    ''' 親がない（ドライブの根など）ときは確かめない。利用者がそのフォルダへ移動する操作は、この確かめの対象ではない。
    ''' </summary>
    Public NotInheritable Class FolderLinkGuard

        Private Sub New()
        End Sub

        ''' <summary>folderPath のフォルダを列挙すると、その親からリンクを通ってほかの共有へ出るか。</summary>
        Public Shared Function LeavesToAnotherShare(check As ShareLeaveCheck, folderPath As String) As Boolean
            If check Is Nothing Then Throw New ArgumentNullException(NameOf(check))
            If String.IsNullOrEmpty(folderPath) Then Return False
            Dim parent As String
            Try
                parent = Path.GetDirectoryName(folderPath.TrimEnd("\"c, "/"c))
            Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is PathTooLongException
                Return False
            End Try
            If String.IsNullOrEmpty(parent) Then Return False
            Return check.LeavesToAnotherShare(parent, folderPath)
        End Function

    End Class

End Namespace
