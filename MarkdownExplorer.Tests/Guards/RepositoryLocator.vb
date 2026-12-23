Imports System.IO

''' <summary>見張りのテスト（リポジトリのファイルやビルドの出力を読むだけ）が、リポジトリの根を探すための部品。</summary>
Friend Module RepositoryLocator

    ''' <summary>リポジトリの根（<c>MarkdownExplorer.slnx</c> のある所）を、テストの出力フォルダから上へたどって探す。見つからなければ失敗にする（黙って飛ばすと、見張りが効かなくなる）。</summary>
    Friend Function Root() As String
        Dim current As DirectoryInfo = New DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory)
        While current IsNot Nothing
            If File.Exists(Path.Combine(current.FullName, "MarkdownExplorer.slnx")) Then Return current.FullName
            current = current.Parent
        End While
        Microsoft.VisualStudio.TestTools.UnitTesting.Assert.Fail("リポジトリの根（MarkdownExplorer.slnx のある所）が見つからない。build.ps1 はリポジトリの中で走らせる")
        Return Nothing
    End Function

End Module
