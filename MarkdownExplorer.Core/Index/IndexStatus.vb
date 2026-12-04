Imports System.Globalization
Imports MarkdownExplorer.Core.FileSystem

Namespace Index

    ''' <summary>
    ''' 名前索引の状態（ステータスバーに出す。02 §2.5、03 §1、M1-61）。<see cref="IndexService.GetStatus"/> がその時点の写しを作る。
    ''' 表示の文字列（<see cref="IndexText"/>・<see cref="WatchText"/>・<see cref="ScanText"/>）もここで作る。
    ''' 例: 「索引 1,234,567 件」「監視中・未接続 1」「C:\ スキャン中 45%」。
    ''' </summary>
    Public NotInheritable Class IndexStatus

        Public Sub New(loaded As Boolean, entryCount As Integer, rootCount As Integer, watchingCount As Integer, unavailableCount As Integer,
                       scans As IReadOnlyList(Of ScanProgressEventArgs), lastScan As ScanProgressEventArgs, Optional holdReason As String = Nothing)
            Me.HoldReason = holdReason
            Me.Loaded = loaded
            Me.EntryCount = entryCount
            Me.RootCount = rootCount
            Me.WatchingCount = watchingCount
            Me.UnavailableCount = unavailableCount
            Me.Scans = If(scans, New List(Of ScanProgressEventArgs)())
            Me.LastScan = lastScan
        End Sub

        ''' <summary>索引の更新を止めているわけ（ルートの設定が不確かなとき。04 §4.6、M1-99a。止めていなければ Nothing）。</summary>
        Public ReadOnly Property HoldReason As String

        ''' <summary>スナップショットを読み込んで、検索できるようになった。</summary>
        Public ReadOnly Property Loaded As Boolean

        ''' <summary>索引の件数（削除済みを除く）。</summary>
        Public ReadOnly Property EntryCount As Integer

        ''' <summary>有効なルートの数。</summary>
        Public ReadOnly Property RootCount As Integer

        ''' <summary>変更監視をしているルートの数。</summary>
        Public ReadOnly Property WatchingCount As Integer

        ''' <summary>未接続（フォルダがないものを含む）のルートの数。</summary>
        Public ReadOnly Property UnavailableCount As Integer

        ''' <summary>走っているスキャン（最新の進捗。始めた順）。</summary>
        Public ReadOnly Property Scans As IReadOnlyList(Of ScanProgressEventArgs)

        ''' <summary>最後に終わったスキャン（成功・失敗・取り消し。なければ Nothing）。</summary>
        Public ReadOnly Property LastScan As ScanProgressEventArgs

        ''' <summary>件数（例: 「索引 1,234,567 件」。読み込む前は「索引 読み込み中…」）。</summary>
        Public ReadOnly Property IndexText As String
            Get
                If Not Loaded Then Return "索引 読み込み中…"
                Return "索引 " & EntryCount.ToString("N0", CultureInfo.CurrentCulture) & " 件"
            End Get
        End Property

        ''' <summary>監視と接続（例: 「監視中」「監視中・未接続 1」「監視なし」。ルートがなければ空。更新を止めていれば、そのわけ）。</summary>
        Public ReadOnly Property WatchText As String
            Get
                If HoldReason IsNot Nothing Then Return HoldReason
                If RootCount = 0 Then Return String.Empty
                Dim parts As New List(Of String)()
                parts.Add(If(WatchingCount > 0, "監視中", "監視なし"))
                If UnavailableCount > 0 Then parts.Add("未接続 " & UnavailableCount.ToString(CultureInfo.CurrentCulture))
                Return String.Join("・", parts)
            End Get
        End Property

        ''' <summary>スキャンの表示に出すルートのパスの長さの上限（長いルートでステータスバーの知らせの欄がつぶれないように、縮めて出す）。</summary>
        Public Const MaxRootText As Integer = 40

        ''' <summary>
        ''' スキャンの進捗（例: 「C:\ スキャン中 45%」。割合が分からなければ列挙した件数。ほかにも走っていれば「ほか 2」）。走っていなければ、
        ''' 最後に終わったスキャンの結果（「C:\ スキャン完了」「失敗」「取り消し」）。どちらもなければ空。ルートのパスは、<see cref="MaxRootText"/> 文字を
        ''' 超えたら縮める（<c>C:\…\docs\notes</c>）。
        ''' </summary>
        Public ReadOnly Property ScanText As String
            Get
                If Scans.Count > 0 Then
                    Dim first As ScanProgressEventArgs = Scans(0)
                    Dim text As String = FolderPath.ShortForDisplay(first.Job.RootFolder, MaxRootText) & " スキャン中 " &
                        If(first.Percent.HasValue, Math.Floor(first.Percent.Value).ToString("0", CultureInfo.CurrentCulture) & "%",
                           first.EntriesListed.ToString("N0", CultureInfo.CurrentCulture) & " 件")
                    If Scans.Count > 1 Then text &= "（ほか " & (Scans.Count - 1).ToString(CultureInfo.CurrentCulture) & "）"
                    Return text
                End If
                If LastScan Is Nothing Then Return String.Empty
                Dim outcome As String = If(LastScan.Cancelled, "スキャン取り消し", If(LastScan.Succeeded, "スキャン完了", "スキャン失敗"))
                Return FolderPath.ShortForDisplay(LastScan.Job.RootFolder, MaxRootText) & " " & outcome
            End Get
        End Property

    End Class

End Namespace
