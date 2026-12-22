Imports System.IO

Namespace FileSystem

    ''' <summary>
    ''' 項目の属性を読む（ルートの接続確認。02 §2.7、M1-49）。実装は本体の Platform にあり、テストでは偽の実装を使う。
    ''' ネットワークの切断では、応答が返るまで長く止まることがある（呼び出し側が専用のスレッドで呼び、時間を区切る）。
    ''' </summary>
    Public Interface IFileAttributesReader

        ''' <summary>path（通常のパス。長いパスの形への変換は実装が行う）の属性を返す。</summary>
        ''' <exception cref="FileNotFoundException">項目がない。名前・パスの形が正しくない（Win32 の 123・161。その名前のものは存在し得ない）ときも、この型で投げる（呼び出し元は IOException の仲間として扱える）。</exception>
        ''' <exception cref="DirectoryNotFoundException">途中のフォルダ・ドライブがない。</exception>
        ''' <exception cref="UnauthorizedAccessException">アクセスが拒否された。</exception>
        ''' <exception cref="IOException">そのほかの理由（ネットワークの切断など）。切断などの原因の Win32 のエラーは、<see cref="System.ComponentModel.Win32Exception"/> を内側の例外に付ける（<see cref="LocationChecker.IsPlaceUnreachable"/> が、場所そのものに届かないかを見分ける）。</exception>
        Function GetAttributes(path As String) As FileAttributes

    End Interface

End Namespace
