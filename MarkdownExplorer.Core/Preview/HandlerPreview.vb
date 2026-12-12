Imports System.Globalization
Imports System.Text

Namespace Preview

    ''' <summary>OS のプレビューハンドラで表示できなかった・表示をやめたわけ（02 §6.2・04 §8。M4-131）。</summary>
    Public Enum HandlerPreviewFailure
        ''' <summary>ハンドラを作れなかった（起動できない・登録が壊れているなど）。</summary>
        CreateFailed
        ''' <summary>ハンドラがファイルを開けなかった（初期化の失敗。壊れている・使用中・読めないなど）。</summary>
        InitializeFailed
        ''' <summary>ハンドラが表示に失敗した（<c>SetWindow</c>・<c>DoPreview</c> の失敗）。</summary>
        PreviewFailed
        ''' <summary>表示した後に、ハンドラのアプリが終わった（落ちた・終了させられた）。</summary>
        Ended
    End Enum

    ''' <summary>
    ''' OS のプレビューハンドラ（Office 等。02 §6.2・04 §8。M4-131）の、待ち・時間切れ・失敗の見分け・「インターネットから来た」印の見方と、ファイル情報に添える文。
    ''' </summary>
    Public NotInheritable Class HandlerPreview

        Private Sub New()
        End Sub

        ''' <summary>表示できたと知らされるのを待つ時間（過ぎたら <see cref="TimedOutNote"/> を出す。その後に表示できたら出す。07 §1 の 387）。</summary>
        Public Shared ReadOnly Property Timeout As TimeSpan = TimeSpan.FromSeconds(20)

        ''' <summary>選んでからハンドラに渡すまでの、待ち時間の下限（↑↓ で通り過ぎるだけの項目で Office のアプリを起動しないため。07 §1 の 389）。</summary>
        Public Shared ReadOnly Property MinimumDelay As TimeSpan = TimeSpan.FromMilliseconds(500)

        ''' <summary>ハンドラが表示するのを待つ間に、ファイル情報に添える文。</summary>
        Public Const PreparingNote As String = "表示の準備をしています…"

        ''' <summary><see cref="Timeout"/> を過ぎても表示できないときに添える文。</summary>
        Public Const TimedOutNote As String = "時間内に表示できませんでした（表示するアプリが応答しません）。表示できたら、ここに出します。F5 でもう一度表示します。"

        ''' <summary>インターネットから来たファイル（<see cref="IsBlockedZone"/>）を渡さないときに添える文（07 §1 の 388）。</summary>
        Public Const InternetNote As String = "インターネットから来たファイルなので、ここでは表示しません（安全のため。標準エクスプローラも表示しません）。" &
                                              "信頼できるファイルなら、ファイルのプロパティで［許可する］にすると表示できます。"

        ''' <summary>
        ''' 表示できなかったとき（わけ failure）に添える文。ハンドラに渡したパス path が長ければ（<see cref="LongPathLength"/> より長い。開く・表示するところで
        ''' 失敗したとき）、そのためかもしれないと添える。
        ''' </summary>
        Public Shared Function FailedNote(failure As HandlerPreviewFailure, path As String) As String
            Dim note As String = FailedNote(failure)
            If (failure = HandlerPreviewFailure.InitializeFailed OrElse failure = HandlerPreviewFailure.PreviewFailed) AndAlso
               path IsNot Nothing AndAlso path.Length > LongPathLength Then
                note &= "パスが長い（" & path.Length.ToString(CultureInfo.InvariantCulture) & " 文字）ためかもしれません（Office のアプリは、長いパスのファイルを開けません）。"
            End If
            Return note
        End Function

        ''' <summary>表示できなかった・表示をやめたとき（わけ failure）に添える文。</summary>
        Public Shared Function FailedNote(failure As HandlerPreviewFailure) As String
            Select Case failure
                Case HandlerPreviewFailure.CreateFailed
                    Return "この種類を表示するアプリ（プレビューハンドラ）を起動できませんでした。"
                Case HandlerPreviewFailure.InitializeFailed
                    Return "表示するアプリが、このファイルを開けませんでした（壊れている、ほかのアプリが使用中、読めない、など）。"
                Case HandlerPreviewFailure.Ended
                    Return "表示していたアプリが終了しました。F5 でもう一度表示します。"
            End Select
            Return "表示するアプリが、このファイルを表示できませんでした。"
        End Function

        ''' <summary>
        ''' 表示を終えたハンドラを残して使い回す時間（02 §6.2・04 §8。M4-145）。ハンドラを使わない設定なら 0（残しているものもすぐ解放する）。
        ''' </summary>
        Public Shared Function KeepAliveFor(settings As Settings.PreviewSettings) As TimeSpan
            If settings Is Nothing Then Throw New ArgumentNullException(NameOf(settings))
            If Not settings.UsePreviewHandlers Then Return TimeSpan.Zero
            Return TimeSpan.FromMinutes(settings.KeepHandlerMinutes)
        End Function

        ''' <summary>
        ''' 初期化し直しで新しい中身を出すことを確かめたハンドラ（Excel・Word・PowerPoint の previewer。拡張子の新旧〔.xlsx と .xls など〕で同じ CLSID。
        ''' 技術検証。04 §8 の「使い回し」。07 §1 の 403）。
        ''' </summary>
        Private Shared ReadOnly ReusableHandlers As Guid() = {
            New Guid("00020827-0000-0000-C000-000000000046"),
            New Guid("84F66100-FF7C-4FB4-B0C0-02CD7FB668FE"),
            New Guid("65235197-874B-4A07-BDC5-E65EA825B718")}

        ''' <summary>
        ''' ハンドラ clsid を、表示を終えた後に残して使い回してよいか（確かめた Office の 3 つだけ。ほかのハンドラは、初期化し直しを無視して前の中身を
        ''' 出すものを見分けられないので、今までどおり解放する。04 §8）。
        ''' </summary>
        Public Shared Function IsReusableHandler(clsid As Guid) As Boolean
            Return Array.IndexOf(ReusableHandlers, clsid) >= 0
        End Function

        ''' <summary>
        ''' hresult が、ハンドラのプロセスが落ちた・切れたことを表すか（<c>RPC_E_SERVER_DIED</c>・<c>RPC_E_DISCONNECTED</c>・<c>RPC_E_SERVER_DIED_DNE</c>・
        ''' <c>CO_E_OBJNOTCONNECTED</c>・<c>RPC_S_SERVER_UNAVAILABLE</c>）。残したハンドラの初期化し直しがこれで失敗したら、作り直すだけで使い回しは続ける（04 §8）。
        ''' </summary>
        Public Shared Function IsDisconnected(hresult As Integer) As Boolean
            Select Case hresult
                Case &H80010007, &H80010108, &H80010012, &H800401FD, &H800706BA
                    Return True
            End Select
            Return False
        End Function

        ''' <summary>
        ''' hresult が、ハンドラが初期化し直しを受け付けないことを表すか（<c>HRESULT_FROM_WIN32(ERROR_ALREADY_INITIALIZED)</c>・<c>E_UNEXPECTED</c>）。
        ''' 残したハンドラの初期化し直しがこれで失敗し、新しく作ったものが初期化できたら、そのハンドラは使い回さない（04 §8）。
        ''' </summary>
        Public Shared Function RefusesReinitialize(hresult As Integer) As Boolean
            Return hresult = &H800704DF OrElse hresult = &H8000FFFF
        End Function

        ''' <summary>
        ''' 選んでから configured（設定の待ち時間。02 §6.1）待った後に、ハンドラに渡す前に足して待つ時間（<see cref="MinimumDelay"/> に足りない分。足りていれば 0）。
        ''' </summary>
        Public Shared Function ExtraDelay(configured As TimeSpan) As TimeSpan
            If configured >= MinimumDelay Then Return TimeSpan.Zero
            If configured < TimeSpan.Zero Then Return MinimumDelay
            Return MinimumDelay - configured
        End Function

        ''' <summary>
        ''' ハンドラの作成が hresult で失敗したとき、何度試しても同じか（登録がない・壊れている・実行ファイルがない・インターフェイスがない。その CLSID は
        ''' アプリを終えるまで使わない。04 §8）。サーバーの起動の失敗・切断・メモリ不足などは、次に選んだときにまた試すので False。
        ''' </summary>
        Public Shared Function IsLastingFailure(hresult As Integer) As Boolean
            Select Case hresult
                Case REGDB_E_CLASSNOTREG, CO_E_APPNOTFOUND, CLASS_E_CLASSNOTAVAILABLE, E_NOINTERFACE,
                     HRESULT_FILE_NOT_FOUND, HRESULT_PATH_NOT_FOUND, HRESULT_BAD_EXE_FORMAT
                    Return True
            End Select
            Return False
        End Function

        Private Const REGDB_E_CLASSNOTREG As Integer = &H80040154
        Private Const CO_E_APPNOTFOUND As Integer = &H800401F5
        Private Const CLASS_E_CLASSNOTAVAILABLE As Integer = &H80040111
        Private Const E_NOINTERFACE As Integer = &H80004002
        Private Const HRESULT_FILE_NOT_FOUND As Integer = &H80070002
        Private Const HRESULT_PATH_NOT_FOUND As Integer = &H80070003
        Private Const HRESULT_BAD_EXE_FORMAT As Integer = &H800700C1

        ''' <summary>
        ''' 表示できなかったときに、パスが長いためかもしれないと添える長さ（これより長いパス。Excel が開けるパスの上限。04 §8）。Office のアプリは長いパスの
        ''' ファイルを開けない（M4-136 のアプリでの確認で、319 文字のパスの docx・xlsx を表示できず、短い名前〔8.3〕のパスで渡しても同じだった）。
        ''' </summary>
        Public Const LongPathLength As Integer = 218

        ''' <summary>ハンドラに渡さないゾーンの下限（3 = インターネット。4 = 制限付き）。</summary>
        Private Const InternetZone As Integer = 3

        ''' <summary>
        ''' 「インターネットから来た」印（<c>Zone.Identifier</c> の中身。ない・写さないなら Nothing）のファイルを、ハンドラに渡さないか（ゾーンがインターネット・
        ''' 制限付き。2025 年 10 月の Windows の更新から、標準エクスプローラもプレビューしない。02 §6.2・07 §1 の 388）。印はあるのにゾーンを読み取れないときも
        ''' 渡さない（安全な側に倒す）。
        ''' </summary>
        Public Shared Function IsBlockedZone(mark As Byte()) As Boolean
            If mark Is Nothing Then Return False
            Dim zone As Integer? = ZoneOf(mark)
            Return Not zone.HasValue OrElse zone.Value >= InternetZone
        End Function

        ''' <summary>印の中身の <c>ZoneId=</c> の値（ない・数でないなら Nothing）。UTF-16（BOM あり）と、ASCII と同じ並びの文字コード（UTF-8・ANSI）を読む。</summary>
        Public Shared Function ZoneOf(mark As Byte()) As Integer?
            If mark Is Nothing Then Return Nothing
            Dim text As String
            If mark.Length >= 2 AndAlso mark(0) = &HFF AndAlso mark(1) = &HFE Then
                text = Encoding.Unicode.GetString(mark, 2, mark.Length - 2)
            ElseIf mark.Length >= 3 AndAlso mark(0) = &HEF AndAlso mark(1) = &HBB AndAlso mark(2) = &HBF Then
                text = Encoding.UTF8.GetString(mark, 3, mark.Length - 3)
            Else
                text = Encoding.UTF8.GetString(mark)
            End If
            For Each line As String In text.Split({vbCr, vbLf}, StringSplitOptions.RemoveEmptyEntries)
                Dim separator As Integer = line.IndexOf("="c)
                If separator <= 0 Then Continue For
                If Not String.Equals(line.Substring(0, separator).Trim(), "ZoneId", StringComparison.OrdinalIgnoreCase) Then Continue For
                Dim value As Integer
                If Integer.TryParse(line.Substring(separator + 1).Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, value) Then Return value
                Return Nothing
            Next
            Return Nothing
        End Function

    End Class

End Namespace
