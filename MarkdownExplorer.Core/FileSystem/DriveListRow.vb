Imports MarkdownExplorer.Core.Index

Namespace FileSystem

    ''' <summary>ドライブの一覧の行の空きの状態（合計サイズ・空き領域の列と、プレビューの知らせを決める。02 §5.7。M4-267）。</summary>
    Public Enum DriveSpaceState
        ''' <summary>最初の問い合わせの間（「確認中…」）。</summary>
        Pending
        ''' <summary>取れた（問い合わせ直している間も、前の値のまま）。</summary>
        Known
        ''' <summary>取れなかった（メディアのないドライブ・切断・アクセス拒否・合計が 0）。</summary>
        Unavailable
        ''' <summary>CD・DVD のドライブ（空きを問い合わせない）。</summary>
        Optical
    End Enum

    ''' <summary>
    ''' ドライブ／ネットワークの一覧（02 §5.7）の 1 行: サイドバーのドライブ・共有の項目 1 つ（デスクトップ・ダウンロードは並べない）。名前・種類・合計サイズ・
    ''' 空き領域の列の文字と、プレビューで中を読んでよいかを決める。作った後は変えない（空きや名前が届いたら、行を作り直す。M4-267）。
    ''' </summary>
    Public NotInheritable Class DriveListRow

        ''' <summary>
        ''' root はドライブ・共有の場所（サイドバーの項目のパス。<c>C:\</c>・<c>\\nas\share</c>）、name は名前の列の文字（サイドバーの項目の文字）、
        ''' typeName はシェルの種類の名前（取れていなければ Nothing か空）、iconIndex はシステムのイメージリストの番号（取れていなければ -1）、
        ''' space は空き（取れていなければ Nothing。state が Known でなければ捨てる）、state は空きの状態、order はサイドバーでの順（0 から）。
        ''' </summary>
        Public Sub New(root As String, name As String, typeName As String, iconIndex As Integer, space As DriveSpace, state As DriveSpaceState, order As Integer)
            If String.IsNullOrEmpty(root) Then Throw New ArgumentException("場所がありません。", NameOf(root))
            Me.Root = root
            Me.Name = If(name, "")
            Me.TypeName = typeName
            Me.IconIndex = iconIndex
            ' 合計サイズ・空き領域の列と並べ替えは、取れた行だけが値を持つ（前に取った値が残ったまま CD・DVD と分かった行などに、数を出さない。M4-276）
            Me.Space = If(state = DriveSpaceState.Known, space, Nothing)
            Me.State = state
            Me.Order = order
        End Sub

        ''' <summary>ドライブ・共有の場所（サイドバーの項目のパス）。</summary>
        Public ReadOnly Property Root As String

        ''' <summary>名前の列の文字（表示名。共有はパス。取れるまでは仮の名前）。</summary>
        Public ReadOnly Property Name As String

        ''' <summary>シェルの種類の名前（取れていなければ Nothing か空）。</summary>
        Public ReadOnly Property TypeName As String

        ''' <summary>システムのイメージリストのアイコンの番号（取れていなければ -1）。</summary>
        Public ReadOnly Property IconIndex As Integer

        ''' <summary>空き（取れていなければ Nothing。状態が <see cref="DriveSpaceState.Known"/> の行だけが持つ）。</summary>
        Public ReadOnly Property Space As DriveSpace

        ''' <summary>空きの状態。</summary>
        Public ReadOnly Property State As DriveSpaceState

        ''' <summary>サイドバーでの順（名前の昇順の並び。同じ値の行の並び）。</summary>
        Public ReadOnly Property Order As Integer

        ''' <summary>種類の列の文字（シェルの種類の名前。取れていなければ、共有は「ネットワークの共有」、それ以外は「ドライブ」）。</summary>
        Public ReadOnly Property TypeText As String
            Get
                If Not String.IsNullOrEmpty(TypeName) Then Return TypeName
                Return If(RootPath.IsUnc(Root), "ネットワークの共有", "ドライブ")
            End Get
        End Property

        ''' <summary>合計サイズの列の文字（取れていなければ空）。</summary>
        Public ReadOnly Property TotalText As String
            Get
                Return If(Space Is Nothing, "", Space.TotalText)
            End Get
        End Property

        ''' <summary>空き領域の列の数の文字（取れていなければ空）。</summary>
        Public ReadOnly Property FreeText As String
            Get
                Return If(Space Is Nothing, "", Space.FreeText)
            End Get
        End Property

        ''' <summary>プレビューで中を読んでよい（空きを取れた行だけ。メディアのないドライブ・止まった NAS を読みに行かない。02 §5.7）。</summary>
        Public ReadOnly Property CanPreview As Boolean
            Get
                Return State = DriveSpaceState.Known
            End Get
        End Property

        ''' <summary>中を読まないときのプレビューの知らせ（読んでよい行なら Nothing。02 §5.7）。</summary>
        Public ReadOnly Property PreviewNote As String
            Get
                Select Case State
                    Case DriveSpaceState.Pending
                        Return "確認中…"
                    Case DriveSpaceState.Unavailable
                        Return "開けません（ディスクがないか、つながりません）"
                    Case DriveSpaceState.Optical
                        Return "CD・DVD は、開くと中を出します"
                    Case Else
                        Return Nothing
                End Select
            End Get
        End Property

        ''' <summary>
        ''' 空きの状態を決める。space は今出している空き（Nothing なら取れていない）、answered は空きの問い合わせの答えが一度でも届いたか、kindKnown は
        ''' ドライブの種類（CD・DVD か）を確かめたか、optical は CD・DVD のドライブか。CD・DVD の空きは Nothing で返るので、種類を確かめるまでは
        ''' 取れなかったと決めない（CD・DVD のドライブに「開けません」を一瞬出さないため）。
        ''' </summary>
        Public Shared Function StateOf(space As DriveSpace, answered As Boolean, kindKnown As Boolean, optical As Boolean) As DriveSpaceState
            If kindKnown AndAlso optical Then Return DriveSpaceState.Optical
            If space IsNot Nothing Then Return DriveSpaceState.Known
            If Not answered OrElse Not kindKnown Then Return DriveSpaceState.Pending
            Return DriveSpaceState.Unavailable
        End Function

    End Class

End Namespace
