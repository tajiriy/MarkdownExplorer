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

    ''' <summary>
    ''' 確かめて届かなかったら忘れる（30 秒たつ前でも、届いていないとみなす。表記はそろえる）。確かめを始めた後の記録は残す（確かめている間にフォルダを
    ''' 読み込めたなら、届いている。M4-191）。
    ''' </summary>
    <TestMethod>
    Public Sub ForgetsWhenUnreachable()
        Dim now As New DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc)
        Dim cache As New ReachabilityCache(Function() now)
        cache.Record("\\server\share\docs")
        cache.Record("\\server\share\other")
        now = now.AddSeconds(1)
        Dim started As DateTime = cache.CurrentTime()
        now = now.AddSeconds(5)
        cache.Forget("\\SERVER\share\docs\", started)
        Assert.IsFalse(cache.IsFresh("\\server\share\docs"))
        Assert.IsTrue(cache.IsFresh("\\server\share\other"), "ほかのフォルダの記録は残る")
        cache.Forget("\\server\share\never", started)
        cache.Forget("relative", started)

        started = cache.CurrentTime()
        now = now.AddSeconds(2)
        cache.Record("\\server\share\docs")
        now = now.AddSeconds(3)
        cache.Forget("\\server\share\docs", started)
        Assert.IsTrue(cache.IsFresh("\\server\share\docs"), "確かめを始めた後に記録したもの（読み込めた）は残す")

        ' 境界: 確かめを始めたのと同じ時刻の記録は残し、1 tick 前の記録は消す
        started = cache.CurrentTime()
        cache.Record("\\server\share\other")
        cache.Forget("\\server\share\other", started)
        Assert.IsTrue(cache.IsFresh("\\server\share\other"), "確かめを始めたのと同じ時刻の記録は残す")
        cache.Forget("\\server\share\other", started.AddTicks(1))
        Assert.IsFalse(cache.IsFresh("\\server\share\other"), "確かめを始める前の記録は消す")
    End Sub

End Class
