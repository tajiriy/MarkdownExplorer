Namespace Startup

    ''' <summary>
    ''' 利用者ごとのレジストリ（HKCU）の読み書き（.md の関連付けの登録・解除。02 §9、M2-59）。実装は本体の Platform に置き、テストでは偽物を差し込む。
    ''' キーは HKCU の下のパス（例: <c>Software\Classes\.md</c>）。値は文字列（REG_SZ）だけを扱い、名前が空の文字列なら既定値。
    ''' 読み書きできないとき（権限など）は、実装の例外（<see cref="UnauthorizedAccessException"/>・<see cref="Security.SecurityException"/>・
    ''' <see cref="IO.IOException"/>）をそのまま投げる。
    ''' </summary>
    Public Interface IUserRegistry

        ''' <summary>key の name の文字列の値。キー・値がない、または文字列でないときは Nothing。</summary>
        Function GetString(key As String, name As String) As String

        ''' <summary>key の値の名前（既定値は空の文字列）。キーがなければ Nothing。</summary>
        Function GetValueNames(key As String) As IReadOnlyList(Of String)

        ''' <summary>key の子のキーの数。キーがなければ -1。</summary>
        Function GetSubKeyCount(key As String) As Integer

        ''' <summary>key（なければ、途中のキーごと作る）の name に文字列を書く。</summary>
        Sub SetString(key As String, name As String, value As String)

        ''' <summary>key の name を消す。キー・値がなければ何もしない。</summary>
        Sub DeleteValue(key As String, name As String)

        ''' <summary>key を、子のキーごと消す。なければ何もしない。</summary>
        Sub DeleteKeyTree(key As String)

    End Interface

End Namespace
