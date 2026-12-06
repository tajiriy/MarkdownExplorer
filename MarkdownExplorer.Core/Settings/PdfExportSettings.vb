Imports MarkdownExplorer.Core.Export
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq

Namespace Settings

    ''' <summary>
    ''' PDF 出力の設定（02 §7.6。07 §1 #276。M4-39）。「PDF に出力」ウィンドウで保存したときに覚え、次に開いたときに使う（設定ウィンドウには出さず、
    ''' 設定のエクスポートには書き出されるが、インポートでは取り込まない。02 §10）。用紙・向き・見出しの改ページは名前で書き、知らない名前は既定として扱って、名前はそのまま書き戻す。
    ''' 余白・文字の大きさは、読み込んだときに範囲に収める（<see cref="Normalize"/>）。
    ''' </summary>
    Public NotInheritable Class PdfExportSettings

        ''' <summary>余白（mm）の下限・上限と既定。</summary>
        Public Const MinMargin As Integer = 0
        Public Const MaxMargin As Integer = 50
        Public Const DefaultVerticalMargin As Integer = 20
        Public Const DefaultHorizontalMargin As Integer = 15

        ''' <summary>文字の大きさ（pt）の下限・上限・刻み・既定。</summary>
        Public Const MinFontSize As Double = 6
        Public Const MaxFontSize As Double = 24
        Public Const FontSizeStep As Double = 0.5
        Public Const DefaultFontSize As Double = 10.5

        ''' <summary>用紙（既定は A4）。</summary>
        <JsonIgnore>
        Public Property Paper As PaperKind
            Get
                Return ParseName(PaperName, PaperKind.A4)
            End Get
            Set(value As PaperKind)
                PaperName = value.ToString()
            End Set
        End Property

        <JsonProperty("Paper", NullValueHandling:=NullValueHandling.Ignore)>
        Private Property PaperName As String

        ''' <summary>用紙の向き（既定は縦）。</summary>
        <JsonIgnore>
        Public Property Orientation As PageOrientation
            Get
                Return ParseName(OrientationName, PageOrientation.Portrait)
            End Get
            Set(value As PageOrientation)
                OrientationName = value.ToString()
            End Set
        End Property

        <JsonProperty("Orientation", NullValueHandling:=NullValueHandling.Ignore)>
        Private Property OrientationName As String

        ''' <summary>上下の余白（mm）。</summary>
        Public Property VerticalMargin As Integer = DefaultVerticalMargin

        ''' <summary>左右の余白（mm）。</summary>
        Public Property HorizontalMargin As Integer = DefaultHorizontalMargin

        ''' <summary>本文の文字の大きさ（pt。見出し・コード・表は本文に比例する）。</summary>
        Public Property FontSize As Double = DefaultFontSize

        ''' <summary>
        ''' 画像のページ送り（07 §1 #274）。True なら、ページの残りに収まらない画像・図は次のページへ送り、1 ページに収まらないものは縮める。False なら、
        ''' 送らずに続けて置き、ページの境目で分ける。
        ''' </summary>
        Public Property KeepImagesWhole As Boolean = True

        ''' <summary>表・コードブロック・引用を、なるべくページの途中で分けない（図は <see cref="KeepImagesWhole"/> に従う）。</summary>
        Public Property KeepBlocksWhole As Boolean

        ''' <summary>見出しの前で改ページするか（既定はしない）。</summary>
        <JsonIgnore>
        Public Property HeadingBreak As HeadingPageBreak
            Get
                Return ParseName(HeadingBreakName, HeadingPageBreak.None)
            End Get
            Set(value As HeadingPageBreak)
                HeadingBreakName = value.ToString()
            End Set
        End Property

        <JsonProperty("HeadingBreak", NullValueHandling:=NullValueHandling.Ignore)>
        Private Property HeadingBreakName As String

        ''' <summary>コードの長い行を折り返す（False なら、用紙の幅からはみ出した部分は切れる）。</summary>
        Public Property WrapCode As Boolean = True

        ''' <summary>背景の色（コードブロック・表の見出し・引用など）を出力する。</summary>
        Public Property PrintBackgrounds As Boolean = True

        ''' <summary>閉じた折りたたみ（details。フロントマターは除く）を開いて出す。</summary>
        Public Property ExpandDetails As Boolean = True

        ''' <summary>フッターの中央にページ番号（ページ / 全体のページ数）を出す。</summary>
        Public Property PageNumbers As Boolean = True

        ''' <summary>ヘッダーの左に文書のファイル名、右に書き出した日付を出す。</summary>
        Public Property Header As Boolean

        ''' <summary>この版が知らない項目（そのまま書き戻す）。</summary>
        <JsonExtensionData>
        Public Property Unknown As IDictionary(Of String, JToken)

        ''' <summary>余白・文字の大きさを範囲に収める（設定のファイルを手で書き換えたときのため）。</summary>
        Public Sub Normalize()
            VerticalMargin = NormalizeMargin(VerticalMargin)
            HorizontalMargin = NormalizeMargin(HorizontalMargin)
            FontSize = NormalizeFontSize(FontSize)
        End Sub

        ''' <summary>余白（mm）を範囲（0〜50）に収める。</summary>
        Public Shared Function NormalizeMargin(value As Integer) As Integer
            Return Math.Max(MinMargin, Math.Min(MaxMargin, value))
        End Function

        ''' <summary>文字の大きさ（pt）を範囲（6〜24）に収め、0.5 刻みに丸める（数でなければ既定）。</summary>
        Public Shared Function NormalizeFontSize(value As Double) As Double
            If Double.IsNaN(value) Then Return DefaultFontSize
            Dim clamped As Double = Math.Max(MinFontSize, Math.Min(MaxFontSize, value))
            Return Math.Round(clamped / FontSizeStep, MidpointRounding.AwayFromZero) * FontSizeStep
        End Function

        ''' <summary>写し（ウィンドウで変えている間に使う。知らない名前・知らない項目も写す）。</summary>
        Public Function Clone() As PdfExportSettings
            Dim copy As PdfExportSettings = DirectCast(MemberwiseClone(), PdfExportSettings)
            If Unknown IsNot Nothing Then copy.Unknown = New Dictionary(Of String, JToken)(Unknown)
            Return copy
        End Function

        ''' <summary>名前を列挙の値にする（大文字小文字・前後の空白は区別しない）。空・知らない名前なら fallback。</summary>
        Private Shared Function ParseName(Of T As Structure)(name As String, fallback As T) As T
            If String.IsNullOrWhiteSpace(name) Then Return fallback
            For Each candidate As String In [Enum].GetNames(GetType(T))
                If String.Equals(candidate, name.Trim(), StringComparison.OrdinalIgnoreCase) Then Return DirectCast([Enum].Parse(GetType(T), candidate), T)
            Next
            Return fallback
        End Function

    End Class

End Namespace
