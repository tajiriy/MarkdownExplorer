Imports MarkdownExplorer.Core.Settings

''' <summary>
''' 設定のページの項目 1 つの束ね（M4-358b。RF-13）。設定の値と入力の欄をつないで、読み込み・インポート・変わったかの判定・適用の 4 つを持つ。
''' ページは束ねの一覧を回すだけで、項目を足すときは一覧に 1 行足す。
''' </summary>
Friend Interface ISettingBinding

    ''' <summary>設定の今の値を欄に入れ、読み込んだ値として覚える（変更は捨てる）。</summary>
    Sub Load(settings As AppSettings)

    ''' <summary>取り込んだ設定の値を欄に入れる（読み込んだ値は変えないので、変更ありになる）。</summary>
    Sub Import(settings As AppSettings)

    ''' <summary>欄の値が、読み込んだ値と違う。</summary>
    ReadOnly Property IsDirty As Boolean

    ''' <summary>欄の値を設定に書く（「変えたときだけ書く」項目は、変えていなければ書かない）。</summary>
    Sub Apply(settings As AppSettings)

End Interface

''' <summary>設定の値 1 つ（型 T）と入力の欄の束ね。欄の種類ごとの作り方は <see cref="SettingBindings"/>。</summary>
Friend NotInheritable Class SettingBinding(Of T)
    Implements ISettingBinding

    Private ReadOnly _read As Func(Of AppSettings, T)
    Private ReadOnly _write As Action(Of AppSettings, T)
    Private ReadOnly _getControl As Func(Of T)
    Private ReadOnly _setControl As Action(Of T)
    Private ReadOnly _onlyIfChanged As Boolean
    Private ReadOnly _importable As Boolean
    Private _loaded As T

    ''' <param name="importable">False なら、設定のインポートでは欄を触らない（端末ごとの値など。<see cref="SettingsTransfer.Merge"/> が取り込まない項目）。</param>
    ''' <param name="onlyIfChanged">True なら、欄を変えていないときは設定に書かない（設定ファイルの知らない値を、ほかの項目の適用で消さないため）。</param>
    Public Sub New(read As Func(Of AppSettings, T), write As Action(Of AppSettings, T), getControl As Func(Of T), setControl As Action(Of T), onlyIfChanged As Boolean,
                   Optional importable As Boolean = True)
        _read = read
        _write = write
        _getControl = getControl
        _setControl = setControl
        _onlyIfChanged = onlyIfChanged
        _importable = importable
    End Sub

    Public Sub Load(settings As AppSettings) Implements ISettingBinding.Load
        _loaded = _read(settings)
        _setControl(_loaded)
    End Sub

    Public Sub Import(settings As AppSettings) Implements ISettingBinding.Import
        If Not _importable Then Return
        _setControl(_read(settings))
    End Sub

    Public ReadOnly Property IsDirty As Boolean Implements ISettingBinding.IsDirty
        Get
            Return Not EqualityComparer(Of T).Default.Equals(_getControl(), _loaded)
        End Get
    End Property

    Public Sub Apply(settings As AppSettings) Implements ISettingBinding.Apply
        If _onlyIfChanged AndAlso Not IsDirty Then Return
        _write(settings, _getControl())
    End Sub

End Class

''' <summary>欄の種類ごとの束ねの作り方（チェックボックス・数値・選ぶ欄・文字の欄）。</summary>
Friend NotInheritable Class SettingBindings

    Private Sub New()
    End Sub

    Public Shared Function CheckBox(box As CheckBox, read As Func(Of AppSettings, Boolean), write As Action(Of AppSettings, Boolean),
                                    Optional onlyIfChanged As Boolean = False, Optional importable As Boolean = True) As ISettingBinding
        Return New SettingBinding(Of Boolean)(read, write, Function() box.Checked, Sub(value) box.Checked = value, onlyIfChanged, importable)
    End Function

    ''' <summary>数値の欄。読み込んだ値が範囲の外なら、欄には範囲に収めた値を入れる（読み込んだ値は元のまま覚える）。</summary>
    Public Shared Function Number(upDown As NumericUpDown, read As Func(Of AppSettings, Integer), write As Action(Of AppSettings, Integer),
                                  Optional onlyIfChanged As Boolean = False, Optional importable As Boolean = True) As ISettingBinding
        Return New SettingBinding(Of Integer)(read, write, Function() CInt(upDown.Value),
                                              Sub(value) upDown.Value = Math.Max(upDown.Minimum, Math.Min(upDown.Maximum, value)), onlyIfChanged, importable)
    End Function

    ''' <summary>選ぶ欄。choices は、欄の Items と同じ順の値（見つからなければ先頭を選ぶ）。</summary>
    Public Shared Function Choice(Of T)(combo As ComboBox, choices As IReadOnlyList(Of T), read As Func(Of AppSettings, T), write As Action(Of AppSettings, T),
                                        Optional onlyIfChanged As Boolean = False, Optional importable As Boolean = True) As ISettingBinding
        Return New SettingBinding(Of T)(read, write,
                                        Function()
                                            Dim index As Integer = combo.SelectedIndex
                                            If index < 0 OrElse index >= choices.Count Then Return Nothing
                                            Return choices(index)
                                        End Function,
                                        Sub(value)
                                            Dim index As Integer = 0
                                            For i As Integer = 0 To choices.Count - 1
                                                If EqualityComparer(Of T).Default.Equals(choices(i), value) Then
                                                    index = i
                                                    Exit For
                                                End If
                                            Next
                                            combo.SelectedIndex = index
                                        End Sub, onlyIfChanged, importable)
    End Function

    Public Shared Function Text(box As TextBox, read As Func(Of AppSettings, String), write As Action(Of AppSettings, String),
                                Optional onlyIfChanged As Boolean = False, Optional importable As Boolean = True) As ISettingBinding
        Return New SettingBinding(Of String)(read, write, Function() box.Text, Sub(value) box.Text = If(value, ""), onlyIfChanged, importable)
    End Function

End Class
