Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

<TestClass>
Public Class BidiControlsTests

    ''' <summary>双方向の制御文字の一覧（U+061C・200E・200F・202A〜202E・2066〜2069）。両端の外の文字は含めない（M4-368b）。</summary>
    <TestMethod>
    Public Sub ListsExactlyTheBidiControls()
        Dim expected As New HashSet(Of Integer) From {&H61C, &H200E, &H200F, &H202A, &H202B, &H202C, &H202D, &H202E, &H2066, &H2067, &H2068, &H2069}
        For code As Integer = 0 To &HFFFF
            Assert.AreEqual(expected.Contains(code), BidiControls.IsBidiControl(ChrW(code)), "U+" & code.ToString("X4"))
        Next
    End Sub

    ''' <summary>見せ方は使う側のまま: zip の名前は [U+…] に置き換え、設定の取り込みの表示は取り除く。</summary>
    <TestMethod>
    Public Sub BothCallersKeepTheirOwnPresentation()
        Assert.AreEqual("a[U+200E]b[U+2067]c", RiskyFileTypes.VisibleName("a" & ChrW(&H200E) & "b" & ChrW(&H2067) & "c"))
        Assert.IsTrue(RiskyFileTypes.HasBidiControl("x" & ChrW(&H200F) & ".exe"))
        Assert.AreEqual("abc", Core.Settings.SettingsTransfer.SafeText("a" & ChrW(&H202E) & "b" & ChrW(&H2069) & vbLf & "c"))
    End Sub

End Class
