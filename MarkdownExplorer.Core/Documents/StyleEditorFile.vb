Imports System.IO
Imports MarkdownExplorer.Core.Editing
Imports MarkdownExplorer.Core.FileSystem
Imports MarkdownExplorer.Core.Logging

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

    ''' <summary><see cref="StyleEditorFile.Save"/>・<see cref="StyleEditorFile.Recreate"/> の結果の種類。</summary>
    Public Enum StyleEditorSaveOutcome
        ''' <summary>書いた（書き直すものがなければ書かずに、保存したことにした）。</summary>
        Saved
        ''' <summary>ファイルがないので書かなかった（削除・名前の変更。保存し直すかを聞く）。</summary>
        Missing
        ''' <summary>範囲が、開いたとき（最後に保存したとき）と違うので書かなかった（ほかのアプリで書き換えられた。上書きするかを聞く）。</summary>
        RangeChanged
        ''' <summary>書く直前に、ファイルがほかのアプリで書き換えられたので書かなかった（もう一度保存すればよい）。</summary>
        Changed
        ''' <summary>保存できない（読み直したファイルが開けない条件に当たる・範囲の印が壊れている・閉じていない・1MB を超える・表せない文字がある）。わけは <see cref="StyleEditorSave.Problem"/>。</summary>
        Refused
    End Enum

    ''' <summary>スタイルエディタの保存の結果（<see cref="StyleEditorFile.Save"/>）。</summary>
    Public NotInheritable Class StyleEditorSave

        Friend Sub New(outcome As StyleEditorSaveOutcome, Optional problem As String = Nothing, Optional text As String = Nothing,
                       Optional encoding As TextEncodingKind = TextEncodingKind.Utf8, Optional rangeText As String = Nothing, Optional written As Boolean = False)
            Me.Outcome = outcome
            Me.Problem = problem
            Me.Text = text
            Me.Encoding = encoding
            Me.RangeText = rangeText
            Me.Written = written
        End Sub

        Public ReadOnly Property Outcome As StyleEditorSaveOutcome

        ''' <summary>保存しなかったわけ（<see cref="StyleEditorSaveOutcome.Refused"/> のときだけ）。</summary>
        Public ReadOnly Property Problem As String

        ''' <summary>保存した後のファイルの中身（保存したときだけ。次の保存の「最後に読んだ中身」）。</summary>
        Public ReadOnly Property Text As String

        ''' <summary>ファイルの文字コード（保存したときだけ）。</summary>
        Public ReadOnly Property Encoding As TextEncodingKind

        ''' <summary>
        ''' 保存した後の範囲の文字（保存したとき。範囲がなければ Nothing。次の保存で、ほかのアプリの書き換えを見る）。
        ''' <see cref="StyleEditorSaveOutcome.RangeChanged"/> のときは、読み直した範囲の文字（時間内に終わらなかった保存が後で書いたものかを見分ける）。
        ''' </summary>
        Public ReadOnly Property RangeText As String

        ''' <summary>ファイルを書いたか（書き直すものがなくて書かなかったときは False）。</summary>
        Public ReadOnly Property Written As Boolean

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

        ''' <summary>
        ''' 保存する（02 §7.8.1 の「保存」。04 §7.5）。ファイルを読み直し、開けない条件に当たる・範囲の印が壊れている・閉じていなければ書かない。overwrite が
        ''' False なら、読み直した範囲の文字が expectedRange（開いたとき・最後に保存したときの範囲の文字。範囲がなかったら Nothing）と違えば書かない（範囲の
        ''' 外だけの変更は見ない）。範囲を values で書き直し（範囲の外は読み直したもののまま）、読み直したときの文字コード・BOM で、読み直したときの中身の印を
        ''' 確かめて書く（<see cref="EditableFile.Write"/>。シンボリックリンクは resolveTarget のパスで置き換える）。書き直すものがなければ書かない。
        ''' ファイルがなければ <see cref="StyleEditorSaveOutcome.Missing"/>。呼んだスレッドで読み書きする（関所の中で呼ぶ）。
        ''' </summary>
        ''' <exception cref="IOException">読めない・書けない（アクセス拒否以外。切断・使用中など）。</exception>
        ''' <exception cref="UnauthorizedAccessException">読み書きの権限がない。</exception>
        Public Shared Function Save(path As String, values As StyleEditorValues, expectedRange As String, overwrite As Boolean, entries As IFileEntryReader,
                                    resolveTarget As Func(Of String, String), Optional log As ILog = Nothing) As StyleEditorSave
            If values Is Nothing Then Throw New ArgumentNullException(NameOf(values))
            Dim current As StyleEditorFileRead
            Try
                current = Read(path, entries)
            Catch ex As Exception When TypeOf ex Is FileNotFoundException OrElse TypeOf ex Is DirectoryNotFoundException
                Return New StyleEditorSave(StyleEditorSaveOutcome.Missing)
            End Try
            If current.Kind <> EditableReadKind.Read Then Return New StyleEditorSave(StyleEditorSaveOutcome.Refused, RefusalText(current.Kind, current.Size))
            Dim range As StyleEditorRange = current.Sheet.Range
            Dim problem As String = RangeProblemText(range.State)
            If problem IsNot Nothing Then Return New StyleEditorSave(StyleEditorSaveOutcome.Refused, problem)
            If Not overwrite AndAlso Not String.Equals(range.Text, expectedRange, StringComparison.Ordinal) Then
                Return New StyleEditorSave(StyleEditorSaveOutcome.RangeChanged, rangeText:=range.Text)
            End If
            Return Write(path, current.Text, current.Encoding, current.Stamp, values, False, entries, resolveTarget, log)
        End Function

        ''' <summary>
        ''' なくなったファイルを、最後に読んだ（保存した）中身 text の範囲を values で書き直したもので、元のパスに作る（02 §7.8.1 の「この場所に保存し直す」。
        ''' 利用者が選んだとき）。文字コードは encoding。確かめずに書く（あれば置き換える）。呼んだスレッドで書く（関所の中で呼ぶ）。
        ''' </summary>
        ''' <exception cref="IOException">書けない（フォルダがない・切断など）。</exception>
        ''' <exception cref="UnauthorizedAccessException">書く権限がない。</exception>
        Public Shared Function Recreate(path As String, text As String, encoding As TextEncodingKind, values As StyleEditorValues, entries As IFileEntryReader,
                                        resolveTarget As Func(Of String, String), Optional log As ILog = Nothing) As StyleEditorSave
            If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
            If values Is Nothing Then Throw New ArgumentNullException(NameOf(values))
            Dim problem As String = RangeProblemText(StyleEditorSheet.FindRange(text).State)
            If problem IsNot Nothing Then Return New StyleEditorSave(StyleEditorSaveOutcome.Refused, problem)
            Return Write(path, text, encoding, Nothing, values, True, entries, resolveTarget, log)
        End Function

        ''' <summary>text の範囲を values で書き直して書く（force なら確かめずに書き、書き直すものがなくても書く）。</summary>
        Private Shared Function Write(path As String, text As String, encoding As TextEncodingKind, stamp As FileStamp, values As StyleEditorValues, force As Boolean,
                                      entries As IFileEntryReader, resolveTarget As Func(Of String, String), log As ILog) As StyleEditorSave
            Dim updated As String = StyleEditorSheet.Apply(text, values)
            Dim rangeText As String = StyleEditorSheet.FindRange(updated).Text
            ' 値がすべて既定で範囲もない・範囲が同じ（02 §7.8.1。保存したことにする）
            If Not force AndAlso String.Equals(updated, text, StringComparison.Ordinal) Then
                Return New StyleEditorSave(StyleEditorSaveOutcome.Saved, text:=text, encoding:=encoding, rangeText:=rangeText)
            End If
            Dim encoded As EncodedText = EditableFile.Encode(updated, encoding)
            If encoded.Bytes Is Nothing Then Return New StyleEditorSave(StyleEditorSaveOutcome.Refused, EditableFile.UnrepresentableText(encoded, encoding))
            If encoded.Bytes.LongLength > UserStyleSheet.MaxBytes Then
                Return New StyleEditorSave(StyleEditorSaveOutcome.Refused,
                                           "保存すると " & SizeText.FormatTotal(encoded.Bytes.LongLength) & " になり、独自スタイルの上限（1 MB）を超えるので、保存できません。")
            End If
            Dim written As EditableWrite = EditableFile.Write(path, encoded.Bytes, entries, stamp, force, resolveTarget, log)
            Select Case written.Outcome
                Case EditableWriteOutcome.Saved
                    Return New StyleEditorSave(StyleEditorSaveOutcome.Saved, text:=updated, encoding:=encoding, rangeText:=rangeText, written:=True)
                Case EditableWriteOutcome.Changed
                    Return New StyleEditorSave(StyleEditorSaveOutcome.Changed)
                Case Else
                    Return New StyleEditorSave(StyleEditorSaveOutcome.Missing)
            End Select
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
