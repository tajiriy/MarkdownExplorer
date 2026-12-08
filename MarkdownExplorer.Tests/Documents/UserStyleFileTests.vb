Imports System.IO
Imports System.Text
Imports MarkdownExplorer.Core.Documents
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>新しい独自スタイルのファイルを作る（02 §7.8 の「追加」。M4-75）。一時フォルダの中だけを使う。</summary>
<TestClass>
Public Class UserStyleFileTests

    Private _root As String

    <TestInitialize>
    Public Sub Initialize()
        _root = Path.Combine(Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(_root)
    End Sub

    <TestCleanup>
    Public Sub Cleanup()
        ' 長いパスの項目も消せるように、長いパスの形で消す
        Dim root As String = Core.FileSystem.LongPath.ToExtended(_root)
        If Directory.Exists(root) Then
            For Each file As String In Directory.GetFiles(root, "*", SearchOption.AllDirectories)
                IO.File.SetAttributes(file, FileAttributes.Normal)
            Next
            Directory.Delete(root, True)
        End If
    End Sub

    ''' <summary>ひな形を UTF-8（BOM 付き）で書く。読み戻すと、ひな形と同じ文字。</summary>
    <TestMethod>
    Public Sub WritesTemplateWithBom()
        Assert.AreEqual(UserStyleCreateOutcome.Created, UserStyleFile.Create(_root, "会社用", createFolder:=False))
        Dim bytes As Byte() = File.ReadAllBytes(Path.Combine(_root, "会社用.css"))
        CollectionAssert.AreEqual(New Byte() {&HEF, &HBB, &HBF}, bytes.Take(3).ToArray())
        Assert.AreEqual(UserStyleCatalog.Template("会社用"), New UTF8Encoding(False).GetString(bytes, 3, bytes.Length - 3))
    End Sub

    ''' <summary>見本から作ると、見本の文を UTF-8（BOM 付き）で書く（M4-85）。</summary>
    <TestMethod>
    Public Sub WritesCrispSampleWithBom()
        Assert.AreEqual(UserStyleCreateOutcome.Created, UserStyleFile.Create(_root, UserStyleCatalog.CrispSampleName, createFolder:=False, base:=UserStyleBase.Crisp))
        Dim bytes As Byte() = File.ReadAllBytes(Path.Combine(_root, "くっきり.css"))
        CollectionAssert.AreEqual(New Byte() {&HEF, &HBB, &HBF}, bytes.Take(3).ToArray())
        Assert.AreEqual(UserStyleCatalog.FromCrispSample("くっきり"), New UTF8Encoding(False).GetString(bytes, 3, bytes.Length - 3))
    End Sub

    ''' <summary>既定のフォルダ（createFolder）ならフォルダを作る。設定したフォルダがなければ作らない。</summary>
    <TestMethod>
    Public Sub CreatesOnlyDefaultFolder()
        Dim missing As String = Path.Combine(_root, "typo", "styles")
        Assert.AreEqual(UserStyleCreateOutcome.FolderMissing, UserStyleFile.Create(missing, "a", createFolder:=False))
        Assert.IsFalse(Directory.Exists(missing))
        Dim defaultFolder As String = Path.Combine(_root, "data", "styles")
        Assert.AreEqual(UserStyleCreateOutcome.Created, UserStyleFile.Create(defaultFolder, "a", createFolder:=True))
        Assert.IsTrue(File.Exists(Path.Combine(defaultFolder, "a.css")))
    End Sub

    ''' <summary>同じ名前のファイル（大文字小文字だけが違う・隠しファイル）・フォルダがあれば、上書きせずに知らせる。</summary>
    <TestMethod>
    Public Sub DoesNotOverwrite()
        Dim existing As String = Path.Combine(_root, "Mine.css")
        File.WriteAllText(existing, "keep")
        Assert.AreEqual(UserStyleCreateOutcome.Exists, UserStyleFile.Create(_root, "mine", createFolder:=False))
        Assert.AreEqual("keep", File.ReadAllText(existing))
        Dim hidden As String = Path.Combine(_root, "hidden.css")
        File.WriteAllText(hidden, "keep")
        File.SetAttributes(hidden, FileAttributes.Hidden)
        Assert.AreEqual(UserStyleCreateOutcome.Exists, UserStyleFile.Create(_root, "hidden", createFolder:=False))
        Assert.AreEqual("keep", File.ReadAllText(hidden))
        Directory.CreateDirectory(Path.Combine(_root, "folder.css"))
        Assert.AreEqual(UserStyleCreateOutcome.Exists, UserStyleFile.Create(_root, "folder", createFolder:=False))
    End Sub

    ''' <summary>260 文字を超えるフォルダにも作れる（長いパスの形で書く。04 §4.3）。</summary>
    <TestMethod>
    Public Sub CreatesInLongPathFolder()
        Dim folder As String = _root
        While folder.Length <= 300
            folder = Path.Combine(folder, New String("d"c, 40))
        End While
        Assert.AreEqual(UserStyleCreateOutcome.Created, UserStyleFile.Create(folder, "long", createFolder:=True))
        Assert.IsTrue(File.Exists(Core.FileSystem.LongPath.ToExtended(UserStyleCatalog.PathFor(folder, "long"))))
    End Sub

    ''' <summary>使えない名前・空のフォルダは引数の誤り。</summary>
    <TestMethod>
    Public Sub RejectsInvalidArguments()
        Assert.ThrowsExactly(Of ArgumentException)(Function() UserStyleFile.Create(_root, "a/b", createFolder:=False))
        Assert.ThrowsExactly(Of ArgumentException)(Function() UserStyleFile.Create("", "a", createFolder:=False))
    End Sub

End Class
