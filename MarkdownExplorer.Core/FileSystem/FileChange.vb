Namespace FileSystem

    ''' <summary>変更監視が知らせた変更の種類（04 §4.4）。</summary>
    Public Enum FileChangeKind
        Created
        Deleted
        Changed
        Renamed
        ''' <summary>監視のエラー（バッファあふれ・切断など）。取りこぼしがあるので、そのルートを再スキャンする（M1-54）。</summary>
        [Error]
    End Enum

    ''' <summary>
    ''' 変更監視が知らせた変更 1 件（M1-51）。OS の通知をそのまま運ぶだけで、実在や属性は確かめていない（反映する前に確かめる。04 §4.4、M1-52）。
    ''' </summary>
    Public NotInheritable Class FileChange

        Public Sub New(source As IFileWatcher, kind As FileChangeKind, path As String, Optional oldPath As String = Nothing, Optional failure As Exception = Nothing)
            If source Is Nothing Then Throw New ArgumentNullException(NameOf(source))
            If path Is Nothing Then Throw New ArgumentNullException(NameOf(path))
            Me.Source = source
            Me.Kind = kind
            Me.Path = path
            Me.OldPath = oldPath
            Me.Failure = failure
        End Sub

        ''' <summary>知らせた監視（どのルートの変更かを見分ける）。</summary>
        Public ReadOnly Property Source As IFileWatcher

        Public ReadOnly Property Kind As FileChangeKind

        ''' <summary>変わった項目のフルパス（名前の変更では変更後。エラーでは監視しているフォルダ）。</summary>
        Public ReadOnly Property Path As String

        ''' <summary>名前の変更の、変更前のフルパス（ほかの種類では Nothing）。</summary>
        Public ReadOnly Property OldPath As String

        ''' <summary>エラーの例外（バッファあふれは <see cref="IO.InternalBufferOverflowException"/>。ほかの種類では Nothing）。</summary>
        Public ReadOnly Property Failure As Exception

    End Class

End Namespace
