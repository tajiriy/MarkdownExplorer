Imports System.IO

''' <summary>
''' テストの一時フォルダ（<c>%TEMP%\mdexplorer-tests-&lt;GUID&gt;</c>）。作って、<see cref="IDisposable.Dispose"/> で中身ごと消す（読み取り専用の属性は外す）。
''' あちこちのテストに写しで書かれていた作成と後始末を 1 つにしたもの（RF-20。M4-338）。
''' </summary>
Friend NotInheritable Class TestFolder
    Implements IDisposable

    Public Sub New()
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(Path)
    End Sub

    ''' <summary>フォルダの絶対パス。</summary>
    Public ReadOnly Property Path As String

    ''' <summary>フォルダの中のパス。</summary>
    Public Function Combine(ParamArray parts As String()) As String
        Dim all As New List(Of String)()
        all.Add(Path)
        all.AddRange(parts)
        Return System.IO.Path.Combine(all.ToArray())
    End Function

    ''' <summary>フォルダの中にファイルを書く（途中のフォルダも作る）。パスを返す。</summary>
    Public Function WriteFile(relativePath As String, content As String) As String
        Dim full As String = Combine(relativePath)
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full))
        File.WriteAllText(full, content)
        Return full
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        ' 260 文字を超える長いパスの項目も消せるように、\\?\ を付けた形で消す
        Dim root As String = MarkdownExplorer.Core.FileSystem.LongPath.ToExtended(Path)
        If Not Directory.Exists(root) Then Return
        Try
            For Each entry As String In Directory.GetFiles(root, "*", SearchOption.AllDirectories)
                Dim attributes As FileAttributes = File.GetAttributes(entry)
                If (attributes And FileAttributes.ReadOnly) <> 0 Then File.SetAttributes(entry, attributes And Not FileAttributes.ReadOnly)
            Next
            Directory.Delete(root, True)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            ' 後始末の失敗でテストを落とさない（ほかのプロセスが一時的に掴んでいる場合）
        End Try
    End Sub

End Class
