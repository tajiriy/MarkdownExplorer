Imports System.IO
Imports System.IO.Compression
Imports System.Text
Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging

Namespace Archives

    ''' <summary>
    ''' zip の中の変更の一覧（<see cref="ZipRewriter.Rewrite"/> が、足した順に当てる。02 §5.6。M4-110）。パスは zip の中のパス（区切りは <c>/</c> か <c>\</c>）で、
    ''' 大文字小文字は区別しない（Windows のパスとして同じになる項目は、まとめて扱う。07 §1 の 348 の (7)）。
    ''' </summary>
    Public NotInheritable Class ZipChanges

        Private ReadOnly _items As New List(Of ZipChange)()

        ''' <summary>項目（ファイル・フォルダ。フォルダは配下ごと）を消す。</summary>
        Public Sub Delete(innerPath As String)
            _items.Add(New ZipChange(ZipChangeKind.Delete, RequirePath(innerPath), Nothing, Nothing))
        End Sub

        ''' <summary>項目の名前（最後の要素）を newName にする。フォルダは配下の項目の名前もまとめて変える。名前は UTF-8 で書く。</summary>
        Public Sub Rename(innerPath As String, newName As String)
            _items.Add(New ZipChange(ZipChangeKind.Rename, RequirePath(innerPath), RequireName(newName), Nothing))
        End Sub

        ''' <summary>空のフォルダを足す（同じパスのフォルダがあれば何もしない）。</summary>
        Public Sub AddFolder(innerPath As String)
            _items.Add(New ZipChange(ZipChangeKind.AddFolder, RequireNewPath(innerPath), Nothing, Nothing))
        End Sub

        ''' <summary>sourcePath（ふだんの形のパス）のファイルを、Deflate で圧縮して足す。同じパスのファイルがあれば置き換える。</summary>
        Public Sub AddFile(innerPath As String, sourcePath As String)
            If String.IsNullOrEmpty(sourcePath) Then Throw New ArgumentException("足すファイルのパスが空です。", NameOf(sourcePath))
            _items.Add(New ZipChange(ZipChangeKind.AddFile, RequireNewPath(innerPath), Nothing, sourcePath))
        End Sub

        ''' <summary>空のファイルを足す。同じパスのファイルがあれば置き換える。</summary>
        Public Sub AddEmptyFile(innerPath As String)
            _items.Add(New ZipChange(ZipChangeKind.AddFile, RequireNewPath(innerPath), Nothing, Nothing))
        End Sub

        ''' <summary>変更の数。</summary>
        Public ReadOnly Property Count As Integer
            Get
                Return _items.Count
            End Get
        End Property

        Friend ReadOnly Property Items As IReadOnlyList(Of ZipChange)
            Get
                Return _items
            End Get
        End Property

        Private Shared Function RequirePath(innerPath As String) As String
            Dim normalized As String = ArchivePath.NormalizeInner(innerPath)
            If normalized.Length = 0 Then Throw New ArgumentException("zip の中のパスが空です。", NameOf(innerPath))
            Return normalized
        End Function

        ''' <summary>足す項目のパス（どの要素も、名前として付けられるもの。「..」・Windows が使う名前・末尾のピリオドなどを途中にも書かない）。</summary>
        Private Shared Function RequireNewPath(innerPath As String) As String
            Dim normalized As String = RequirePath(innerPath)
            For Each segment As String In normalized.Split("/"c)
                RequireName(segment)
            Next
            Return normalized
        End Function

        ''' <summary>名前として付けられるか（区切り・使えない文字・Windows が使う名前・前後の空白と末尾のピリオドがない。02 §5.4 の確かめと同じ）。</summary>
        Private Shared Function RequireName(name As String) As String
            If name Is Nothing OrElse FileNameRules.Check(name) <> FileNameProblem.None OrElse Not String.Equals(name, FileNameRules.Clean(name), StringComparison.Ordinal) Then
                Throw New ArgumentException("名前に使えません: " & name, NameOf(name))
            End If
            Return name
        End Function

    End Class

    ''' <summary>zip の中の変更の種類。</summary>
    Friend Enum ZipChangeKind
        Delete
        Rename
        AddFolder
        AddFile
    End Enum

    ''' <summary>zip の中の変更 1 つ（<see cref="ZipChanges"/>）。</summary>
    Friend NotInheritable Class ZipChange

        Public Sub New(kind As ZipChangeKind, innerPath As String, newName As String, sourcePath As String)
            Me.Kind = kind
            Me.InnerPath = innerPath
            Me.NewName = newName
            Me.SourcePath = sourcePath
        End Sub

        Public ReadOnly Property Kind As ZipChangeKind

        ''' <summary>そろえた中のパス（<see cref="ArchivePath.NormalizeInner"/>）。</summary>
        Public ReadOnly Property InnerPath As String

        ''' <summary>名前の変更の新しい名前。</summary>
        Public ReadOnly Property NewName As String

        ''' <summary>足すファイル（空のファイル・フォルダは Nothing）。</summary>
        Public ReadOnly Property SourcePath As String

    End Class

End Namespace
