Imports System.IO
Imports MarkdownExplorer.Core.FileSystem

Namespace Viewer

    ''' <summary>自動リロードで読めなかったときの扱い（02 §7.4。M2-44）。</summary>
    Public Enum ReloadFailureKind
        ''' <summary>見つからない（削除・移動された）。最後の表示を残して知らせる。</summary>
        Gone
        ''' <summary>共有違反・アクセス拒否など（書いている途中）。間を置いてやり直す。</summary>
        Retry
        ''' <summary>それ以外（やり直しても変わらない）。前の表示を残す。</summary>
        Keep
    End Enum

    ''' <summary>
    ''' ビューワの自動リロード（02 §7.4。M2-44）の判断。表示中の文書のフォルダを監視し、文書に関わる知らせだけを受ける。知らせは、最後の知らせから
    ''' <see cref="QuietMilliseconds"/> 待ってから 1 回にまとめて読む（<see cref="ReloadDebounce"/>）。読めなければ、<see cref="RetryDelayMilliseconds"/> の間を置いて
    ''' <see cref="RetryCount"/> 回までやり直す。
    ''' </summary>
    Public NotInheritable Class AutoReload

        Private Sub New()
        End Sub

        ''' <summary>最後の知らせから読むまでの待ち（ミリ秒。エディタの保存は知らせが続けて届き、途中の内容を描かないため）。</summary>
        Public Const QuietMilliseconds As Integer = 200

        ''' <summary>知らせが続いても、最初の知らせからこれだけたてば読む（ミリ秒。書き続けられるファイルでも、描き直しが止まったままにならないように）。</summary>
        Public Const MaxWaitMilliseconds As Integer = 2000

        ''' <summary>読めなかったときにやり直す回数。</summary>
        Public Const RetryCount As Integer = 3

        ''' <summary>やり直すまでの間（ミリ秒）。</summary>
        Public Const RetryDelayMilliseconds As Integer = 500

        ''' <summary>
        ''' フォルダの変更の知らせが、文書に関わるか。changedPath は変更の後のパス、oldPath は名前の変更の前のパス（名前の変更でなければ Nothing）。
        ''' どちらかが文書のパスなら関わる（置き換えによる保存は、文書への名前の変更・文書の削除として届く。文書から別の名前への変更は、移動として扱う）。
        ''' 大文字小文字は区別しない。
        ''' </summary>
        Public Shared Function Touches(documentPath As String, changedPath As String, oldPath As String) As Boolean
            If String.IsNullOrEmpty(documentPath) Then Return False
            Return SamePath(documentPath, changedPath) OrElse SamePath(documentPath, oldPath)
        End Function

        Private Shared Function SamePath(a As String, b As String) As Boolean
            If String.IsNullOrEmpty(b) Then Return False
            Return String.Equals(a.TrimEnd("\"c), b.TrimEnd("\"c), StringComparison.OrdinalIgnoreCase)
        End Function

        ''' <summary>読み直しで起きた失敗の扱い（見つからない → <see cref="ReloadFailureKind.Gone"/>、共有違反・アクセス拒否など → やり直し、それ以外は前の表示を残す）。</summary>
        Public Shared Function Classify(failure As Exception) As ReloadFailureKind
            If failure Is Nothing Then Throw New ArgumentNullException(NameOf(failure))
            If TypeOf failure Is FileNotFoundException OrElse TypeOf failure Is DirectoryNotFoundException Then Return ReloadFailureKind.Gone
            If TypeOf failure Is PathTooLongException Then Return ReloadFailureKind.Keep
            If TypeOf failure Is IOException OrElse TypeOf failure Is UnauthorizedAccessException Then Return ReloadFailureKind.Retry
            Return ReloadFailureKind.Keep
        End Function

    End Class

    ''' <summary>
    ''' ファイルの版（大きさと更新日時。M2-44a）。読み直す前に、表示したときから変わったかを見る（プレビューは、表示中のフォルダの監視〔属性の変化も知らせる〕を
    ''' 使うので、クラウドのみ⇔ローカルの切り替わり・隠し属性の変化などの、中身の変わらない知らせでは読み直さないように）。
    ''' </summary>
    Public NotInheritable Class FileStamp

        Public Sub New(size As Long, lastWriteTimeUtc As DateTime)
            Me.Size = size
            Me.LastWriteTimeUtc = lastWriteTimeUtc
        End Sub

        Public ReadOnly Property Size As Long
        Public ReadOnly Property LastWriteTimeUtc As DateTime

        ''' <summary>項目の情報から作る。</summary>
        Public Shared Function [For](entry As FileEntry) As FileStamp
            If entry Is Nothing Then Throw New ArgumentNullException(NameOf(entry))
            Return New FileStamp(entry.Size, entry.LastWriteTimeUtc)
        End Function

        ''' <summary>同じ版か（大きさと更新日時が同じ）。other が Nothing なら違う。</summary>
        Public Function SameAs(other As FileStamp) As Boolean
            Return other IsNot Nothing AndAlso other.Size = Size AndAlso other.LastWriteTimeUtc = LastWriteTimeUtc
        End Function

    End Class

    ''' <summary>
    ''' 自動リロードの知らせのまとめ（M2-44）。知らせを受けた時刻から、読む時刻を決める（最後の知らせから <see cref="AutoReload.QuietMilliseconds"/> 後。
    ''' ただし最初の知らせから <see cref="AutoReload.MaxWaitMilliseconds"/> を超えない）。時刻はミリ秒（単調に増える時計の値）で受け取る。UI スレッドだけで使う。
    ''' </summary>
    Public NotInheritable Class ReloadDebounce

        Private _first As Long
        Private _last As Long

        ''' <summary>読むのを待っている知らせがある。</summary>
        Public ReadOnly Property Pending As Boolean

        ''' <summary>知らせを受けた。</summary>
        Public Sub Notify(now As Long)
            If Not Pending Then
                _first = now
                _Pending = True
            End If
            _last = now
        End Sub

        ''' <summary>読むまでの残り（ミリ秒。0 なら今読む）。待っている知らせがなければ -1。</summary>
        Public Function DelayUntilDue(now As Long) As Integer
            If Not Pending Then Return -1
            Dim due As Long = Math.Min(_last + AutoReload.QuietMilliseconds, _first + AutoReload.MaxWaitMilliseconds)
            Return CInt(Math.Max(0L, Math.Min(due - now, CLng(AutoReload.MaxWaitMilliseconds))))
        End Function

        ''' <summary>待っている知らせを捨てる（読み始めたとき・文書を替えたとき）。</summary>
        Public Sub Clear()
            _Pending = False
        End Sub

    End Class

End Namespace
