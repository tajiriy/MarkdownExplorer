Imports System.Drawing
Imports System.IO
Imports Windows.Data.Pdf
Imports Windows.Foundation
Imports Windows.Storage.Streams

''' <summary>
''' PDF を読み、ページを絵に描く（PDF 出力のプレビュー。04 §1・§7.3。07 §1 #275。M4-43）。WinRT の <c>Windows.Data.Pdf</c>（OS に付属）を使う。
''' 参照は OS の <c>WinMetadata</c> の winmd だけで、非同期の操作は完了の知らせを <see cref="TaskCompletionSource(Of TResult)"/> に渡して <see cref="Task"/>
''' にする（<c>System.Runtime.WindowsRuntime</c> の拡張メソッドは、Windows SDK の統合版の winmd がないと使えないため）。ページの大きさ（<c>PdfPage.Size</c>）は、
''' .NET Framework では <c>System.Runtime.WindowsRuntime</c> の型として投影されて参照が増えるので読まない（呼んだ側が設定の用紙から求める。PDF 出力の PDF は
''' どのページも同じ大きさ）。UI スレッドから呼んでよい（読み込み・描画は WinRT の非同期の操作で、待つだけ）。<see cref="RenderAsync"/> は 1 つずつ呼ぶ
''' （前の描画を待ってから次を呼ぶ）。
''' </summary>
Friend NotInheritable Class PdfDocumentRenderer
    Implements IDisposable

    Private ReadOnly _source As InMemoryRandomAccessStream
    Private ReadOnly _document As PdfDocument
    Private ReadOnly _pageCount As Integer
    Private _disposed As Boolean

    Private Sub New(source As InMemoryRandomAccessStream, document As PdfDocument)
        _source = source
        _document = document
        _pageCount = CInt(Math.Min(CLng(Integer.MaxValue), CLng(document.PageCount)))
    End Sub

    ''' <summary>
    ''' PDF のバイト列を読む。PDF として読めないときは例外（<see cref="Exception"/>。WinRT の失敗は HRESULT の例外になる）。
    ''' </summary>
    Friend Shared Async Function LoadAsync(bytes As Byte()) As Task(Of PdfDocumentRenderer)
        If bytes Is Nothing Then Throw New ArgumentNullException(NameOf(bytes))
        Dim source As New InMemoryRandomAccessStream()
        Try
            Using writer As New DataWriter(source)
                writer.WriteBytes(bytes)
                Await AsTask(writer.StoreAsync())
                ' 書き込みに使った入れ物を閉じても、流れ（source）は閉じない
                writer.DetachStream()
            End Using
            source.Seek(0)
            Dim document As PdfDocument = Await AsTask(PdfDocument.LoadFromStreamAsync(source))
            Return New PdfDocumentRenderer(source, document)
        Catch
            source.Dispose()
            Throw
        End Try
    End Function

    ''' <summary>ページの数。</summary>
    Friend ReadOnly Property PageCount As Integer
        Get
            Return _pageCount
        End Get
    End Property

    ''' <summary>
    ''' 描いた絵のピクセルの数と、頼んだ幅（<c>DestinationWidth</c>。DIP）の比（0 はまだ測っていない）。WinRT は頼んだ幅に OS の拡大率を掛けて描く
    ''' （プロセスの DPI の扱いによらない。150% の環境で 200 を頼むと 300 ピクセルになった）ので、プロセスで最初に描くときに小さく描いて測り、描いた幅が
    ''' 頼んだピクセルとずれたら測り直す（拡大率を変えたときなど。頼んだ幅が <see cref="MaxRecalibrationWidth"/> を超えるときは、WinRT が幅を切り詰めた
    ''' 結果を比と取り違えないように測り直さない）。複数の描き手・スレッドから読み書きするが、ロックはしない（競合しても、同じ値か次の測り直しで直る程度）。
    ''' </summary>
    Private Shared _pixelsPerDip As Double

    ''' <summary>測り直すのは、頼んだ幅（DIP）がこれ以下のとき。</summary>
    Private Const MaxRecalibrationWidth As Integer = 4000

    ''' <summary>比を測るときに頼む幅（DIP）。</summary>
    Private Const CalibrationWidth As Integer = 100

    ''' <summary>
    ''' ページ（0 から数える）を、幅 pixelWidth（1 以上。物理ピクセル）の絵に描く（高さはページの縦横比で決まる。背景は白。ハイコントラストの配色にしない）。
    ''' 拡大率を変えた直後は、幅が少しずれることがある（呼んだ側は、描く場所に合わせて伸縮して出す）。幅に上限は設けない（大きな絵のメモリと時間を
    ''' 抑えるのは呼んだ側。プレビューは 2,000 物理ピクセルまでにする）。呼んだ側が絵を破棄する。
    ''' </summary>
    Friend Async Function RenderAsync(index As Integer, pixelWidth As Integer) As Task(Of Bitmap)
        If _disposed Then Throw New ObjectDisposedException(NameOf(PdfDocumentRenderer))
        If index < 0 OrElse index >= _pageCount Then Throw New ArgumentOutOfRangeException(NameOf(index))
        If pixelWidth < 1 Then Throw New ArgumentOutOfRangeException(NameOf(pixelWidth))
        If _pixelsPerDip <= 0 Then
            Dim sample As Byte() = Await RenderPngAsync(index, CalibrationWidth)
            If _disposed Then Throw New ObjectDisposedException(NameOf(PdfDocumentRenderer))
            Dim measured As Integer = PngWidth(sample)
            _pixelsPerDip = If(measured > 0, CDbl(measured) / CalibrationWidth, 1.0)
        End If
        Dim request As Integer = CInt(Math.Max(1, Math.Round(pixelWidth / _pixelsPerDip)))
        Dim png As Byte() = Await RenderPngAsync(index, request)
        ' GDI+ の絵は、読み込んだ流れを閉じると使えなくなるので、写しを作って返す
        Dim bitmap As Bitmap
        Using stream As New MemoryStream(png)
            Using decoded As Image = Image.FromStream(stream)
                bitmap = New Bitmap(decoded)
            End Using
        End Using
        If Math.Abs(bitmap.Width - pixelWidth) > 1 AndAlso request <= MaxRecalibrationWidth Then _pixelsPerDip = CDbl(bitmap.Width) / request
        Return bitmap
    End Function

    ''' <summary>ページを、頼んだ幅（DIP）で PNG に描く。</summary>
    Private Async Function RenderPngAsync(index As Integer, dipWidth As Integer) As Task(Of Byte())
        Using page As PdfPage = _document.GetPage(CUInt(index))
            Using target As New InMemoryRandomAccessStream()
                Dim options As New PdfPageRenderOptions()
                options.DestinationWidth = CUInt(dipWidth)
                ' PDF と同じ色で見せる（既定では、ハイコントラストの環境でその配色に替えて描く）
                options.IsIgnoringHighContrast = True
                Await AsTask(page.RenderToStreamAsync(target, options))
                Dim size As UInteger = CUInt(target.Size)
                Using reader As New DataReader(target.GetInputStreamAt(0))
                    Dim loaded As UInteger = Await AsTask(reader.LoadAsync(size))
                    If loaded <> size Then Throw New InvalidOperationException("描いた絵を読み切れませんでした（" & loaded.ToString() & " / " & size.ToString() & " バイト）。")
                    Dim png As Byte() = New Byte(CInt(size) - 1) {}
                    reader.ReadBytes(png)
                    Return png
                End Using
            End Using
        End Using
    End Function

    ''' <summary>PNG の幅（IHDR の幅。PNG でなければ 0）。</summary>
    Private Shared Function PngWidth(png As Byte()) As Integer
        If png Is Nothing OrElse png.Length < 24 OrElse png(0) <> &H89 OrElse png(1) <> &H50 OrElse png(2) <> &H4E OrElse png(3) <> &H47 Then Return 0
        Return (CInt(png(16)) << 24) Or (CInt(png(17)) << 16) Or (CInt(png(18)) << 8) Or CInt(png(19))
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        If _disposed Then Return
        _disposed = True
        _source.Dispose()
    End Sub

    ''' <summary>WinRT の非同期の操作（結果あり）を Task にする（続きは呼んだ側の文脈で動く）。</summary>
    Private Shared Function AsTask(Of T)(operation As IAsyncOperation(Of T)) As Task(Of T)
        Dim completion As New TaskCompletionSource(Of T)(TaskCreationOptions.RunContinuationsAsynchronously)
        operation.Completed =
            Sub(finished As IAsyncOperation(Of T), status As AsyncStatus)
                Try
                    Select Case status
                        Case AsyncStatus.Completed
                            completion.TrySetResult(finished.GetResults())
                        Case AsyncStatus.Canceled
                            completion.TrySetCanceled()
                        Case Else
                            completion.TrySetException(If(finished.ErrorCode, New InvalidOperationException("WinRT の操作が失敗しました。")))
                    End Select
                Catch ex As Exception
                    ' 結果を取り出せなかった（WinRT の失敗。呼んだ側へ渡す）
                    completion.TrySetException(ex)
                End Try
            End Sub
        Return completion.Task
    End Function

    ''' <summary>WinRT の非同期の操作（結果なし）を Task にする。</summary>
    Private Shared Function AsTask(action As IAsyncAction) As Task
        Dim completion As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
        action.Completed =
            Sub(finished As IAsyncAction, status As AsyncStatus)
                Try
                    Select Case status
                        Case AsyncStatus.Completed
                            finished.GetResults()
                            completion.TrySetResult(True)
                        Case AsyncStatus.Canceled
                            completion.TrySetCanceled()
                        Case Else
                            completion.TrySetException(If(finished.ErrorCode, New InvalidOperationException("WinRT の操作が失敗しました。")))
                    End Select
                Catch ex As Exception
                    completion.TrySetException(ex)
                End Try
            End Sub
        Return completion.Task
    End Function

End Class
