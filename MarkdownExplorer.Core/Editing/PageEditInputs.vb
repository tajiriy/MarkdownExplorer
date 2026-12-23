Imports MarkdownExplorer.Core.Documents

Namespace Editing

    ''' <summary>
    ''' 編集モードで、ページが出している入力欄・直しているものと、ホストが頼んだ入力欄の状態（04 §7.4 の「ページは信頼しない」。M4-363b）。いつも一緒に
    ''' 書き換わる・一緒に初期化される組をまとめたもの: ページが知らせた直しているもの（<see cref="Kind"/>・<see cref="EditingRun"/>）と、ページに頼んだ入力欄
    ''' （足す入力欄・Markdown を追加・図の編集・ソースの編集）。確定は、頼んだものと目印などが合うものだけを受ける（受ける判定は各要求の <c>Matches</c>）。
    ''' UI スレッドだけで使う（ロックはしない）。
    ''' </summary>
    Public NotInheritable Class PageEditInputs

        ''' <summary>ページが知らせた、直しているもの（ランの文字・ソースの編集の入力欄・なし）。</summary>
        Public Property Kind As PageEditStateKind = PageEditStateKind.None

        ''' <summary>ページが知らせた、文字を直しているラン（直していなければ -1。操作の前に、その編集を終える。M4-124）。</summary>
        Public Property EditingRun As Integer = -1

        ''' <summary>出している足す入力欄（ページに頼んだもの。確定は、これと番号などの合うものだけを受ける。出していなければ Nothing。M4-125）。</summary>
        Public Property Insert As PageEditInsert

        ''' <summary>出している Markdown を追加の入力欄の足す所（出していなければ Nothing。M4-127）。</summary>
        Public Property Markdown As MarkdownInsertRequest

        ''' <summary>出している図の編集の図（出していなければ Nothing。M4-128）。</summary>
        Public Property Diagram As DiagramEditRequest

        ''' <summary>出している「ソースを編集」の入力欄のブロック（出していなければ Nothing。M4-294）。</summary>
        Public Property Source As SourceEditRequest

        ''' <summary>頼んだ入力欄の要求（足す・Markdown を追加・図・ソース）をすべて消す。</summary>
        Public Sub ClearRequests()
            Insert = Nothing
            Markdown = Nothing
            Diagram = Nothing
            Source = Nothing
        End Sub

        ''' <summary>本文を描いた・描き直した・ページを読み直した・編集を始めた/終えたとき: 直しているものをなしにし、頼んだ入力欄をすべて消す。</summary>
        Public Sub Reset()
            Kind = PageEditStateKind.None
            EditingRun = -1
            ClearRequests()
        End Sub

        ''' <summary>
        ''' ページが「直しているものが替わった」と知らせた。直しているものを書き換え（<paramref name="run"/> は、ランの文字のときだけ残す）、前の
        ''' 直しているものを返す。ソースの編集の入力欄を閉じたとき（前がソースで、今はなし）は、頼んだ入力欄の要求も消す（確定は先に届いている）。
        ''' </summary>
        Public Function ApplyState(newKind As PageEditStateKind, run As Integer) As PageEditStateKind
            Dim previous As PageEditStateKind = Kind
            Kind = newKind
            EditingRun = If(newKind = PageEditStateKind.Run, run, -1)
            If newKind = PageEditStateKind.None AndAlso previous = PageEditStateKind.Source Then ClearRequests()
            Return previous
        End Function

    End Class

    ''' <summary>Markdown を追加の入力欄を頼んだ足す所（M4-127）。</summary>
    Public NotInheritable Class MarkdownInsertRequest

        Public Sub New(token As String, block As Integer, below As Boolean)
            Me.Token = token
            Me.Block = block
            Me.Below = below
        End Sub

        Public ReadOnly Property Token As String

        ''' <summary>足す所のブロック（文書の直下のブロック。文書の最後は -1）。</summary>
        Public ReadOnly Property Block As Integer

        Public ReadOnly Property Below As Boolean

        ''' <summary>確定（Markdown を追加のもの）が、この入力欄のもの（目印・ブロック・上か下かが合う）か。</summary>
        Public Function Matches(source As PageEditSource) As Boolean
            Return source IsNot Nothing AndAlso source.Insert AndAlso String.Equals(source.Token, Token, StringComparison.Ordinal) AndAlso
                source.Block = Block AndAlso source.Below = Below
        End Function

    End Class

    ''' <summary>「ソースを編集」を頼んだブロック（M4-294）。</summary>
    Public NotInheritable Class SourceEditRequest

        Public Sub New(token As String, block As Integer)
            Me.Token = token
            Me.Block = block
        End Sub

        Public ReadOnly Property Token As String

        Public ReadOnly Property Block As Integer

        ''' <summary>確定（ふつうのソースの編集のもの）が、この入力欄のもの（目印・ブロックが合う）か。</summary>
        Public Function Matches(source As PageEditSource) As Boolean
            Return source IsNot Nothing AndAlso Not source.Insert AndAlso String.Equals(source.Token, Token, StringComparison.Ordinal) AndAlso source.Block = Block
        End Function

    End Class

    ''' <summary>図の編集を頼んだ図（M4-128）。</summary>
    Public NotInheritable Class DiagramEditRequest

        Public Sub New(token As String, block As Integer)
            Me.Token = token
            Me.Block = block
        End Sub

        Public ReadOnly Property Token As String

        Public ReadOnly Property Block As Integer

        ''' <summary>確定が、この図のもの（目印・ブロックが合う）か。</summary>
        Public Function Matches(diagram As PageEditDiagram) As Boolean
            Return diagram IsNot Nothing AndAlso diagram.Text IsNot Nothing AndAlso String.Equals(diagram.Token, Token, StringComparison.Ordinal) AndAlso
                diagram.Block = Block
        End Function

    End Class

End Namespace
