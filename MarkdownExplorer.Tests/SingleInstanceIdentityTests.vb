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

    ''' <summary>本体のアセンブリの <c>MarkdownExplorer.My.MyApplication</c>。</summary>
    Private Shared Function MyApplicationType() As Type
        Dim found As Type = GetType(Global.MarkdownExplorer.MemoryDiagnostics).Assembly.GetType("MarkdownExplorer.My.MyApplication")
        Assert.IsNotNull(found, "MarkdownExplorer.My.MyApplication がある")
        Return found
    End Function

    ''' <summary>method の IL から、呼んでいるメソッド（<c>call</c>・<c>callvirt</c> の引数）を、粗く読んで集める（解決できないバイトは 1 つ進める）。</summary>
    Private Shared Function CalledMethods(method As Reflection.MethodBase) As List(Of Reflection.MethodBase)
        Dim il As Byte() = method.GetMethodBody().GetILAsByteArray()
        Dim found As New List(Of Reflection.MethodBase)()
        Dim index As Integer = 0
        While index < il.Length - 4
            If il(index) = &H28 OrElse il(index) = &H6F Then
                Try
                    Dim target As Reflection.MethodBase = method.Module.ResolveMethod(BitConverter.ToInt32(il, index + 1))
                    found.Add(target)
                    index += 5
                    Continue While
                Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is ArgumentOutOfRangeException OrElse TypeOf ex Is BadImageFormatException
                    ' オペコードではなく、ほかの命令の中のバイトだった
                End Try
            End If
            index += 1
        End While
        Return found
    End Function

    ''' <summary>
    ''' 診断のコマンドの起動は、単一インスタンスの判定を通さない（04 §10。M4-378）。そのために <c>MyApplication</c> が自分で宣言した <c>Run(String())</c> を持つ。
    ''' フレームワークが作る <c>Main</c> がこの <c>Run</c> を呼ぶ形（テンプレートの形）に頼る作りなので、形が変わったら気づけるよう、IL で確かめる。
    ''' </summary>
    <TestMethod>
    Public Sub MyApplicationDeclaresRunForDiagnostics()
        Dim run As Reflection.MethodInfo = MyApplicationType().GetMethod("Run", Reflection.BindingFlags.Instance Or Reflection.BindingFlags.Public Or Reflection.BindingFlags.NonPublic Or Reflection.BindingFlags.DeclaredOnly, Nothing, {GetType(String())}, Nothing)
        Assert.IsNotNull(run, "MyApplication が自分で宣言した Run(String()) がある（診断のコマンドの判定を外す所。M4-378）")
    End Sub

    <TestMethod>
    Public Sub FrameworkMainCallsMyApplicationRun()
        Dim main As Reflection.MethodInfo = MyApplicationType().GetMethod("Main", Reflection.BindingFlags.Static Or Reflection.BindingFlags.Public Or Reflection.BindingFlags.NonPublic Or Reflection.BindingFlags.DeclaredOnly, Nothing, {GetType(String())}, Nothing)
        Assert.IsNotNull(main, "フレームワークが作る Main(String()) がある")
        Dim runs As List(Of Reflection.MethodBase) = CalledMethods(main).Where(Function(target) target.Name = "Run").ToList()
        Assert.IsTrue(runs.Count > 0, "Main が Run を呼んでいる")
        Assert.IsTrue(runs.All(Function(target) target.DeclaringType Is MyApplicationType()), "Main が呼ぶ Run は、MyApplication の Run（基底の Run を直接呼ばない）: " & String.Join(", ", runs.Select(Function(target) target.DeclaringType.FullName)))
    End Sub

    <TestMethod>
    Public Sub MyApplicationRunChecksDiagnosticsAndCallsBaseRun()
        Dim run As Reflection.MethodInfo = MyApplicationType().GetMethod("Run", Reflection.BindingFlags.Instance Or Reflection.BindingFlags.Public Or Reflection.BindingFlags.NonPublic Or Reflection.BindingFlags.DeclaredOnly, Nothing, {GetType(String())}, Nothing)
        Assert.IsNotNull(run)
        Dim called As List(Of Reflection.MethodBase) = CalledMethods(run)
        Assert.IsTrue(called.Any(Function(target) target.Name = "IsDiagnosticsLaunch" AndAlso target.DeclaringType.Name = "UpdateMark"), "Run が UpdateMark.IsDiagnosticsLaunch で診断のコマンドかを見る")
        Assert.IsTrue(called.Any(Function(target) target.Name = "Run" AndAlso target.DeclaringType Is GetType(Microsoft.VisualBasic.ApplicationServices.WindowsFormsApplicationBase)), "Run が基底の Run を呼ぶ")
    End Sub

End Class
