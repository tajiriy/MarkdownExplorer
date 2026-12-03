Imports System.IO

Namespace FileSystem

    ''' <summary>
    ''' 項目 1 つの情報（属性・サイズ・更新日時）を読む（変更監視の反映で、実在と属性を確かめる。04 §4.4、M1-52）。中身は読まない
    ''' （クラウドのみのファイルをダウンロードさせない。04 §9）。実装は本体の Platform にあり、テストでは偽の実装を使う。
    ''' ネットワークの切断では、応答が返るまで長く止まることがある（UI スレッドでは呼ばない）。
    ''' </summary>
    Public Interface IFileEntryReader

        ''' <summary>path（通常のパス。長いパスの形への変換は実装が行う）の情報を返す。名前は path の最後の部分。</summary>
        ''' <exception cref="FileNotFoundException">項目がない。</exception>
        ''' <exception cref="DirectoryNotFoundException">途中のフォルダ・ドライブがない。</exception>
        ''' <exception cref="UnauthorizedAccessException">アクセスが拒否された。</exception>
        ''' <exception cref="IOException">そのほかの理由（ネットワークの切断など）。</exception>
        Function GetEntry(path As String) As FileEntry

    End Interface

End Namespace
