Namespace FullText

    ''' <summary>本文索引で使うパスの小さな道具。</summary>
    Friend NotInheritable Class FullTextPaths

        Private Sub New()
        End Sub

        ''' <summary>
        ''' path の祖先のフォルダ（区切り文字で切った前の部分。<c>D:</c> は <c>D:\</c> でも見る）のどれかが folders にあるか。パスの深さの数だけ引く
        ''' （フォルダの数をなめない。数万件のパスを数千のフォルダと比べても遅くならないように。B-FT-04）。folders は大文字小文字を区別しない比べ方の集合を渡す。
        ''' </summary>
        Public Shared Function HasAncestorIn(path As String, folders As ISet(Of String)) As Boolean
            If folders.Count = 0 OrElse String.IsNullOrEmpty(path) Then Return False
            Dim limit As Integer = path.Length
            While limit > 0
                Dim cut As Integer = path.LastIndexOf("\"c, limit - 1)
                If cut <= 0 Then Return False
                Dim parent As String = path.Substring(0, cut)
                If folders.Contains(parent) Then Return True
                ' ドライブの直下（D:\x）の親は、D:\ の形で持っていることがある
                If cut = 2 AndAlso parent(1) = ":"c AndAlso folders.Contains(parent & "\") Then Return True
                limit = cut
            End While
            Return False
        End Function

    End Class

End Namespace
