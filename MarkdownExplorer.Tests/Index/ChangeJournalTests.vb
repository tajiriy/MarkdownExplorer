Imports MarkdownExplorer.Core.Index
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class ChangeJournalTests

    ''' <summary>スキャンの間だけ記録し、時刻より後の変更かを答える。パスの形の違いは同じに扱う。最後のスキャンが終わったら捨てる（M1-46）。</summary>
    <TestMethod>
    Public Sub RecordsOnlyDuringSessions()
        Dim journal As New ChangeJournal()
        journal.Touch("C:\a.md")
        Assert.AreEqual(1L, journal.Clock, "記録しなくても時刻は進む")
        Assert.AreEqual(0, journal.Count)

        Dim first As Long = journal.BeginSession()
        Assert.AreEqual(1L, first)
        journal.Touch("C:\docs\b.md")
        Dim afterB As Long = journal.Clock
        journal.Touch("\\?\c:\DOCS\c.md\")
        Assert.IsTrue(journal.TouchedAfter("C:\docs\b.md", first))
        Assert.IsFalse(journal.TouchedAfter("C:\docs\b.md", afterB), "その時刻の後には変えていない")
        Assert.IsTrue(journal.TouchedAfter("C:\Docs\C.MD", afterB))
        Assert.IsFalse(journal.TouchedAfter("C:\a.md", 0), "スキャンの前の変更は記録していない")
        Assert.IsFalse(journal.TouchedAfter("relative", 0))

        ' 入れ子のスキャン: 最後が終わるまで残す
        journal.BeginSession()
        journal.EndSession()
        Assert.AreEqual(2, journal.Count)
        journal.EndSession()
        Assert.AreEqual(0, journal.Count)
        Assert.IsFalse(journal.TouchedAfter("C:\docs\b.md", 0))
        Assert.ThrowsExactly(Of InvalidOperationException)(Sub() journal.EndSession())
    End Sub

    ''' <summary>「/」の区切り・末尾の区切りも同じキーにする。パスでないもの・Nothing は記録も一致もしない。同じ時刻は「後」ではない。</summary>
    <TestMethod>
    Public Sub NormalizesKeysAndBoundaries()
        Dim journal As New ChangeJournal()
        Dim start As Long = journal.BeginSession()
        journal.Touch("C:/x/y.md")
        journal.Touch(Nothing)
        journal.Touch("relative\path")
        Assert.AreEqual(1, journal.Count)
        Assert.IsTrue(journal.TouchedAfter("c:\X\Y.MD\", start))
        Dim touchedAt As Long = journal.Clock - 2
        Assert.IsFalse(journal.TouchedAfter("C:\x\y.md", touchedAt), "記録した時刻と同じなら「後」ではない")
        Assert.IsTrue(journal.TouchedAfter("C:\x\y.md", touchedAt - 1))
        Assert.IsFalse(journal.TouchedAfter(Nothing, 0))
        journal.EndSession()
    End Sub

End Class
