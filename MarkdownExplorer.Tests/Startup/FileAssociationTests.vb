Imports MarkdownExplorer.Core.Startup
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>.md の関連付けの登録・解除（02 §9。M2-59）。レジストリは偽物（実際の HKCU には触れない）。</summary>
<TestClass>
Public Class FileAssociationTests

    Private Const Exe As String = "C:\Tools\MarkdownExplorer\MarkdownExplorer.exe"

    ''' <summary>ふつうの HKCU（Software\Classes と RegisteredApplications がある）。ほかのアプリの登録も入れておく。</summary>
    Private Shared Function NewRegistry() As FakeUserRegistry
        Dim registry As New FakeUserRegistry()
        registry.AddKey("Software\Classes")
        registry.Put("Software\RegisteredApplications", "OtherApp", "Software\OtherApp\Capabilities")
        Return registry
    End Function

    ''' <summary>技術検証 T8 の M0-35 の表のとおりに書き、状態として読める。</summary>
    <TestMethod>
    Public Sub RegistersKeysAndReadsState()
        Dim registry As FakeUserRegistry = NewRegistry()
        Assert.IsFalse(FileAssociation.GetState(registry).IsRegistered)
        FileAssociation.Register(registry, Exe)
        Assert.AreEqual("""" & Exe & """ ""%1""", registry.GetString("Software\Classes\MarkdownExplorer.Markdown\shell\open\command", ""))
        Assert.AreEqual("""C:\Tools\MarkdownExplorer\Assets\MarkdownDocument.ico"",0", registry.GetString("Software\Classes\MarkdownExplorer.Markdown\DefaultIcon", ""))
        Assert.AreEqual("MarkdownExplorer", registry.GetString("Software\Classes\MarkdownExplorer.Markdown\shell\open", "FriendlyAppName"))
        For Each extension As String In {".md", ".markdown"}
            Assert.AreEqual("", registry.GetString("Software\Classes\" & extension & "\OpenWithProgids", "MarkdownExplorer.Markdown"), extension)
            Assert.AreEqual("MarkdownExplorer.Markdown", registry.GetString("Software\MarkdownExplorer\Capabilities\FileAssociations", extension), extension)
        Next
        Assert.AreEqual("MarkdownExplorer", registry.GetString("Software\MarkdownExplorer\Capabilities", "ApplicationName"))
        Assert.AreEqual("Software\MarkdownExplorer\Capabilities", registry.GetString("Software\RegisteredApplications", "MarkdownExplorer"))
        Assert.AreEqual("Software\OtherApp\Capabilities", registry.GetString("Software\RegisteredApplications", "OtherApp"), "ほかのアプリの登録はそのまま")
        Dim state As AssociationState = FileAssociation.GetState(registry)
        Assert.IsTrue(state.IsRegistered)
        Assert.AreEqual(Exe, state.RegisteredExePath)
        Assert.IsTrue(state.IsRegisteredFor(Exe.ToUpperInvariant()))
        Assert.IsFalse(state.IsRegisteredFor("D:\Other\MarkdownExplorer.exe"))
        CollectionAssert.AreEqual({".md", ".markdown"}, state.ListedExtensions.ToArray())
        Assert.AreEqual(0, state.DefaultExtensions.Count)
        Assert.AreEqual("ms-settings:defaultapps?registeredAppUser=MarkdownExplorer", FileAssociation.DefaultAppsSettingsUri)
    End Sub

    ''' <summary>解除は、このアプリが書いたものだけを消し、登録で作られて空になったキーも消す（登録の前と同じに戻る）。ほかのアプリの値は残す。</summary>
    <TestMethod>
    Public Sub UnregisterRestoresPreviousState()
        ' .md のキーがなかった HKCU
        Dim fresh As FakeUserRegistry = NewRegistry()
        Dim before As String() = fresh.Dump()
        FileAssociation.Register(fresh, Exe)
        FileAssociation.Unregister(fresh)
        CollectionAssert.AreEqual(before, fresh.Dump())
        ' ほかのアプリが .md を「プログラムから開く」に登録していた HKCU
        Dim existing As FakeUserRegistry = NewRegistry()
        existing.Put("Software\Classes\.md\OpenWithProgids", "VSCode.md", "")
        existing.Put("Software\Classes\.markdown", "", "markdownfile")
        before = existing.Dump()
        FileAssociation.Register(existing, Exe)
        FileAssociation.Unregister(existing)
        CollectionAssert.AreEqual(before, existing.Dump())
        Assert.IsTrue(existing.HasKey("Software\Classes\.md\OpenWithProgids"), "ほかのアプリの値があるキーは残す")
        Assert.IsFalse(existing.HasKey("Software\MarkdownExplorer"))
        ' ほかのアプリが一度も登録していなかった（RegisteredApplications がない）HKCU
        Dim empty As New FakeUserRegistry()
        empty.AddKey("Software\Classes")
        before = empty.Dump()
        FileAssociation.Register(empty, Exe)
        Assert.IsTrue(empty.HasKey("Software\RegisteredApplications"))
        FileAssociation.Unregister(empty)
        CollectionAssert.AreEqual(before, empty.Dump())
        ' 登録していなければ何もしない
        Dim untouched As FakeUserRegistry = NewRegistry()
        FileAssociation.Unregister(untouched)
        Assert.AreEqual(0, untouched.Changes)
    End Sub

    ''' <summary>登録の途中で書けなかったら、書いた分を片付けてから、その例外を返す（一部だけ登録した状態を残さない）。</summary>
    <TestMethod>
    Public Sub RegisterCleansUpAfterFailure()
        Dim registry As FakeUserRegistry = NewRegistry()
        Dim before As String() = registry.Dump()
        registry.FailWhenWriting = "Software\MarkdownExplorer\Capabilities"
        Assert.ThrowsExactly(Of UnauthorizedAccessException)(Sub() FileAssociation.Register(registry, Exe))
        CollectionAssert.AreEqual(before, registry.Dump())
        Assert.IsFalse(FileAssociation.GetState(registry).IsRegistered)
    End Sub

    ''' <summary>既定のアプリ（UserChoice）にこのアプリが選ばれている拡張子を読む。</summary>
    <TestMethod>
    Public Sub ReadsDefaultApp()
        Dim registry As FakeUserRegistry = NewRegistry()
        FileAssociation.Register(registry, Exe)
        registry.Put("Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\.md\UserChoice", "ProgId", "MarkdownExplorer.Markdown")
        registry.Put("Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\.markdown\UserChoice", "ProgId", "VSCode.markdown")
        CollectionAssert.AreEqual({".md"}, FileAssociation.GetState(registry).DefaultExtensions.ToArray())
    End Sub

    ''' <summary>
    ''' 起動のときに登録の更新を確かめるのは、別の exe を登録していて、この exe を登録でき、「今後確認しない」を選んでいないときだけ（M2-61）。
    ''' </summary>
    <TestMethod>
    Public Sub ConfirmsOnlyForOtherExe()
        Dim registry As FakeUserRegistry = NewRegistry()
        Dim none As String() = {}
        Assert.IsFalse(FileAssociation.NeedsConfirmation(FileAssociation.GetState(registry), Exe, none), "登録していない")
        FileAssociation.Register(registry, Exe)
        Dim state As AssociationState = FileAssociation.GetState(registry)
        Assert.IsFalse(FileAssociation.NeedsConfirmation(state, Exe.ToLowerInvariant(), none), "同じ exe")
        Assert.IsTrue(FileAssociation.NeedsConfirmation(state, "D:\New\MarkdownExplorer.exe", none))
        Assert.IsTrue(FileAssociation.NeedsConfirmation(state, "D:\New\MarkdownExplorer.exe", Nothing))
        Assert.IsFalse(FileAssociation.NeedsConfirmation(state, "D:\New\MarkdownExplorer.exe", {"d:\new\markdownexplorer.exe"}), "今後確認しない")
        Assert.IsFalse(FileAssociation.NeedsConfirmation(state, "D:\100%\MarkdownExplorer.exe", none), "この exe を登録できない")
        Assert.IsFalse(FileAssociation.NeedsConfirmation(Nothing, Exe, none))
    End Sub

    ''' <summary>
    ''' 起動のときに登録し直すかを確かめるわけ（M2-61・M4-16）。別の exe を登録している・この exe を前の版で登録した（DefaultIcon が exe のアイコン）なら
    ''' 確かめ、文書のアイコンで登録していれば確かめない。「今後確認しない」と、この exe を登録できないときは、どちらのわけでも確かめない。
    ''' </summary>
    <TestMethod>
    Public Sub FindsWhyToReregister()
        Dim none As String() = {}
        Dim registry As FakeUserRegistry = NewRegistry()
        Assert.AreEqual(AssociationUpdate.None, FileAssociation.UpdateNeeded(FileAssociation.GetState(registry), Exe, none), "登録していない")
        FileAssociation.Register(registry, Exe)
        Dim state As AssociationState = FileAssociation.GetState(registry)
        Assert.AreEqual(IconOf(Exe), state.Icon)
        Assert.IsTrue(state.HasIconFor(Exe.ToUpperInvariant()))
        Assert.AreEqual(AssociationUpdate.None, FileAssociation.UpdateNeeded(state, Exe, none), "この exe を文書のアイコンで登録している")
        Assert.AreEqual(AssociationUpdate.OtherExe, FileAssociation.UpdateNeeded(state, "D:\New\MarkdownExplorer.exe", none))
        ' 前の版（M2〜M3）の登録: アイコンは exe
        registry.Put("Software\Classes\MarkdownExplorer.Markdown\DefaultIcon", "", """" & Exe & """,0")
        state = FileAssociation.GetState(registry)
        Assert.IsFalse(state.HasIconFor(Exe))
        Assert.AreEqual(AssociationUpdate.OldIcon, FileAssociation.UpdateNeeded(state, Exe, none))
        Assert.IsTrue(FileAssociation.NeedsConfirmation(state, Exe, none))
        Assert.AreEqual(AssociationUpdate.OtherExe, FileAssociation.UpdateNeeded(state, "D:\New\MarkdownExplorer.exe", none), "exe の違いを先に知らせる")
        Assert.AreEqual(AssociationUpdate.None, FileAssociation.UpdateNeeded(state, Exe, {Exe.ToLowerInvariant()}), "今後確認しない")
        StringAssert.Contains(FileAssociation.Describe(state, Exe), "アイコンが前の版のもの")
        ' アイコンの値がない（ほかのアプリが消したなど）も、前の版と同じに扱う
        registry.DeleteKeyTree("Software\Classes\MarkdownExplorer.Markdown\DefaultIcon")
        Assert.AreEqual(AssociationUpdate.OldIcon, FileAssociation.UpdateNeeded(FileAssociation.GetState(registry), Exe, none))
        ' 登録し直すと、文書のアイコンになる
        FileAssociation.Register(registry, Exe)
        Assert.AreEqual(AssociationUpdate.None, FileAssociation.UpdateNeeded(FileAssociation.GetState(registry), Exe, none))
        Assert.AreEqual(AssociationUpdate.None, FileAssociation.UpdateNeeded(Nothing, Exe, none))
    End Sub

    ''' <summary>文書のアイコンは exe のフォルダの Assets\MarkdownDocument.ico（DefaultIcon には引用符で囲んで「,0」を付ける）。</summary>
    Private Shared Function IconOf(exePath As String) As String
        Return """" & IO.Path.Combine(IO.Path.GetDirectoryName(exePath), "Assets", "MarkdownDocument.ico") & """,0"
    End Function

    ''' <summary>設定画面に出す状態の文（M2-60）。</summary>
    <TestMethod>
    Public Sub DescribesState()
        Dim registry As FakeUserRegistry = NewRegistry()
        Assert.AreEqual("登録していません。", FileAssociation.Describe(FileAssociation.GetState(registry), Exe))
        FileAssociation.Register(registry, Exe)
        StringAssert.StartsWith(FileAssociation.Describe(FileAssociation.GetState(registry), Exe), "登録しています。既定のアプリにはなっていません")
        StringAssert.StartsWith(FileAssociation.Describe(FileAssociation.GetState(registry), "D:\New\MarkdownExplorer.exe"), "別の場所の MarkdownExplorer を登録しています: " & Exe)
        registry.Put("Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\.md\UserChoice", "ProgId", "MarkdownExplorer.Markdown")
        Assert.AreEqual("登録しています。.md の既定のアプリになっています（.markdown はなっていません）。", FileAssociation.Describe(FileAssociation.GetState(registry), Exe))
        registry.Put("Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\.markdown\UserChoice", "ProgId", "MarkdownExplorer.Markdown")
        Assert.AreEqual("登録しています。.md・.markdown の既定のアプリになっています。", FileAssociation.Describe(FileAssociation.GetState(registry), Exe))
    End Sub

    ''' <summary>開くコマンドと exe の取り出し。登録できない exe（フルパスでない・exe でない・% を含む）は、何も書かずに断る。</summary>
    <TestMethod>
    Public Sub ChecksExePathAndCommand()
        Assert.AreEqual(Exe, FileAssociation.ExePathFromCommand(FileAssociation.CommandFor(Exe)))
        Assert.AreEqual("C:\Program Files\ME\MarkdownExplorer.exe", FileAssociation.ExePathFromCommand("C:\Program Files\ME\MarkdownExplorer.exe ""%1"""))
        Assert.IsNull(FileAssociation.ExePathFromCommand(Nothing))
        Assert.IsNull(FileAssociation.ExePathFromCommand(""""""))
        Assert.IsNull(FileAssociation.ExePathFromCommand("notepad"))
        ' 引用符がないときも、フォルダ名の中の .exe では切らない
        Assert.AreEqual("C:\tools.exe-old\ME.exe", FileAssociation.ExePathFromCommand("C:\tools.exe-old\ME.exe ""%1"""))
        Assert.AreEqual("C:\ME.exe", FileAssociation.ExePathFromCommand("C:\ME.exe"))
        Assert.IsNull(FileAssociation.ExePathFromCommand("C:\tools.exe-old\run.cmd"))
        Assert.IsNull(FileAssociation.CheckExePath(Exe))
        Assert.IsNull(FileAssociation.CheckExePath("\\server\share\tools\MarkdownExplorer.exe"))
        For Each bad As String In {Nothing, "MarkdownExplorer.exe", "C:\Tools\MarkdownExplorer.dll", "C:\100%\MarkdownExplorer.exe", "\\?\C:\Tools\MarkdownExplorer.exe",
                                   "\\.\C:\Tools\MarkdownExplorer.exe", "C:/Tools/MarkdownExplorer.exe"}
            Assert.IsNotNull(FileAssociation.CheckExePath(bad), bad)
            Dim registry As FakeUserRegistry = NewRegistry()
            Assert.ThrowsExactly(Of ArgumentException)(Sub() FileAssociation.Register(registry, bad))
            Assert.AreEqual(0, registry.Changes, bad)
        Next
    End Sub

End Class
