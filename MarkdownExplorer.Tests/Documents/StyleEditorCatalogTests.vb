Imports MarkdownExplorer.Core.Documents
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>スタイルエディタの部位と項目の一覧・値（02 §7.8.1・04 §7.5。M4-138）。</summary>
<TestClass>
Public Class StyleEditorCatalogTests

    Private Shared Function Item(id As String) As StyleEditorItem
        Dim found As StyleEditorItem = StyleEditorCatalog.FindItem(id)
        Assert.IsNotNull(found, id)
        Return found
    End Function

    ''' <summary>部位は 02 §7.8.1 の表の順（見出し 1〜6 は 1 つずつ）。</summary>
    <TestMethod>
    Public Sub PartsFollowSpecificationOrder()
        CollectionAssert.AreEqual(
            {"本文", "段落・リスト", "見出し（共通）", "見出し 1", "見出し 2", "見出し 3", "見出し 4", "見出し 5", "見出し 6", "表", "コードブロック", "文中のコード", "引用", "リンク"},
            StyleEditorCatalog.Parts.Select(Function(part) part.Name).ToArray())
    End Sub

    ''' <summary>項目の名前（Id）は重ならず、どの項目にも名前と説明があり、数の項目は範囲を持つ。</summary>
    <TestMethod>
    Public Sub ItemsAreWellFormed()
        Dim items As List(Of StyleEditorItem) = StyleEditorCatalog.AllItems().ToList()
        Assert.AreEqual(items.Count, items.Select(Function(entry) entry.Id).Distinct(StringComparer.Ordinal).Count())
        For Each entry As StyleEditorItem In items
            Assert.IsFalse(String.IsNullOrWhiteSpace(entry.Name), entry.Id)
            Assert.IsFalse(String.IsNullOrWhiteSpace(entry.Description), entry.Id)
            If entry.IsNumber Then Assert.IsTrue(entry.Minimum < entry.Maximum, entry.Id)
            If entry.Kind = StyleItemKind.Choice Then
                Assert.IsTrue(entry.Choices.Count > 0, entry.Id)
                ' 選択肢を見分ける性質は、どの選択肢でも同じ
                Dim primary As String = entry.Choices(0).Declarations(0).Key
                Assert.IsTrue(entry.Choices.All(Function(choice) choice.Declarations(0).Key = primary), entry.Id)
            Else
                Assert.IsTrue(entry.Properties.Count > 0, entry.Id)
            End If
            ' セレクタの並びは、どれも本文（.markdown-body）の中の要素か本文（本文の背景の色だけは、ビューワのページの html・body も塗る）
            For Each selector As String In entry.Selector.Split(","c)
                Dim trimmed As String = selector.Trim()
                Dim viewerPage As Boolean = trimmed = "html:not(.compact)" OrElse trimmed = "html:not(.compact) body"
                Assert.IsTrue(trimmed.Contains(".markdown-body") OrElse (entry.Id.StartsWith("body.background", StringComparison.Ordinal) AndAlso viewerPage), entry.Id & ": " & trimmed)
            Next
        Next
    End Sub

    ''' <summary>色の項目は、ライトとダークの組で並ぶ（名前に配色が付く）。</summary>
    <TestMethod>
    Public Sub ColorsComeInLightAndDarkPairs()
        Dim items As List(Of StyleEditorItem) = StyleEditorCatalog.AllItems().ToList()
        For index As Integer = 0 To items.Count - 1
            Dim entry As StyleEditorItem = items(index)
            If entry.Kind <> StyleItemKind.Color Then
                Assert.AreEqual(StyleColorScheme.None, entry.Scheme, entry.Id)
                Continue For
            End If
            If entry.Scheme = StyleColorScheme.Light Then
                Dim dark As StyleEditorItem = items(index + 1)
                Assert.AreEqual(StyleColorScheme.Dark, dark.Scheme, entry.Id)
                Assert.AreEqual(entry.Selector, dark.Selector, entry.Id)
                Assert.IsTrue(entry.Name.EndsWith("（ライト）", StringComparison.Ordinal), entry.Id)
                Assert.IsTrue(dark.Name.EndsWith("（ダーク）", StringComparison.Ordinal), dark.Id)
            Else
                Assert.AreEqual(StyleColorScheme.Light, items(index - 1).Scheme, entry.Id)
            End If
        Next
    End Sub

    ''' <summary>要望の項目（余白・フォント・文字の大きさ・表のセルの余白・見出し）がある。</summary>
    <TestMethod>
    Public Sub CoversRequestedItems()
        Assert.AreEqual("padding-top", Item("body.padding.viewer.top").Properties(0))
        Assert.AreEqual(StyleItemKind.Font, Item("body.font").Kind)
        Assert.AreEqual(StyleItemKind.Pixels, Item("body.size.viewer").Kind)
        CollectionAssert.AreEqual({"padding-left", "padding-right"}, Item("table.padding.horizontal").Properties.ToArray())
        Assert.AreEqual(StyleItemKind.Scale, Item("h2.size").Kind)
        Assert.AreEqual(StyleItemKind.LineWidth, Item("h1.underline").Kind)
    End Sub

    ''' <summary>項目が効く表示（ビューワだけ・プレビューだけ・両方）は、セレクタから決まる。</summary>
    <TestMethod>
    Public Sub TargetsFollowSelectors()
        Assert.AreEqual(StyleEditorTarget.Viewer, Item("body.size.viewer").Target)
        Assert.AreEqual(StyleEditorTarget.Viewer, Item("body.maxWidth").Target)
        Assert.AreEqual(StyleEditorTarget.Preview, Item("body.padding.preview.top").Target)
        Assert.AreEqual(StyleEditorTarget.Both, Item("body.background.light").Target)
        Assert.AreEqual(StyleEditorTarget.Both, Item("h1.size").Target)
    End Sub

    ''' <summary>
    ''' 背景は background（色 1 つ）で書き、スタイルのグラデーションも置き換える（07 §1 の 400）。コードブロックの折り返しは、見本のくっきりが折り返しを
    ''' 付けた <c>pre:not(.mermaid-diagram) &gt; code</c> にも書く（04 §7.5）。
    ''' </summary>
    <TestMethod>
    Public Sub OverridesSampleStyleRules()
        For Each entry As StyleEditorItem In StyleEditorCatalog.AllItems()
            Assert.IsFalse(entry.Properties.Contains("background-color"), entry.Id)
        Next
        Assert.AreEqual("background", Item("h2.background.light").Properties(0))
        Dim crisp As String = UserStyleCatalog.FromCrispSample("くっきり")
        StringAssert.Contains(crisp, ".markdown-body pre:not(.mermaid-diagram) > code {")
        CollectionAssert.Contains(Item("code.wrap").Selector.Split(","c).Select(Function(entry) entry.Trim()).ToArray(), ".markdown-body pre:not(.mermaid-diagram) > code")
    End Sub

    ''' <summary>見本の文書は、すべての部位を含む。</summary>
    <TestMethod>
    Public Sub SampleContainsEveryPart()
        Dim sample As String = vbLf & StyleEditorCatalog.SampleMarkdown()
        For level As Integer = 1 To 6
            StringAssert.Contains(sample, vbLf & New String("#"c, level) & " 見出し " & level.ToString(Globalization.CultureInfo.InvariantCulture))
        Next
        StringAssert.Contains(sample, "- リストの項目")
        StringAssert.Contains(sample, "> 引用")
        StringAssert.Contains(sample, "|---|")
        StringAssert.Contains(sample, "```vb")
        StringAssert.Contains(sample, "`文中のコード`")
        StringAssert.Contains(sample, "[リンク](")
    End Sub

    ' ---- 値 ----

    ''' <summary>数は範囲に収め、項目の桁で丸める（px は整数、倍は小数 2 桁）。Nothing で既定に戻る。</summary>
    <TestMethod>
    Public Sub NumbersAreClampedAndRounded()
        Dim values As New StyleEditorValues()
        Dim size As StyleEditorItem = Item("body.size.viewer")
        values.SetNumber(size, 100D)
        Assert.AreEqual(72D, values.GetNumber(size).Value)
        values.SetNumber(size, 3D)
        Assert.AreEqual(8D, values.GetNumber(size).Value)
        values.SetNumber(size, 16.5D)
        Assert.AreEqual(17D, values.GetNumber(size).Value)
        Dim scale As StyleEditorItem = Item("h1.size")
        values.SetNumber(scale, 1.234D)
        Assert.AreEqual(1.23D, values.GetNumber(scale).Value)
        Assert.AreEqual(2, values.Count)
        values.SetNumber(size, Nothing)
        Assert.IsFalse(values.HasValue(size))
        Assert.IsNull(values.GetNumber(size))
        Assert.AreEqual(1, values.Count)
    End Sub

    ''' <summary>フォントの名前はビューワのフォントの欄の決まり（02 §10）で確かめ、空なら既定に戻る。</summary>
    <TestMethod>
    Public Sub FontNamesAreValidated()
        Dim values As New StyleEditorValues()
        Dim font As StyleEditorItem = Item("body.font")
        values.SetText(font, "  Meiryo  ")
        Assert.AreEqual("Meiryo", values.GetText(font))
        Assert.ThrowsExactly(Of ArgumentException)(Sub() values.SetText(font, "Meiryo, sans-serif"))
        Assert.ThrowsExactly(Of ArgumentException)(Sub() values.SetText(font, New String("x"c, 101)))
        Assert.AreEqual("Meiryo", values.GetText(font))
        values.SetText(font, " ")
        Assert.IsFalse(values.HasValue(font))
    End Sub

    ''' <summary>選択肢は Key（大文字小文字を区別しない）だけを受け、項目の Key で持つ。</summary>
    <TestMethod>
    Public Sub ChoicesAcceptKeysOnly()
        Dim values As New StyleEditorValues()
        Dim weight As StyleEditorItem = Item("headings.weight")
        values.SetText(weight, "NORMAL")
        Assert.AreEqual("normal", values.GetText(weight))
        Assert.ThrowsExactly(Of ArgumentException)(Sub() values.SetText(weight, "heavy"))
    End Sub

    ''' <summary>種類の違う読み書きは受けない。写しは元と切り離されている。</summary>
    <TestMethod>
    Public Sub KindsAreCheckedAndClonesAreIndependent()
        Dim values As New StyleEditorValues()
        Assert.ThrowsExactly(Of ArgumentException)(Sub() values.SetNumber(Item("body.font"), 1D))
        Assert.ThrowsExactly(Of ArgumentException)(Sub() values.SetColor(Item("body.size.viewer"), New StyleColor(1, 2, 3)))
        Assert.ThrowsExactly(Of ArgumentException)(Sub() values.GetText(Item("body.color.light")))
        values.SetColor(Item("body.color.light"), New StyleColor(1, 2, 3))
        Dim copy As StyleEditorValues = values.Clone()
        copy.Reset(Item("body.color.light"))
        Assert.AreEqual(New StyleColor(1, 2, 3), values.GetColor(Item("body.color.light")).Value)
        Assert.AreEqual(0, copy.Count)
    End Sub

    ' ---- 値の文字 ----

    <TestMethod>
    Public Sub FormatsNumbersInvariantly()
        Assert.AreEqual("1.5", StyleValueText.FormatNumber(1.5D, 2))
        Assert.AreEqual("2", StyleValueText.FormatNumber(2D, 2))
        Assert.AreEqual("0.88", StyleValueText.FormatNumber(0.875D, 2))
        Assert.AreEqual("17", StyleValueText.FormatNumber(16.5D, 0))
        Assert.AreEqual("-0.05", StyleValueText.FormatNumber(-0.05D, 2))
    End Sub

    ''' <summary>単位の付いた数を読む（単位のない 0 は受ける。ほかの単位・+ の符号・数でないものは読まない）。</summary>
    <TestMethod>
    Public Sub ParsesNumbersWithUnits()
        Assert.AreEqual(16D, StyleValueText.ParseNumber("16px", "px").Value)
        Assert.AreEqual(16D, StyleValueText.ParseNumber(" 16PX ", "px").Value)
        Assert.AreEqual(0D, StyleValueText.ParseNumber("0", "px").Value)
        Assert.AreEqual(1.25D, StyleValueText.ParseNumber("1.25em", "em").Value)
        Assert.AreEqual(1.8D, StyleValueText.ParseNumber("1.8", "").Value)
        Assert.AreEqual(-0.5D, StyleValueText.ParseNumber("-0.5em", "em").Value)
        Assert.IsNull(StyleValueText.ParseNumber("16", "px"))
        Assert.IsNull(StyleValueText.ParseNumber("1.5rem", "em"))
        Assert.IsNull(StyleValueText.ParseNumber("16px", "em"))
        Assert.IsNull(StyleValueText.ParseNumber("+1px", "px"))
        Assert.IsNull(StyleValueText.ParseNumber("big", "px"))
        Assert.IsNull(StyleValueText.ParseNumber("1e2px", "px"))
        Assert.IsNull(StyleValueText.ParseNumber("", "px"))
    End Sub

    ''' <summary>画面で打った数は、全角でも読み、単位は省いてよい（ほかの単位・+ の符号・指数・空は読まない）。</summary>
    <TestMethod>
    Public Sub ParsesTypedNumbers()
        Assert.AreEqual("60px #ff8800 -1.5 a", StyleValueText.ToHalfWidth("６０ｐｘ　＃ｆｆ８８００ −１．５ a"))
        Assert.AreEqual("", StyleValueText.ToHalfWidth(Nothing))
        Assert.AreEqual(60D, StyleValueText.ParseTypedNumber("６０ｐｘ", "px").Value)
        Assert.AreEqual(60D, StyleValueText.ParseTypedNumber(" 60 PX ", "px").Value)
        Assert.AreEqual(60D, StyleValueText.ParseTypedNumber("60", "px").Value)
        Assert.AreEqual(1.5D, StyleValueText.ParseTypedNumber("1.5倍", "倍").Value)
        Assert.AreEqual(-0.05D, StyleValueText.ParseTypedNumber("−０．０５ｅｍ", "em").Value)
        Assert.AreEqual(1.8D, StyleValueText.ParseTypedNumber("1.8", "").Value)
        For Each text As String In {"", "  ", "px", "16em", "+1", "1e2", "big", "1,5"}
            Assert.IsNull(StyleValueText.ParseTypedNumber(text, "px"), text)
        Next
    End Sub

    <TestMethod>
    Public Sub FormatsAndParsesColors()
        Assert.AreEqual("#1a73e8", StyleValueText.FormatColor(New StyleColor(&H1A, &H73, &HE8)))
        Assert.AreEqual("rgba(1, 2, 3, 0.5)", StyleValueText.FormatColor(New StyleColor(1, 2, 3, 128)))
        Assert.AreEqual("transparent", StyleValueText.FormatColor(StyleValueText.Transparent))
        Dim color As StyleColor
        Assert.IsTrue(StyleValueText.TryParseColor("#ABC", color))
        Assert.AreEqual(New StyleColor(&HAA, &HBB, &HCC), color)
        Assert.IsTrue(StyleValueText.TryParseColor("#1A73E8", color))
        Assert.AreEqual(New StyleColor(&H1A, &H73, &HE8), color)
        Assert.IsTrue(StyleValueText.TryParseColor("#11223380", color))
        Assert.AreEqual(New StyleColor(&H11, &H22, &H33, &H80), color)
        Assert.IsTrue(StyleValueText.TryParseColor("rgb(1, 2, 3)", color))
        Assert.AreEqual(New StyleColor(1, 2, 3), color)
        Assert.IsTrue(StyleValueText.TryParseColor("RGBA(1,2,3,0.5)", color))
        Assert.AreEqual(New StyleColor(1, 2, 3, 128), color)
        Assert.IsTrue(StyleValueText.TryParseColor(" Transparent ", color))
        Assert.AreEqual(StyleValueText.Transparent, color)
        ' 書いた形は、読むと同じ色になる
        Assert.IsTrue(StyleValueText.TryParseColor(StyleValueText.FormatColor(New StyleColor(10, 20, 30, 64)), color))
        Assert.AreEqual(New StyleColor(10, 20, 30, 64), color)
        For Each text As String In {"red", "#12", "#gggggg", "rgb(256, 0, 0)", "rgb(1, 2)", "rgba(1, 2, 3, 2)", "hsl(0, 0%, 0%)", ""}
            Assert.IsFalse(StyleValueText.TryParseColor(text, color), text)
        Next
    End Sub

    ''' <summary>フォントは引用して総称の書体を付ける。読むときは最初の名前を取る（総称の書体だけ・使えない名前は読まない）。</summary>
    <TestMethod>
    Public Sub FormatsAndParsesFonts()
        Assert.AreEqual("""BIZ UDPGothic"", sans-serif", StyleValueText.FormatFont("BIZ UDPGothic", "sans-serif"))
        Assert.AreEqual("""A\""B\\C"", monospace", StyleValueText.FormatFont("A""B\C", "monospace"))
        Assert.AreEqual("A""B\C", StyleValueText.ParseFont(StyleValueText.FormatFont("A""B\C", "monospace")))
        Assert.AreEqual("BIZ UDPGothic", StyleValueText.ParseFont("""BIZ UDPGothic"", sans-serif"))
        Assert.AreEqual("Yu Gothic", StyleValueText.ParseFont("'Yu Gothic'"))
        Assert.AreEqual("Meiryo", StyleValueText.ParseFont("Meiryo, sans-serif"))
        Assert.IsNull(StyleValueText.ParseFont("sans-serif"))
        Assert.IsNull(StyleValueText.ParseFont("""unclosed, sans-serif"))
        Assert.IsNull(StyleValueText.ParseFont(""))
    End Sub

End Class
