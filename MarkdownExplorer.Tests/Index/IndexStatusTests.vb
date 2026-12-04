Imports MarkdownExplorer.Core.Index
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class IndexStatusTests

    Private Shared Function Progress(path As String, entries As Integer, expected As Integer, Optional completed As Boolean = False,
                                     Optional succeeded As Boolean = False, Optional cancelled As Boolean = False) As ScanProgressEventArgs
        Dim job As New ScanJob(IndexRoot.Create(path, RootKind.Folder), path, 1US, rescan:=True, expectedEntries:=expected)
        Return New ScanProgressEventArgs(job, 1, entries, completed, succeeded, cancelled)
    End Function

    ''' <summary>
    ''' ステータスバーの表示（02 §2.5 の例「索引 1,234,567 件 | 監視中 | C:\ 再スキャン中 45%」、03 §1 の (6)、M1-61）。
    ''' 読み込む前・ルートがない・未接続・割合が分からないスキャン・複数のスキャン・終わったスキャンの結果（成功・失敗・取り消しを分ける）。
    ''' </summary>
    <TestMethod>
    Public Sub FormatsStatusTexts()
        Assert.AreEqual("止めている", New IndexStatus(True, 10, 0, 0, 0, Nothing, Nothing, "止めている").WatchText, "更新を止めていれば、そのわけ（M1-99a）")
        Dim loading As New IndexStatus(False, 0, 0, 0, 0, Nothing, Nothing)
        Assert.AreEqual("索引 読み込み中…", loading.IndexText)
        Assert.AreEqual(String.Empty, loading.WatchText, "ルートがなければ出さない")
        Assert.AreEqual(String.Empty, loading.ScanText)

        Dim scanning As New IndexStatus(True, 1234567, 2, 1, 0, {Progress("C:\", 450, 1000)}, Nothing)
        Assert.AreEqual("索引 " & 1234567.ToString("N0") & " 件", scanning.IndexText)
        Assert.AreEqual("監視中", scanning.WatchText)
        Assert.AreEqual("C:\ スキャン中 45%", scanning.ScanText)

        Dim unknown As New IndexStatus(True, 10, 3, 0, 2, {Progress("\\nas\share", 1500, 0), Progress("D:\", 1, 10)}, Nothing)
        Assert.AreEqual("監視なし・未接続 2", unknown.WatchText)
        Assert.AreEqual("\\nas\share スキャン中 " & 1500.ToString("N0") & " 件（ほか 1）", unknown.ScanText, "見込みがなければ件数を出す")

        Assert.AreEqual("C:\ スキャン完了", New IndexStatus(True, 1, 1, 1, 0, Nothing, Progress("C:\", 10, 10, completed:=True, succeeded:=True)).ScanText)
        Assert.AreEqual("C:\ スキャン失敗", New IndexStatus(True, 1, 1, 1, 0, Nothing, Progress("C:\", 3, 10, completed:=True)).ScanText)
        Assert.AreEqual("C:\ スキャン取り消し", New IndexStatus(True, 1, 1, 1, 0, Nothing, Progress("C:\", 3, 10, completed:=True, cancelled:=True)).ScanText)
    End Sub

    ''' <summary>長いルートのパスは縮めて出す（ステータスバーの知らせの欄がつぶれないように。40 文字まで）。</summary>
    <TestMethod>
    Public Sub ScanTextShortensLongRoot()
        Dim root As String = "C:\Users\someone\AppData\Local\Temp\claude\scratchpad\uitree\docs"
        Dim text As String = New IndexStatus(True, 1, 1, 1, 0, Nothing, Progress(root, 10, 10, completed:=True, succeeded:=True)).ScanText
        Assert.AreEqual("C:\…\Temp\claude\scratchpad\uitree\docs スキャン完了", text)
        text = New IndexStatus(True, 1, 1, 1, 0, {Progress(root, 450, 1000)}, Nothing).ScanText
        Assert.AreEqual("C:\…\Temp\claude\scratchpad\uitree\docs スキャン中 45%", text)
    End Sub

End Class
