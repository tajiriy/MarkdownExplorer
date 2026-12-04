Imports System.Globalization
Imports MarkdownExplorer.Core.FileSystem

Namespace Preview

    ''' <summary>フォルダの中身の一覧の 1 項目（画面に出す文字だけ）。</summary>
    Public NotInheritable Class FolderPreviewItem

        Friend Sub New(name As String, isFolder As Boolean, sizeLabel As String, modified As String)
            Me.Name = name
            Me.IsFolder = isFolder
            Me.SizeLabel = sizeLabel
            Me.Modified = modified
        End Sub

        Public ReadOnly Property Name As String
        Public ReadOnly Property IsFolder As Boolean

        ''' <summary>大きさ（一覧と同じ KB 単位。フォルダは空）。</summary>
        Public ReadOnly Property SizeLabel As String

        ''' <summary>更新日時（地方時の「yyyy/MM/dd HH:mm」。わからなければ空）。</summary>
        Public ReadOnly Property Modified As String

    End Class

    ''' <summary>
    ''' フォルダのプレビュー（02 §6.1・§6.2 の「フォルダを選択したとき、中に README.md があればそれをプレビューする〔設定で OFF にできる〕。なければ中身の
    ''' 一覧〔先頭 100 件〕を表示する」。M2-36）。README の見つけ方と、中身の一覧の文字を決める。
    ''' </summary>
    Public NotInheritable Class FolderPreview

        ''' <summary>一覧に出す項目の数の上限。</summary>
        Public Const MaxItems As Integer = 100

        ''' <summary>プレビューする README の名前（大文字小文字は区別しない）。</summary>
        Public Const ReadmeName As String = "README.md"

        ''' <summary>フォルダの名前。</summary>
        Public ReadOnly Property Name As String

        ''' <summary>見出しの文（フォルダとファイルの数。空ならその旨）。</summary>
        Public ReadOnly Property Info As String

        ''' <summary>出す項目（一覧に出す順の先頭 <see cref="MaxItems"/> 件）。</summary>
        Public ReadOnly Property Items As IReadOnlyList(Of FolderPreviewItem)

        ''' <summary>出さなかった項目の文（「ほか 50 個の項目」。すべて出したら空）。</summary>
        Public ReadOnly Property More As String

        ''' <summary>entries（一覧に出す順）の中の README.md（ファイル。なければ Nothing）。</summary>
        Public Shared Function FindReadme(entries As IEnumerable(Of FileEntry)) As FileEntry
            If entries Is Nothing Then Throw New ArgumentNullException(NameOf(entries))
            Return entries.FirstOrDefault(Function(entry) Not entry.IsDirectory AndAlso String.Equals(entry.Name, ReadmeName, StringComparison.OrdinalIgnoreCase))
        End Function

        ''' <summary>読んだ README の文字を出すか（空・空白だけなら出さず、中身の一覧にする。何も出ない白いページにしないため）。</summary>
        Public Shared Function ShowsReadme(text As String) As Boolean
            Return Not String.IsNullOrWhiteSpace(text)
        End Function

        ''' <summary>path のフォルダの中身 entries（一覧に出す順）から、一覧の文字を作る。</summary>
        Public Shared Function ListFor(path As String, entries As IReadOnlyList(Of FileEntry)) As FolderPreview
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            If entries Is Nothing Then Throw New ArgumentNullException(NameOf(entries))
            Dim items As New List(Of FolderPreviewItem)()
            For Each entry As FileEntry In entries.Take(MaxItems)
                Dim modified As String = If(entry.LastWriteTimeUtc > DateTime.MinValue,
                    DateTime.SpecifyKind(entry.LastWriteTimeUtc, DateTimeKind.Utc).ToLocalTime().ToString("yyyy/MM/dd HH:mm", CultureInfo.InvariantCulture), "")
                items.Add(New FolderPreviewItem(entry.Name, entry.IsDirectory, FolderContents.FormatSize(entry), modified))
            Next
            Dim folders As Integer = entries.Where(Function(entry) entry.IsDirectory).Count()
            Dim files As Integer = entries.Count - folders
            Dim info As String = If(entries.Count = 0, "空のフォルダです。",
                String.Format(CultureInfo.InvariantCulture, "{0:N0} 個の項目（フォルダ {1:N0}、ファイル {2:N0}）", entries.Count, folders, files))
            Dim rest As Integer = entries.Count - items.Count
            Return New FolderPreview(If(FolderPath.GetName(path), path), info, items,
                                     If(rest > 0, String.Format(CultureInfo.InvariantCulture, "ほか {0:N0} 個の項目", rest), ""))
        End Function

        Private Sub New(name As String, info As String, items As IReadOnlyList(Of FolderPreviewItem), more As String)
            Me.Name = name
            Me.Info = info
            Me.Items = items
            Me.More = more
        End Sub

    End Class

End Namespace
