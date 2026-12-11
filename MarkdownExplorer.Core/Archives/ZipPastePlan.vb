Imports MarkdownExplorer.Core.FileSystem

Namespace Archives

    ''' <summary>zip の中へ貼り付けるとき、同じ名前のファイルをどう扱うか（02 §5.6）。</summary>
    Public Enum ZipPasteMode
        ''' <summary>同じ名前のファイルを置き換える。</summary>
        Replace
        ''' <summary>同じ名前のファイルをとばす（zip の中の項目を残す）。</summary>
        Skip
    End Enum

    ''' <summary>
    ''' zip の中のフォルダへ貼り付ける項目（02 §5.6。07 §1 の 357。M4-111）。<see cref="ZipCreator.Plan"/> で数えた項目を、表示中の zip の目録と照らして、
    ''' 同じ名前のファイル（置き換えるか・とばすかを尋ねる）、ぶつかる項目（ファイルとフォルダの名前が同じ・zip ではファイルの所へ入る。貼り付けない）、zip に
    ''' 付けられない名前、表示中の zip そのもの（入れない）を見分け、<see cref="ZipChanges"/> を作る。
    ''' </summary>
    Public NotInheritable Class ZipPastePlan

        Private ReadOnly _items As New List(Of PasteItem)()

        ''' <summary>
        ''' plan の項目を、catalog（表示中の zip の目録）の folder（zip の中のフォルダ）へ入れる計画を作る。plan の中の、表示中の zip そのもの（元のパスが
        ''' <see cref="ArchivePath.ZipPath"/> と同じファイル）は入れない。
        ''' </summary>
        Public Sub New(catalog As ZipCatalog, folder As ArchivePath, plan As ZipCreationPlan)
            If catalog Is Nothing Then Throw New ArgumentNullException(NameOf(catalog))
            If folder Is Nothing Then Throw New ArgumentNullException(NameOf(folder))
            If plan Is Nothing Then Throw New ArgumentNullException(NameOf(plan))
            For Each source As ZipSourceItem In plan.Items
                If Not source.IsDirectory AndAlso String.Equals(source.SourcePath, folder.ZipPath, StringComparison.OrdinalIgnoreCase) Then
                    ExcludesZipItself = True
                    Continue For
                End If
                Dim relative As String = source.EntryName.TrimEnd("/"c)
                Dim segments As String() = relative.Split("/"c)
                If InvalidName Is Nothing AndAlso Not segments.All(AddressOf IsAcceptableName) Then InvalidName = source.SourcePath
                Dim innerPath As String = If(folder.IsRoot, relative, folder.InnerPath & "/" & relative)
                Dim blocked As Boolean = False
                ' 貼り付け先より下の上のフォルダが、zip の中ではファイル
                Dim above As String = folder.InnerPath
                For index As Integer = 0 To segments.Length - 2
                    above = If(above.Length = 0, segments(index), above & "/" & segments(index))
                    If catalog.FindFile(above) IsNot Nothing Then blocked = True
                Next
                Dim exists As Boolean
                If source.IsDirectory Then
                    If catalog.FindFile(innerPath) IsNot Nothing Then blocked = True
                    exists = catalog.FolderExists(innerPath)
                Else
                    If catalog.FolderExists(innerPath) Then blocked = True
                    exists = catalog.FindFile(innerPath) IsNot Nothing
                    If exists Then ConflictCount += 1
                End If
                If blocked AndAlso BlockedPath Is Nothing Then BlockedPath = innerPath
                _items.Add(New PasteItem(source, innerPath, exists))
            Next
        End Sub

        ''' <summary>入れる項目の数（表示中の zip そのものを除く）。</summary>
        Public ReadOnly Property Count As Integer
            Get
                Return _items.Count
            End Get
        End Property

        ''' <summary>plan に表示中の zip そのものがあった（入れない）。</summary>
        Public ReadOnly Property ExcludesZipItself As Boolean

        ''' <summary>zip の中に同じ名前のファイルがある、入れるファイルの数（置き換えるか・とばすかを尋ねる）。</summary>
        Public ReadOnly Property ConflictCount As Integer

        ''' <summary>
        ''' ぶつかる項目（入れるファイルと同じ名前のフォルダ・入れるフォルダと同じ名前のファイルが zip にある、上のフォルダが zip ではファイル）の、最初の zip の中の
        ''' パス（なければ Nothing）。あれば貼り付けない。
        ''' </summary>
        Public ReadOnly Property BlockedPath As String

        ''' <summary>zip の中の名前に付けられない名前（02 §5.4 の確かめを通らない。末尾の空白・ピリオドなど）の、最初の元の項目のパス（なければ Nothing）。</summary>
        Public ReadOnly Property InvalidName As String

        ''' <summary>
        ''' mode で入れる変更（フォルダは、zip にまだなければ足す。ファイルは足し、同じ名前のファイルは置き換えるかとばす）。ぶつかる項目・付けられない名前が
        ''' あるときは作らない（<see cref="InvalidOperationException"/>）。
        ''' </summary>
        Public Function Changes(mode As ZipPasteMode) As ZipChanges
            If BlockedPath IsNot Nothing OrElse InvalidName IsNot Nothing Then Throw New InvalidOperationException("貼り付けられない項目があります。")
            Dim result As New ZipChanges()
            For Each item As PasteItem In _items
                If item.Source.IsDirectory Then
                    If Not item.Exists Then result.AddFolder(item.InnerPath)
                ElseIf Not item.Exists OrElse mode = ZipPasteMode.Replace Then
                    result.AddFile(item.InnerPath, item.Source.SourcePath)
                End If
            Next
            Return result
        End Function

        ''' <summary>name を zip の中の名前に付けられるか（名前の変更と同じ確かめ。02 §5.4）。</summary>
        Private Shared Function IsAcceptableName(name As String) As Boolean
            Return FileNameRules.Check(name) = FileNameProblem.None AndAlso String.Equals(name, FileNameRules.Clean(name), StringComparison.Ordinal)
        End Function

        ''' <summary>入れる項目 1 つ。</summary>
        Private NotInheritable Class PasteItem

            Public Sub New(source As ZipSourceItem, innerPath As String, exists As Boolean)
                Me.Source = source
                Me.InnerPath = innerPath
                Me.Exists = exists
            End Sub

            Public ReadOnly Property Source As ZipSourceItem
            Public ReadOnly Property InnerPath As String

            ''' <summary>zip に同じ種類の同じ名前の項目がある。</summary>
            Public ReadOnly Property Exists As Boolean

        End Class

    End Class

End Namespace
