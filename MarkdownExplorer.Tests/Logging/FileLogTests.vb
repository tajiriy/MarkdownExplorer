Imports System.IO
Imports MarkdownExplorer.Core.Logging
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class FileLogTests

    Private _folder As String

    <TestInitialize>
    Public Sub CreateFolder()
        _folder = Path.Combine(Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"), "logs")
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        Dim parent As String = Path.GetDirectoryName(_folder)
        If Directory.Exists(parent) Then Directory.Delete(parent, True)
    End Sub

    <TestMethod>
    Public Sub WritesToDailyFile()
        Dim now As New DateTime(2026, 12, 2, 10, 30, 0)
        Using log As New FileLog(_folder, LogLevel.Info, Function() now)
            log.Write(LogLevel.Info, "起動した")
            Assert.IsTrue(log.Flush())
        End Using
        Dim text As String = File.ReadAllText(Path.Combine(_folder, "2026-12-02.log"))
        StringAssert.Contains(text, "2026-12-02 10:30:00.000 [INFO ]")
        StringAssert.Contains(text, "起動した")
    End Sub

    ''' <summary>日付が変わったら、次の日のファイルに書く。</summary>
    <TestMethod>
    Public Sub SwitchesFileWhenDateChanges()
        Dim now As New DateTime(2026, 12, 2, 23, 59, 59)
        Using log As New FileLog(_folder, LogLevel.Info, Function() now)
            log.Write(LogLevel.Info, "前の日")
            now = now.AddSeconds(2)
            log.Write(LogLevel.Info, "次の日")
            Assert.IsTrue(log.Flush())
        End Using
        StringAssert.Contains(File.ReadAllText(Path.Combine(_folder, "2026-12-02.log")), "前の日")
        StringAssert.Contains(File.ReadAllText(Path.Combine(_folder, "2026-12-03.log")), "次の日")
    End Sub

    <TestMethod>
    Public Sub SkipsBelowMinimumLevel()
        Dim now As New DateTime(2026, 12, 2)
        Using log As New FileLog(_folder, LogLevel.Info, Function() now)
            log.Write(LogLevel.Debug, "詳しすぎる")
            log.Write(LogLevel.Warning, "警告")
            Assert.IsTrue(log.Flush())
        End Using
        Dim text As String = File.ReadAllText(Path.Combine(_folder, "2026-12-02.log"))
        Assert.IsFalse(text.Contains("詳しすぎる"))
        StringAssert.Contains(text, "[WARN ] ")
    End Sub

    <TestMethod>
    Public Sub IncludesExceptionDetails()
        Dim now As New DateTime(2026, 12, 2)
        Using log As New FileLog(_folder, LogLevel.Info, Function() now)
            log.Write(LogLevel.Error, "読めなかった", New IOException("ディスクがない"))
            Assert.IsTrue(log.Flush())
        End Using
        Dim text As String = File.ReadAllText(Path.Combine(_folder, "2026-12-02.log"))
        StringAssert.Contains(text, "[ERROR] ")
        StringAssert.Contains(text, "System.IO.IOException: ディスクがない")
    End Sub

    ''' <summary>今日を含めて 7 日分を残し、それより古いログだけを消す。名前の形が違うファイルには触れない。</summary>
    <TestMethod>
    Public Sub DeletesFilesOlderThanSevenDays()
        Directory.CreateDirectory(_folder)
        For Each name As String In {"2026-11-25.log", "2026-11-26.log", "2026-12-02.log", "notes.log", "2026-11-01.txt"}
            File.WriteAllText(Path.Combine(_folder, name), "x")
        Next
        Dim now As New DateTime(2026, 12, 2, 9, 0, 0)
        Using log As New FileLog(_folder, LogLevel.Info, Function() now)
            Assert.AreEqual(1, log.DeleteOldFiles())
        End Using
        Dim remaining As String() = Directory.GetFiles(_folder).Select(Function(file) Path.GetFileName(file)).OrderBy(Function(name) name).ToArray()
        CollectionAssert.AreEqual({"2026-11-01.txt", "2026-11-26.log", "2026-12-02.log", "notes.log"}, remaining)
    End Sub

    ''' <summary>拡張子がちょうど .log のものだけを消す（検索の「*.log」が当たる「.logx」には触れない。B-IX-14）。</summary>
    <TestMethod>
    Public Sub DoesNotDeleteFilesWithLongerExtension()
        Directory.CreateDirectory(_folder)
        For Each name As String In {"2026-11-01.log", "2026-11-01.logx", "2026-11-01.log.bak"}
            File.WriteAllText(Path.Combine(_folder, name), "x")
        Next
        Using log As New FileLog(_folder, LogLevel.Info, Function() New DateTime(2026, 12, 2, 9, 0, 0))
            Assert.AreEqual(1, log.DeleteOldFiles())
        End Using
        Dim remaining As String() = Directory.GetFiles(_folder).Select(Function(file) Path.GetFileName(file)).OrderBy(Function(name) name, StringComparer.Ordinal).ToArray()
        CollectionAssert.AreEqual({"2026-11-01.log.bak", "2026-11-01.logx"}, remaining)
    End Sub

    ''' <summary>同じ記録が続くときは 1 件目だけを書き、続いた回数を次の違う記録の前に 1 行で書く（B-IX-14）。</summary>
    <TestMethod>
    Public Sub CoalescesRepeatedRecords()
        Dim now As New DateTime(2026, 12, 2, 10, 0, 0)
        Using log As New FileLog(_folder, LogLevel.Info, Function() now)
            log.Write(LogLevel.Warning, "同じ記録")
            log.Write(LogLevel.Warning, "同じ記録")
            log.Write(LogLevel.Warning, "同じ記録")
            log.Write(LogLevel.Warning, "同じ記録")
            log.Write(LogLevel.Info, "別の記録")
            log.Write(LogLevel.Info, "別の記録")
            Assert.IsTrue(log.Flush())
        End Using
        Dim lines As String() = File.ReadAllLines(Path.Combine(_folder, "2026-12-02.log"))
        Assert.AreEqual(1, lines.Count(Function(line) line.Contains("同じ記録") AndAlso line.Contains("[WARN ]")))
        Assert.AreEqual(1, lines.Count(Function(line) line.Contains("さらに 3 回続いた")))
        Assert.AreEqual(1, lines.Count(Function(line) line.Contains("別の記録")))
        Assert.AreEqual(1, lines.Count(Function(line) line.Contains("さらに 1 回続いた")), "終了のときも、続いた回数を書く")
    End Sub

    ''' <summary>1 日のファイルが上限に達したら、旨を 1 行書いて以降を捨てる。エラーは残す。次の日は書ける（B-IX-14）。</summary>
    <TestMethod>
    Public Sub StopsWritingAfterDailyLimit()
        Dim now As New DateTime(2026, 12, 2, 10, 0, 0)
        Using log As New FileLog(_folder, LogLevel.Info, Function() now, 600)
            For i As Integer = 0 To 19
                log.Write(LogLevel.Info, "記録 " & i.ToString(Globalization.CultureInfo.InvariantCulture) & " " & New String("あ"c, 20))
            Next
            log.Write(LogLevel.Error, "エラーは残す")
            Assert.IsTrue(log.Flush())
            now = now.AddDays(1)
            log.Write(LogLevel.Info, "次の日")
            Assert.IsTrue(log.Flush())
        End Using
        Dim text As String = File.ReadAllText(Path.Combine(_folder, "2026-12-02.log"))
        StringAssert.Contains(text, "上限")
        Assert.IsFalse(text.Contains("記録 19 "), "上限の後は捨てる")
        StringAssert.Contains(text, "エラーは残す")
        StringAssert.Contains(text, "件を捨てた")
        StringAssert.Contains(File.ReadAllText(Path.Combine(_folder, "2026-12-03.log")), "次の日")
        Assert.IsTrue(New FileInfo(Path.Combine(_folder, "2026-12-02.log")).Length < 2500)
    End Sub

    ''' <summary>更新用の exe のログ（update-yyyy-MM-dd.log。04 §10.1。M4-62）も、同じ日数で消す。</summary>
    <TestMethod>
    Public Sub DeletesOldUpdateLogsToo()
        Directory.CreateDirectory(_folder)
        For Each name As String In {"update-2026-11-25.log", "update-2026-11-26.log", "update-x.log", "updates-2026-11-01.log"}
            File.WriteAllText(Path.Combine(_folder, name), "x")
        Next
        Using log As New FileLog(_folder, LogLevel.Info, Function() New DateTime(2026, 12, 2, 9, 0, 0))
            Assert.AreEqual(1, log.DeleteOldFiles())
        End Using
        Dim remaining As String() = Directory.GetFiles(_folder).Select(Function(file) Path.GetFileName(file)).OrderBy(Function(name) name, StringComparer.Ordinal).ToArray()
        CollectionAssert.AreEqual({"update-2026-11-26.log", "update-x.log", "updates-2026-11-01.log"}, remaining)
    End Sub

    <TestMethod>
    Public Sub DeleteOldFilesWithoutFolderDoesNothing()
        Using log As New FileLog(_folder, LogLevel.Info, Function() New DateTime(2026, 12, 2))
            Assert.AreEqual(0, log.DeleteOldFiles())
        End Using
        Assert.IsFalse(Directory.Exists(_folder))
    End Sub

    ''' <summary>書けないとき（フォルダの名前が不正など）も、書くスレッドは止まらず、次の書き込みを受け付け続ける。</summary>
    <TestMethod>
    Public Sub WriteFailureDoesNotStopWriter()
        ' Path.Combine は不正な文字を受け付けないので、文字列でつなぐ
        Dim badFolder As String = Path.GetDirectoryName(_folder) & "\bad|name"
        Using log As New FileLog(badFolder, LogLevel.Info, Function() New DateTime(2026, 12, 2))
            log.Write(LogLevel.Info, "1 行目")
            Assert.IsTrue(log.Flush())
            log.Write(LogLevel.Info, "2 行目")
            ' 書くスレッドが落ちていれば、待ちきれずに False になる
            Assert.IsTrue(log.Flush())
        End Using
    End Sub

    <TestMethod>
    Public Sub DisposeTwiceIsAllowed()
        Dim log As New FileLog(_folder, LogLevel.Info, Function() New DateTime(2026, 12, 2))
        log.Dispose()
        log.Dispose()
    End Sub

    <TestMethod>
    Public Sub NullLogAcceptsWrites()
        NullLog.Instance.Write(LogLevel.Error, "どこにも書かない", New InvalidOperationException())
    End Sub

    ''' <summary>終了（Dispose）の後に書いても、例外にならずに捨てられる。</summary>
    <TestMethod>
    Public Sub WriteAfterDisposeIsIgnored()
        Dim log As New FileLog(_folder, LogLevel.Info, Function() New DateTime(2026, 12, 2))
        log.Dispose()
        log.Write(LogLevel.Error, "終わった後")
        Assert.IsFalse(File.Exists(Path.Combine(_folder, "2026-12-02.log")))
    End Sub

End Class
