Namespace Settings

    ''' <summary>
    ''' 画面のフォント（アプリのウィンドウの文字。02 §10、07 §1 #258、M4-12）の既定と範囲。既定は Meiryo UI の 9pt（デザイナのフォントと同じ。M4-11）。
    ''' 大きさは 8〜12pt（設定のページの配置が崩れない範囲）。
    ''' </summary>
    Public NotInheritable Class UiFont

        Private Sub New()
        End Sub

        ''' <summary>既定のフォントの名前（デザイナのフォントと同じ）。</summary>
        Public Const DefaultFamily As String = "Meiryo UI"

        ''' <summary>既定の大きさ（pt）。</summary>
        Public Const DefaultSize As Single = 9.0F

        ''' <summary>大きさの下限・上限（pt）。</summary>
        Public Const MinSize As Single = 8.0F
        Public Const MaxSize As Single = 12.0F

        ''' <summary>フォントの名前をそろえる（前後の空白を除く。空なら既定）。一覧にない名前もそのまま残す（表示のときに <see cref="Choose"/> で代わりの書体にする）。</summary>
        Public Shared Function NormalizeFamily(name As String) As String
            Dim trimmed As String = If(name, "").Trim()
            Return If(trimmed.Length = 0, DefaultFamily, trimmed)
        End Function

        ''' <summary>
        ''' 設定の書体を使えない（入っていない・標準のスタイルがない）ときに、代わりに試す書体（この順。どれもなければ OS のメッセージのフォント。
        ''' Meiryo UI のない Windows のため。02 §10。M4-26）。
        ''' </summary>
        Public Shared ReadOnly Property FallbackFamilies As IReadOnlyList(Of String) = Array.AsReadOnly({DefaultFamily, "Yu Gothic UI"})

        ''' <summary>
        ''' 画面に当てる書体を決める。family（そろえた名前）を使えればその書体、使えなければ <see cref="FallbackFamilies"/> の順に試し、どれも使えなければ
        ''' systemFamily（OS のメッセージのフォント）。find は、名前が使えるならその書体の名前（OS の言語での名前）を、使えなければ Nothing を返す。
        ''' </summary>
        Public Shared Function Choose(family As String, find As Func(Of String, String), systemFamily As String) As String
            If find Is Nothing Then Throw New ArgumentNullException(NameOf(find))
            Dim found As String = find(NormalizeFamily(family))
            If found IsNot Nothing Then Return found
            For Each candidate As String In FallbackFamilies
                found = find(candidate)
                If found IsNot Nothing Then Return found
            Next
            Return systemFamily
        End Function

        ''' <summary>大きさを範囲に収める（数でない値は既定）。</summary>
        Public Shared Function ClampSize(size As Single) As Single
            If Single.IsNaN(size) OrElse Single.IsInfinity(size) Then Return DefaultSize
            Return Math.Min(MaxSize, Math.Max(MinSize, size))
        End Function

    End Class

End Namespace
