Imports System.IO
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>
''' DPI の決まりの見張り（M4-371e）。画面に出すフォームが、Load で <c>DpiHandles.SyncToMonitor(Me)</c> を呼んでいること（04 §1。CLAUDE.md の WinForms の決まり）。
''' 呼び忘れは、主のモニターでは気づけない（拡大率の違うモニターへ開いたときだけ、中身が元の拡大率のまま出る）。
''' </summary>
<TestClass>
Public Class DpiGuardTests

    Private Const SyncCall As String = "DpiHandles.SyncToMonitor(Me)"

    ''' <summary>画面に出すフォーム（<c>Inherits System.Windows.Forms.Form</c> の .Designer.vb。常に非表示の HostForm を除く）は、同じフォームの .vb のどれかで SyncToMonitor を呼ぶ。</summary>
    <TestMethod>
    Public Sub EveryFormSyncsToMonitor()
        Dim folder As String = Path.Combine(RepositoryLocator.Root(), "MarkdownExplorer")
        Dim count As Integer = 0
        Dim missing As New List(Of String)()
        For Each designer As String In SourceFiles(folder, "*.Designer.vb")
            If Path.GetFileName(designer) = "HostForm.Designer.vb" Then Continue For
            If Not File.ReadAllText(designer).Contains("Inherits System.Windows.Forms.Form") Then Continue For
            count += 1
            Dim name As String = Path.GetFileName(designer).Substring(0, Path.GetFileName(designer).Length - ".Designer.vb".Length)
            Dim found As Boolean = False
            For Each code As String In Directory.GetFiles(Path.GetDirectoryName(designer), name & "*.vb")
                Dim fileName As String = Path.GetFileName(code)
                If fileName.EndsWith(".Designer.vb", StringComparison.OrdinalIgnoreCase) Then Continue For
                ' 「<名前>.vb」と、部分クラスの「<名前>.*.vb」だけ（ViewerForm と ViewerFormX のような別のフォームを混ぜない）
                If Not (String.Equals(fileName, name & ".vb", StringComparison.OrdinalIgnoreCase) OrElse fileName.StartsWith(name & ".", StringComparison.OrdinalIgnoreCase)) Then Continue For
                If File.ReadAllText(code).Contains(SyncCall) Then
                    found = True
                    Exit For
                End If
            Next
            If Not found Then missing.Add(name)
        Next
        Assert.IsTrue(count > 10, "フォームが見つからない（探し方が壊れている）: " & count)
        Assert.AreEqual(0, missing.Count, "Load で " & SyncCall & " を呼んでいないフォーム: " & String.Join("、", missing))
    End Sub

    Private Shared Function SourceFiles(folder As String, pattern As String) As IEnumerable(Of String)
        Dim separator As Char = Path.DirectorySeparatorChar
        Return Directory.GetFiles(folder, pattern, SearchOption.AllDirectories).Where(Function(f)
                                                                                         Dim relative As String = f.Substring(folder.Length)
                                                                                         Return Not relative.Contains(separator & "bin" & separator) AndAlso Not relative.Contains(separator & "obj" & separator)
                                                                                     End Function)
    End Function

End Class
