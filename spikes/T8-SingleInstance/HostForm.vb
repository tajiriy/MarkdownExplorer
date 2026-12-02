''' <summary>
''' 常に非表示のメインフォーム（T8）。アプリの寿命と、2 つ目の起動からの要求の受け口だけを受け持つ。
''' 見えるウィンドウ（DocumentForm）は、起動の引数と StartupNextInstance の引数に従ってこのフォームが開く。
''' 最後のウィンドウが閉じたら保存（スナップショットの保存の代わり）をしてから閉じ、アプリを終える。
''' 保存中に次の起動要求が来たら、ウィンドウを開いて終了を取りやめる（04 §10）。
''' </summary>
Public Class HostForm

    Private _options As SpikeOptions
    Private _openCount As Integer
    Private _saving As Boolean

    ''' <summary>表示しようとしても非表示のままにする。ハンドルは作る（StartupNextInstance をこのフォームのスレッドで受けるため）。</summary>
    Protected Overrides Sub SetVisibleCore(value As Boolean)
        If Not IsHandleCreated Then
            CreateHandle()
        End If
        MyBase.SetVisibleCore(False)
    End Sub

    Protected Overrides Sub OnHandleCreated(e As EventArgs)
        MyBase.OnHandleCreated(e)
        ' 起動の引数のウィンドウは、メッセージのループが回り始めてから開く
        _options = SpikeOptions.Parse(Environment.GetCommandLineArgs().Skip(1))
        BeginInvoke(New Action(Sub() OpenDocument(_options)))
    End Sub

    ''' <summary>ウィンドウを開く。保存中（終了処理中）なら、終了を取りやめることになる。</summary>
    Friend Sub OpenDocument(options As SpikeOptions)
        Dim document As New DocumentForm(options)
        AddHandler document.FormClosed, AddressOf Document_FormClosed
        _openCount += 1
        document.Show()
        document.Activate()
        If _saving Then SpikeLog.Write("保存中（終了処理中）に起動要求が来たので、ウィンドウを開いた。保存の後も終了しない")
    End Sub

    Private Async Sub Document_FormClosed(sender As Object, e As FormClosedEventArgs)
        _openCount -= 1
        If _openCount > 0 OrElse _saving Then Return
        _saving = True
        ' 保存の時間は、最初の起動の --save の値を使う（検証用）
        SpikeLog.Write(String.Format("最後のウィンドウが閉じた。保存を始める（{0} ms）", _options.SaveMilliseconds))
        ' 本体では保存はバックグラウンドで行う。その間も UI スレッドは起動要求を受けられる
        Await Task.Delay(_options.SaveMilliseconds)
        _saving = False
        If _openCount > 0 Then
            SpikeLog.Write("保存が終わった。ウィンドウが開いているので終了しない")
            Return
        End If
        SpikeLog.Write("保存が終わった。終了する")
        Close()
    End Sub

End Class
