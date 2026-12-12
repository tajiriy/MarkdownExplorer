Namespace Settings

    ''' <summary>
    ''' エクスプローラのペイン（一覧 1 つ分の表示。プレビューペインとは別）の並べ方（02 §5.1。M4-170）。タブごとに持ち、最後に選んだものを設定に覚える。
    ''' 並べ方の数・向きは <see cref="Tabs.PaneLayouts"/>。
    ''' </summary>
    Public Enum PaneLayout
        ''' <summary>1 つ（既定）。</summary>
        One
        ''' <summary>2 つを左右に。</summary>
        TwoSideBySide
        ''' <summary>2 つを上下に。</summary>
        TwoStacked
        ''' <summary>3 つを左右に。</summary>
        ThreeSideBySide
        ''' <summary>3 つを上下に。</summary>
        ThreeStacked
    End Enum

End Namespace
