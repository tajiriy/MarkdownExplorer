Imports MarkdownExplorer.Core.Documents

Namespace Editing

    ''' <summary>
    ''' 簡易編集の変換（02 §7.7、04 §7.4。M4-49）。編集用のパイプライン（行の中の要素にもソースの位置を付ける）で構文木を作り、ブロックとランの対応
    ''' （<see cref="EditMap"/>）を作る。どのスレッドから使ってもよい（UI スレッドからは呼ばない）。
    ''' </summary>
    Public NotInheritable Class EditRendering

        Private Sub New()
        End Sub

        ''' <summary>
        ''' 描かずに対応だけを作る（文字の編集を終えたときの確かめ。04 §7.4）。token は今の目印（同じ形なら、ページの目印をそのまま使い続けるため）。
        ''' </summary>
        ''' <exception cref="DocumentTooComplexException">入れ子が深すぎる（Markdig の上限）。</exception>
        Public Shared Function Check(source As String, token As String) As EditMap
            If source Is Nothing Then Throw New ArgumentNullException(NameOf(source))
            If String.IsNullOrEmpty(token) Then Throw New ArgumentException("目印が空です。", NameOf(token))
            Return EditMap.Build(MarkdownConverter.Parse(source, forEditing:=True), source, token)
        End Function

        ''' <summary>推測できない目印（16 進の 8 文字。生の HTML に書いた属性と区別するため）。</summary>
        Friend Shared Function NewToken() As String
            Return Guid.NewGuid().ToString("N").Substring(0, 8)
        End Function

    End Class

End Namespace
