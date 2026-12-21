Imports System.Globalization
Imports MarkdownExplorer.Core.FileSystem

Namespace Tabs

    ''' <summary>
    ''' エクスプローラのペインの見出しの文字（02 §5.1。07 §1 の 443。M4-235）: 「番号: 場所」と後ろの印（「（開けません）」「（読み込み中）」）。場所は、
    ''' フォルダ（zip の中も）ならフルパス、検索結果・候補表示ならタブの名前。フルパスは、見出しの幅に入らなければ、番号と印を残して縮める
    ''' （<see cref="FolderPath.FitForDisplay"/>）。
    ''' </summary>
    Public NotInheritable Class PaneHeaderText

        ''' <summary>
        ''' 見出しの文字を作る。position はペインの位置（0 から。番号は 1 から）、title はタブの名前（検索結果・候補表示の場所）、folderPath はフォルダを
        ''' 出しているときのそのパス（検索結果・候補表示・空なら Nothing か空。そのときは title を場所にする）、note は後ろの印（なければ Nothing か空）。
        ''' folderPath がドライブの一覧の印なら、場所は「ドライブ／ネットワーク」で、縮めない（02 §5.7。M4-266）。
        ''' </summary>
        Public Sub New(position As Integer, title As String, folderPath As String, note As String)
            Prefix = (position + 1).ToString(CultureInfo.InvariantCulture) & ": "
            Dim driveList As Boolean = DriveListLocation.IsPath(folderPath)
            IsPath = Not String.IsNullOrEmpty(folderPath) AndAlso Not driveList
            Place = If(driveList, DriveListLocation.DisplayName, If(IsPath, folderPath, If(title, "")))
            Suffix = If(note, "")
        End Sub

        ''' <summary>頭の番号（「1: 」）。</summary>
        Public ReadOnly Property Prefix As String

        ''' <summary>場所（フォルダのフルパスか、タブの名前）。</summary>
        Public ReadOnly Property Place As String

        ''' <summary>場所がフォルダのフルパスか（幅に合わせて縮める）。</summary>
        Public ReadOnly Property IsPath As Boolean

        ''' <summary>後ろの印（なければ空）。</summary>
        Public ReadOnly Property Suffix As String

        ''' <summary>縮めない文字（見出しを出していないとき）。</summary>
        Public ReadOnly Property FullText As String
            Get
                Return Prefix & Place & Suffix
            End Get
        End Property

        ''' <summary>
        ''' 幅に入るように縮めた文字（fits は、見出しの文字全体が幅に入るか）。番号と印は残し、場所のパスを残りの幅に入るように縮める。場所がパスでなければ
        ''' 縮めない（はみ出す分は表示する側が切る）。
        ''' </summary>
        Public Function Fit(fits As Func(Of String, Boolean)) As String
            If fits Is Nothing Then Throw New ArgumentNullException(NameOf(fits))
            If Not IsPath Then Return FullText
            Return Prefix & FolderPath.FitForDisplay(Place, Function(candidate) fits(Prefix & candidate & Suffix)) & Suffix
        End Function

        ''' <summary>
        ''' 場所のパスが maxPathLength 文字を超えるときだけ、見出しと同じ規則で縮めた文字（「ほかのペインへコピー」のメニューの項目。メニューが画面の幅に
        ''' 入るように）。maxPathLength は 8 以上。
        ''' </summary>
        Public Function Within(maxPathLength As Integer) As String
            If Not IsPath Then Return FullText
            Return Prefix & FolderPath.ShortForDisplay(Place, maxPathLength) & Suffix
        End Function

    End Class

End Namespace
