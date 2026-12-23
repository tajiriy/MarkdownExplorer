Imports System.Threading
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Index
Imports MarkdownExplorer.Core.Logging

Namespace FullText

    ''' <summary>本文索引の取り込みの進み具合（<see cref="FullTextService.GetProgress"/>。M3-08）。</summary>
    Public Structure FullTextProgress

        Public Sub New(done As Integer, total As Integer, Optional stopped As Boolean = False)
            Me.Done = done
            Me.Total = total
            Me.Stopped = stopped
        End Sub

        ''' <summary>書き込みに続けて失敗したので、取り込みを止めている（待ち行列は残す。次の突き合わせ・作り直しの依頼で再開する。B-FT-03）。</summary>
        Public ReadOnly Property Stopped As Boolean

        ''' <summary>処理した件数。</summary>
        Public ReadOnly Property Done As Integer
        ''' <summary>積んだ件数（待ち行列が空なら 0）。</summary>
        Public ReadOnly Property Total As Integer

        ''' <summary>取り込みの途中か（積んだものが残っている）。</summary>
        Public ReadOnly Property IsBusy As Boolean
            Get
                Return Total > 0
            End Get
        End Property

    End Structure

End Namespace
