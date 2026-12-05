Imports System.Threading

Namespace FileSystem

    ''' <summary>
    ''' フォルダの直下にサブフォルダがあるかを調べる（サイドバーのフォルダのツリーで、開いても何も出ない項目に開閉の印を出さないため。02 §4.1。
    ''' M4-36）。列挙するので、呼び出し側は UI スレッドから呼ばない。
    ''' </summary>
    Public NotInheritable Class SubfolderProbe

        Private Sub New()
        End Sub

        ''' <summary>
        ''' folder の直下に、出すサブフォルダがあるか（includeHidden でなければ、隠し・システムのフォルダは数えない。<see cref="FolderContents.Load"/>
        ''' と同じ）。最初のサブフォルダが見つかったら列挙をやめる。
        ''' </summary>
        Public Shared Function HasSubfolder(enumerator As IDirectoryEnumerator, folder As String, includeHidden As Boolean,
                                           cancellationToken As CancellationToken) As Boolean
            If enumerator Is Nothing Then Throw New ArgumentNullException(NameOf(enumerator))
            For Each entry As FileEntry In enumerator.Enumerate(folder, cancellationToken)
                If entry Is Nothing OrElse Not entry.IsDirectory Then Continue For
                If Not includeHidden AndAlso (entry.IsHidden OrElse entry.IsSystem) Then Continue For
                Return True
            Next
            Return False
        End Function

        ''' <summary>
        ''' フォルダの項目 entry の中を調べてよいか。リンク（ジャンクション・シンボリックリンク。リンク先がネットワークのことがある）と、クラウドのみの
        ''' フォルダ（列挙すると中身を取りに行くことがある。04 §9）は調べない。
        ''' </summary>
        Public Shared Function CanProbe(entry As FileEntry) As Boolean
            Return entry IsNot Nothing AndAlso entry.IsDirectory AndAlso Not entry.IsReparsePoint AndAlso Not entry.IsCloudOnly
        End Function

        ''' <summary>
        ''' parent の直下のフォルダ folders のそれぞれにサブフォルダがあるかを、先頭から順に調べる。結果は folders と同じ順で、ある・ないと、
        ''' 分からないもの（Nothing。調べてはいけないもの〔<see cref="CanProbe"/>〕と、調べ切れなかったもの）。stop が取り消されたら、調べている
        ''' 途中のフォルダ（列挙の途中でも止める。ファイルの多いフォルダで待たない）と残りは Nothing にして返す（数万のフォルダで、並べるのを
        ''' 待たせ過ぎないため）。読めないフォルダ（アクセス拒否・見つからないなど。<see cref="LocationChecker.IsExpected"/>）は「ない」とする
        ''' （開いても「開けません」しか出ないため）。
        ''' </summary>
        Public Shared Function Probe(enumerator As IDirectoryEnumerator, parent As String, folders As IReadOnlyList(Of FileEntry), includeHidden As Boolean,
                                     [stop] As CancellationToken) As Boolean?()
            If enumerator Is Nothing Then Throw New ArgumentNullException(NameOf(enumerator))
            If parent Is Nothing Then Throw New ArgumentNullException(NameOf(parent))
            If folders Is Nothing Then Throw New ArgumentNullException(NameOf(folders))
            Dim results(folders.Count - 1) As Boolean?
            For i As Integer = 0 To folders.Count - 1
                If [stop].IsCancellationRequested Then Exit For
                If Not CanProbe(folders(i)) Then Continue For
                Try
                    results(i) = HasSubfolder(enumerator, IO.Path.Combine(parent, folders(i).Name), includeHidden, [stop])
                Catch ex As OperationCanceledException When [stop].IsCancellationRequested
                    ' 時間が尽きた（このフォルダと残りは、調べ切れなかった）
                    Exit For
                Catch ex As Exception When LocationChecker.IsExpected(ex)
                    ' 読めないフォルダ（想定内。開いても中身は出ない）
                    results(i) = False
                End Try
            Next
            Return results
        End Function

    End Class

End Namespace
