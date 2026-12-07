Imports System.Globalization
Imports System.Text.RegularExpressions
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq

Namespace Update

    ''' <summary>リリースのアセット 1 つ（02 §11.3。GitHub の REST API の答えのうち、使う項目だけ）。</summary>
    Public NotInheritable Class ReleaseAsset

        Public Sub New(name As String, downloadUrl As String, size As Long, digest As String)
            Me.Name = If(name, "")
            Me.DownloadUrl = If(downloadUrl, "")
            Me.Size = size
            Me.Digest = digest
            Sha256 = ReleaseInfo.ParseSha256(digest)
        End Sub

        ''' <summary>ファイルの名前（<c>MarkdownExplorer-vX.Y.Z-win-x64.zip</c> など）。</summary>
        Public ReadOnly Property Name As String

        ''' <summary>ダウンロードの URL（<c>browser_download_url</c>）。</summary>
        Public ReadOnly Property DownloadUrl As String

        ''' <summary>大きさ（バイト。API の <c>size</c>）。</summary>
        Public ReadOnly Property Size As Long

        ''' <summary>API の <c>digest</c> のまま（<c>sha256:&lt;16 進&gt;</c>。ないこともある）。</summary>
        Public ReadOnly Property Digest As String

        ''' <summary>SHA-256 の 16 進（小文字の 64 文字）。<see cref="Digest"/> が SHA-256 の形でなければ Nothing。</summary>
        Public ReadOnly Property Sha256 As String

    End Class

    ''' <summary>
    ''' GitHub のリリース 1 件（02 §11.1。REST API の <c>releases/latest</c> の答えから、使う項目だけを読む。04 §10.1）。
    ''' </summary>
    Public NotInheritable Class ReleaseInfo

        Private Sub New(tagName As String, notes As String, pageUrl As String, assets As List(Of ReleaseAsset))
            Me.TagName = tagName
            Version = ParseTag(tagName)
            Me.Notes = notes
            Me.PageUrl = pageUrl
            Me.Assets = assets.AsReadOnly()
        End Sub

        ''' <summary>タグの名前（<c>v0.9.1</c> など）。</summary>
        Public ReadOnly Property TagName As String

        ''' <summary>タグが <c>vX.Y.Z</c> の形なら、その版（3 つの数）。形でなければ Nothing。</summary>
        Public ReadOnly Property Version As Version

        ''' <summary>リリースノート（リリースの本文。なければ空）。</summary>
        Public ReadOnly Property Notes As String

        ''' <summary>リリースのページの URL（<c>html_url</c>。なければ空）。</summary>
        Public ReadOnly Property PageUrl As String

        ''' <summary>アセット（形の違うものは除く）。</summary>
        Public ReadOnly Property Assets As IReadOnlyList(Of ReleaseAsset)

        ' \d は Unicode の数字（全角・アラビア数字など）にも合い、$ は末尾の改行の前にも合うので、[0-9] と \z を使う
        Private Shared ReadOnly TagPattern As New Regex("^v([0-9]{1,9})\.([0-9]{1,9})\.([0-9]{1,9})\z", RegexOptions.CultureInvariant)
        Private Shared ReadOnly Sha256Pattern As New Regex("^sha256:([0-9a-fA-F]{64})\z", RegexOptions.CultureInvariant)

        ''' <summary>
        ''' API の答え（JSON）を読む。JSON でない・オブジェクトでない・<c>tag_name</c> が文字列でないときは <see cref="FormatException"/>。
        ''' 本文・ページの URL がなければ空にし、アセットは形の違うもの（名前・URL が文字列でない、大きさが数でない）を除く。
        ''' </summary>
        Public Shared Function Parse(json As String) As ReleaseInfo
            If json Is Nothing Then Throw New ArgumentNullException(NameOf(json))
            Dim root As JObject
            Try
                root = TryCast(JToken.Parse(json), JObject)
            Catch ex As JsonException
                Throw New FormatException("リリースの答えを JSON として読めません。", ex)
            End Try
            If root Is Nothing Then Throw New FormatException("リリースの答えがオブジェクトではありません。")
            Dim tag As String = StringOf(root("tag_name"))
            If tag Is Nothing Then Throw New FormatException("リリースの答えに tag_name がありません。")
            Dim assets As New List(Of ReleaseAsset)()
            Dim items As JArray = TryCast(root("assets"), JArray)
            If items IsNot Nothing Then
                For Each item As JToken In items
                    Dim asset As JObject = TryCast(item, JObject)
                    If asset Is Nothing Then Continue For
                    Dim name As String = StringOf(asset("name"))
                    Dim url As String = StringOf(asset("browser_download_url"))
                    ' 大きさは 64bit の整数に収まるものだけ（収まらない整数は、Newtonsoft が BigInteger で読む）
                    Dim sizeValue As JValue = TryCast(asset("size"), JValue)
                    Dim size As Object = If(sizeValue Is Nothing, Nothing, sizeValue.Value)
                    If name Is Nothing OrElse url Is Nothing OrElse Not (TypeOf size Is Long OrElse TypeOf size Is Integer) Then Continue For
                    assets.Add(New ReleaseAsset(name, url, Convert.ToInt64(size, CultureInfo.InvariantCulture), StringOf(asset("digest"))))
                Next
            End If
            Return New ReleaseInfo(tag, If(StringOf(root("body")), ""), If(StringOf(root("html_url")), ""), assets)
        End Function

        ''' <summary>タグ <c>vX.Y.Z</c>（数 3 つ）を版にする。形でなければ Nothing。</summary>
        Public Shared Function ParseTag(tag As String) As Version
            If tag Is Nothing Then Return Nothing
            Dim match As Match = TagPattern.Match(tag)
            If Not match.Success Then Return Nothing
            Return New Version(Integer.Parse(match.Groups(1).Value, CultureInfo.InvariantCulture),
                               Integer.Parse(match.Groups(2).Value, CultureInfo.InvariantCulture),
                               Integer.Parse(match.Groups(3).Value, CultureInfo.InvariantCulture))
        End Function

        ''' <summary>API の <c>digest</c>（<c>sha256:&lt;16 進 64 文字&gt;</c>）から、小文字の 16 進を取り出す。ほかの算法・形なら Nothing。</summary>
        Public Shared Function ParseSha256(digest As String) As String
            If digest Is Nothing Then Return Nothing
            Dim match As Match = Sha256Pattern.Match(digest.Trim())
            Return If(match.Success, match.Groups(1).Value.ToLowerInvariant(), Nothing)
        End Function

        ''' <summary>文字列の値なら、その文字列（null・ほかの型なら Nothing）。</summary>
        Private Shared Function StringOf(token As JToken) As String
            If token Is Nothing OrElse token.Type <> JTokenType.String Then Return Nothing
            Return CStr(token)
        End Function

    End Class

End Namespace
