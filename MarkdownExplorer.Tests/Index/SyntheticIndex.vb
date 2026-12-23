Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Search

''' <summary>
''' 性能テストの合成データ（M1-82・M1-83）。ルート <c>E:\</c> の下に、親を既存のフォルダからランダムに選んで項目を足していく。名前は 12 語から 2 語 +
''' 通し番号（ファイルは + 拡張子）。同じ種からは同じ索引になる。
''' </summary>
Friend NotInheritable Class SyntheticIndex

    Private Shared ReadOnly Words As String() = {"project", "spec", "report", "markdown", "readme", "notes", "仕様書", "議事録", "見積", "design", "test", "data"}
    Private Shared ReadOnly Extensions As String() = {".md", ".txt", ".xlsx", ".pdf", ".docx", ".png"}

    Private Sub New(index As NameIndex, folders As List(Of Integer), files As List(Of Integer))
        Me.Index = index
        Me.Folders = folders
        Me.Files = files
    End Sub

    ''' <summary>索引（ルートは番号 0、ルートの番号も 0）。</summary>
    Public ReadOnly Property Index As NameIndex

    ''' <summary>フォルダの項目の番号（ルートを含む。足した順）。</summary>
    Public ReadOnly Property Folders As List(Of Integer)

    ''' <summary>ファイルの項目の番号（足した順）。</summary>
    Public ReadOnly Property Files As List(Of Integer)

    ''' <summary>ルートを含めて count 件の索引を作る。folderOneIn 件に 1 件をフォルダにする（8 なら 12.5%。C:\ に近い構成）。</summary>
    Public Shared Function Build(count As Integer, Optional folderOneIn As Integer = 8, Optional seed As Integer = 42) As SyntheticIndex
        Dim index As New NameIndex(New TextNormalizer(True))
        Dim root As Integer = index.Add(-1, "E:\", EntryFlags.Directory, 0US, 0, 0)
        Dim random As New Random(seed)
        ' 大きさと更新日時は別の乱数で散らす（全件同じにしない。T-08）。木の形と名前は、これまでと同じ種から同じになる
        Dim attributes As New Random(seed + 1)
        Dim folders As New List(Of Integer) From {root}
        Dim files As New List(Of Integer)()
        For i As Integer = 1 To count - 1
            Dim parent As Integer = folders(random.Next(folders.Count))
            Dim name As String = Words(random.Next(Words.Length)) & "_" & Words(random.Next(Words.Length)) & "_" & i.ToString(Globalization.CultureInfo.InvariantCulture)
            If random.Next(folderOneIn) = 0 Then
                folders.Add(index.Add(parent, name, EntryFlags.Directory, 0US, 0, 0))
            Else
                files.Add(index.Add(parent, name & Extensions(random.Next(Extensions.Length)), EntryFlags.None, 0US, attributes.Next(1, 50000000), 130000000000000000L + attributes.Next(0, 1000000000) * 10000L))
            End If
        Next
        Return New SyntheticIndex(index, folders, files)
    End Function

End Class
