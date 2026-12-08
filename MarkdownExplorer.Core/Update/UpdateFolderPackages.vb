Imports System.Globalization
Imports System.Text.RegularExpressions
Imports MarkdownExplorer.Core.FileSystem

Namespace Update

    ''' <summary>配布フォルダの zip 1 つ（02 §11.5）: 列挙で読んだ項目（名前・大きさ・属性）と、名前から読んだ版。</summary>
    Public NotInheritable Class FolderPackage

        Public Sub New(entry As FileEntry, version As Version)
            If entry Is Nothing Then Throw New ArgumentNullException(NameOf(entry))
            If version Is Nothing Then Throw New ArgumentNullException(NameOf(version))
            Me.Entry = entry
            Me.Version = version
        End Sub

        Public ReadOnly Property Entry As FileEntry

        ''' <summary>名前から読んだ版（数 3 つ）。</summary>
        Public ReadOnly Property Version As Version

    End Class

    ''' <summary>
    ''' 配布フォルダ（02 §11.5。04 §10.1）の決まり: 置く zip の名前と版、いちばん新しい版の選び方、隣に置く <c>.sha256</c>（zip の SHA-256）とリリースノートの名前と形。
    ''' ファイルシステムには触れない（列挙・読み書きは本体が行う）。
    ''' </summary>
    Public NotInheritable Class UpdateFolderPackages

        Private Sub New()
        End Sub

        ''' <summary>zip の SHA-256 を書くファイルの、zip の名前の後ろに付ける拡張子。</summary>
        Public Const Sha256Extension As String = ".sha256"

        ''' <summary>リリースノートのファイルの拡張子（名前は zip の根のフォルダの名前と同じ）。</summary>
        Public Const NotesExtension As String = ".md"

        ''' <summary>読むリリースノートの大きさの上限（これを超えるものは読まない）。</summary>
        Public Const MaxNotesBytes As Long = 1024L * 1024

        ''' <summary>読む <c>.sha256</c> の大きさの上限（これを超えるものは形が違うとみなす）。</summary>
        Public Const MaxSha256FileBytes As Long = 4096

        ''' <summary>書きかけのファイルの名前の後ろ（<c>&lt;名前&gt;.partial</c>。書き終えてから名前を替える）。</summary>
        Public Const PartialSuffix As String = ".partial"

        ' \d は Unicode の数字にも合い、$ は末尾の改行の前にも合うので、[0-9] と \z を使う（ReleaseInfo のタグと同じ）。先頭の 0 は許さない
        ' （v0.9.06 を選ぶと、展開の根のフォルダの名前〔版から作る v0.9.6〕と合わずに必ず止まるため。07 §1 の 330）
        Private Shared ReadOnly PackageNamePattern As New Regex("^MarkdownExplorer-v(0|[1-9][0-9]{0,8})\.(0|[1-9][0-9]{0,8})\.(0|[1-9][0-9]{0,8})-win-x64\.zip\z",
                                                               RegexOptions.CultureInvariant Or RegexOptions.IgnoreCase)
        Private Shared ReadOnly Sha256LinePattern As New Regex("^([0-9a-fA-F]{64})(?:[ \t]|\z)", RegexOptions.CultureInvariant)

        ''' <summary>
        ''' 配布フォルダの zip の名前（<c>MarkdownExplorer-vX.Y.Z-win-x64.zip</c>。大文字小文字は区別しない。版の数に先頭の 0 は付けない）から版を読む。
        ''' 形が違えば Nothing。
        ''' </summary>
        Public Shared Function ParsePackageName(fileName As String) As Version
            If fileName Is Nothing Then Return Nothing
            Dim match As Match = PackageNamePattern.Match(fileName)
            If Not match.Success Then Return Nothing
            Return New Version(Integer.Parse(match.Groups(1).Value, CultureInfo.InvariantCulture),
                               Integer.Parse(match.Groups(2).Value, CultureInfo.InvariantCulture),
                               Integer.Parse(match.Groups(3).Value, CultureInfo.InvariantCulture))
        End Function

        ''' <summary>
        ''' 配布フォルダの直下の項目から、版の形の名前の zip のうち、いちばん新しい版を選ぶ（フォルダは除く）。なければ Nothing。
        ''' </summary>
        Public Shared Function SelectLatest(entries As IEnumerable(Of FileEntry)) As FolderPackage
            If entries Is Nothing Then Throw New ArgumentNullException(NameOf(entries))
            Dim latest As FolderPackage = Nothing
            For Each entry As FileEntry In entries
                If entry Is Nothing OrElse entry.IsDirectory Then Continue For
                Dim version As Version = ParsePackageName(entry.Name)
                If version Is Nothing Then Continue For
                If latest Is Nothing OrElse version > latest.Version Then latest = New FolderPackage(entry, version)
            Next
            Return latest
        End Function

        ''' <summary>zip の SHA-256 を書くファイルの名前（<c>&lt;zip の名前&gt;.sha256</c>）。</summary>
        Public Shared Function Sha256FileName(packageName As String) As String
            If String.IsNullOrEmpty(packageName) Then Throw New ArgumentException("zip の名前が空です。", NameOf(packageName))
            Return packageName & Sha256Extension
        End Function

        ''' <summary>リリースノートのファイルの名前（<c>MarkdownExplorer-vX.Y.Z-win-x64.md</c>）。</summary>
        Public Shared Function NotesFileName(version As Version) As String
            Return UpdateCheck.PackageFolderName(version) & NotesExtension
        End Function

        ''' <summary>
        ''' <c>.sha256</c> の中身（文字にしたもの。バイト列の BOM に従って文字にするのは呼び出し側）から、SHA-256 の 16 進（小文字の 64 文字）を読む。
        ''' 1 行目（先頭の BOM の文字と前後の空白は除く）が 16 進 64 文字だけか、その後に空白が続く形（<c>sha256sum</c> の形。後ろのファイルの名前は見ない）。
        ''' 大文字小文字は問わない。65 文字以上の 16 進・ほかの形なら Nothing。
        ''' </summary>
        Public Shared Function ParseSha256File(text As String) As String
            If text Is Nothing Then Return Nothing
            Dim firstLine As String = text.TrimStart(ChrW(&HFEFF)).Split({ChrW(13), ChrW(10)}, 2)(0).Trim()
            Dim match As Match = Sha256LinePattern.Match(firstLine)
            Return If(match.Success, match.Groups(1).Value.ToLowerInvariant(), Nothing)
        End Function

        ''' <summary><c>.sha256</c> の中身（<c>&lt;16 進 64 文字&gt;  &lt;zip の名前&gt;</c> の 1 行。<c>sha256sum</c> の形）。</summary>
        Public Shared Function FormatSha256File(sha256 As String, packageName As String) As String
            If sha256 Is Nothing OrElse Not Sha256LinePattern.IsMatch(sha256) OrElse sha256.Length <> 64 Then
                Throw New ArgumentException("SHA-256 の 16 進 64 文字ではありません。", NameOf(sha256))
            End If
            If String.IsNullOrEmpty(packageName) Then Throw New ArgumentException("zip の名前が空です。", NameOf(packageName))
            Return sha256.ToLowerInvariant() & "  " & packageName & vbCrLf
        End Function

    End Class

End Namespace
