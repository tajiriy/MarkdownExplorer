Namespace FileSystem

    ''' <summary>書き出す前の確かめの結果（<see cref="VirtualDropLimits.Check"/>）。</summary>
    Public Enum VirtualDropProblem
        ''' <summary>書き出せる。</summary>
        None
        ''' <summary>項目が多すぎる。</summary>
        TooManyItems
        ''' <summary>渡された大きさの合計が、上限を超える。</summary>
        TooLarge
        ''' <summary>渡された大きさの合計が、書き出す先の空きを超える。</summary>
        NoSpace
    End Enum

    ''' <summary>
    ''' 実体のないもの（メール・添付ファイル・ブラウザの画像など。02 §5.4）を一時フォルダへ書き出すときの上限（S-24。M4-323）。書き出しは DragDrop・貼り付けの中
    ''' （UI スレッド）で、取り消せずに行うので、数 GB を渡されても止まらないよう、書き出す前に件数と大きさの合計を空きと比べ、書きながらも合計を数える。
    ''' ファイルには触れない（空きは呼び出し側が渡す）。
    ''' </summary>
    Public NotInheritable Class VirtualDropLimits

        Private Sub New()
        End Sub

        ''' <summary>1 回に受け取る項目（フォルダを含む）の数の上限。</summary>
        Public Const MaxItems As Integer = 10000

        ''' <summary>1 回に書き出す中身の合計の上限（2GB。大きいものは、ファイルとして落としてもらう）。</summary>
        Public Const MaxTotalBytes As Long = 2L * 1024 * 1024 * 1024

        ''' <summary>
        ''' 書き出す前の確かめ。itemCount は項目の数、declaredBytes は元のアプリが渡した大きさの合計（渡さない項目は 0 として数える）、freeBytes は書き出す先の空き
        ''' （分からなければ Nothing）。
        ''' </summary>
        Public Shared Function Check(itemCount As Integer, declaredBytes As Long, freeBytes As Long?) As VirtualDropProblem
            If itemCount > MaxItems Then Return VirtualDropProblem.TooManyItems
            If declaredBytes > MaxTotalBytes Then Return VirtualDropProblem.TooLarge
            If freeBytes.HasValue AndAlso declaredBytes > freeBytes.Value Then Return VirtualDropProblem.NoSpace
            Return VirtualDropProblem.None
        End Function

        ''' <summary>問題 problem を利用者に知らせる文（<see cref="VirtualDropProblem.None"/> は空）。</summary>
        Public Shared Function Describe(problem As VirtualDropProblem) As String
            Select Case problem
                Case VirtualDropProblem.TooManyItems
                    Return "項目が多すぎます（" & MaxItems.ToString(Globalization.CultureInfo.InvariantCulture) & " 件まで）"
                Case VirtualDropProblem.TooLarge
                    Return "大きすぎます（合計 2GB まで。大きいものは、ファイルとして落としてください）"
                Case VirtualDropProblem.NoSpace
                    Return "一時フォルダの空きが足りません"
                Case Else
                    Return ""
            End Select
        End Function

        ''' <summary>
        ''' 書き出した合計 written バイトの後に、次の項目（大きさ size バイト）を書けるか。合計の上限を超えるなら False。
        ''' </summary>
        Public Shared Function CanWrite(written As Long, size As Long) As Boolean
            Return size >= 0 AndAlso written >= 0 AndAlso written + size <= MaxTotalBytes
        End Function

    End Class

End Namespace
