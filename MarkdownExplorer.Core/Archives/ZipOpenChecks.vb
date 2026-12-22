Imports MarkdownExplorer.Core.FileSystem

Namespace Archives

    ''' <summary>
    ''' zip の中のファイルを「開く」ために取り出す前の確かめ（02 §5.6。B-ZP-02・03。M4-316）。取り出す前に、展開後の大きさと取り出し先の空き容量を比べ、
    ''' 大きいものは尋ねる。実行できる種類の確かめは <see cref="RiskyFileTypes"/>。判定と文だけを持ち、ファイルには触れない。
    ''' </summary>
    Public NotInheritable Class ZipOpenChecks

        Private Sub New()
        End Sub

        ''' <summary>取り出す前に利用者に尋ねる展開後の大きさ（1GB 以上）。</summary>
        Public Const ConfirmBytes As Long = 1024L * 1024 * 1024

        ''' <summary>展開後の大きさ size が、尋ねる大きさ（<see cref="ConfirmBytes"/>）以上か。</summary>
        Public Shared Function NeedsSizeConfirmation(size As Long) As Boolean
            Return size >= ConfirmBytes
        End Function

        ''' <summary>大きいファイルを取り出す前の確かめの文。</summary>
        Public Shared Function ConfirmSizeText(name As String, size As Long) As String
            Return "「" & RiskyFileTypes.VisibleName(name) & "」は、取り出すと " & SizeText.FormatTotal(size) & " になります。" & vbCrLf &
                   "取り出しには時間と空き容量がかかります。取り出して開きますか？"
        End Function

        ''' <summary>
        ''' 取り出す前の空き容量の知らせ（足りないとき。足りる・空きが分からないなら Nothing）。取り出し先の空きは、展開後の大きさより少し余裕を見て比べる
        ''' （取り出しの間は <c>.partial</c> が増えるだけなので、大きさ分あれば足りる）。
        ''' </summary>
        Public Shared Function SpaceNotice(size As Long, freeBytes As Long?) As String
            Return ZipExpander.SpaceNotice(size, freeBytes)
        End Function

        ''' <summary>開いたあとの知らせ（取り出した写しを開いたこと。変えても zip には戻らない）。</summary>
        Public Shared Function OpenedCopyNotice(name As String) As String
            Return "zip から取り出した写しを開きました（読み取り専用。変えても zip には戻りません）: " & RiskyFileTypes.VisibleName(name)
        End Function

    End Class

End Namespace
