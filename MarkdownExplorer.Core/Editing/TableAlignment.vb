Imports System.Text.RegularExpressions

Namespace Editing

    ''' <summary>
    ''' 表（パイプテーブル）のソースの扱い（02 §7.7 の「列の寄せ」「数値の列を右寄せ」、04 §7.4。M4-49・M4-51）。
    ''' </summary>
    Public NotInheritable Class TableAlignment

        Private Sub New()
        End Sub

        ''' <summary>
        ''' 区切りの行の形（<c>|</c>・<c>:</c>・<c>-</c>・空白だけで、<c>-</c> を含む。引用の中の表は、行頭の <c>&gt;</c> を許す。リストの中の表は字下げ）。
        ''' </summary>
        Private Shared ReadOnly DelimiterRow As New Regex("^(\s*>)*[\s|:\-]*-[\s|:\-]*$", RegexOptions.CultureInvariant)

        ''' <summary>line が表の区切りの行か（<c>|:--|--:|</c> など）。</summary>
        Public Shared Function IsDelimiterRow(line As String) As Boolean
            Return line IsNot Nothing AndAlso DelimiterRow.IsMatch(line)
        End Function

    End Class

End Namespace
