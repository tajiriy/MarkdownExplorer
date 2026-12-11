Imports System.Text

Namespace Platform

    ''' <summary>
    ''' 拡張子に登録された OS のプレビューハンドラ（02 §6.2・04 §8。M4-132）。<c>AssocQueryString(ASSOCSTR_SHELLEXTENSION)</c> で引き（<c>HKCR\&lt;拡張子&gt;\ShellEx</c>
    ''' のほか、ProgID・<c>SystemFileAssociations</c>・知覚型もたどる。標準エクスプローラと同じ）、拡張子ごとに覚える（アプリを終えるまで。レジストリを読むだけ
    ''' なので、UI スレッドで引く）。何度試しても使えないハンドラ（<see cref="MarkFailed"/>）は、アプリを終えるまで「なし」として扱う。どのスレッドからも呼べる。
    ''' </summary>
    Friend NotInheritable Class PreviewHandlerRegistry

        Private Sub New()
        End Sub

        Private Shared ReadOnly Gate As New Object()

        ''' <summary>拡張子（大文字小文字は区別しない）→ ハンドラの CLSID（なければ Nothing）。</summary>
        Private Shared ReadOnly Handlers As New Dictionary(Of String, Guid?)(StringComparer.OrdinalIgnoreCase)

        ''' <summary>何度試しても使えないハンドラの CLSID。</summary>
        Private Shared ReadOnly Failed As New HashSet(Of Guid)()

        ''' <summary>extension（「.xlsx」の形）のハンドラの CLSID。なければ・何度試しても使えないものなら Nothing。</summary>
        Friend Shared Function Find(extension As String) As Guid?
            If String.IsNullOrEmpty(extension) Then Return Nothing
            Dim clsid As Guid?
            SyncLock Gate
                If Not Handlers.TryGetValue(extension, clsid) Then
                    clsid = Lookup(extension)
                    Handlers(extension) = clsid
                End If
                If clsid.HasValue AndAlso Failed.Contains(clsid.Value) Then Return Nothing
            End SyncLock
            Return clsid
        End Function

        ''' <summary>extension にハンドラがあるか（<see cref="Core.Preview.PreviewTarget.ForItem"/> に渡す）。</summary>
        Friend Shared Function HasHandler(extension As String) As Boolean
            Return Find(extension).HasValue
        End Function

        ''' <summary>
        ''' clsid のハンドラは何度試しても使えない（作成が <see cref="Core.Preview.HandlerPreview.IsLastingFailure"/> の失敗だった・初期化のインターフェイスが
        ''' どれもない。アプリを終えるまで使わない。02 §6.2・04 §8）。
        ''' </summary>
        Friend Shared Sub MarkFailed(clsid As Guid)
            SyncLock Gate
                Failed.Add(clsid)
            End SyncLock
        End Sub

        Private Shared Function Lookup(extension As String) As Guid?
            Dim buffer As New StringBuilder(64)
            Dim size As UInteger = CUInt(buffer.Capacity)
            Dim hr As Integer = PreviewHandlerInterop.AssocQueryString(PreviewHandlerInterop.ASSOCF_INIT_DEFAULTTOSTAR, PreviewHandlerInterop.ASSOCSTR_SHELLEXTENSION,
                                                                     extension, PreviewHandlerInterop.PreviewHandlerKey, buffer, size)
            ' 登録がない（ERROR_NO_ASSOCIATION など）
            If hr <> 0 Then Return Nothing
            Dim clsid As Guid
            If Not Guid.TryParse(buffer.ToString(), clsid) Then Return Nothing
            Return clsid
        End Function

    End Class

End Namespace
