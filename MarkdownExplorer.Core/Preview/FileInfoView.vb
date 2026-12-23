Imports System.Globalization
Imports MarkdownExplorer.Core.FileSystem

Namespace Preview

    ''' <summary>
    ''' プレビューのファイル情報（02 §6.1 の「表示できない種類はファイル情報〔大きいアイコン、名前、種類、サイズ、更新日時〕と『開く』ボタン」。M2-30）。
    ''' 画面に出す文字だけを持つ（ページは文字として出す）。値は一覧・索引のもので、ファイルは読まない。
    ''' </summary>
    Public NotInheritable Class FileInfoView

        Private Sub New()
        End Sub

        ''' <summary>名前。</summary>
        Public ReadOnly Property Name As String

        ''' <summary>種類の名前（OS の「Markdown ソース ファイル」など。わからなければ空）。</summary>
        Public ReadOnly Property TypeName As String

        ''' <summary>大きさ（「1.2 KB」など。フォルダなら空）。</summary>
        Public ReadOnly Property SizeLabel As String

        ''' <summary>更新日時（地方時の「yyyy/MM/dd HH:mm」。わからなければ空）。</summary>
        Public ReadOnly Property Modified As String

        ''' <summary>場所（親フォルダ。わからなければ空）。</summary>
        Public ReadOnly Property Location As String

        ''' <summary>大きいアイコン（PNG の data: URL。なければ空）。</summary>
        Public ReadOnly Property Icon As String

        ''' <summary>添える文（プレビューしない理由など。なければ空）。</summary>
        Public ReadOnly Property Note As String

        ''' <summary>「開く」ボタンを出す（読まない項目〔つながらない場所〕では出さない）。</summary>
        Public ReadOnly Property CanOpen As Boolean

        ''' <summary>ショートカットのリンク先（.lnk に記録されたパス。M2-30a。なければ空）。</summary>
        Public ReadOnly Property LinkTarget As String

        ''' <summary>「表示する（ダウンロードされます）」ボタンを出す（クラウドのみのファイルで、中身を出せる種類のとき。02 §6.1・04 §9。M2-37）。</summary>
        Public ReadOnly Property CanDownload As Boolean

        ''' <summary>「ビューワで開く」ボタンを出す（プレビューしない大きい Markdown。02 §6.1。M2-39）。</summary>
        Public ReadOnly Property CanOpenInViewer As Boolean

        ''' <summary>クラウドのみのファイルを読まなかったときの添える文（M2-37）。</summary>
        Public Const CloudOnlyNote As String = "クラウドのみのファイルです（この PC にはまだダウンロードされていません）。プレビューでは、自動ではダウンロードしません。"

        ''' <summary>
        ''' target（一覧・索引の値）から作る。typeName と icon（PNG の data: URL）は、呼び出し側が OS から取ったもの（取れなければ Nothing）。
        ''' linkTarget はショートカットのリンク先（読めたときだけ）。canDownload は「表示する（ダウンロードされます）」ボタンを、canOpenInViewer は「ビューワで開く」ボタンを出すか。
        ''' </summary>
        Public Shared Function [For](target As PreviewTarget, typeName As String, icon As String, note As String, canOpen As Boolean,
                                     Optional linkTarget As String = Nothing, Optional canDownload As Boolean = False,
                                     Optional canOpenInViewer As Boolean = False) As FileInfoView
            If target Is Nothing OrElse String.IsNullOrEmpty(target.Path) Then Throw New ArgumentException("パスのない表示対象です。", NameOf(target))
            Dim view As New FileInfoView()
            ' ドライブの一覧の行は、行の表示名と種類の名前（OS から取った種類より先）。大きさと場所は出さない（02 §5.7。M4-274）
            view._Name = If(Not String.IsNullOrEmpty(target.DisplayName), target.DisplayName, If(FolderPath.GetName(target.Path), target.Path))
            view._TypeName = If(Not String.IsNullOrEmpty(target.TypeName), target.TypeName, If(typeName, ""))
            view._SizeLabel = If(target.Kind = PreviewKind.Folder OrElse target.IsDrive OrElse target.IsFolder, "", SizeText.FormatTotal(Math.Max(0L, target.Size)))
            view._Modified = If(target.LastWriteTimeUtc > DateTime.MinValue,
                                DateTime.SpecifyKind(target.LastWriteTimeUtc, DateTimeKind.Utc).ToLocalTime().ToString("yyyy/MM/dd HH:mm", CultureInfo.InvariantCulture), "")
            view._Location = If(target.IsDrive, "", If(FolderPath.GetParent(target.Path), ""))
            view._Icon = If(icon, "")
            view._Note = If(note, "")
            view._CanOpen = canOpen
            view._LinkTarget = If(linkTarget, "")
            view._CanDownload = canDownload
            view._CanOpenInViewer = canOpenInViewer
            Return view
        End Function

        ''' <summary>
        ''' 複数の項目の件数と、ファイルの大きさの合計（02 §6.1。M2-30b）。名前の欄に「3 個の項目を選択」、大きさの欄に合計（フォルダだけのときは出さない）。
        ''' アイコン・場所・「開く」は出さない。
        ''' </summary>
        Public Shared Function ForSelection(target As PreviewTarget) As FileInfoView
            If target Is Nothing OrElse target.Kind <> PreviewKind.Multiple Then Throw New ArgumentException("複数の項目ではありません。", NameOf(target))
            Dim view As New FileInfoView()
            view._Name = target.Count.ToString("N0", CultureInfo.InvariantCulture) & " 個の項目を選択"
            view._TypeName = ""
            view._SizeLabel = If(target.HasFiles, SizeText.FormatTotal(Math.Max(0L, target.Size)) & "（ファイルの合計）", "")
            view._Modified = ""
            view._Location = ""
            view._Icon = ""
            view._Note = ""
            view._LinkTarget = ""
            Return view
        End Function

    End Class

End Namespace
