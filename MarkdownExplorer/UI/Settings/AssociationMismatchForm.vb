Imports MarkdownExplorer.Core.Startup

''' <summary>
''' 起動のときに、関連付けに登録されている exe と実行中の exe が違う（zip を別の場所に展開し直したときなど）か、この exe を前の版で登録した（アイコンが
''' 文書のアイコンでない。M4-16）ことを知らせ、登録し直すかを確かめる（02 §9。M2-61）。「登録し直す」は Yes。それ以外（「そのままにする」・Esc・右上の閉じる）は登録し直さない（そのとき「この exe では今後確認しない」に
''' チェックがあれば、呼び出し側が覚える。<see cref="DontAskAgain"/>）。
''' 配置と表示文字列はデザイナにあり、ここにはパスの表示だけを書く（登録し直すのと、設定に覚えるのは呼び出し側）。
''' </summary>
Public Class AssociationMismatchForm

    ''' <summary>確かめるわけ（開く前に設定する。前の版のアイコンなら、その文を出す。M4-16）。</summary>
    Friend Property Reason As AssociationUpdate = AssociationUpdate.OtherExe

    ''' <summary>関連付けに登録されている exe（開く前に設定する）。</summary>
    Friend Property RegisteredExePath As String

    ''' <summary>実行中の exe（開く前に設定する）。</summary>
    Friend Property CurrentExePath As String

    ''' <summary>「この exe では今後確認しない」を選んだ。</summary>
    Friend ReadOnly Property DontAskAgain As Boolean
        Get
            Return DontAskCheckBox.Checked
        End Get
    End Property

    Public Sub New()
        InitializeComponent()
        ' 画面のフォント（02 §10、M4-12。配置が固定の画面なので、配置もフォントの比で広げる。子の Load より前に当てる）
        UiFonts.Apply(Me, scaleLayout:=True)
        ' アプリのアイコン（03 §4、M4-15）
        Icon = AppIcons.Application
    End Sub


    Private Sub AssociationMismatchForm_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        ' 窓が最初から拡大率の違うモニターにあれば、DPI の変化の知らせを自分で送って、WinForms に拡大させる（位置の中心は保つ。M4-371）
        DpiHandles.SyncToMonitor(Me, keepBounds:=False)
        ' 確かめるわけの文（別の exe か、前の版のアイコンか）
        MessageLabel.Visible = Reason <> AssociationUpdate.OldIcon
        IconMessageLabel.Visible = Reason = AssociationUpdate.OldIcon
        RegisteredPathLabel.Text = RegisteredExePath
        CurrentPathLabel.Text = CurrentExePath
        ' 長いパスは末尾を省いて出すので、読み上げ用の名前に全体を持たせる
        RegisteredPathLabel.AccessibleName = RegisteredExePath
        CurrentPathLabel.AccessibleName = CurrentExePath
    End Sub

End Class
