Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Tabs
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>ペインの見出しの文字（02 §5.1。07 §1 の 443。M4-235）。</summary>
<TestClass>
Public Class PaneHeaderTextTests

    Private Const DeepPath As String = "C:\Users\someone\Projects\Customer Alpha Holdings\Department of Information Systems\2026\Certificates\SSI"

    ''' <summary>フォルダは「番号: フルパス」。番号は位置の 1 から。区切りはそろえる。</summary>
    <TestMethod>
    Public Sub ShowsFolderFullPath()
        Dim parts As New PaneHeaderText(1, "SSI", DeepPath, Nothing)
        Assert.AreEqual("2: ", parts.Prefix)
        Assert.IsTrue(parts.IsPath)
        Assert.AreEqual("", parts.Suffix)
        Assert.AreEqual("2: " & DeepPath, parts.FullText)
        Assert.AreEqual("2: " & DeepPath, parts.Fit(Function(text) True), "入れば縮めない")
        Assert.AreEqual("1: C:\data\docs", New PaneHeaderText(0, "docs", "C:/data/docs/", "").Fit(Function(text) True))
        Assert.AreEqual("3: C:\data\arch.zip\docs", New PaneHeaderText(2, "docs", "C:\data\arch.zip\docs", Nothing).FullText, "zip の中もフォルダと同じ")
    End Sub

    ''' <summary>検索結果・候補表示（フォルダのパスがない）はタブの名前を出し、縮めない。</summary>
    <TestMethod>
    Public Sub ShowsTitleWhenNotFolder()
        Dim search As New PaneHeaderText(2, "検索: plan", Nothing, Nothing)
        Assert.IsFalse(search.IsPath)
        Assert.AreEqual("3: 検索: plan", search.FullText)
        Assert.AreEqual("3: 検索: plan", search.Fit(Function(text) False), "入らなくても縮めない（はみ出す分は表示する側が切る）")
        Assert.AreEqual("3: 検索: plan", search.Within(8))
        Assert.AreEqual("1: よく使う・最近使った", New PaneHeaderText(0, "よく使う・最近使った", "", Nothing).FullText, "パスが空")
        Assert.AreEqual("1: ", New PaneHeaderText(0, Nothing, Nothing, Nothing).FullText)
    End Sub

    ''' <summary>入らなければ、番号と印を残し、パスを残りの幅に入る最も長い形に縮める。</summary>
    <TestMethod>
    Public Sub FitKeepsNumberAndNote()
        Dim note As String = "（開けません）"
        Dim parts As New PaneHeaderText(1, "SSI", DeepPath, note)
        Assert.AreEqual("2: " & DeepPath & note, parts.FullText)
        Dim width As Integer = 40
        Dim fitted As String = parts.Fit(Function(text) text.Length <= width)
        Assert.AreEqual("2: " & FolderPath.ShortForDisplay(DeepPath, width - 3 - note.Length) & note, fitted)
        StringAssert.StartsWith(fitted, "2: C:\…\")
        StringAssert.EndsWith(fitted, "\SSI" & note)
        ' 測るのは、番号と印を付けた見出しの文字全体
        Dim measured As New List(Of String)()
        parts.Fit(Function(text)
                      measured.Add(text)
                      Return text.Length <= width
                  End Function)
        Assert.IsTrue(measured.Count > 0)
        Assert.IsTrue(measured.All(Function(text) text.StartsWith("2: ", StringComparison.Ordinal) AndAlso text.EndsWith(note, StringComparison.Ordinal)))
        ' 読み込み中の印も残す
        Dim loading As New PaneHeaderText(0, "SSI", DeepPath, "（読み込み中）")
        StringAssert.EndsWith(loading.Fit(Function(text) text.Length <= 30), "（読み込み中）")
        ' どれも入らなければ、最も短い形（はみ出す分は表示する側が切る）
        Assert.AreEqual("2: " & FolderPath.ShortForDisplay(DeepPath, 8) & note, parts.Fit(Function(text) False))
    End Sub

    ''' <summary>メニューの項目: パスが上限の文字数を超えるときだけ縮める。番号と印は残す。</summary>
    <TestMethod>
    Public Sub WithinShortensOnlyLongPath()
        Dim note As String = "（開けません）"
        Dim parts As New PaneHeaderText(0, "SSI", DeepPath, note)
        Assert.AreEqual("1: " & DeepPath & note, parts.Within(DeepPath.Length), "ちょうど上限")
        Dim shortened As String = parts.Within(40)
        Assert.AreEqual("1: " & FolderPath.ShortForDisplay(DeepPath, 40) & note, shortened)
        Assert.IsTrue(shortened.Length <= 3 + 40 + note.Length, shortened)
        Dim veryLong As String = "D:\" & String.Join("\", Enumerable.Repeat("folder", 30))
        Dim item As String = New PaneHeaderText(2, "folder", veryLong, Nothing).Within(100)
        Assert.IsTrue(item.Length <= 3 + 100, item)
        StringAssert.StartsWith(item, "3: D:\…\")
        StringAssert.EndsWith(item, "\folder")
    End Sub

    ''' <summary>幅の測り方がなければ受け付けない。</summary>
    <TestMethod>
    Public Sub FitRejectsNullMeasure()
        Try
            Call New PaneHeaderText(0, "docs", "C:\docs", Nothing).Fit(Nothing)
            Assert.Fail("幅の測り方がない")
        Catch ex As ArgumentNullException
        End Try
    End Sub

    ''' <summary>ドライブの一覧の印は「ドライブ／ネットワーク」と出し、パスとしては扱わない（02 §5.7。M4-266）。</summary>
    <TestMethod>
    Public Sub ShowsDriveListName()
        Dim parts As New PaneHeaderText(0, "ドライブ／ネットワーク", DriveListLocation.Path, Nothing)
        Assert.IsFalse(parts.IsPath)
        Assert.AreEqual("1: ドライブ／ネットワーク", parts.FullText)
        Assert.AreEqual("1: ドライブ／ネットワーク", parts.Fit(Function(text) True))
    End Sub

End Class
