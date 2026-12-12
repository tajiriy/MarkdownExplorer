Imports System.Text
Imports MarkdownExplorer.Core.Preview
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>OS のプレビューハンドラの待ち・時間切れ・失敗の見分け・「インターネットから来た」印の見方と、ファイル情報に添える文（02 §6.2・04 §8。M4-131）。</summary>
<TestClass>
Public Class HandlerPreviewTests

    ''' <summary>時間切れは 20 秒（07 §1 の 387）。わけごとに違う文を添え、どれも空でない。</summary>
    <TestMethod>
    Public Sub DescribesFailures()
        Assert.AreEqual(TimeSpan.FromSeconds(20), HandlerPreview.Timeout)
        Dim notes As New HashSet(Of String)()
        For Each failure As HandlerPreviewFailure In [Enum].GetValues(GetType(HandlerPreviewFailure))
            Dim note As String = HandlerPreview.FailedNote(failure)
            Assert.IsFalse(String.IsNullOrWhiteSpace(note), failure.ToString())
            Assert.IsTrue(notes.Add(note), "わけごとに違う文: " & failure.ToString())
        Next
        StringAssert.Contains(HandlerPreview.FailedNote(HandlerPreviewFailure.CreateFailed), "起動できません")
        StringAssert.Contains(HandlerPreview.FailedNote(HandlerPreviewFailure.Ended), "F5")
        Assert.IsFalse(String.IsNullOrEmpty(HandlerPreview.PreparingNote))
        StringAssert.Contains(HandlerPreview.TimedOutNote, "F5")
        StringAssert.Contains(HandlerPreview.InternetNote, "許可する")
    End Sub

    ''' <summary>ハンドラに渡すまでは、設定の待ち時間と合わせて少なくとも 0.5 秒待つ（07 §1 の 389）。</summary>
    <TestMethod>
    Public Sub WaitsAtLeastHalfSecond()
        Assert.AreEqual(TimeSpan.FromMilliseconds(500), HandlerPreview.MinimumDelay)
        Assert.AreEqual(TimeSpan.FromMilliseconds(350), HandlerPreview.ExtraDelay(TimeSpan.FromMilliseconds(150)), "既定の 150ms なら足りない分を足す")
        Assert.AreEqual(TimeSpan.FromMilliseconds(500), HandlerPreview.ExtraDelay(TimeSpan.Zero))
        Assert.AreEqual(TimeSpan.Zero, HandlerPreview.ExtraDelay(TimeSpan.FromMilliseconds(500)))
        Assert.AreEqual(TimeSpan.Zero, HandlerPreview.ExtraDelay(TimeSpan.FromMilliseconds(1000)), "設定のほうが長ければ足さない")
    End Sub

    ''' <summary>
    ''' 表示を終えたハンドラを残す時間（M4-145）は設定の分。ハンドラを使わない設定なら 0（残しているものもすぐ解放する）。
    ''' </summary>
    <TestMethod>
    Public Sub KeepsHandlerForConfiguredMinutes()
        Dim settings As New Core.Settings.PreviewSettings()
        Assert.AreEqual(TimeSpan.FromMinutes(10), HandlerPreview.KeepAliveFor(settings), "既定は 10 分")
        settings.KeepHandlerMinutes = 0
        Assert.AreEqual(TimeSpan.Zero, HandlerPreview.KeepAliveFor(settings), "0 なら残さない")
        settings.KeepHandlerMinutes = 25
        Assert.AreEqual(TimeSpan.FromMinutes(25), HandlerPreview.KeepAliveFor(settings))
        settings.UsePreviewHandlers = False
        Assert.AreEqual(TimeSpan.Zero, HandlerPreview.KeepAliveFor(settings), "ハンドラを使わないなら残さない")
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() HandlerPreview.KeepAliveFor(Nothing))
    End Sub

    ''' <summary>使い回すのは、確かめた Excel・Word・PowerPoint の previewer だけ（Visio などは使い回さない。07 §1 の 403）。</summary>
    <TestMethod>
    Public Sub ReusesOnlyCheckedOfficeHandlers()
        Assert.IsTrue(HandlerPreview.IsReusableHandler(New Guid("{00020827-0000-0000-C000-000000000046}")), "Excel")
        Assert.IsTrue(HandlerPreview.IsReusableHandler(New Guid("{84f66100-ff7c-4fb4-b0c0-02cd7fb668fe}")), "Word（小文字でも同じ）")
        Assert.IsTrue(HandlerPreview.IsReusableHandler(New Guid("{65235197-874B-4A07-BDC5-E65EA825B718}")), "PowerPoint")
        Assert.IsFalse(HandlerPreview.IsReusableHandler(New Guid("{21E17C2F-AD3A-4b89-841F-09CFE02D16B7}")), "Visio は確かめていない")
        Assert.IsFalse(HandlerPreview.IsReusableHandler(Guid.Empty))
    End Sub

    ''' <summary>
    ''' 残したハンドラの初期化し直しの失敗を見分ける（04 §8）: 切断の類は作り直すだけ。初期化し直しを受け付けない印（ERROR_ALREADY_INITIALIZED・E_UNEXPECTED）
    ''' は、作り直して初期化できたら使い回さない。ファイルが原因の失敗（E_FAIL・E_NOTIMPL など）はどちらでもない。
    ''' </summary>
    <TestMethod>
    Public Sub TellsReinitializeFailures()
        For Each hresult As Integer In {&H80010007, &H80010108, &H80010012, &H800401FD, &H800706BA}
            Assert.IsTrue(HandlerPreview.IsDisconnected(hresult), "0x" & hresult.ToString("X8"))
            Assert.IsFalse(HandlerPreview.RefusesReinitialize(hresult), "0x" & hresult.ToString("X8"))
        Next
        For Each hresult As Integer In {&H800704DF, &H8000FFFF}
            Assert.IsTrue(HandlerPreview.RefusesReinitialize(hresult), "0x" & hresult.ToString("X8"))
            Assert.IsFalse(HandlerPreview.IsDisconnected(hresult), "0x" & hresult.ToString("X8"))
        Next
        ' E_FAIL・E_NOTIMPL（長いパスの docx）・E_ACCESSDENIED・S_OK
        For Each hresult As Integer In {&H80004005, &H80004001, &H80070005, 0}
            Assert.IsFalse(HandlerPreview.IsDisconnected(hresult), "0x" & hresult.ToString("X8"))
            Assert.IsFalse(HandlerPreview.RefusesReinitialize(hresult), "0x" & hresult.ToString("X8"))
        Next
    End Sub

    ''' <summary>
    ''' 何度試しても同じ作成の失敗（登録がない・壊れている・実行ファイルがない・インターフェイスがない）だけを覚える。サーバーの起動の失敗・切断・メモリ不足・
    ''' 時間切れなどは、次に選んだときにまた試す（04 §8）。
    ''' </summary>
    <TestMethod>
    Public Sub TellsLastingFailures()
        For Each hresult As Integer In {&H80040154, &H800401F5, &H80040111, &H80004002, &H80070002, &H80070003, &H800700C1}
            Assert.IsTrue(HandlerPreview.IsLastingFailure(hresult), "0x" & hresult.ToString("X8"))
        Next
        ' CO_E_SERVER_EXEC_FAILURE・RPC_E_DISCONNECTED・RPC_S_SERVER_UNAVAILABLE・E_OUTOFMEMORY・E_FAIL・RPC_E_CALL_REJECTED・S_OK
        For Each hresult As Integer In {&H80080005, &H80010108, &H800706BA, &H8007000E, &H80004005, &H80010001, 0}
            Assert.IsFalse(HandlerPreview.IsLastingFailure(hresult), "0x" & hresult.ToString("X8"))
        Next
    End Sub

    ''' <summary>
    ''' 開く・表示するところで失敗したときだけ、パスが 218 文字（Excel の上限）より長ければ、そのためかもしれないと添える（作れなかった・アプリが終わったときは
    ''' 添えない。04 §8）。
    ''' </summary>
    <TestMethod>
    Public Sub MentionsLongPathsWhenOpeningFails()
        Dim folder As String = "C:\" & New String("a"c, 200) & "\"
        Dim atLimit As String = folder & New String("b"c, 218 - folder.Length)
        Dim overLimit As String = folder & New String("b"c, 219 - folder.Length)
        For Each failure As HandlerPreviewFailure In {HandlerPreviewFailure.InitializeFailed, HandlerPreviewFailure.PreviewFailed}
            Assert.AreEqual(HandlerPreview.FailedNote(failure), HandlerPreview.FailedNote(failure, Nothing))
            Assert.AreEqual(HandlerPreview.FailedNote(failure), HandlerPreview.FailedNote(failure, atLimit))
            StringAssert.StartsWith(HandlerPreview.FailedNote(failure, overLimit), HandlerPreview.FailedNote(failure))
            StringAssert.Contains(HandlerPreview.FailedNote(failure, overLimit), "パスが長い（219 文字）")
        Next
        For Each failure As HandlerPreviewFailure In {HandlerPreviewFailure.CreateFailed, HandlerPreviewFailure.Ended}
            Assert.AreEqual(HandlerPreview.FailedNote(failure), HandlerPreview.FailedNote(failure, overLimit))
        Next
    End Sub

    ''' <summary>
    ''' 「インターネットから来た」印のゾーンがインターネット（3）・制限付き（4）なら渡さない。印がない・ローカル（0）・イントラネット（1）・信頼済み（2）なら渡す。
    ''' 印はあるのにゾーンを読み取れなければ渡さない（07 §1 の 388）。UTF-8（BOM あり・なし）・UTF-16 の印を読む。
    ''' </summary>
    <TestMethod>
    Public Sub BlocksInternetZones()
        Assert.IsFalse(HandlerPreview.IsBlockedZone(Nothing), "印がない")
        Assert.IsTrue(HandlerPreview.IsBlockedZone(Mark("[ZoneTransfer]" & vbCrLf & "ZoneId=3" & vbCrLf & "HostUrl=https://example.com/a.xlsx" & vbCrLf)))
        Assert.IsTrue(HandlerPreview.IsBlockedZone(Mark("[ZoneTransfer]" & vbLf & "ZoneId=4" & vbLf)), "制限付き（LF だけの改行）")
        Assert.IsFalse(HandlerPreview.IsBlockedZone(Mark("[ZoneTransfer]" & vbCrLf & "ZoneId=2" & vbCrLf)), "信頼済み")
        Assert.IsFalse(HandlerPreview.IsBlockedZone(Mark("[ZoneTransfer]" & vbCrLf & "ZoneId=1" & vbCrLf)), "イントラネット")
        Assert.IsFalse(HandlerPreview.IsBlockedZone(Mark("[ZoneTransfer]" & vbCrLf & " zoneid = 0 " & vbCrLf)), "大文字小文字・空白によらない")
        Assert.IsTrue(HandlerPreview.IsBlockedZone(Mark("[ZoneTransfer]" & vbCrLf)), "ゾーンがない")
        Assert.IsTrue(HandlerPreview.IsBlockedZone(Mark("[ZoneTransfer]" & vbCrLf & "ZoneId=x" & vbCrLf)), "ゾーンが数でない")
        Assert.IsTrue(HandlerPreview.IsBlockedZone(New Byte() {}), "空の印")
        Dim withBom As Byte() = New Byte() {&HEF, &HBB, &HBF}.Concat(Mark("[ZoneTransfer]" & vbCrLf & "ZoneId=3" & vbCrLf)).ToArray()
        Assert.AreEqual(3, HandlerPreview.ZoneOf(withBom))
        Dim unicode As Byte() = New Byte() {&HFF, &HFE}.Concat(Encoding.Unicode.GetBytes("[ZoneTransfer]" & vbCrLf & "ZoneId=1" & vbCrLf)).ToArray()
        Assert.AreEqual(1, HandlerPreview.ZoneOf(unicode))
        Assert.IsFalse(HandlerPreview.IsBlockedZone(unicode))
    End Sub

    Private Shared Function Mark(text As String) As Byte()
        Return Encoding.UTF8.GetBytes(text)
    End Function

End Class
