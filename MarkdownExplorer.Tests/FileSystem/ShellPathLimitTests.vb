Imports System.ComponentModel
Imports System.Runtime.InteropServices
Imports MarkdownExplorer.Core.FileSystem
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>シェル連携の失敗が長いパスのためかの見分けと、知らせる文（M3-29a。01 §7.3・04 §9）。</summary>
<TestClass>
Public Class ShellPathLimitTests

    ''' <summary>長さ length のパス（C:\ の下に、a を続けたフォルダ名を重ねる）。</summary>
    Private Shared Function PathOfLength(length As Integer) As String
        Dim path As New Text.StringBuilder("C:\")
        While path.Length < length
            If path.Length Mod 100 = 50 Then path.Append("\") Else path.Append("a"c)
        End While
        Return path.ToString()
    End Function

    ''' <summary>MAX_PATH（終端を含めて 260）に収まらない 260 文字以上を長いパスとする。\\?\ 付きは、ふだんの形で数える。</summary>
    <TestMethod>
    Public Sub IsLongFromMaxPath()
        Assert.IsFalse(ShellPathLimit.IsLong(PathOfLength(259)))
        Assert.IsTrue(ShellPathLimit.IsLong(PathOfLength(260)))
        Assert.IsFalse(ShellPathLimit.IsLong("\\?\" & PathOfLength(259)), "\\?\ の 4 文字は数えない")
        Assert.IsTrue(ShellPathLimit.IsLong("\\?\UNC\server\share\" & New String("b"c, 250)), "UNC はふだんの形（\\server\share\…）で数える")
        Assert.IsFalse(ShellPathLimit.IsLong(Nothing))
        Assert.IsFalse(ShellPathLimit.IsLong(""))
    End Sub

    ''' <summary>
    ''' 新しいファイル（右クリックの「新規作成」。M4-71）は、ふだんのパスの上限（260 文字）以上なら作る前に断る。OS の長いパスの設定が有効なら、OS の
    ''' 判断に任せる（断らない）。
    ''' </summary>
    <TestMethod>
    Public Sub NewFileLimitIs260()
        Assert.IsFalse(ShellPathLimit.IsTooLongForNewFile(PathOfLength(259), False))
        Assert.IsTrue(ShellPathLimit.IsTooLongForNewFile(PathOfLength(260), False))
        Assert.IsFalse(ShellPathLimit.IsTooLongForNewFile(PathOfLength(300), True), "長いパスの設定が有効なら断らない")
        Assert.IsFalse(ShellPathLimit.IsTooLongForNewFile("\\?\" & PathOfLength(259), False), "\\?\ の 4 文字は数えない")
        Assert.IsFalse(ShellPathLimit.IsTooLongForNewFile(Nothing, False))
        StringAssert.StartsWith(ShellPathLimit.DescribeNewFile(PathOfLength(316)), "パスが長すぎます: 316 文字。")
        StringAssert.Contains(ShellPathLimit.DescribeNewFile(PathOfLength(316)), "260 文字以上")
    End Sub

    ''' <summary>
    ''' 新しいフォルダは、パスが 248 文字以上なら作れない（CreateDirectory の決まり。アプリで、247 文字は作れ、248 文字は OS が断った）。OS の長いパスの設定が
    ''' 有効なら、OS の判断に任せる（断らない）。
    ''' </summary>
    <TestMethod>
    Public Sub NewFolderLimitIs248()
        Assert.IsFalse(ShellPathLimit.IsTooLongForNewFolder(PathOfLength(247), False))
        Assert.IsTrue(ShellPathLimit.IsTooLongForNewFolder(PathOfLength(248), False))
        Assert.IsFalse(ShellPathLimit.IsTooLongForNewFolder(PathOfLength(300), True), "長いパスの設定が有効なら断らない")
        Assert.IsFalse(ShellPathLimit.IsTooLongForNewFolder("\\?\" & PathOfLength(247), False), "\\?\ の 4 文字は数えない")
        Assert.IsTrue(ShellPathLimit.IsTooLongForNewFolder("\\?\UNC\server\share\" & New String("b"c, 233), False), "UNC はふだんの形（\\server\share\…）で数える")
        Assert.IsFalse(ShellPathLimit.IsTooLongForNewFolder(Nothing, False))
        StringAssert.StartsWith(ShellPathLimit.DescribeNewFolder(PathOfLength(316)), "パスが長すぎます: 316 文字。")
        StringAssert.Contains(ShellPathLimit.DescribeNewFolder(PathOfLength(316)), "248 文字以上")
    End Sub

    ''' <summary>
    ''' 長すぎることそのものを表す HRESULT は、対象のパスが短くても長いパスのため。パスや引数の誤りは、対象に長いパスがあるときだけ。見つからないは、
    ''' 本当になくなったときと見分けられないので、長いパスがあっても長いパスのためとしない。
    ''' </summary>
    <TestMethod>
    Public Sub ClassifiesFailures()
        Dim shortPaths As String() = {"C:\data\a.md"}
        Dim longPaths As String() = {"C:\data\a.md", PathOfLength(300)}
        ' ERROR_FILENAME_EXCED_RANGE・ERROR_BUFFER_OVERFLOW・COPYENGINE_E_PATH_TOO_DEEP_SRC・_DEST・COPYENGINE_E_RECYCLE_PATH_TOO_LONG・
        ' COPYENGINE_E_NEWFILE_NAME_TOO_LONG・COPYENGINE_E_NEWFOLDER_NAME_TOO_LONG
        For Each hresult As Integer In {&H800700CE, &H8007006F, &H8027001D, &H8027001E, &H80270038, &H8027003B, &H8027003C}
            Assert.IsTrue(ShellPathLimit.IsLongPathFailure(hresult, shortPaths), hresult.ToString("X8"))
            Assert.IsTrue(ShellPathLimit.IsLongPathFailure(hresult, Nothing), hresult.ToString("X8"))
        Next
        ' E_INVALIDARG・E_FAIL・ERROR_INVALID_NAME・ERROR_BAD_PATHNAME・COPYENGINE_E_INVALID_FILES_DEST
        For Each hresult As Integer In {&H80070057, &H80004005, &H8007007B, &H800700A1, &H8027001C}
            Assert.IsFalse(ShellPathLimit.IsLongPathFailure(hresult, shortPaths), hresult.ToString("X8"))
            Assert.IsTrue(ShellPathLimit.IsLongPathFailure(hresult, longPaths), hresult.ToString("X8"))
        Next
        ' 見つからない（ERROR_FILE_NOT_FOUND・ERROR_PATH_NOT_FOUND・COPYENGINE_E_PATH_NOT_FOUND_SRC）・アクセス拒否・共有違反・利用者の取り消しは、
        ' 長いパスがあっても長いパスのためとしない
        For Each hresult As Integer In {&H80070002, &H80070003, &H80270023, &H80070005, &H80070020, &H800704C7}
            Assert.IsFalse(ShellPathLimit.IsLongPathFailure(hresult, longPaths), hresult.ToString("X8"))
        Next
    End Sub

    ''' <summary>例外の HRESULT: Win32Exception は Win32 のエラーコードから作る（コードがなければ E_FAIL）。ほかは例外の HResult。</summary>
    <TestMethod>
    Public Sub HResultOfExceptions()
        Assert.AreEqual(&H80070002, ShellPathLimit.HResultOf(New Win32Exception(2)))
        Assert.AreEqual(&H800700CE, ShellPathLimit.HResultOf(New Win32Exception(206)))
        Assert.AreEqual(&H80004005, ShellPathLimit.HResultOf(New Win32Exception(0, "理由なし")))
        Assert.AreEqual(&H80070057, ShellPathLimit.HResultOf(New COMException("引数", &H80070057)))
        Assert.AreEqual(&H800700CE, ShellPathLimit.HResultOf(New IO.PathTooLongException()))
        Assert.AreEqual(&H80070057, ShellPathLimit.HResultOf(New ArgumentException("引数")))
    End Sub

    ''' <summary>
    ''' 知らせる文: 長すぎることそのものを表す HRESULT なら断定し、パスや引数の誤りからの推定なら「かもしれません」とする。対象に長いパスがあれば、いちばん長い
    ''' パスの文字数を入れ、対象が短ければ（中の項目が長い）入れない。長いパスのためでなければ Nothing。
    ''' </summary>
    <TestMethod>
    Public Sub DescribesLongPathFailures()
        Dim text As String = ShellPathLimit.Describe(New COMException("引数", &H80070057), {"C:\data\a.md", PathOfLength(300), "\\?\" & PathOfLength(280)})
        StringAssert.StartsWith(text, "パスが長いためかもしれません: 300 文字。")
        StringAssert.Contains(text, "260 文字以上")
        StringAssert.StartsWith(ShellPathLimit.Describe(New IO.PathTooLongException(), {PathOfLength(300)}), "パスが長すぎます: 300 文字。")
        text = ShellPathLimit.Describe(&H8027001D, {"C:\data\folder"})
        StringAssert.StartsWith(text, "パスが長すぎます: ")
        StringAssert.Contains(text, "フォルダの中の項目を含む")
        Assert.IsNull(ShellPathLimit.Describe(&H80070057, {"C:\data\a.md"}))
        Assert.IsNull(ShellPathLimit.Describe(New Win32Exception(2), {PathOfLength(300)}), "見つからないは、長いパスがあっても理由のまま")
        Assert.IsNull(ShellPathLimit.Describe(New UnauthorizedAccessException(), {PathOfLength(300)}))
        Assert.IsNotNull(ShellPathLimit.Describe(New Win32Exception(206), Nothing), "長すぎることそのものなら、対象がなくても知らせる")
    End Sub

End Class
