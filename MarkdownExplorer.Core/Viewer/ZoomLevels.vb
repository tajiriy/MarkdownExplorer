Imports System.Globalization

Namespace Viewer

    ''' <summary>
    ''' 本文の表示の倍率（ズーム。02 §7.4・03 §5.2。M2-45）。Ctrl + ホイール・Ctrl+±で、決まった段階を 1 つずつ上下する（Edge・Chrome と同じ段階）。
    ''' Ctrl+0 で 100% に戻す。
    ''' </summary>
    Public NotInheritable Class ZoomLevels

        Private Sub New()
        End Sub

        ''' <summary>段階（倍率。小さい順）。</summary>
        Private Shared ReadOnly Steps As Double() = {0.25, 0.33, 0.5, 0.67, 0.75, 0.8, 0.9, 1.0, 1.1, 1.25, 1.5, 1.75, 2.0, 2.5, 3.0, 4.0, 5.0}

        ''' <summary>100%。</summary>
        Public Const Normal As Double = 1.0

        ''' <summary>いちばん小さい倍率。</summary>
        Public Shared ReadOnly Property Minimum As Double
            Get
                Return Steps(0)
            End Get
        End Property

        ''' <summary>いちばん大きい倍率。</summary>
        Public Shared ReadOnly Property Maximum As Double
            Get
                Return Steps(Steps.Length - 1)
            End Get
        End Property

        ''' <summary>
        ''' current から 1 段階上げた（zoomIn が False なら下げた）倍率。current が段階の間なら、その向きで次の段階にする。端ではそのまま。
        ''' 数でない・範囲の外の値は、範囲に収めてから数える。
        ''' </summary>
        Public Shared Function [Step](current As Double, zoomIn As Boolean) As Double
            Dim value As Double = Clamp(current)
            If zoomIn Then
                For Each level As Double In Steps
                    If level > value + Tolerance Then Return level
                Next
                Return Maximum
            End If
            For index As Integer = Steps.Length - 1 To 0 Step -1
                If Steps(index) < value - Tolerance Then Return Steps(index)
            Next
            Return Minimum
        End Function

        ''' <summary>範囲（25%〜500%）に収める（保存した値を戻すとき。数でなければ 100%）。</summary>
        Public Shared Function Clamp(value As Double) As Double
            If Double.IsNaN(value) OrElse Double.IsInfinity(value) Then Return Normal
            Return Math.Max(Minimum, Math.Min(Maximum, value))
        End Function

        ''' <summary>100% か（段階の丸めの誤差は同じとみなす）。</summary>
        Public Shared Function IsNormal(value As Double) As Boolean
            Return Math.Abs(value - Normal) < Tolerance
        End Function

        ''' <summary>画面に出す倍率（「125%」の形。整数に丸める）。</summary>
        Public Shared Function Describe(value As Double) As String
            Return Math.Round(Clamp(value) * 100, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture) & "%"
        End Function

        ''' <summary>段階を同じとみなす差（WebView2 の倍率は丸められて戻るため）。</summary>
        Private Const Tolerance As Double = 0.005

    End Class

End Namespace
