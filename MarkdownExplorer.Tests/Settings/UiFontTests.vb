Imports MarkdownExplorer.Core.Settings
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>画面のフォントの書体の決め方（02 §10。07 §1 #258。M4-26）。</summary>
<TestClass>
Public Class UiFontTests

    ''' <summary>installed にある名前なら、その書体の名前（大文字小文字は入っている側に合わせる）を返す偽物の find。</summary>
    Private Shared Function FinderOf(ParamArray installed As String()) As Func(Of String, String)
        Return Function(name) installed.FirstOrDefault(Function(family) String.Equals(family, name, StringComparison.OrdinalIgnoreCase))
    End Function

    ''' <summary>設定の書体が使えれば、その書体（前後の空白を除き、入っている側の名前で）。</summary>
    <TestMethod>
    Public Sub UsesRequestedFamily()
        Assert.AreEqual("BIZ UDPゴシック", UiFont.Choose(" biz udpゴシック ", FinderOf("Meiryo UI", "BIZ UDPゴシック"), "Segoe UI"))
        Assert.AreEqual("Meiryo UI", UiFont.Choose("", FinderOf("Meiryo UI", "Yu Gothic UI"), "Segoe UI"), "空なら既定")
        Assert.AreEqual("Meiryo UI", UiFont.Choose(Nothing, FinderOf("Meiryo UI"), "Segoe UI"))
    End Sub

    ''' <summary>使えなければ Meiryo UI → Yu Gothic UI → OS のメッセージのフォントの順。</summary>
    <TestMethod>
    Public Sub FallsBackInOrder()
        Assert.AreEqual("Meiryo UI", UiFont.Choose("Missing", FinderOf("Yu Gothic UI", "Meiryo UI"), "Segoe UI"))
        Assert.AreEqual("Yu Gothic UI", UiFont.Choose("Missing", FinderOf("Yu Gothic UI"), "Segoe UI"), "Meiryo UI のない Windows")
        Assert.AreEqual("Yu Gothic UI", UiFont.Choose(Nothing, FinderOf("Yu Gothic UI"), "Segoe UI"), "既定の Meiryo UI がなくても")
        Assert.AreEqual("Segoe UI", UiFont.Choose("Missing", FinderOf("Arial"), "Segoe UI"), "どれもなければ OS のメッセージのフォント")
        CollectionAssert.AreEqual(New String() {"Meiryo UI", "Yu Gothic UI"}, UiFont.FallbackFamilies.ToArray())
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() UiFont.Choose("Meiryo UI", Nothing, "Segoe UI"))
    End Sub

End Class
