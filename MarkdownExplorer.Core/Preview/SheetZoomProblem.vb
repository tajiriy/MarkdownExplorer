Imports System.Collections.Concurrent
Imports System.Collections.ObjectModel
Imports System.Globalization
Imports System.IO
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Xml
Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging

Namespace Preview

    ''' <summary>Excel のブックの倍率を変えられなかったわけ（02 §6.2・04 §8。M4-248）。</summary>
    Public Enum SheetZoomProblem
        ''' <summary>変えた。</summary>
        None
        ''' <summary>一部のシートだけ変えられなかった（写しは使う）。</summary>
        SomeSheets
        ''' <summary>ファイルか、シートの中身（展開後）の合計が上限を超える。</summary>
        TooLarge
        ''' <summary>時間内に写せなかった（画面が決める）。</summary>
        TimedOut
        ''' <summary>zip の形でない（パスワードで暗号化したブックなど）。</summary>
        NotZip
        ''' <summary>壊れている（目録・<c>[Content_Types].xml</c> を読めない、中身が目録と合わないなど）。</summary>
        Broken
        ''' <summary>zip64 の形。</summary>
        Zip64
        ''' <summary>シートの中身がパスワード付き・ほかの圧縮方式。</summary>
        Encrypted
        ''' <summary>写しを作れなかった（一時フォルダに書けない・読み書きの失敗）。</summary>
        CopyFailed
        ''' <summary>どのシートの表示の設定も読み取れなかった。</summary>
        NoSheetViews
    End Enum

End Namespace
