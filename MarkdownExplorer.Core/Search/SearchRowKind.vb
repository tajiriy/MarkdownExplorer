Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.QuickAccess
Imports System.Text.RegularExpressions

Namespace Search

    ''' <summary>一覧の行の種類（M1-86）。</summary>
    Public Enum SearchRowKind
        ''' <summary>項目（開ける行）。</summary>
        Item
        ''' <summary>欄の見出し（候補表示の「よく使う」「最近使った」など。開けない）。</summary>
        Header
    End Enum

End Namespace
