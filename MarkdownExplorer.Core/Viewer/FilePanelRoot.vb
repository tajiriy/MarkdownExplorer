Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index

Namespace Viewer

    ''' <summary>
    ''' ビューワのファイルパネルの根（いちばん上のフォルダ）を替えるかの判定（02 §7.2、M4-10）。根の配下の文書を表示したときは根を替えず、
    ''' その文書までのフォルダを開いて選ぶ。根の外の文書を表示したときだけ、その文書のフォルダを根にする。
    ''' </summary>
    Public NotInheritable Class FilePanelRoot

        Private Sub New()
        End Sub

        ''' <summary>folder が root と同じか、その配下か（大文字小文字・末尾の区切りは問わない。root が Nothing なら False）。</summary>
        Public Shared Function Contains(root As String, folder As String) As Boolean
            Dim normalizedRoot As String = FolderPath.Normalize(root)
            Dim normalizedFolder As String = FolderPath.Normalize(folder)
            If normalizedRoot Is Nothing OrElse normalizedFolder Is Nothing Then Return False
            Return RootPath.IsSameOrInside(normalizedFolder, normalizedRoot)
        End Function

        ''' <summary>
        ''' 根 root から folder までに開くフォルダ（root の直下から folder まで。folder が root と同じなら空）。folder が root の配下でなければ Nothing。
        ''' パスは folder の表記（正規化したもの）で返す。
        ''' </summary>
        Public Shared Function FoldersBetween(root As String, folder As String) As List(Of String)
            If Not Contains(root, folder) Then Return Nothing
            Dim normalizedRoot As String = FolderPath.Normalize(root)
            Dim chain As New List(Of String)()
            Dim current As String = FolderPath.Normalize(folder)
            While current IsNot Nothing AndAlso Not String.Equals(current, normalizedRoot, StringComparison.OrdinalIgnoreCase)
                chain.Add(current)
                current = FolderPath.GetParent(current)
            End While
            chain.Reverse()
            Return chain
        End Function

    End Class

End Namespace
