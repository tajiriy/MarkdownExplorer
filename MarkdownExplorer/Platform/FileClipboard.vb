Imports System.Collections.Specialized
Imports System.IO
Imports MarkdownExplorer.Core.FileSystem

Namespace Platform

    ''' <summary>
    ''' ファイルのコピー・切り取りで、クリップボードに入れる形（04 §9 の「クリップボード」。M3-14）。標準エクスプローラと同じく、<c>CF_HDROP</c>
    ''' （パスの一覧）と <c>Preferred DropEffect</c>（コピーか切り取りか。<c>DROPEFFECT_COPY</c> = 1・<c>DROPEFFECT_MOVE</c> = 2 の 4 バイト）を
    ''' 入れる。切り取りでは、貼り付けた側が移す。パスはふだんの形で入れる（<c>\\?\</c> を付けない。シェルが読むため。04 §9）。
    ''' </summary>
    Friend NotInheritable Class FileClipboard

        Private Sub New()
        End Sub

        ''' <summary>コピーか切り取りかを表すクリップボードの形式の名前（標準エクスプローラと同じ）。</summary>
        Friend Const PreferredDropEffectFormat As String = "Preferred DropEffect"

        Friend Const DropEffectCopy As Integer = 1
        Friend Const DropEffectMove As Integer = 2

        ''' <summary>paths をコピー（cut なら切り取り）としてクリップボードに入れる形を作る（クリップボードには触れない）。paths が空なら ArgumentException。</summary>
        Friend Shared Function CreateDataObject(paths As IEnumerable(Of String), cut As Boolean) As DataObject
            If paths Is Nothing Then Throw New ArgumentNullException(NameOf(paths))
            Dim files As New StringCollection()
            For Each path As String In paths
                files.Add(LongPath.ToNormal(path))
            Next
            If files.Count = 0 Then Throw New ArgumentException("クリップボードに入れる項目がない", NameOf(paths))
            Dim data As New DataObject()
            data.SetFileDropList(files)
            ' Stream は、そのままの中身で HGLOBAL として渡る（4 バイトの DWORD）
            data.SetData(PreferredDropEffectFormat, New MemoryStream(BitConverter.GetBytes(If(cut, DropEffectMove, DropEffectCopy))))
            Return data
        End Function

        ''' <summary>
        ''' paths をコピー（cut なら切り取り）としてクリップボードに入れる（アプリを閉じても残す）。UI スレッド（STA）から呼ぶこと（ほかのスレッドでは
        ''' ThreadStateException）。paths が空なら ArgumentException。ほかのアプリがクリップボードを開いていて入れられなければ、少し間を置いてやり直し、
        ''' だめなら <see cref="Runtime.InteropServices.ExternalException"/>（呼び出し側が受ける想定内の失敗はこれだけ）。
        ''' </summary>
        Friend Shared Sub SetFiles(paths As IEnumerable(Of String), cut As Boolean)
            Clipboard.SetDataObject(CreateDataObject(paths, cut), True, 5, 100)
        End Sub

    End Class

End Namespace
