''' <summary>
''' アプリのアイコン（青いフォルダに白い M↓。03 §4、07 §1 #261、M4-15）。exe のアイコン（vbproj の ApplicationIcon）と同じ <c>AppIcon.ico</c> を、
''' 埋め込みのリソースから 1 度だけ読み、各ウィンドウの <c>Icon</c> に当てる（ICO を各フォームの resx に入れると、同じ画像がフォームの数だけ増えるため）。
''' ICO は <c>tools\icon\make-icon.ps1</c> で描き直す。
''' </summary>
Friend NotInheritable Class AppIcons

    Private Sub New()
    End Sub

    ''' <summary>埋め込みのリソースの名前（vbproj の LogicalName）。</summary>
    Private Const ResourceName As String = "MarkdownExplorer.AppIcon.ico"

    Private Shared _application As Icon

    ''' <summary>アプリのアイコン（各大きさを含む。ウィンドウで共有し、解放しない）。UI スレッドで使う。</summary>
    Friend Shared ReadOnly Property Application As Icon
        Get
            If _application Is Nothing Then
                Using stream As IO.Stream = GetType(AppIcons).Assembly.GetManifestResourceStream(ResourceName)
                    _application = New Icon(stream)
                End Using
            End If
            Return _application
        End Get
    End Property

End Class
