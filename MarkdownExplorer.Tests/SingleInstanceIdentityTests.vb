Imports System.Runtime.InteropServices
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>
''' 単一インスタンスの見分け（04 §10。M4-197）。VB のアプリケーションフレームワークは、エントリのアセンブリの TypeLib の GUID（<c>&lt;Assembly: Guid&gt;</c>）と
''' 版の先頭 2 つ（Major.Minor）で、同じアプリかを見分ける。Release は今までの GUID のまま（版を上げても、前の版と同じアプリとして引数を渡す）。
''' Debug は別の GUID にして、利用者が使っている Release と並べて起動できるようにする（アプリでの確認。08 §1）。
''' テストのプロジェクトは本体と同じ構成（Debug・Release）でビルドするので、DEBUG の定数で見分けられる。
''' </summary>
<TestClass>
Public Class SingleInstanceIdentityTests

    ''' <summary>Release の GUID（M0 から変えていない）。</summary>
    Private Const ReleaseGuid As String = "400f3aeb-1b91-4bd1-abc5-b5b0be984241"

    <TestMethod>
    Public Sub UsesReleaseGuidOnlyInReleaseBuild()
        Dim identity As Guid = Marshal.GetTypeLibGuidForAssembly(GetType(Global.MarkdownExplorer.UpdateFolderClient).Assembly)
#If DEBUG Then
        Assert.AreNotEqual(New Guid(ReleaseGuid), identity, "Debug ビルドは Release と別の GUID にする（利用者の Release と並べて起動するため。M4-197）")
#Else
        Assert.AreEqual(New Guid(ReleaseGuid), identity, "Release の GUID は変えない（前の版と同じアプリとして引数を渡す。04 §10）")
#End If
    End Sub

End Class
