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

        <Runtime.InteropServices.DllImport("user32.dll")>
        Private Shared Function GetClipboardSequenceNumber() As UInteger
        End Function

        ''' <summary>
        ''' クリップボードの順番の番号（中身が替わるたびに増える。どのアプリが替えても）。zip の中の項目のコピーで、取り出している間にクリップボードが替わった
        ''' かを見る（02 §5.6。04 §15。M4-109）。
        ''' </summary>
        Friend Shared Function SequenceNumber() As UInteger
            Return GetClipboardSequenceNumber()
        End Function

        ''' <summary>
        ''' data（クリップボードの中身）から、ファイルの一覧と、移すか（切り取り）を読む（M3-15）。ファイルがなければ Nothing。<c>Preferred DropEffect</c>
        ''' が移動だけ（コピーを含まない）のときに移す。ないとき・読めないときはコピー（標準エクスプローラのコピーは「コピー + リンク」の 5 を入れる）。
        ''' 読む途中で、入れたアプリが応えなければ <see cref="Runtime.InteropServices.ExternalException"/>。
        ''' </summary>
        Friend Shared Function Read(data As IDataObject) As ClipboardFiles
            If data Is Nothing OrElse Not data.GetDataPresent(DataFormats.FileDrop, False) Then Return Nothing
            Dim files As String() = TryCast(data.GetData(DataFormats.FileDrop, False), String())
            If files Is Nothing OrElse files.Length = 0 Then Return Nothing
            Dim effect As Integer = DropEffectCopy
            If data.GetDataPresent(PreferredDropEffectFormat, False) Then
                Dim bytes As Byte() = ReadBytes(data.GetData(PreferredDropEffectFormat, False))
                If bytes IsNot Nothing AndAlso bytes.Length >= 4 Then effect = BitConverter.ToInt32(bytes, 0)
            End If
            Return New ClipboardFiles(files, (effect And DropEffectMove) <> 0 AndAlso (effect And DropEffectCopy) = 0)
        End Function

        ''' <summary><c>Preferred DropEffect</c> の値の中身（クリップボードからは MemoryStream で来る）。読めなければ Nothing。</summary>
        Private Shared Function ReadBytes(value As Object) As Byte()
            Dim memory As MemoryStream = TryCast(value, MemoryStream)
            If memory IsNot Nothing Then Return memory.ToArray()
            Dim stream As Stream = TryCast(value, Stream)
            If stream IsNot Nothing AndAlso stream.CanRead Then
                If stream.CanSeek Then stream.Position = 0
                Dim buffer(3) As Byte
                Dim count As Integer = 0
                While count < buffer.Length
                    Dim got As Integer = stream.Read(buffer, count, buffer.Length - count)
                    If got <= 0 Then Exit While
                    count += got
                End While
                Return If(count = buffer.Length, buffer, Nothing)
            End If
            Return TryCast(value, Byte())
        End Function

        ''' <summary>
        ''' クリップボードのファイルを読む（UI スレッドから呼ぶ。ファイルがなければ Nothing）。ほかのアプリがクリップボードを開いたまま・入れたアプリが
        ''' 応えないときは <see cref="Runtime.InteropServices.ExternalException"/>。
        ''' </summary>
        Friend Shared Function GetFiles() As ClipboardFiles
            Return Read(Clipboard.GetDataObject())
        End Function

        ''' <summary>
        ''' クリップボードが、まだ files と同じ切り取りなら空にする（切り取りを貼り付けた後。項目はもう元の場所にないので、標準エクスプローラと同じく
        ''' もう一度は貼り付けさせない）。UI スレッドから呼ぶ。
        ''' </summary>
        Friend Shared Sub ClearIfSame(files As ClipboardFiles)
            If files Is Nothing Then Throw New ArgumentNullException(NameOf(files))
            Dim current As ClipboardFiles = GetFiles()
            If current IsNot Nothing AndAlso current.Move AndAlso current.Paths.SequenceEqual(files.Paths, StringComparer.OrdinalIgnoreCase) Then Clipboard.Clear()
        End Sub

    End Class

    ''' <summary>クリップボードから読んだファイルの一覧と、移すか（<see cref="FileClipboard.Read"/>）。</summary>
    Friend NotInheritable Class ClipboardFiles

        Friend Sub New(paths As IReadOnlyList(Of String), move As Boolean)
            Me.Paths = paths
            Me.Move = move
        End Sub

        ''' <summary>ファイルとフォルダのパス（入れたアプリの形のまま）。</summary>
        Friend ReadOnly Property Paths As IReadOnlyList(Of String)

        ''' <summary>移す（切り取り）か。False ならコピー。</summary>
        Friend ReadOnly Property Move As Boolean

    End Class

End Namespace
