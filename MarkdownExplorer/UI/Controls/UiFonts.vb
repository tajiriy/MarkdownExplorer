Imports System.Runtime.CompilerServices
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Settings

''' <summary>
''' 画面のフォント（02 §10、04 §3、07 §1 #258、M4-12）をウィンドウに当てる。フォームのフォントを設定の書体・大きさにし（子のコントロールは引き継ぐ）、
''' デザイナで別のフォントを指定したコントロール（太字の見出し・ページの題）と、フォームのフォントを引き継がないツールバー類（ToolStrip・StatusStrip・
''' 右クリックのメニュー）は、大きさを同じ比で替える。書体は、画面のフォント（前に当てた書体。初めはデザイナの既定と、ツールバー類・コントロールの既定）
''' のものだけを替え、別の書体（等幅など）を指定したものは書体を保つ。
''' 大きさは、前に当てた設定の値との比で替える（WinForms が DPI に合わせて替えた大きさを保つ）。そのため、デザイナのフォームのフォントは既定の 9pt に
''' しておく（違う大きさにしたフォームは、設定の大きさとずれる）。実行時に別のフォントを入れたコントロール（フォントの見本など）も、次に当てたときに
''' 同じ比で替わる（入れ直すものは、入れ直す側で大きさを決める）。
''' メッセージボックス・OS のダイアログ・ヒントは OS が描くので当てない。メニューは、コントロールの ContextMenuStrip に結び付けたものに当てる
''' （メニューの項目とサブメニューはメニューのフォントを引き継ぐ。項目に個別のフォントを指定しない）。UI スレッドで呼ぶ。
''' </summary>
Friend NotInheritable Class UiFonts

    Private Sub New()
    End Sub

    ''' <summary>ウィンドウ（ルートのコントロール）ごとの、今当てている書体・大きさと、配置を広げた比。</summary>
    Private Shared ReadOnly AppliedFonts As New ConditionalWeakTable(Of Control, AppliedFont)()

    ''' <summary>ウィンドウごとの、コントロールに結び付けずにコードで出す右クリックのメニュー（<see cref="AddMenu"/>。M4-124）。</summary>
    Private Shared ReadOnly ExtraMenus As New ConditionalWeakTable(Of Control, List(Of ContextMenuStrip))()

    Private NotInheritable Class AppliedFont
        ''' <summary>当てた設定の書体（一覧で確かめた名前）。Nothing はまだ当てていない印。</summary>
        Public Property Family As String
        ''' <summary>実際にできたフォームのフォントの書体（入っていない書体を OS が置き換えたときは、置き換えた書体）。</summary>
        Public Property ActualFamily As String
        ''' <summary>当てた大きさ（pt）。初めはデザイナの 9pt。</summary>
        Public Property Size As Single = UiFont.DefaultSize
        ''' <summary>配置（大きさ・位置）を広げた比（scaleLayout で当てた画面。ほかは 1）。</summary>
        Public Property LayoutScale As Single = 1.0F
    End Class

    ''' <summary>使えないことを記録したフォントの名前（同じ名前は 1 度だけ記録する）。</summary>
    Private Shared ReadOnly Unusable As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

    ''' <summary>初めて当てるときに画面のフォントとみなす書体（デザイナの既定と、ツールバー類・コントロールの既定）。</summary>
    Private Shared _defaultFamilies As HashSet(Of String)

    ''' <summary>
    ''' 設定の画面のフォントを root とその子に当てる。scaleLayout なら、配置（大きさ・位置）もフォントの大きさの比で広げる（設定ウィンドウなど、
    ''' 配置が固定の画面。文字が切れないように。WinForms の Font の自動拡大と同じ考え方）。そうした画面は、子の Load より前に当てるため、
    ''' コンストラクタ（InitializeComponent の後）で呼ぶ。
    ''' </summary>
    Friend Shared Sub Apply(root As Control, Optional scaleLayout As Boolean = False)
        Dim general As GeneralSettings = AppServices.Settings.General
        Apply(root, general.UiFontFamily, general.UiFontSize, scaleLayout)
    End Sub

    ''' <summary>
    ''' root に当てるときに、menu にも当てる（コントロールの ContextMenuStrip に結び付けず、コードで出すメニュー。ビューワの編集のメニューなど。M4-124）。
    ''' root に初めて当てる前（フォームの Load で Apply より前）に呼ぶ。
    ''' </summary>
    Friend Shared Sub AddMenu(root As Control, menu As ContextMenuStrip)
        If root Is Nothing OrElse menu Is Nothing Then Return
        Dim list As List(Of ContextMenuStrip) = ExtraMenus.GetValue(root, Function(key) New List(Of ContextMenuStrip)())
        If Not list.Contains(menu) Then list.Add(menu)
    End Sub

    ''' <summary>family・size（pt）のフォントを root とその子に当てる（同じ値なら何もしない）。</summary>
    Friend Shared Sub Apply(root As Control, family As String, size As Single, Optional scaleLayout As Boolean = False)
        If root Is Nothing OrElse root.IsDisposed Then Return
        Dim applied As AppliedFont = AppliedFonts.GetValue(root, Function(key) New AppliedFont())
        Dim target As Single = UiFont.ClampSize(size)
        Dim name As String = Resolve(family)
        ' 同じ書体・大きさを当て済みなら何もしない（初めての 1 回は、ツールバー類を書体にそろえるため既定の値でも当てる）
        If applied.Family IsNot Nothing AndAlso applied.Size = target AndAlso String.Equals(applied.Family, name, StringComparison.OrdinalIgnoreCase) Then Return
        Dim ratio As Single = target / applied.Size
        ' 書体を替える対象（画面のフォントの書体）。初めは、デザイナの既定・ツールバー類の既定と、今のフォームのフォント（置き換えられた書体を含む）
        Dim uiFamilies As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        If applied.ActualFamily IsNot Nothing Then
            uiFamilies.Add(applied.ActualFamily)
        Else
            uiFamilies.UnionWith(DefaultFamilies())
            uiFamilies.Add(root.Font.Name)
        End If
        ' 自分のフォントを持つコントロールは、親のフォントを替える前に集める（替えた後は、引き継いだものと見分けられない）
        Dim own As New HashSet(Of Control)()
        Dim menus As New HashSet(Of ContextMenuStrip)()
        CollectAll(root, own, menus)
        root.SuspendLayout()
        Try
            root.Font = Scaled(root.Font, name, ratio, uiFamilies)
            For Each control As Control In own
                control.Font = Scaled(control.Font, name, ratio * DefaultFontDpiRatio(control, root), uiFamilies)
            Next
            For Each menu As ContextMenuStrip In menus
                menu.Font = Scaled(menu.Font, name, ratio * DefaultFontDpiRatio(menu, root), uiFamilies)
            Next
            If scaleLayout AndAlso ratio <> 1.0F Then
                root.Scale(New SizeF(ratio, ratio))
                applied.LayoutScale *= ratio
            End If
        Finally
            root.ResumeLayout(True)
        End Try
        applied.Family = name
        applied.ActualFamily = root.Font.Name
        applied.Size = target
    End Sub

    ''' <summary>
    ''' 論理の大きさ（96 DPI・既定の 9pt で決めた値）を、今の DPI と、control のフォームの配置を広げた比に合わせる。ListView の列の幅など、
    ''' WinForms が DPI にもフォームの拡大にも合わせないものに使う（04 §1）。
    ''' </summary>
    Friend Shared Function LayoutUnits(control As Control, logical As Integer) As Integer
        Dim scale As Single = 1.0F
        Dim root As Form = control.FindForm()
        Dim applied As AppliedFont = Nothing
        If root IsNot Nothing AndAlso AppliedFonts.TryGetValue(root, applied) Then scale = applied.LayoutScale
        Return control.LogicalToDeviceUnits(CInt(Math.Round(logical * scale)))
    End Function

    ''' <summary>
    ''' control のフォームのフォントが、当てた大きさから何倍になっているか（拡大率の違うモニターで、WinForms が DPI に合わせて拡大した比。ふつうは 1）。
    ''' 実行時に作るフォント（フォントの見本）の大きさを、ほかの文字とそろえるのに使う。
    ''' </summary>
    Friend Shared Function DpiScale(control As Control) As Single
        Dim root As Form = control.FindForm()
        If root Is Nothing Then Return 1.0F
        Dim applied As AppliedFont = Nothing
        Dim size As Single = If(AppliedFonts.TryGetValue(root, applied), applied.Size, UiFont.DefaultSize)
        Return root.Font.SizeInPoints / size
    End Function

    ''' <summary>
    ''' control にフォントを指定してあるか（親や既定のフォントを引き継いでいない。デザイナが Font を書き出すかどうかの判定と同じ）。ToolStrip（ツールバー・
    ''' ステータスバー・メニュー）は、指定していなくても親と別の既定のフォントを返すので、フォントのオブジェクトの比べでは見分けられない。
    ''' </summary>
    Friend Shared Function IsFontSet(control As Control) As Boolean
        If control Is Nothing OrElse control.IsDisposed Then Return False
        Dim fontProperty As System.ComponentModel.PropertyDescriptor = System.ComponentModel.TypeDescriptor.GetProperties(control)("Font")
        Return fontProperty IsNot Nothing AndAlso fontProperty.ShouldSerializeValue(control)
    End Function

    ''' <summary>
    ''' root の右クリックのメニュー（コントロールの ContextMenuStrip に結び付けたものと、<see cref="AddMenu"/> で足したもの）。フォームの子ではないので、
    ''' DPI が変わったときにフォントを合わせる側（<see cref="DpiHandles"/>）が使う。
    ''' </summary>
    Friend Shared Function MenusOf(root As Control) As List(Of ContextMenuStrip)
        Dim menus As New HashSet(Of ContextMenuStrip)()
        If root IsNot Nothing AndAlso Not root.IsDisposed Then CollectAll(root, New HashSet(Of Control)(), menus)
        Return menus.Where(Function(menu) Not menu.IsDisposed).ToList()
    End Function

    ''' <summary>
    ''' ToolStrip（ツールバー・ステータスバー・メニュー）の、フォントを指定する前の既定のフォントを、root（フォーム）の DPI での大きさに直す比（ほかは 1）。
    ''' 既定のフォントは、WinForms がその部品の DPI（作ったときはシステムの DPI、窓ができたらその窓のモニターの DPI）に合わせて選ぶので、フォームが覚えている
    ''' DPI と違うことがある（拡大率の違うモニターに最初から作った窓のツールバー、DPI が変わった後でまだ出していないメニューなど）。当てるフォントは、どの部品も
    ''' 「フォームの DPI での大きさ」で持つ（DPI の変化では、WinForms と <see cref="DpiHandles"/> が、その大きさに比を掛けて替える。04 §1。M4-370）。
    ''' </summary>
    Private Shared Function DefaultFontDpiRatio(control As Control, root As Control) As Single
        If Not TypeOf control Is ToolStrip OrElse IsFontSet(control) Then Return 1.0F
        If control.DeviceDpi <= 0 OrElse root.DeviceDpi <= 0 OrElse control.DeviceDpi = root.DeviceDpi Then Return 1.0F
        Return CSng(root.DeviceDpi) / control.DeviceDpi
    End Function

    ''' <summary>root の、自分のフォントを持つコントロールと、右クリックのメニュー（<see cref="AddMenu"/> で足したものを含む）を集める。</summary>
    Private Shared Sub CollectAll(root As Control, own As HashSet(Of Control), menus As HashSet(Of ContextMenuStrip))
        Collect(root, own, menus)
        Dim extra As List(Of ContextMenuStrip) = Nothing
        If ExtraMenus.TryGetValue(root, extra) Then menus.UnionWith(extra.Where(Function(menu) Not menu.IsDisposed))
    End Sub

    ''' <summary>
    ''' parent の子のうち、親と違うフォントを持つもの（デザイナで指定したもの・ツールバー類）と、ToolStrip に載せたコントロール、右クリックのメニューを集める。
    ''' </summary>
    Private Shared Sub Collect(parent As Control, own As HashSet(Of Control), menus As HashSet(Of ContextMenuStrip))
        If parent.ContextMenuStrip IsNot Nothing Then menus.Add(parent.ContextMenuStrip)
        Dim strip As ToolStrip = TryCast(parent, ToolStrip)
        If strip IsNot Nothing Then
            ' ToolStrip に載せたコントロール（ToolStripComboBox など）は、ToolStrip と同じ Font のオブジェクトを持っていても、ToolStrip のフォントを
            ' 替えたときに引き継がない
            For Each item As ToolStripItem In strip.Items
                Dim host As ToolStripControlHost = TryCast(item, ToolStripControlHost)
                If host IsNot Nothing AndAlso host.Control IsNot Nothing Then own.Add(host.Control)
            Next
        End If
        For Each child As Control In parent.Controls
            If Not ReferenceEquals(child.Font, parent.Font) Then own.Add(child)
            Collect(child, own, menus)
        Next
    End Sub

    ''' <summary>font の大きさを ratio 倍にする。書体が画面のフォントのもの（uiFamilies）なら、書体も name に替える。</summary>
    Private Shared Function Scaled(font As Font, name As String, ratio As Single, uiFamilies As HashSet(Of String)) As Font
        Dim size As Single = Math.Max(1.0F, font.Size * ratio)
        If uiFamilies.Contains(font.Name) Then
            Try
                Return New Font(name, size, font.Style, font.Unit, font.GdiCharSet)
            Catch ex As ArgumentException
                ' その書体に、このスタイル（太字など）がない。書体はそのままにして大きさだけ替える
                AppServices.Log.Write(LogLevel.Warning, String.Format(Globalization.CultureInfo.InvariantCulture,
                                                                   "画面のフォント {0} に {1} のスタイルがないので、{2} のままにした", name, font.Style, font.Name))
            End Try
        End If
        Return New Font(font.FontFamily, size, font.Style, font.Unit, font.GdiCharSet)
    End Function

    ''' <summary>
    ''' 画面に当てる書体（入っていて標準のスタイルを持つならその書体、なければ Meiryo UI → Yu Gothic UI → OS のメッセージのフォント。02 §10。M4-26）。
    ''' </summary>
    Friend Shared Function Resolve(family As String) As String
        Dim name As String = UiFont.NormalizeFamily(family)
        Dim chosen As String = UiFont.Choose(name, AddressOf FontChoice.Find, SystemFamily())
        ' 入っていない（ほかの PC で選んだもの、Meiryo UI のない Windows など）か、太字だけの書体など
        If FontChoice.Find(name) Is Nothing AndAlso Unusable.Add(name) Then
            AppServices.Log.Write(LogLevel.Warning, String.Format(Globalization.CultureInfo.InvariantCulture,
                                                                  "画面のフォント {0} を使えないので、{1} にした", name, chosen))
        End If
        Return chosen
    End Function

    ''' <summary>OS のメッセージのフォントの書体（代わりの書体が 1 つもないときの受け皿）。</summary>
    Private Shared Function SystemFamily() As String
        ' SystemFonts は呼ぶたびに新しいフォントを返すので、名前を取ったら解放する
        Using systemFont As Font = SystemFonts.MessageBoxFont
            Return systemFont.Name
        End Using
    End Function

    Private Shared Function DefaultFamilies() As HashSet(Of String)
        If _defaultFamilies Is Nothing Then
            Dim names As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {UiFont.DefaultFamily, Control.DefaultFont.Name}
            ' ツールバー類の既定はメニューのフォント（SystemFonts は呼ぶたびに新しいフォントを返すので、名前を取ったら解放する）
            For Each systemFont As Font In {SystemFonts.MenuFont, SystemFonts.MessageBoxFont, SystemFonts.StatusFont}
                Using systemFont
                    names.Add(systemFont.Name)
                End Using
            Next
            _defaultFamilies = names
        End If
        Return _defaultFamilies
    End Function

End Class
