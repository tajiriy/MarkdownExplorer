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

    ''' <summary>写しを作った結果（<see cref="SheetZoom.MakeCopy"/>）。</summary>
    Public NotInheritable Class SheetZoomResult

        Friend Sub New(copyPath As String, problem As SheetZoomProblem)
            Me.CopyPath = copyPath
            Me.Problem = problem
        End Sub

        ''' <summary>ハンドラに渡す写しのパス（写さなかったら Nothing。元のファイルを渡す）。</summary>
        Public ReadOnly Property CopyPath As String

        ''' <summary>変えられなかったわけ（変えたら <see cref="SheetZoomProblem.None"/>）。</summary>
        Public ReadOnly Property Problem As SheetZoomProblem

    End Class

End Namespace
