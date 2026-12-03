Imports System.Threading

Namespace FileSystem

    ''' <summary>
    ''' フォルダの中身を列挙する（04 §3、§4.3）。実装は本体の Platform（<c>FindFirstFileExW</c>）にあり、テストでは偽の実装を使う。
    ''' 呼び出し側は UI スレッドから呼ばない（NAS の列挙は止まることがある）。
    ''' </summary>
    Public Interface IDirectoryEnumerator

        ''' <summary>
        ''' path（通常のパス。長いパスの形への変換は実装が行う）の直下の項目を列挙する。「.」と「..」は含めない。
        ''' 列挙の途中でも cancellationToken を見て止める。
        ''' 例外は、列挙を始めたとき（最初の MoveNext）か途中で起きる（呼んだだけでは起きない）。
        ''' 呼び出し側は、最後まで列挙するか、途中でやめるなら破棄する（For Each・ToList などは自動で破棄する。破棄しないと OS のハンドルが残る）。
        ''' </summary>
        ''' <exception cref="UnauthorizedAccessException">アクセスが拒否された。</exception>
        ''' <exception cref="IO.DirectoryNotFoundException">フォルダがない。</exception>
        ''' <exception cref="IO.IOException">そのほかの理由（ネットワークの切断など）で列挙できない。</exception>
        ''' <exception cref="OperationCanceledException">取り消された。</exception>
        Function Enumerate(path As String, cancellationToken As CancellationToken) As IEnumerable(Of FileEntry)

    End Interface

End Namespace
