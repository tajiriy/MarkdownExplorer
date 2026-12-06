Imports MarkdownExplorer.Core.Export
Imports MarkdownExplorer.Core.Settings
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>PDF 出力の設定（02 §7.6。07 §1 #276。M4-39）。</summary>
<TestClass>
Public Class PdfExportSettingsTests

    ''' <summary>既定は 02 §7.6 の表のとおり。設定のファイルに項目がない・null なら既定。</summary>
    <TestMethod>
    Public Sub DefaultsFollowSpec()
        Dim settings As PdfExportSettings = New AppSettings().PdfExport
        Assert.AreEqual(PaperKind.A4, settings.Paper)
        Assert.AreEqual(PageOrientation.Portrait, settings.Orientation)
        Assert.AreEqual(20, settings.VerticalMargin)
        Assert.AreEqual(15, settings.HorizontalMargin)
        Assert.AreEqual(10.5, settings.FontSize)
        Assert.IsTrue(settings.KeepImagesWhole)
        Assert.IsFalse(settings.KeepBlocksWhole)
        Assert.AreEqual(HeadingPageBreak.None, settings.HeadingBreak)
        Assert.IsTrue(settings.WrapCode)
        Assert.IsTrue(settings.PrintBackgrounds)
        Assert.IsTrue(settings.ExpandDetails)
        Assert.IsTrue(settings.PageNumbers)
        Assert.IsFalse(settings.Header)
        Assert.AreEqual(PaperKind.A4, SettingsSerializer.Deserialize("{ }").PdfExport.Paper, "項目がない")
        Assert.AreEqual(10.5, SettingsSerializer.Deserialize("{ ""PdfExport"": null }").PdfExport.FontSize, "null")
        StringAssert.DoesNotMatch(SettingsSerializer.Serialize(New AppSettings()), New Text.RegularExpressions.Regex("""Paper"""), "既定のままなら名前を書かない")
    End Sub

    ''' <summary>書いて読むと同じ値に戻る。用紙・向き・見出しの改ページは名前で書く。</summary>
    <TestMethod>
    Public Sub RoundTripKeepsValues()
        Dim settings As New AppSettings()
        With settings.PdfExport
            .Paper = PaperKind.B5
            .Orientation = PageOrientation.Landscape
            .VerticalMargin = 12
            .HorizontalMargin = 8
            .FontSize = 12.5
            .KeepImagesWhole = False
            .KeepBlocksWhole = True
            .HeadingBreak = HeadingPageBreak.Level1And2
            .WrapCode = False
            .PrintBackgrounds = False
            .ExpandDetails = False
            .PageNumbers = False
            .Header = True
        End With
        Dim json As String = SettingsSerializer.Serialize(settings)
        StringAssert.Contains(json, """Paper"": ""B5""")
        StringAssert.Contains(json, """Orientation"": ""Landscape""")
        StringAssert.Contains(json, """HeadingBreak"": ""Level1And2""")
        Dim restored As PdfExportSettings = SettingsSerializer.Deserialize(json).PdfExport
        Assert.AreEqual(PaperKind.B5, restored.Paper)
        Assert.AreEqual(PageOrientation.Landscape, restored.Orientation)
        Assert.AreEqual(12, restored.VerticalMargin)
        Assert.AreEqual(8, restored.HorizontalMargin)
        Assert.AreEqual(12.5, restored.FontSize)
        Assert.IsFalse(restored.KeepImagesWhole)
        Assert.IsTrue(restored.KeepBlocksWhole)
        Assert.AreEqual(HeadingPageBreak.Level1And2, restored.HeadingBreak)
        Assert.IsFalse(restored.WrapCode)
        Assert.IsFalse(restored.PrintBackgrounds)
        Assert.IsFalse(restored.ExpandDetails)
        Assert.IsFalse(restored.PageNumbers)
        Assert.IsTrue(restored.Header)
    End Sub

    ''' <summary>知らない名前は既定として扱い、名前はそのまま書き戻す。大文字小文字・前後の空白は区別しない。数は名前として扱わない。知らない項目も書き戻す。</summary>
    <TestMethod>
    Public Sub UnknownNamesFallBackAndAreKept()
        Dim unknown As AppSettings = SettingsSerializer.Deserialize(
            "{ ""PdfExport"": { ""Paper"": ""Tabloid"", ""Orientation"": ""Diagonal"", ""HeadingBreak"": ""Level3"", ""Watermark"": ""draft"" } }")
        Assert.AreEqual(PaperKind.A4, unknown.PdfExport.Paper)
        Assert.AreEqual(PageOrientation.Portrait, unknown.PdfExport.Orientation)
        Assert.AreEqual(HeadingPageBreak.None, unknown.PdfExport.HeadingBreak)
        Dim json As String = SettingsSerializer.Serialize(unknown)
        StringAssert.Contains(json, """Paper"": ""Tabloid""")
        StringAssert.Contains(json, """Orientation"": ""Diagonal""")
        StringAssert.Contains(json, """HeadingBreak"": ""Level3""")
        StringAssert.Contains(json, """Watermark"": ""draft""")
        Dim cased As PdfExportSettings = SettingsSerializer.Deserialize(
            "{ ""PdfExport"": { ""Paper"": "" letter "", ""Orientation"": ""LANDSCAPE"", ""HeadingBreak"": ""level1"" } }").PdfExport
        Assert.AreEqual(PaperKind.Letter, cased.Paper)
        Assert.AreEqual(PageOrientation.Landscape, cased.Orientation)
        Assert.AreEqual(HeadingPageBreak.Level1, cased.HeadingBreak)
        Assert.AreEqual(PaperKind.A4, SettingsSerializer.Deserialize("{ ""PdfExport"": { ""Paper"": ""3"" } }").PdfExport.Paper, "数は名前として扱わない")
    End Sub

    ''' <summary>余白は 0〜50、文字の大きさは 6〜24 の 0.5 刻みに収める（読み込んだとき）。</summary>
    <TestMethod>
    Public Sub NormalizesRanges()
        Dim settings As PdfExportSettings = SettingsSerializer.Deserialize(
            "{ ""PdfExport"": { ""VerticalMargin"": -5, ""HorizontalMargin"": 80, ""FontSize"": 3 } }").PdfExport
        Assert.AreEqual(0, settings.VerticalMargin)
        Assert.AreEqual(50, settings.HorizontalMargin)
        Assert.AreEqual(6.0, settings.FontSize)
        Assert.AreEqual(24.0, SettingsSerializer.Deserialize("{ ""PdfExport"": { ""FontSize"": 30 } }").PdfExport.FontSize)
        Assert.AreEqual(10.5, PdfExportSettings.NormalizeFontSize(10.3), "0.5 刻みに丸める")
        Assert.AreEqual(10.0, PdfExportSettings.NormalizeFontSize(10.2))
        Assert.AreEqual(10.5, PdfExportSettings.NormalizeFontSize(10.25), "中間は大きいほうへ")
        Assert.AreEqual(10.5, PdfExportSettings.NormalizeFontSize(Double.NaN), "数でなければ既定")
        Assert.AreEqual(24.0, PdfExportSettings.NormalizeFontSize(Double.PositiveInfinity))
        Assert.AreEqual(50, PdfExportSettings.NormalizeMargin(Integer.MaxValue))
        Assert.AreEqual(0, PdfExportSettings.NormalizeMargin(Integer.MinValue))
    End Sub

    ''' <summary>写しは元と別のもの（写しを変えても元は変わらない）。知らない名前・知らない項目も写す。</summary>
    <TestMethod>
    Public Sub CloneIsIndependent()
        Dim original As PdfExportSettings = SettingsSerializer.Deserialize(
            "{ ""PdfExport"": { ""Paper"": ""Tabloid"", ""FontSize"": 12, ""Watermark"": ""draft"" } }").PdfExport
        Dim copy As PdfExportSettings = original.Clone()
        copy.FontSize = 9
        copy.Header = True
        copy.Unknown.Remove("Watermark")
        Assert.AreEqual(12.0, original.FontSize)
        Assert.IsFalse(original.Header)
        Assert.IsTrue(original.Unknown.ContainsKey("Watermark"), "知らない項目の入れ物も別")
        Dim settings As New AppSettings()
        settings.PdfExport = original.Clone()
        StringAssert.Contains(SettingsSerializer.Serialize(settings), """Paper"": ""Tabloid""", "知らない名前も写す")
    End Sub

End Class
