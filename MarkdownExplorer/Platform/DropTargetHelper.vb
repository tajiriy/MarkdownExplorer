Imports System.Runtime.InteropServices
Imports MarkdownExplorer.Core.Logging
Imports ComTypes = System.Runtime.InteropServices.ComTypes

Namespace Platform

    ''' <summary>
    ''' アプリへのドロップで、元のアプリが渡すドラッグの絵（標準エクスプローラ・ブラウザなど）を、落とす所の上にも出し、その下に添え書き（「&lt;名前&gt; へ移動」
    ''' など）を出す（02 §5.4。04 §9 の表。M4-162）。OS の <c>IDropTargetHelper</c>（<c>CLSID_DragDropHelper</c>）に、落とす所の DragEnter・DragOver・
    ''' DragLeave・Drop をそのまま渡し、添え書きは元のデータに <c>DropDescription</c> を入れる（ドラッグの絵があるときだけ。絵を渡さない元〔アプリの一覧・
    ''' ツリーなど〕では、OS の矢印のまま）。UI スレッド（STA）で作って使う。作れない・呼べないときは何もしない（飾りなので、ドロップは続ける）。
    ''' </summary>
    Friend NotInheritable Class DropTargetHelper
        Implements IDisposable

        Private Const DragImageBitsFormat As String = "DragImageBits"
        Private Const DropDescriptionFormat As String = "DropDescription"

        ''' <summary>DROPDESCRIPTION の文字の長さ（MAX_PATH。終わりの NUL を含む）。</summary>
        Private Const DescriptionLength As Integer = 260

        ' DROPIMAGETYPE
        Private Const DropImageInvalid As Integer = -1
        Private Const DropImageCopy As Integer = 1
        Private Const DropImageMove As Integer = 2
        Private Const DropImageLink As Integer = 4

        Private Const GMEM_MOVEABLE As UInteger = &H2UI

        Private ReadOnly _log As ILog
        Private _helper As IDropTargetHelper

        ''' <summary>最後に記録した失敗（同じ失敗を続けて記録しない。DragOver は止めていても呼ばれ続ける）。</summary>
        Private _lastFailure As String

        ''' <summary>最後に添え書きを入れた元のデータと、その中身（同じなら入れ直さない。DragOver は止めていても呼ばれ続ける）。</summary>
        Private _describedData As ComTypes.IDataObject
        Private _describedType As Integer = DropImageInvalid
        Private _describedInsert As String

        Friend Sub New(log As ILog)
            If log Is Nothing Then Throw New ArgumentNullException(NameOf(log))
            _log = log
            Try
                Dim helperType As Type = Type.GetTypeFromCLSID(New Guid("4657278A-411B-11D2-839A-00C04FD918D0"))
                _helper = DirectCast(Activator.CreateInstance(helperType), IDropTargetHelper)
            Catch ex As Exception When TypeOf ex Is COMException OrElse TypeOf ex Is InvalidCastException OrElse TypeOf ex Is TypeLoadException
                ' 部品がない・作れない（ドラッグの絵が出ないだけ）
                log.Write(LogLevel.Warning, "ドラッグの絵を出す OS の部品を作れなかった", ex)
            End Try
        End Sub

        ''' <summary>落とす所 target に入った（screenPoint はスクリーンの座標、effect は落とすときの動き）。</summary>
        Friend Sub DragEnter(target As Control, data As IDataObject, screenPoint As Point, effect As DragDropEffects)
            Dim com As ComTypes.IDataObject = TryCast(data, ComTypes.IDataObject)
            If _helper Is Nothing OrElse com Is Nothing OrElse target Is Nothing OrElse Not target.IsHandleCreated Then Return
            Dim point As New NativePoint With {.X = screenPoint.X, .Y = screenPoint.Y}
            Report("DragEnter", _helper.DragEnter(target.Handle, com, point, CInt(effect)))
        End Sub

        ''' <summary>落とす所の上を動いている。</summary>
        Friend Sub DragOver(screenPoint As Point, effect As DragDropEffects)
            If _helper Is Nothing Then Return
            Dim point As New NativePoint With {.X = screenPoint.X, .Y = screenPoint.Y}
            Report("DragOver", _helper.DragOver(point, CInt(effect)))
        End Sub

        ''' <summary>落とす所を出た。</summary>
        Friend Sub DragLeave()
            If _helper Is Nothing Then Return
            Report("DragLeave", _helper.DragLeave())
        End Sub

        ''' <summary>落とした（絵を消す）。</summary>
        Friend Sub Drop(data As IDataObject, screenPoint As Point, effect As DragDropEffects)
            Dim com As ComTypes.IDataObject = TryCast(data, ComTypes.IDataObject)
            If _helper Is Nothing OrElse com Is Nothing Then Return
            Dim point As New NativePoint With {.X = screenPoint.X, .Y = screenPoint.Y}
            Report("Drop", _helper.Drop(com, point, CInt(effect)))
            ForgetDescription()
        End Sub

        ''' <summary>
        ''' 元のデータに添え書きを入れる（effect が移動・コピー・リンクで label があれば「label へ移動」「label へコピー」「label にリンクを作成」、ほかは消す）。
        ''' 元のアプリがドラッグの絵を渡しているときだけ（絵がなければ、添え書きも出ない）。
        ''' </summary>
        Friend Sub Describe(data As IDataObject, effect As DragDropEffects, label As String)
            Dim com As ComTypes.IDataObject = TryCast(data, ComTypes.IDataObject)
            If com Is Nothing Then Return
            Dim type As Integer = DropImageInvalid
            Dim message As String = ""
            If Not String.IsNullOrEmpty(label) Then
                Select Case effect
                    Case DragDropEffects.Move
                        type = DropImageMove
                        message = "%1 へ移動"
                    Case DragDropEffects.Copy
                        type = DropImageCopy
                        message = "%1 へコピー"
                    Case DragDropEffects.Link
                        type = DropImageLink
                        message = "%1 にリンクを作成"
                End Select
            End If
            Dim insert As String = If(type = DropImageInvalid, "", label)
            If com Is _describedData AndAlso type = _describedType AndAlso String.Equals(insert, _describedInsert, StringComparison.Ordinal) Then Return
            ' 前のデータに入れていなかった「消す」は入れない（絵のない元・まだ何も出していない）
            If com IsNot _describedData AndAlso type = DropImageInvalid Then Return
            If Not HasFormat(com, DragImageBitsFormat) Then Return
            If SetDescription(com, type, message, insert) Then
                _describedData = com
                _describedType = type
                _describedInsert = insert
            End If
        End Sub

        ''' <summary>入れた添え書きを消す（落とす所を出たとき。ほかの落とす所・アプリの上で、こちらの添え書きが残らないように）。</summary>
        Friend Sub ClearDescription(data As IDataObject)
            Dim com As ComTypes.IDataObject = TryCast(data, ComTypes.IDataObject)
            If com IsNot Nothing AndAlso com Is _describedData AndAlso _describedType <> DropImageInvalid Then SetDescription(com, DropImageInvalid, "", "")
            ForgetDescription()
        End Sub

        Private Sub ForgetDescription()
            _describedData = Nothing
            _describedType = DropImageInvalid
            _describedInsert = Nothing
        End Sub

        ''' <summary>DROPDESCRIPTION を HGLOBAL で入れる（受けたら、元のアプリが HGLOBAL を放す）。入れられたか。</summary>
        Private Function SetDescription(com As ComTypes.IDataObject, type As Integer, message As String, insert As String) As Boolean
            Dim size As Integer = 4 + DescriptionLength * 2 * 2
            Dim handle As IntPtr = GlobalAlloc(GMEM_MOVEABLE Or &H40UI, New UIntPtr(CUInt(size)))
            If handle = IntPtr.Zero Then Return False
            Dim pointer As IntPtr = GlobalLock(handle)
            If pointer = IntPtr.Zero Then
                GlobalFree(handle)
                Return False
            End If
            Try
                Marshal.WriteInt32(pointer, type)
                WriteText(pointer + 4, message)
                WriteText(pointer + 4 + DescriptionLength * 2, insert)
            Finally
                GlobalUnlock(handle)
            End Try
            Dim format As New ComTypes.FORMATETC With {.cfFormat = ClipboardFormat(DropDescriptionFormat), .dwAspect = ComTypes.DVASPECT.DVASPECT_CONTENT,
                                                       .lindex = -1, .ptd = IntPtr.Zero, .tymed = ComTypes.TYMED.TYMED_HGLOBAL}
            Dim medium As New ComTypes.STGMEDIUM With {.tymed = ComTypes.TYMED.TYMED_HGLOBAL, .unionmember = handle, .pUnkForRelease = Nothing}
            Try
                com.SetData(format, medium, True)
                Return True
            Catch ex As Exception
                ' 元のアプリの SetData は、COMException・NotImplementedException のほか、いろいろな型の例外で失敗しうる（どれでも、この結果の通知はなくてよい。
                ' 受け取れなかった HGLOBAL は呼び出し側のものなので放す。B-PF-04。M4-322）
                GlobalFree(handle)
                _log.Write(LogLevel.Debug, "元のアプリがドラッグの添え書きを受けなかった", ex)
                Return False
            End Try
        End Function

        ''' <summary>text を UTF-16 で pointer に書く（<see cref="DescriptionLength"/> − 1 文字まで。終わりの NUL は GMEM_ZEROINIT で入っている）。</summary>
        Private Shared Sub WriteText(pointer As IntPtr, text As String)
            Dim value As String = If(text, "")
            If value.Length > DescriptionLength - 1 Then
                ' 代理ペアの途中で切らない
                Dim length As Integer = DescriptionLength - 1
                If Char.IsHighSurrogate(value(length - 1)) Then length -= 1
                value = value.Substring(0, length)
            End If
            Dim chars As Char() = value.ToCharArray()
            Marshal.Copy(chars, 0, pointer, chars.Length)
        End Sub

        ''' <summary>name の形を HGLOBAL で渡せるか。</summary>
        Private Shared Function HasFormat(com As ComTypes.IDataObject, name As String) As Boolean
            Dim request As New ComTypes.FORMATETC With {.cfFormat = ClipboardFormat(name), .dwAspect = ComTypes.DVASPECT.DVASPECT_CONTENT, .lindex = -1,
                                                        .ptd = IntPtr.Zero, .tymed = ComTypes.TYMED.TYMED_HGLOBAL}
            Try
                Return com.QueryGetData(request) = 0
            Catch ex As Exception When TypeOf ex Is COMException OrElse TypeOf ex Is NotImplementedException
                Return False
            End Try
        End Function

        ''' <summary>登録した形の番号（0xC000〜0xFFFF）を FORMATETC の Short にする（そのままの CShort はあふれる）。</summary>
        Private Shared Function ClipboardFormat(name As String) As Short
            Dim id As Integer = DataFormats.GetFormat(name).Id
            Return If(id > Short.MaxValue, CShort(id - 65536), CShort(id))
        End Function

        ''' <summary>OS の部品の失敗を記録する（絵が出ないだけなので、続ける）。</summary>
        Private Sub Report(operation As String, result As Integer)
            If result >= 0 Then Return
            Dim failure As String = String.Format("ドラッグの絵の {0} が失敗した（0x{1:X8}）", operation, result)
            If String.Equals(failure, _lastFailure, StringComparison.Ordinal) Then Return
            _lastFailure = failure
            _log.Write(LogLevel.Debug, failure)
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            If _helper IsNot Nothing Then
                Marshal.ReleaseComObject(_helper)
                _helper = Nothing
            End If
            ForgetDescription()
        End Sub

        <StructLayout(LayoutKind.Sequential)>
        Private Structure NativePoint
            Public X As Integer
            Public Y As Integer
        End Structure

        ''' <summary>ドラッグの絵を落とす所に出す OS の部品（<c>IDropTargetHelper</c>。並びは vtable の順のまま）。</summary>
        <ComImport, Guid("4657278B-411B-11D2-839A-00C04FD918D0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
        Private Interface IDropTargetHelper
            <PreserveSig>
            Function DragEnter(hwndTarget As IntPtr, dataObject As ComTypes.IDataObject, ByRef point As NativePoint, effect As Integer) As Integer
            <PreserveSig>
            Function DragLeave() As Integer
            <PreserveSig>
            Function DragOver(ByRef point As NativePoint, effect As Integer) As Integer
            <PreserveSig>
            Function Drop(dataObject As ComTypes.IDataObject, ByRef point As NativePoint, effect As Integer) As Integer
            <PreserveSig>
            Function Show(<MarshalAs(UnmanagedType.Bool)> visible As Boolean) As Integer
        End Interface

        <DllImport("kernel32.dll")>
        Private Shared Function GlobalAlloc(flags As UInteger, size As UIntPtr) As IntPtr
        End Function

        <DllImport("kernel32.dll")>
        Private Shared Function GlobalLock(handle As IntPtr) As IntPtr
        End Function

        <DllImport("kernel32.dll")>
        Private Shared Function GlobalUnlock(handle As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
        End Function

        <DllImport("kernel32.dll")>
        Private Shared Function GlobalFree(handle As IntPtr) As IntPtr
        End Function

    End Class

End Namespace
