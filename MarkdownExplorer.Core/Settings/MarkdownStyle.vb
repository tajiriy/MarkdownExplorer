Namespace Settings

    ''' <summary>
    ''' 本文（プレビュー・ビューワ）のスタイル（02 §7.4。07 §1 #260。M4-14）。どちらにもライトとダークがある（配色は <see cref="ViewerTheme"/>）。
    ''' </summary>
    Public Enum MarkdownStyle
        ''' <summary>読みやすさ重視（既定）。github-markdown-css の上に <c>css/readable.css</c> を重ねる（読むための字体・広めの行間・1 行の長さを抑える）。</summary>
        Readable
        ''' <summary>GitHub（github-markdown-css のまま。M3 までの見た目）。</summary>
        GitHub
    End Enum

End Namespace
