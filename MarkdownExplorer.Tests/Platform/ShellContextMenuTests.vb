Imports System.IO
Imports System.Runtime.InteropServices
Imports MarkdownExplorer.Platform
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>OS 標準の右クリックメニュー（M3-24）を、一時フォルダのファイルで作って確かめる（メニューは出さない）。</summary>
<TestClass>
Public Class ShellContextMenuTests

    ''' <summary>
    ''' 同じフォルダの項目のメニューに、標準の項目が入り、番号から言語に依らない動詞を取れる。名前の変更は 1 つのときだけ（canRename）。シェルの項目は
    ''' 決まった番号の範囲に入る（アプリの項目は、その後ろの番号を使う）。
    ''' </summary>
    <TestMethod>
    Public Sub BuildsMenuWithVerbs()
        RunSta(AddressOf CheckMenu)
    End Sub

    Private Shared Sub CheckMenu()
        Dim folder As String = Path.Combine(Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(folder)
        Try
            Dim a As String = Path.Combine(folder, "a.md")
            Dim b As String = Path.Combine(folder, "b.md")
            File.WriteAllText(a, "a")
            File.WriteAllText(b, "b")
            Using menu As New ShellContextMenu(IntPtr.Zero, {a}, canRename:=True)
                Dim verbs As List(Of String) = VerbsOf(menu)
                CollectionAssert.IsSubsetOf({"delete", "properties", "rename", "copy", "cut"}, verbs.Select(Function(verb) verb.ToLowerInvariant()).ToList(), String.Join(", ", verbs))
                Assert.IsTrue(menu.QueryMilliseconds >= 0)
            End Using
            Using menu As New ShellContextMenu(IntPtr.Zero, {a, b}, canRename:=False)
                Dim verbs As List(Of String) = VerbsOf(menu).Select(Function(verb) verb.ToLowerInvariant()).ToList()
                CollectionAssert.Contains(verbs, "delete")
                CollectionAssert.DoesNotContain(verbs, "rename", "複数では名前の変更を入れない")
            End Using
            Assert.ThrowsExactly(Of FileNotFoundException)(Function() New ShellContextMenu(IntPtr.Zero, {Path.Combine(folder, "missing.md")}, canRename:=False))
        Finally
            Directory.Delete(folder, True)
        End Try
    End Sub

    ''' <summary>シェルの COM のオブジェクトは STA で使うので、STA のスレッドで action を行う（失敗したら、その例外をこのスレッドで投げ直す）。</summary>
    Private Shared Sub RunSta(action As Action)
        Dim failure As Exception = Nothing
        Dim worker As New Threading.Thread(
            Sub()
                Try
                    action()
                Catch ex As Exception
                    failure = ex
                End Try
            End Sub)
        worker.SetApartmentState(Threading.ApartmentState.STA)
        worker.Start()
        worker.Join()
        If failure IsNot Nothing Then Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw()
    End Sub

    ''' <summary>メニューの一番上の階層の項目の動詞（動詞のない項目・サブメニューは除く）。番号は、シェルの項目の範囲に入る。</summary>
    Private Shared Function VerbsOf(menu As ShellContextMenu) As List(Of String)
        Dim verbs As New List(Of String)()
        Dim count As Integer = GetMenuItemCount(menu.Menu)
        Assert.IsTrue(count > 0)
        For position As Integer = 0 To count - 1
            Dim id As Integer = GetMenuItemID(menu.Menu, position)
            If id <= 0 Then Continue For
            Assert.IsTrue(id >= ShellContextMenu.FirstCommandId AndAlso id <= ShellContextMenu.LastCommandId, id.ToString())
            Dim verb As String = menu.VerbOf(id)
            If verb.Length > 0 Then verbs.Add(verb)
        Next
        Return verbs
    End Function

    <DllImport("user32.dll")>
    Private Shared Function GetMenuItemCount(menu As IntPtr) As Integer
    End Function

    <DllImport("user32.dll")>
    Private Shared Function GetMenuItemID(menu As IntPtr, position As Integer) As Integer
    End Function

End Class
