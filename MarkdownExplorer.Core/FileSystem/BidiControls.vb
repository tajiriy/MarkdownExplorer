Namespace FileSystem

    ''' <summary>
    ''' 文字の並びを入れ替える双方向の制御文字の判定（1 か所にまとめる。M4-368b）。zip の中のファイルの名前の確かめ（<see cref="RiskyFileTypes"/>）と、設定の取り込みの
    ''' 表示（<c>SettingsTransfer.SafeText</c>）が使う。見せ方（置き換える・取り除く）は使う側が決める。
    ''' </summary>
    Public NotInheritable Class BidiControls

        Private Sub New()
        End Sub

        ''' <summary>双方向の制御文字（U+061C・U+200E・U+200F・U+202A〜U+202E・U+2066〜U+2069）か。</summary>
        Public Shared Function IsBidiControl(c As Char) As Boolean
            Dim code As Integer = AscW(c)
            Return code = &H61C OrElse code = &H200E OrElse code = &H200F OrElse (code >= &H202A AndAlso code <= &H202E) OrElse (code >= &H2066 AndAlso code <= &H2069)
        End Function

    End Class

End Namespace
