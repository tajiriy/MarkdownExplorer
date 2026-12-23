Imports System.Globalization
Imports MarkdownExplorer.Core.FileSystem

Namespace Preview

    ''' <summary>プレビューに出すものの種類（02 §6。どの提供者が出すかを決める。M2-29）。</summary>
    Public Enum PreviewKind
        ''' <summary>何も出さない（選択なし・見出しの行）。</summary>
        None
        ''' <summary>Markdown（02 §6.2。拡張子は設定）。</summary>
        Markdown
        ''' <summary>テキスト・コード（02 §6.2。拡張子は設定。M2-32）。</summary>
        Text
        ''' <summary>画像（02 §6.2。拡張子は <see cref="Documents.ContentPolicy.ImageMimeType"/> の種類。M2-33）。</summary>
        Image
        ''' <summary>PDF（02 §6.2。WebView2 の内蔵のビューアで出す。M2-34）。</summary>
        Pdf
        ''' <summary>OS のプレビューハンドラで出す種類（Office 等。02 §6.2・04 §8。拡張子にハンドラが登録されているもの。M4-131）。</summary>
        Handler
        ''' <summary>フォルダ（README・中身の一覧は M2-36）。</summary>
        Folder
        ''' <summary>複数の項目（件数と合計の大きさは M2-30b）。</summary>
        Multiple
        ''' <summary>読まない項目（未接続のルートの中・つながらない・見つからない）。索引の情報と、読まない理由を出す（02 §6.1）。</summary>
        Unreachable
        ''' <summary>そのほかのファイル（テキスト・画像・PDF・ファイル情報は M2-30〜M2-34）。</summary>
        Other
    End Enum

    ''' <summary>プレビューに出すもの（選択から決める。比べて、同じなら読み直さない）。</summary>
    Public NotInheritable Class PreviewTarget

        Private Sub New(kind As PreviewKind)
            Me.Kind = kind
        End Sub

        ''' <summary>何も出さない。</summary>
        Public Shared ReadOnly Property None As New PreviewTarget(PreviewKind.None)

        Public ReadOnly Property Kind As PreviewKind

        ''' <summary>項目のパス（<see cref="PreviewKind.None"/>・<see cref="PreviewKind.Multiple"/> では Nothing）。</summary>
        Public ReadOnly Property Path As String

        ''' <summary>大きさ（索引・一覧の値。フォルダは 0）。複数のときは、ファイルの大きさの合計。</summary>
        Public ReadOnly Property Size As Long

        ''' <summary>更新日時（UTC。索引・一覧の値。わからなければ <see cref="DateTime.MinValue"/>）。</summary>
        Public ReadOnly Property LastWriteTimeUtc As DateTime

        ''' <summary>複数のときの項目の数。</summary>
        Public ReadOnly Property Count As Integer

        ''' <summary><see cref="PreviewKind.Unreachable"/> の、読まない理由（画面に出す文）。</summary>
        Public ReadOnly Property Reason As String

        ''' <summary>クラウドのみのファイル（一覧・索引の属性。中身を読むとダウンロードされる。04 §9）。</summary>
        Public ReadOnly Property IsCloudOnly As Boolean

        ''' <summary>
        ''' クラウドのみのとき、利用者が押せば、ダウンロードして中身を出せる種類か（Markdown・テキスト・画像・PDF・OS のプレビューハンドラ。02 §6.1 の
        ''' 「表示するとダウンロードされます」。M2-37・M4-131）。
        ''' </summary>
        Public ReadOnly Property CanShowCloudOnly As Boolean
            Get
                Return Kind = PreviewKind.Markdown OrElse Kind = PreviewKind.Text OrElse Kind = PreviewKind.Image OrElse Kind = PreviewKind.Pdf OrElse
                       Kind = PreviewKind.Handler
            End Get
        End Property

        ''' <summary>ショートカット（拡張子が .lnk。M2-30a）。</summary>
        Public ReadOnly Property IsShortcut As Boolean
            Get
                Return Kind <> PreviewKind.Folder AndAlso Path IsNot Nothing AndAlso Path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)
            End Get
        End Property

        ''' <summary>
        ''' 一覧の 1 項目から決める。isFolder ならフォルダ、拡張子が markdownExtensions（「.md」の形。大文字小文字は区別しない）のどれかなら Markdown、
        ''' textExtensions のどれかならテキスト・コード、画像の拡張子なら画像、.pdf なら PDF（この順に先）、それ以外で hasHandler（拡張子〔「.xlsx」の形〕に
        ''' OS のプレビューハンドラがあるか。Nothing なら使わない）が True を返せば OS のプレビューハンドラ（ショートカットの種類と zip は除く。M4-131）、ほかはそのほかの
        ''' ファイル。isCloudOnly は一覧・索引の属性。
        ''' </summary>
        Public Shared Function ForItem(path As String, isFolder As Boolean, size As Long, lastWriteTimeUtc As DateTime, markdownExtensions As IEnumerable(Of String),
                                       Optional isCloudOnly As Boolean = False, Optional textExtensions As IEnumerable(Of String) = Nothing,
                                       Optional hasHandler As Func(Of String, Boolean) = Nothing) As PreviewTarget
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            Dim kind As PreviewKind = PreviewKind.Other
            If isFolder Then
                kind = PreviewKind.Folder
            ElseIf MarkdownExtensionRules.HasLastExtension(path, markdownExtensions) Then
                kind = PreviewKind.Markdown
            ElseIf HasExtension(path, textExtensions) Then
                kind = PreviewKind.Text
            ElseIf Documents.ContentPolicy.ImageMimeType(path) IsNot Nothing Then
                kind = PreviewKind.Image
            ElseIf Documents.ContentPolicy.ViewMimeType(path) = Documents.ContentPolicy.PdfMimeType Then
                kind = PreviewKind.Pdf
            ElseIf hasHandler IsNot Nothing Then
                ' ショートカットの種類は、記録されたリンク先をファイル情報に出し（M2-30a）、zip は開くと中へ移る（02 §5.6）ので、ハンドラには渡さない（02 §6.2）
                Dim extension As String = ExtensionOf(path)
                If extension IsNot Nothing AndAlso Not FileSystem.ShortcutNames.IsShortcutFile(path, isFolder:=False) AndAlso
                   Not String.Equals(extension, ".zip", StringComparison.OrdinalIgnoreCase) AndAlso hasHandler(extension) Then
                    kind = PreviewKind.Handler
                End If
            End If
            Return New PreviewTarget(kind) With {._Path = path, ._Size = If(isFolder, 0L, size), ._LastWriteTimeUtc = lastWriteTimeUtc, ._IsCloudOnly = isCloudOnly AndAlso Not isFolder}
        End Function

        ''' <summary>
        ''' zip の中の項目（02 §5.6。M4-108）。種類は <see cref="ForItem"/> と同じに決め、パスは zip の中のパスの形（<see cref="Archives.ArchivePath.FullPath"/>）。
        ''' 大きさは展開後の大きさ。クラウドのみかは、プレビューするときに zip の属性で見る。
        ''' </summary>
        Public Shared Function ForArchiveItem(location As Archives.ArchivePath, isFolder As Boolean, size As Long, lastWriteTimeUtc As DateTime,
                                              markdownExtensions As IEnumerable(Of String), Optional textExtensions As IEnumerable(Of String) = Nothing,
                                              Optional hasHandler As Func(Of String, Boolean) = Nothing) As PreviewTarget
            If location Is Nothing Then Throw New ArgumentNullException(NameOf(location))
            If location.IsRoot Then Throw New ArgumentException("zip の中の項目ではありません: " & location.ZipPath, NameOf(location))
            Dim target As PreviewTarget = ForItem(location.FullPath, isFolder, size, lastWriteTimeUtc, markdownExtensions, textExtensions:=textExtensions, hasHandler:=hasHandler)
            target._Archive = location
            Return target
        End Function

        ''' <summary>zip の中の項目なら、その場所（ふだんの項目なら Nothing。M4-108）。</summary>
        Public ReadOnly Property Archive As Archives.ArchivePath

        ''' <summary>名前の代わりに出す表示名（ドライブの一覧の行。<see cref="ForDriveNote"/>。ほかは Nothing〔パスの名前を出す〕）。</summary>
        Public ReadOnly Property DisplayName As String

        ''' <summary>種類の名前（ドライブの一覧の行。<see cref="ForDriveNote"/>。ほかは Nothing〔OS から取る〕）。</summary>
        Public ReadOnly Property TypeName As String

        ''' <summary>ドライブ・共有そのもの（ドライブの一覧の行。<see cref="ForDriveNote"/>）。大きさ・場所は出さない。</summary>
        Public ReadOnly Property IsDrive As Boolean

        ''' <summary>
        ''' フォルダの項目（つながらないフォルダの行。<see cref="ForUnreachable"/>）。ファイルとして、大きさ「0 バイト」・ファイルのアイコンを出さない（B-EX-12 (b)。M4-327）。
        ''' </summary>
        Public ReadOnly Property IsFolder As Boolean

        ''' <summary>読まない項目（未接続のルートの中など）。reason は読まない理由（画面に出す文）。isFolder はフォルダの項目か。</summary>
        Public Shared Function ForUnreachable(path As String, size As Long, lastWriteTimeUtc As DateTime, reason As String, Optional isFolder As Boolean = False) As PreviewTarget
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            Return New PreviewTarget(PreviewKind.Unreachable) With {._Path = path, ._Size = size, ._LastWriteTimeUtc = lastWriteTimeUtc, ._Reason = reason, ._IsFolder = isFolder}
        End Function

        ''' <summary>
        ''' ドライブの一覧の、中を読まない行（空きを取れていない・CD・DVD。02 §5.7。M4-274）。root はドライブ・共有の根、displayName は行の表示名、typeName は
        ''' 行の種類の名前、reason は読まない理由。読まない項目（<see cref="PreviewKind.Unreachable"/>）と同じ出し方で、大きさ・更新日時・場所は出さない。
        ''' </summary>
        Public Shared Function ForDriveNote(root As String, displayName As String, typeName As String, reason As String) As PreviewTarget
            If String.IsNullOrEmpty(root) Then Throw New ArgumentException("パスが空です。", NameOf(root))
            Return New PreviewTarget(PreviewKind.Unreachable) With {._Path = root, ._LastWriteTimeUtc = DateTime.MinValue, ._Reason = reason, ._DisplayName = displayName,
                                                                    ._TypeName = typeName, ._IsDrive = True}
        End Function

        ''' <summary>複数の項目（count は数、totalSize はファイルの大きさの合計、hasFiles はファイルが 1 つでもあるか〔フォルダだけなら大きさは出さない〕）。</summary>
        Public Shared Function ForMultiple(count As Integer, totalSize As Long, Optional hasFiles As Boolean = True) As PreviewTarget
            Return New PreviewTarget(PreviewKind.Multiple) With {._Count = count, ._Size = totalSize, ._HasFiles = hasFiles}
        End Function

        ''' <summary>複数の項目に、ファイルが 1 つでもあるか（<see cref="PreviewKind.Multiple"/> のとき）。</summary>
        Public ReadOnly Property HasFiles As Boolean

        ''' <summary>
        ''' 同じものを出すか（種類とパスが同じ。パスの大文字小文字は区別しない。複数は数・合計・ファイルの有無が同じ。読まない項目は、理由・表示名・種類の名前も
        ''' 同じ〔ドライブの一覧の行が「確認中…」から「開けません」に替わったら出し直す。02 §5.7。M4-274〕）。
        ''' </summary>
        Public Function SameAs(other As PreviewTarget) As Boolean
            If other Is Nothing OrElse other.Kind <> Kind Then Return False
            If Kind = PreviewKind.Multiple Then Return other.Count = Count AndAlso other.Size = Size AndAlso other.HasFiles = HasFiles
            If Kind = PreviewKind.Unreachable AndAlso Not (String.Equals(other.Reason, Reason, StringComparison.Ordinal) AndAlso
                                                          String.Equals(other.DisplayName, DisplayName, StringComparison.Ordinal) AndAlso
                                                          String.Equals(other.TypeName, TypeName, StringComparison.Ordinal)) Then
                Return False
            End If
            Return String.Equals(other.Path, Path, StringComparison.OrdinalIgnoreCase)
        End Function

        ''' <summary>
        ''' 読まない項目の知らせ（理由と、索引の情報〔名前・場所・大きさ・更新日時〕。02 §6.1）。日時は地方時で出す。
        ''' </summary>
        Public Function DescribeUnreachable() As String
            Dim lines As New List(Of String) From {If(Reason, "読み込みません。"), ""}
            Dim name As String = If(DisplayName, FolderPath.GetName(Path))
            lines.Add("名前: " & If(name, Path))
            If Not String.IsNullOrEmpty(TypeName) Then lines.Add("種類: " & TypeName)
            Dim location As String = If(IsDrive, Nothing, FolderPath.GetParent(Path))
            If location IsNot Nothing Then lines.Add("場所: " & location)
            If Size > 0 AndAlso Not IsFolder Then lines.Add("大きさ: " & SizeText.FormatTotal(Size))
            If LastWriteTimeUtc > DateTime.MinValue Then
                lines.Add("更新日時: " & DateTime.SpecifyKind(LastWriteTimeUtc, DateTimeKind.Utc).ToLocalTime().ToString("yyyy/MM/dd HH:mm", CultureInfo.InvariantCulture))
            End If
            Return String.Join(vbLf, lines)
        End Function

        Private Shared Function HasExtension(path As String, extensions As IEnumerable(Of String)) As Boolean
            If extensions Is Nothing Then Return False
            Dim extension As String = ExtensionOf(path)
            If extension Is Nothing Then Return False
            Return extensions.Any(Function(candidate) String.Equals(candidate, extension, StringComparison.OrdinalIgnoreCase))
        End Function

        ''' <summary>名前の拡張子（「.md」の形。フォルダの名前の「.」は見ない。名前が「.」で終わる・拡張子がなければ Nothing）。</summary>
        Private Shared Function ExtensionOf(path As String) As String
            Dim dot As Integer = path.LastIndexOf("."c)
            If dot < 0 OrElse dot < path.LastIndexOf("\"c) OrElse dot = path.Length - 1 Then Return Nothing
            Return path.Substring(dot)
        End Function

    End Class

End Namespace
