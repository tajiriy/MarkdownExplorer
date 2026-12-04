Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>フォルダに直近に届いたかの記録（M3-28。04 §14 の「直近 30 秒以内」）。</summary>
<TestClass>
Public Class ReachabilityCacheTests

    ''' <summary>記録してから 30 秒までは届いたとみなす（表記〔大文字小文字・\\?\・末尾の区切り〕はそろえる）。記録のないフォルダ・相対パスは届いていない。</summary>
    <TestMethod>
    Public Sub IsFreshWithinThirtySeconds()
        Dim now As New DateTime(2026, 12, 4, 12, 0, 0, DateTimeKind.Utc)
        Dim cache As New ReachabilityCache(Function() now)
        Assert.IsFalse(cache.IsFresh("\\server\share\docs"))
        cache.Record("\\server\share\docs\")
        Assert.IsTrue(cache.IsFresh("\\SERVER\share\docs"))
        Assert.IsTrue(cache.IsFresh("\\?\UNC\server\share\docs"))
        now = now.AddSeconds(30)
        Assert.IsTrue(cache.IsFresh("\\server\share\docs"), "30 秒ちょうどまで")
        now = now.AddSeconds(1)
        Assert.IsFalse(cache.IsFresh("\\server\share\docs"))
        cache.Record("\\server\share\docs")
        Assert.IsTrue(cache.IsFresh("\\server\share\docs"), "記録し直せば届いたとみなす")
        Assert.IsFalse(cache.IsFresh("\\server\share\other"))
        cache.Record("relative")
        Assert.IsFalse(cache.IsFresh("relative"))
    End Sub

End Class
