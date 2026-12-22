Imports System.IO
Imports System.Security.Cryptography
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>
''' 同梱の第三者の JS・CSS が、公式のバイトのままであること（M4-335。09 の S-27）。.gitattributes で改行の変換を止めた（<c>-text</c>）うえで、
''' ファイルごとの SHA-256 の台帳（<c>TestData\web-lib-hashes.txt</c>）と、実物を照合する。公式の配布物との照合はここではしない（外へつながない。版を上げるときに行う）。
''' </summary>
<TestClass>
Public Class WebAssetHashesTests

    Private Const LedgerName As String = "web-lib-hashes.txt"

    ''' <summary>台帳にないファイル・台帳にだけあるファイル・ハッシュが違うファイルがない。</summary>
    <TestMethod>
    Public Sub BundledWebAssetsMatchLedger()
        Dim root As String = RepositoryLocator.Root()
        Dim webRoot As String = Path.Combine(root, "MarkdownExplorer", "Assets", "web")
        Dim ledger As Dictionary(Of String, String) = ReadLedger(Path.Combine(root, "MarkdownExplorer.Tests", "TestData", LedgerName))

        Dim actual As New List(Of String)
        actual.Add("css/github-markdown.css")
        For Each file As String In Directory.GetFiles(Path.Combine(webRoot, "lib"), "*", SearchOption.AllDirectories)
            actual.Add(file.Substring(webRoot.Length).TrimStart("\"c, "/"c).Replace("\"c, "/"c))
        Next

        Dim problems As New List(Of String)
        Dim crlfFound As Boolean = False
        For Each relative As String In actual
            Dim expected As String = Nothing
            If Not ledger.TryGetValue(relative, expected) Then
                problems.Add("台帳にない: " & relative)
                Continue For
            End If
            Dim hash As String = HashOf(Path.Combine(webRoot, relative.Replace("/"c, "\"c)))
            If Not String.Equals(hash, expected, StringComparison.OrdinalIgnoreCase) Then
                Dim crlf As Boolean = HasCrLf(Path.Combine(webRoot, relative.Replace("/"c, "\"c)))
                If crlf Then crlfFound = True
                problems.Add("ハッシュが違う" & If(crlf, "（改行が CRLF になっている）", "") & ": " & relative)
            End If
        Next
        For Each relative As String In ledger.Keys
            If Not actual.Contains(relative) Then problems.Add("台帳にだけある: " & relative)
        Next
        If crlfFound Then
            problems.Add(".gitattributes を -text にした後は、同梱の JS・CSS の取り出し直しが要る（改行が CRLF のまま残っている）。" &
                         "手順は CLAUDE.md の「ファイルのエンコーディングと改行」。")
        End If
        Assert.AreEqual(0, problems.Count, String.Join(Environment.NewLine, problems))
    End Sub

    ''' <summary>同梱の JS・CSS は、改行を変換しない設定（<c>-text</c>）になっている（作業ツリーのバイトをリポジトリの中と同じにする）。</summary>
    <TestMethod>
    Public Sub GitAttributesKeepsBundledAssetsAsIs()
        Dim text As String = File.ReadAllText(Path.Combine(RepositoryLocator.Root(), ".gitattributes"))
        StringAssert.Contains(text, "MarkdownExplorer/Assets/web/lib/** -text")
        StringAssert.Contains(text, "MarkdownExplorer/Assets/web/css/github-markdown.css -text")
    End Sub

    ''' <summary>ファイルに CRLF（0x0D 0x0A）がある。</summary>
    Private Shared Function HasCrLf(path As String) As Boolean
        Dim bytes As Byte() = File.ReadAllBytes(path)
        For i As Integer = 0 To bytes.Length - 2
            If bytes(i) = &HD AndAlso bytes(i + 1) = &HA Then Return True
        Next
        Return False
    End Function

    Private Shared Function HashOf(path As String) As String
        Using sha As SHA256 = SHA256.Create()
            Using stream As FileStream = File.OpenRead(path)
                Return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant()
            End Using
        End Using
    End Function

    Private Shared Function ReadLedger(path As String) As Dictionary(Of String, String)
        Dim result As New Dictionary(Of String, String)(StringComparer.Ordinal)
        For Each line As String In File.ReadAllLines(path)
            Dim trimmed As String = line.Trim()
            If trimmed.Length = 0 OrElse trimmed.StartsWith("#", StringComparison.Ordinal) Then Continue For
            Dim space As Integer = trimmed.IndexOf(" "c)
            Assert.IsTrue(space = 64, "台帳の形が違う: " & trimmed)
            result.Add(trimmed.Substring(space).Trim(), trimmed.Substring(0, space))
        Next
        Return result
    End Function

End Class
