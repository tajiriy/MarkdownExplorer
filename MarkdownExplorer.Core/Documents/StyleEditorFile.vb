Imports MarkdownExplorer.Core.Editing
Imports MarkdownExplorer.Core.FileSystem

Namespace Documents

    ''' <summary>スタイルエディタで開くために読んだ結果（<see cref="StyleEditorFile.Read"/>）。</summary>
    Public NotInheritable Class StyleEditorFileRead

        Friend Sub New(kind As EditableReadKind, size As Long, Optional text As String = Nothing, Optional encoding As TextEncodingKind = TextEncodingKind.Utf8,
                       Optional stamp As FileStamp = Nothing, Optional sheet As StyleEditorRead = Nothing)
            Me.Kind = kind
            Me.Size = size
            Me.Text = text
            Me.Encoding = encoding
            Me.Stamp = stamp
            Me.Sheet = sheet
        End Sub

        ''' <summary>読めて、そのままの形で書き戻せるなら <see cref="EditableReadKind.Read"/>。1MB を超えるものは <see cref="EditableReadKind.TooLarge"/>。</summary>
        Public ReadOnly Property Kind As EditableReadKind

        ''' <summary>ファイルの大きさ（バイト）。</summary>
        Public ReadOnly Property Size As Long

        ''' <summary>読んだ文字（読めたときだけ。改行は読んだまま）。</summary>
        Public ReadOnly Property Text As String

        ''' <summary>文字コード（読めたときだけ。保存はこれで書く）。</summary>
        Public ReadOnly Property Encoding As TextEncodingKind

        ''' <summary>読んだバイト列の印（読めたときだけ）。</summary>
        Public ReadOnly Property Stamp As FileStamp

        ''' <summary>範囲と、範囲から読んだ値（読めたときだけ）。</summary>
        Public ReadOnly Property Sheet As StyleEditorRead

    End Class

    ''' <summary>
    ''' スタイルエディタのファイルの読み書き（02 §7.8.1・04 §7.5。M4-140）。読み書きは簡易編集の <see cref="EditableFile"/>（文字コード・BOM を保つ・中身の印）を使い、
    ''' 大きさの上限は独自スタイルの 1MB（<see cref="UserStyleSheet.MaxBytes"/>）。呼んだスレッドで読み書きするので、UI スレッドからは呼ばず、場所ごとの関所を
    ''' 通して呼ぶ。
    ''' </summary>
    Public NotInheritable Class StyleEditorFile

        Private Sub New()
        End Sub

        ''' <summary>
        ''' path をスタイルエディタで開くために読む（02 §7.8.1 の「開く」「開けないとき」）。1MB を超える・フォルダ・読み取り専用・文字でない・文字コードを
        ''' そのままの形で書き戻せないときは、その種類だけを返す。読めれば、範囲を探して値を読む。読めない（見つからない・アクセス拒否・切断など）ときは、
        ''' その例外を投げる。
        ''' </summary>
        Public Shared Function Read(path As String, entries As IFileEntryReader) As StyleEditorFileRead
            If String.IsNullOrEmpty(path) Then Throw New ArgumentException("パスが空です。", NameOf(path))
            If entries Is Nothing Then Throw New ArgumentNullException(NameOf(entries))
            Dim entry As FileEntry = entries.GetEntry(path)
            If Not entry.IsDirectory AndAlso entry.Size > UserStyleSheet.MaxBytes Then Return New StyleEditorFileRead(EditableReadKind.TooLarge, entry.Size)
            Dim loaded As EditableRead = EditableFile.Read(path, entries)
            ' 属性を読んだ後に書き足されたもの
            If loaded.Kind = EditableReadKind.Read AndAlso loaded.Size > UserStyleSheet.MaxBytes Then Return New StyleEditorFileRead(EditableReadKind.TooLarge, loaded.Size)
            If loaded.Kind <> EditableReadKind.Read Then Return New StyleEditorFileRead(loaded.Kind, loaded.Size)
            Return New StyleEditorFileRead(EditableReadKind.Read, loaded.Size, loaded.Text, loaded.Encoding, loaded.Stamp, StyleEditorSheet.Read(loaded.Text))
        End Function

        ''' <summary>開けなかった・保存しなかったわけ（02 §7.8.1 の「開けないとき」）。読めた（<see cref="EditableReadKind.Read"/>）なら Nothing。</summary>
        Public Shared Function RefusalText(kind As EditableReadKind, size As Long) As String
            Select Case kind
                Case EditableReadKind.TooLarge
                    Return "大きいファイル（" & SizeText.FormatTotal(Math.Max(0L, size)) & "）なので、スタイルエディタでは扱えません（1 MB まで）。"
                Case EditableReadKind.NotFile
                    Return "ファイルではないので、スタイルエディタでは扱えません。"
                Case EditableReadKind.ReadOnly
                    Return "読み取り専用のファイルなので、スタイルエディタでは扱えません。"
                Case EditableReadKind.NotText
                    Return "文字のファイルではないので、スタイルエディタでは扱えません。"
                Case EditableReadKind.Unsupported
                    Return "文字コードをそのままの形で保存し直せないので、スタイルエディタでは扱えません（CSS をエディタで開いて直してください）。"
                Case Else
                    Return Nothing
            End Select
        End Function

        ''' <summary>範囲の状態の知らせ（02 §7.8.1・03 §3.4 の知らせ）。保存できない状態（印が壊れている・閉じていない）なら、そのわけ。ほかは Nothing。</summary>
        Public Shared Function RangeProblemText(state As StyleEditorRangeState) As String
            Select Case state
                Case StyleEditorRangeState.Broken
                    Return "スタイルエディタの範囲の印が壊れているので、保存できません（CSS をエディタで開いて、印を直すか消してください）。"
                Case StyleEditorRangeState.Unclosed
                    Return "範囲の前でコメントか { が閉じていません（CSS をエディタで開いて直してください）。保存できません。"
                Case Else
                    Return Nothing
            End Select
        End Function

    End Class

End Namespace
