Imports MarkdownExplorer.Core.Documents
Imports MarkdownExplorer.Core.Preview
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports Newtonsoft.Json.Linq

''' <summary>プレビューのファイル情報（02 §6.1、M2-30）。</summary>
<TestClass>
Public Class FileInfoViewTests

    Private Shared ReadOnly Modified As New DateTime(2026, 12, 1, 1, 2, 0, DateTimeKind.Utc)

    ''' <summary>一覧・索引の値から、出す文字を作る（名前・場所・大きさ・更新日時〔地方時〕）。種類の名前・アイコン・添える文は渡したもの。</summary>
    <TestMethod>
    Public Sub BuildsFromTarget()
        Dim target As PreviewTarget = PreviewTarget.ForItem("C:\docs\data.bin", False, 2048, Modified, {".md"})
        Dim view As FileInfoView = FileInfoView.For(target, "BIN ファイル", "data:image/png;base64,AA==", "文字のファイルではありません。", True)
        Assert.AreEqual("data.bin", view.Name)
        Assert.AreEqual("C:\docs", view.Location)
        Assert.AreEqual("2.00 KB", view.SizeLabel)
        Assert.AreEqual(Modified.ToLocalTime().ToString("yyyy/MM/dd HH:mm", Globalization.CultureInfo.InvariantCulture), view.Modified)
        Assert.AreEqual("BIN ファイル", view.TypeName)
        Assert.AreEqual("data:image/png;base64,AA==", view.Icon)
        Assert.AreEqual("文字のファイルではありません。", view.Note)
        Assert.IsTrue(view.CanOpen)
        ' わからない値は空。0 バイトのファイルは「0 バイト」。読まない項目
        Dim unknown As FileInfoView = FileInfoView.For(PreviewTarget.ForUnreachable("\\nas\share\a.md", 0, DateTime.MinValue, "つながらない"), Nothing, Nothing, Nothing, False)
        Assert.AreEqual("a.md", unknown.Name)
        Assert.AreEqual("\\nas\share", unknown.Location)
        Assert.AreEqual("0 バイト", unknown.SizeLabel)
        Assert.AreEqual("", unknown.Modified)
        Assert.AreEqual("", unknown.TypeName)
        Assert.AreEqual("", unknown.Icon)
        Assert.AreEqual("", unknown.Note)
        Assert.IsFalse(unknown.CanOpen)
        Assert.ThrowsExactly(Of ArgumentException)(Function() FileInfoView.For(PreviewTarget.None, Nothing, Nothing, Nothing, False))
    End Sub

    ''' <summary>ドライブの一覧の、中を読まない行（02 §5.7。M4-274）: 名前は行の表示名、種類は行の種類（OS から取った種類より先）、大きさと場所は空。</summary>
    <TestMethod>
    Public Sub BuildsDriveNote()
        Dim view As FileInfoView = FileInfoView.For(PreviewTarget.ForDriveNote("D:\", "USB ドライブ (D:)", "リムーバブル ディスク", "確認中…"), "ファイル フォルダー", Nothing, "確認中…", False)
        Assert.AreEqual("USB ドライブ (D:)", view.Name)
        Assert.AreEqual("リムーバブル ディスク", view.TypeName)
        Assert.AreEqual("", view.SizeLabel)
        Assert.AreEqual("", view.Location)
        Assert.AreEqual("", view.Modified)
        Assert.AreEqual("確認中…", view.Note)
        Assert.IsFalse(view.CanOpen)
    End Sub

    ''' <summary>複数の項目の件数と合計（M2-30b）。フォルダだけのときは大きさを出さない。複数でないものは受け付けない。</summary>
    <TestMethod>
    Public Sub BuildsSelectionSummary()
        Dim files As FileInfoView = FileInfoView.ForSelection(PreviewTarget.ForMultiple(1234, 2048))
        Assert.AreEqual("1,234 個の項目を選択", files.Name)
        Assert.AreEqual("2.00 KB（ファイルの合計）", files.SizeLabel)
        Assert.IsFalse(files.CanOpen)
        Assert.AreEqual("", files.Icon)
        Assert.AreEqual("", files.Location)
        Assert.AreEqual("", FileInfoView.ForSelection(PreviewTarget.ForMultiple(2, 0, hasFiles:=False)).SizeLabel)
        Assert.ThrowsExactly(Of ArgumentException)(Function() FileInfoView.ForSelection(PreviewTarget.None))
        Assert.ThrowsExactly(Of ArgumentException)(Function() FileInfoView.ForSelection(Nothing))
    End Sub

    ''' <summary>ページへ送るメッセージ（項目は文字のまま入る）。</summary>
    <TestMethod>
    Public Sub BuildsPageMessage()
        Dim target As PreviewTarget = PreviewTarget.ForItem("C:\docs\<b>x&amp;.txt", False, 10, Modified, {".md"})
        Dim message As JObject = JObject.Parse(PageMessages.FileInfo(FileInfoView.For(target, "テキスト", "", "注", True)))
        Assert.AreEqual("fileinfo", CStr(message("type")))
        Assert.AreEqual("<b>x&amp;.txt", CStr(message("name")))
        Assert.AreEqual("10 バイト", CStr(message("size")))
        Assert.AreEqual("注", CStr(message("note")))
        Assert.IsTrue(CBool(message("canOpen")))
        Assert.AreEqual("", CStr(message("linkTarget")))
        ' ショートカットのリンク先（M2-30a）
        Dim link As PreviewTarget = PreviewTarget.ForItem("C:\docs\a.lnk", False, 10, Modified, {".md"})
        Dim linked As JObject = JObject.Parse(PageMessages.FileInfo(FileInfoView.For(link, "ショートカット", "", Nothing, True, "\\nas\share\target.txt")))
        Assert.AreEqual("\\nas\share\target.txt", CStr(linked("linkTarget")))
        Assert.IsFalse(CBool(message("canDownload")), "既定では「表示する（ダウンロードされます）」を出さない")
        Assert.IsFalse(CBool(message("canView")), "既定では「ビューワで開く」を出さない")
        ' プレビューしない大きい Markdown は「ビューワで開く」（M2-39）
        Dim large As PreviewTarget = PreviewTarget.ForItem("C:\docs\big.md", False, 5L * 1024 * 1024, Modified, {".md"})
        Dim view As FileInfoView = FileInfoView.For(large, "Markdown", "", "大きい", True, canOpenInViewer:=True)
        Assert.IsTrue(view.CanOpenInViewer)
        Assert.IsTrue(CBool(JObject.Parse(PageMessages.FileInfo(view))("canView")))
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() PageMessages.FileInfo(Nothing))
    End Sub

    ''' <summary>
    ''' クラウドのみのファイル（M2-37）。中身を出せる種類（Markdown・テキスト・画像・PDF）だけ「表示する（ダウンロードされます）」を出せる。ボタンの印と
    ''' 添える文がメッセージに入る。
    ''' </summary>
    <TestMethod>
    Public Sub OffersDownloadForCloudOnlyFiles()
        Dim texts As String() = {".txt"}
        For Each name As String In {"C:\cloud\a.md", "C:\cloud\b.txt", "C:\cloud\c.png", "C:\cloud\d.pdf"}
            Assert.IsTrue(PreviewTarget.ForItem(name, False, 10, Modified, {".md"}, isCloudOnly:=True, textExtensions:=texts).CanShowCloudOnly, name)
        Next
        Assert.IsFalse(PreviewTarget.ForItem("C:\cloud\e.zip", False, 10, Modified, {".md"}, isCloudOnly:=True, textExtensions:=texts).CanShowCloudOnly)
        Assert.IsFalse(PreviewTarget.ForItem("C:\cloud\sub", True, 0, Modified, {".md"}).CanShowCloudOnly)
        Assert.IsFalse(PreviewTarget.None.CanShowCloudOnly)
        Dim target As PreviewTarget = PreviewTarget.ForItem("C:\cloud\a.md", False, 10, Modified, {".md"}, isCloudOnly:=True)
        Dim view As FileInfoView = FileInfoView.For(target, "Markdown", "", FileInfoView.CloudOnlyNote, True, canDownload:=target.CanShowCloudOnly)
        Assert.IsTrue(view.CanDownload)
        Dim message As JObject = JObject.Parse(PageMessages.FileInfo(view))
        Assert.IsTrue(CBool(message("canDownload")))
        Assert.AreEqual(FileInfoView.CloudOnlyNote, CStr(message("note")))
    End Sub

End Class
