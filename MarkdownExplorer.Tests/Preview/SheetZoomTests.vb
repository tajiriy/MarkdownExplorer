Imports System.IO
Imports System.IO.Compression
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading
Imports MarkdownExplorer.Core.Archives
Imports MarkdownExplorer.Core.Logging
Imports MarkdownExplorer.Core.Preview
Imports Microsoft.VisualStudio.TestTools.UnitTesting

''' <summary>
''' Excel のプレビューの倍率（02 §6.2・04 §8。M4-248）: シートの先頭の書き換え、ブックの写しの作り方と写せないわけ、写しのパス、覚えたわけ、対象と倍率の選び方。
''' ブックは手で組む（Excel で保存したものの代わりに、同じ形の部品を置く）。
''' </summary>
<TestClass>
Public Class SheetZoomTests

    Private Const MainNamespace As String = "http://schemas.openxmlformats.org/spreadsheetml/2006/main"
    Private Const Declaration As String = "<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?>" & vbCrLf
    Private Const WorksheetType As String = "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"
    Private Const ChartsheetType As String = "application/vnd.openxmlformats-officedocument.spreadsheetml.chartsheet+xml"

    Private Shared ReadOnly Utf8 As New UTF8Encoding(False)
    Private Shared ReadOnly ShiftJis As Encoding = Encoding.GetEncoding(932)

    Private _folder As String

    <TestInitialize>
    Public Sub CreateFolder()
        _folder = Path.Combine(Path.GetTempPath(), "mdexplorer-tests-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(_folder)
    End Sub

    <TestCleanup>
    Public Sub DeleteFolder()
        If Directory.Exists(_folder) Then Directory.Delete(_folder, True)
    End Sub

    ''' <summary>xml（UTF-8）を書き換えた結果の文字列。changed に書き換えたかを返す。</summary>
    Private Shared Function Rewrite(xml As String, percent As Integer, ByRef changed As Boolean) As String
        Return Utf8.GetString(RewriteBytes(Utf8.GetBytes(xml), percent, changed))
    End Function

    Private Shared Function RewriteBytes(bytes As Byte(), percent As Integer, ByRef changed As Boolean) As Byte()
        Using input As New MemoryStream(bytes), output As New MemoryStream()
            changed = SheetZoom.RewriteSheet(input, output, percent)
            Return output.ToArray()
        End Using
    End Function

    Private Shared Function Worksheet(children As String) As String
        Return Declaration & "<worksheet xmlns=""" & MainNamespace & """ xmlns:r=""http://schemas.openxmlformats.org/officeDocument/2006/relationships"">" &
               children & "</worksheet>"
    End Function

    ''' <summary>
    ''' sheetViews のすべての sheetView の zoomScale を替える（なければ足す）。ほかの属性・子・コメント（中の sheetView も）・属性の値の中の &gt;・
    ''' 多バイトの文字・UTF-8 の BOM・先頭の後ろはそのまま。グラフシートの zoomToFit も変えない。
    ''' </summary>
    <TestMethod>
    Public Sub ReplacesZoomScaleOfEverySheetView()
        Dim tail As String = "<sheetFormatPr defaultRowHeight=""18""/><sheetData><row r=""1""><c r=""A1"" t=""inlineStr""><is><t>表&gt;</t></is></c></row></sheetData>"
        Dim input As String = Worksheet(
            "<sheetPr codeName=""シート&gt;1""><tabColor rgb=""FFFF0000""/></sheetPr><dimension ref=""A1:C3""/>" &
            "<sheetViews><sheetView tabSelected=""1"" zoomScale=""150"" zoomScaleNormal=""150"" workbookViewId=""0"" note='a>b'>" &
            "<pane xSplit=""1"" topLeftCell=""B1"" activePane=""topRight"" state=""frozen""/><selection activeCell=""A1"" sqref=""A1""/></sheetView>" &
            "<!-- <sheetView zoomScale=""9""> --><sheetView workbookViewId=""1"" topLeftCell=""B2""/></sheetViews>" & tail)
        Dim expected As String = input.Replace("zoomScale=""150""", "zoomScale=""75""").Replace("<sheetView workbookViewId=""1""", "<sheetView zoomScale=""75"" workbookViewId=""1""")
        Dim changed As Boolean
        Assert.AreEqual(expected, Rewrite(input, 75, changed))
        Assert.IsTrue(changed)

        ' UTF-8 の BOM は残す
        Dim withBom As Byte() = Utf8.GetPreamble().Concat(Utf8.GetBytes(input)).ToArray()
        CollectionAssert.AreEqual(Utf8.GetPreamble().Concat(Utf8.GetBytes(expected)).ToArray(), RewriteBytes(withBom, 75, changed))
        Assert.IsTrue(changed)

        Dim chart As String = Declaration & "<chartsheet xmlns=""" & MainNamespace & """><sheetPr/><sheetViews><sheetView zoomToFit=""1"" workbookViewId=""0""/></sheetViews><drawing/></chartsheet>"
        Assert.AreEqual(chart.Replace("<sheetView zoomToFit", "<sheetView zoomScale=""200"" zoomToFit"), Rewrite(chart, 200, changed))
        Assert.IsTrue(changed)
    End Sub

    ''' <summary>
    ''' sheetViews がなければ、sheetPr・dimension の後（どちらもなければ最初の子の前、子がなければ根の終わりの前）に足す。接頭辞は隣の要素に合わせる
    ''' （根だけが接頭辞を持つマクロシート）。空の sheetViews には sheetView を足す。
    ''' </summary>
    <TestMethod>
    Public Sub AddsSheetViewsWhenMissing()
        Dim changed As Boolean
        Dim added As String = "<sheetViews><sheetView workbookViewId=""0"" zoomScale=""50""/></sheetViews>"
        Assert.AreEqual(Worksheet("<sheetPr><outlinePr summaryBelow=""0""/></sheetPr><dimension ref=""A1""/>" & added & "<sheetFormatPr defaultRowHeight=""18""/><sheetData/>"),
                        Rewrite(Worksheet("<sheetPr><outlinePr summaryBelow=""0""/></sheetPr><dimension ref=""A1""/><sheetFormatPr defaultRowHeight=""18""/><sheetData/>"), 50, changed))
        Assert.IsTrue(changed)
        Assert.AreEqual(Worksheet(added & "<sheetData/>"), Rewrite(Worksheet("<sheetData/>"), 50, changed))
        Assert.AreEqual(Worksheet(added), Rewrite(Worksheet(""), 50, changed))
        Assert.AreEqual(Worksheet(added), Rewrite(Worksheet("<sheetViews/>"), 50, changed))
        Assert.AreEqual(Worksheet("<sheetViews><sheetView workbookViewId=""0"" zoomScale=""50""/></sheetViews>"), Rewrite(Worksheet("<sheetViews></sheetViews>"), 50, changed))
        Assert.IsTrue(changed)

        Dim prefixed As String = Declaration & "<x:worksheet xmlns:x=""" & MainNamespace & """><x:dimension ref=""A1""/>{0}<x:sheetData/></x:worksheet>"
        Assert.AreEqual(String.Format(prefixed, "<x:sheetViews><x:sheetView workbookViewId=""0"" zoomScale=""100""/></x:sheetViews>"),
                        Rewrite(String.Format(prefixed, ""), 100, changed))
        Dim macro As String = Declaration & "<xm:macrosheet xmlns=""" & MainNamespace & """ xmlns:xm=""http://schemas.microsoft.com/office/excel/2006/main"">{0}</xm:macrosheet>"
        Assert.AreEqual(String.Format(macro, "<sheetPr/><sheetViews><sheetView workbookViewId=""0"" zoomScale=""100""/></sheetViews><sheetData/>"),
                        Rewrite(String.Format(macro, "<sheetPr/><sheetData/>"), 100, changed))
        Assert.AreEqual(String.Format(macro, "<sheetViews><sheetView workbookViewId=""0"" zoomScale=""100""/></sheetViews><sheetData/>"),
                        Rewrite(String.Format(macro, "<sheetData/>"), 100, changed))
        Assert.IsTrue(changed)
    End Sub

    ''' <summary>
    ''' 変えずにそのまま流す（False）: UTF-16（BOM あり・なし）、UTF-8 でない encoding の宣言、DOCTYPE、先頭が 64KB の中で終わらない、途中で切れている。
    ''' </summary>
    <TestMethod>
    Public Sub KeepsSheetsItCannotRead()
        Dim xml As String = Worksheet("<sheetViews><sheetView zoomScale=""150"" workbookViewId=""0""/></sheetViews><sheetData/>")
        Dim inputs As New Dictionary(Of String, Byte()) From {
            {"UTF-16 の BOM", Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(xml.Replace("UTF-8", "UTF-16"))).ToArray()},
            {"UTF-16（BOM なし）", Encoding.Unicode.GetBytes(xml.Replace("UTF-8", "UTF-16"))},
            {"Shift_JIS の宣言", ShiftJis.GetBytes(xml.Replace("UTF-8", "Shift_JIS"))},
            {"DOCTYPE", Utf8.GetBytes(Declaration & "<!DOCTYPE worksheet>" & xml.Substring(Declaration.Length))},
            {"64KB を超える先頭", Utf8.GetBytes(Worksheet("<dimension ref=""A1""/><!--" & New String("x"c, SheetZoom.HeadLimit) & "--><sheetViews><sheetView workbookViewId=""0""/></sheetViews>"))},
            {"途中で切れている", Utf8.GetBytes(Declaration & "<worksheet xmlns=""" & MainNamespace & """><sheetViews><sheetView zoomScale=""150""")}}
        For Each pair As KeyValuePair(Of String, Byte()) In inputs
            Dim changed As Boolean = True
            CollectionAssert.AreEqual(pair.Value, RewriteBytes(pair.Value, 75, changed), pair.Key)
            Assert.IsFalse(changed, pair.Key)
        Next
        ' encoding の宣言が utf8・UTF-8 なら書き換える
        Dim changedUtf8 As Boolean
        Rewrite(xml.Replace("UTF-8", "utf8"), 75, changedUtf8)
        Assert.IsTrue(changedUtf8)
    End Sub

    ''' <summary>先頭の後ろ（64KB を超える中身）は、バイト列のまま流す。</summary>
    <TestMethod>
    Public Sub StreamsRestOfSheet()
        Dim rows As New StringBuilder()
        For index As Integer = 1 To 20000
            rows.Append("<row r=""").Append(index).Append("""><c r=""A").Append(index).Append("""><v>").Append(index).Append("</v></c></row>")
        Next
        Dim input As String = Worksheet("<dimension ref=""A1:A20000""/><sheetViews><sheetView zoomScale=""60"" workbookViewId=""0""/></sheetViews><sheetData>" & rows.ToString() & "</sheetData>")
        Assert.IsTrue(Utf8.GetByteCount(input) > SheetZoom.HeadLimit * 4)
        Dim changed As Boolean
        Assert.AreEqual(input.Replace("zoomScale=""60""", "zoomScale=""125"""), Rewrite(input, 125, changed))
        Assert.IsTrue(changed)
    End Sub

    ''' <summary>ブック（zip）を書く。parts は名前と中身（文字列は UTF-8、バイト列はそのまま）の組。</summary>
    Private Function CreateBook(name As String, parts As IEnumerable(Of KeyValuePair(Of String, Object))) As String
        Dim bookPath As String = Path.Combine(_folder, name)
        Using archive As ZipArchive = ZipFile.Open(bookPath, ZipArchiveMode.Create)
            For Each part As KeyValuePair(Of String, Object) In parts
                Dim bytes As Byte() = If(TypeOf part.Value Is String, Utf8.GetBytes(DirectCast(part.Value, String)), DirectCast(part.Value, Byte()))
                Using stream As Stream = archive.CreateEntry(part.Key).Open()
                    stream.Write(bytes, 0, bytes.Length)
                End Using
            Next
        End Using
        Return bookPath
    End Function

    Private Shared Function ContentTypes() As String
        Return Declaration & "<Types xmlns=""http://schemas.openxmlformats.org/package/2006/content-types"">" &
               "<Default Extension=""xml"" ContentType=""application/xml""/>" &
               "<Default Extension=""sheet"" ContentType=""" & WorksheetType & """/>" &
               "<Override PartName=""/xl/workbook.xml"" ContentType=""application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml""/>" &
               "<Override PartName=""/XL/Worksheets/Sheet1.xml"" ContentType=""" & WorksheetType & """/>" &
               "<Override PartName=""/xl/chartsheets/sheet1.xml"" ContentType=""" & ChartsheetType & """/>" &
               "</Types>"
    End Function

    ''' <summary>ワークシート 2 つ（Override・拡張子の Default）とグラフシート 1 つのブック。sheet2 の中身は second。</summary>
    Private Function CreateWorkbook(name As String, Optional second As Object = Nothing) As String
        Return CreateBook(name, New Dictionary(Of String, Object) From {
            {"[Content_Types].xml", ContentTypes()},
            {"xl/workbook.xml", Declaration & "<workbook xmlns=""" & MainNamespace & """><bookViews><workbookView xWindow=""0""/></bookViews></workbook>"},
            {"xl/worksheets/sheet1.xml", Worksheet("<sheetViews><sheetView zoomScale=""150"" workbookViewId=""0""/></sheetViews><sheetData/>")},
            {"xl/worksheets/sheet2.sheet", If(second, Worksheet("<dimension ref=""A1""/><sheetData/>"))},
            {"xl/chartsheets/sheet1.xml", Declaration & "<chartsheet xmlns=""" & MainNamespace & """><sheetPr/><drawing/></chartsheet>"},
            {"xl/media/image1.png", New Byte() {&H89, &H50, &H4E, &H47, 0, 1, 2, 3}}})
    End Function

    ''' <summary>ZipArchive で読んだ項目の名前と中身（UTF-8）。</summary>
    Private Shared Function ReadParts(zip As String) As Dictionary(Of String, String)
        Dim result As New Dictionary(Of String, String)(StringComparer.Ordinal)
        Using archive As ZipArchive = ZipFile.OpenRead(zip)
            For Each entry As ZipArchiveEntry In archive.Entries
                Using reader As New StreamReader(entry.Open(), Encoding.UTF8)
                    result.Add(entry.FullName, reader.ReadToEnd())
                End Using
            Next
        End Using
        Return result
    End Function

    Private Function NewZoom(Optional maxBytes As Long = SheetZoom.DefaultMaxBytes) As SheetZoom
        Return New SheetZoom(NullLog.Instance, ShiftJis, maxBytes)
    End Function

    ''' <summary>
    ''' 写し: すべてのシート（Override〔大文字小文字は区別しない〕・拡張子の Default・グラフシート）の倍率を替え、ほかの部品はそのまま。元のファイルは変えない。
    ''' ほかのアプリが書き込みの権利で開いているブックも読める。
    ''' </summary>
    <TestMethod>
    Public Sub MakesCopyWithEverySheetZoomed()
        Dim book As String = CreateWorkbook("請求.xlsx")
        Dim before As Byte() = File.ReadAllBytes(book)
        Dim destination As String = SheetZoom.CopyPathOf(Path.Combine(_folder, "sheetzoom"), book)
        Dim result As SheetZoomResult
        Using holder As New FileStream(book, FileMode.Open, FileAccess.ReadWrite, FileShare.Read)
            result = NewZoom().MakeCopy(book, destination, 125, CancellationToken.None)
        End Using
        Assert.AreEqual(SheetZoomProblem.None, result.Problem)
        Assert.AreEqual(destination, result.CopyPath)
        CollectionAssert.AreEqual(before, File.ReadAllBytes(book))
        Dim original As Dictionary(Of String, String) = ReadParts(book)
        Dim copy As Dictionary(Of String, String) = ReadParts(destination)
        CollectionAssert.AreEqual(original.Keys.ToArray(), copy.Keys.ToArray())
        StringAssert.Contains(copy("xl/worksheets/sheet1.xml"), "<sheetView zoomScale=""125"" workbookViewId=""0""/>")
        StringAssert.Contains(copy("xl/worksheets/sheet2.sheet"), "<dimension ref=""A1""/><sheetViews><sheetView workbookViewId=""0"" zoomScale=""125""/></sheetViews>")
        StringAssert.Contains(copy("xl/chartsheets/sheet1.xml"), "<sheetPr/><sheetViews><sheetView workbookViewId=""0"" zoomScale=""125""/></sheetViews><drawing/>")
        For Each name As String In {"[Content_Types].xml", "xl/workbook.xml", "xl/media/image1.png"}
            Assert.AreEqual(original(name), copy(name), name)
        Next
    End Sub

    ''' <summary>読み取れないシートがあれば、そのシートだけ変えずに「一部のシート」。どのシートも変えられなければ、写しを残さずにわけを返す。</summary>
    <TestMethod>
    Public Sub ReportsSheetsLeftUnchanged()
        Dim utf16 As Byte() = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(Worksheet("<sheetData/>").Replace("UTF-8", "UTF-16"))).ToArray()
        Dim some As String = CreateWorkbook("some.xlsx", utf16)
        Dim destination As String = SheetZoom.CopyPathOf(Path.Combine(_folder, "sheetzoom"), some)
        Dim result As SheetZoomResult = NewZoom().MakeCopy(some, destination, 50, CancellationToken.None)
        Assert.AreEqual(SheetZoomProblem.SomeSheets, result.Problem)
        Assert.AreEqual(destination, result.CopyPath)
        Assert.IsTrue(File.Exists(destination))

        Dim none As String = CreateBook("none.xlsx", New Dictionary(Of String, Object) From {
            {"[Content_Types].xml", ContentTypes()},
            {"xl/worksheets/sheet2.sheet", utf16}})
        destination = SheetZoom.CopyPathOf(Path.Combine(_folder, "sheetzoom"), none)
        result = NewZoom().MakeCopy(none, destination, 50, CancellationToken.None)
        Assert.AreEqual(SheetZoomProblem.NoSheetViews, result.Problem)
        Assert.IsNull(result.CopyPath)
        Assert.IsFalse(File.Exists(destination))
    End Sub

    ''' <summary>
    ''' 写せないわけ: zip でない（暗号化したブックは OLE の複合ファイル）・壊れている（[Content_Types].xml がない・途中で切れている）・zip64・シートが
    ''' パスワード付き・大きい（ファイル・シートの中身の展開後）・一時フォルダに書けない。どれも写しを残さない。取り消し・元のファイルがないときは例外。
    ''' </summary>
    <TestMethod>
    Public Sub ReportsBooksItCannotCopy()
        Dim cases As New Dictionary(Of String, SheetZoomProblem)()
        Dim encryptedBook As String = Path.Combine(_folder, "encrypted.xlsx")
        File.WriteAllBytes(encryptedBook, New Byte() {&HD0, &HCF, &H11, &HE0, &HA1, &HB1, &H1A, &HE1, 0, 0, 0, 0})
        cases.Add(encryptedBook, SheetZoomProblem.NotZip)
        cases.Add(CreateBook("no-types.xlsx", New Dictionary(Of String, Object) From {{"xl/worksheets/sheet1.xml", Worksheet("<sheetData/>")}}), SheetZoomProblem.Broken)
        Dim truncated As String = Path.Combine(_folder, "truncated.xlsx")
        File.WriteAllBytes(truncated, File.ReadAllBytes(CreateWorkbook("whole.xlsx")).Take(100).ToArray())
        cases.Add(truncated, SheetZoomProblem.Broken)
        Dim zip64 As String = Path.Combine(_folder, "zip64.xlsx")
        File.WriteAllBytes(zip64, New RawZip With {.Zip64 = True}.Add("[Content_Types].xml", ContentTypes()).Add("xl/worksheets/sheet1.xml", Worksheet("")).Build())
        cases.Add(zip64, SheetZoomProblem.Zip64)
        Dim locked As String = Path.Combine(_folder, "locked.xlsx")
        File.WriteAllBytes(locked, New RawZip().Add("[Content_Types].xml", ContentTypes()).
                                   Add("xl/worksheets/sheet1.xml", Worksheet(""), flags:=ZipEntryInfo.FlagEncrypted).Build())
        cases.Add(locked, SheetZoomProblem.Encrypted)
        For Each pair As KeyValuePair(Of String, SheetZoomProblem) In cases
            Dim destination As String = SheetZoom.CopyPathOf(Path.Combine(_folder, "sheetzoom"), pair.Key)
            Dim result As SheetZoomResult = NewZoom().MakeCopy(pair.Key, destination, 100, CancellationToken.None)
            Assert.AreEqual(pair.Value, result.Problem, pair.Key)
            Assert.IsNull(result.CopyPath, pair.Key)
            Assert.IsFalse(File.Exists(destination), pair.Key)
        Next

        ' 大きい: ファイルが上限を超える・ファイルは小さいがシートの中身（展開後）が上限を超える
        Dim book As String = CreateWorkbook("book.xlsx", Worksheet("<sheetData>" & String.Concat(Enumerable.Repeat("<row/>", 20000)) & "</sheetData>"))
        Dim length As Long = New FileInfo(book).Length
        Assert.AreEqual(SheetZoomProblem.TooLarge, NewZoom(length - 1).MakeCopy(book, Path.Combine(_folder, "a", "book.xlsx"), 100, CancellationToken.None).Problem)
        Assert.AreEqual(SheetZoomProblem.TooLarge, NewZoom(length + 1).MakeCopy(book, Path.Combine(_folder, "b", "book.xlsx"), 100, CancellationToken.None).Problem)
        Assert.AreEqual(SheetZoomProblem.None, NewZoom(200000).MakeCopy(book, Path.Combine(_folder, "c", "book.xlsx"), 100, CancellationToken.None).Problem)

        ' 一時フォルダに書けない（写しのフォルダの場所がファイル）
        Dim blocker As String = Path.Combine(_folder, "blocker")
        File.WriteAllText(blocker, "x")
        Dim blocked As SheetZoomResult = NewZoom().MakeCopy(book, Path.Combine(blocker, "abcd1234", "book.xlsx"), 100, CancellationToken.None)
        Assert.AreEqual(SheetZoomProblem.CopyFailed, blocked.Problem)
        Assert.IsNull(blocked.CopyPath)

        Using cancellation As New CancellationTokenSource()
            cancellation.Cancel()
            Assert.ThrowsExactly(Of OperationCanceledException)(Sub() NewZoom().MakeCopy(book, Path.Combine(_folder, "d", "book.xlsx"), 100, cancellation.Token))
        End Using
        Assert.ThrowsExactly(Of FileNotFoundException)(Sub() NewZoom().MakeCopy(Path.Combine(_folder, "missing.xlsx"), Path.Combine(_folder, "e", "book.xlsx"), 100, CancellationToken.None))
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Sub() NewZoom().MakeCopy(book, Path.Combine(_folder, "f", "book.xlsx"), SheetZoom.AsSaved, CancellationToken.None))
        Assert.ThrowsExactly(Of ArgumentOutOfRangeException)(Sub() NewZoom().MakeCopy(book, Path.Combine(_folder, "f", "book.xlsx"), 60, CancellationToken.None))
    End Sub

    ''' <summary>写しのパスは、乱数 8 文字のフォルダの下に元の名前。218 文字を超えるなら book&lt;拡張子&gt;。</summary>
    <TestMethod>
    Public Sub ChoosesCopyPath()
        Dim folder As String = Path.Combine(_folder, "sheetzoom")
        Dim copyPath As String = SheetZoom.CopyPathOf(folder, "D:\data\請求.xlsm")
        Assert.AreEqual("請求.xlsm", Path.GetFileName(copyPath))
        Assert.AreEqual(folder, Path.GetDirectoryName(Path.GetDirectoryName(copyPath)))
        StringAssert.Matches(Path.GetFileName(Path.GetDirectoryName(copyPath)), New Regex("^[0-9a-f]{8}$"))
        Assert.AreNotEqual(Path.GetDirectoryName(copyPath), Path.GetDirectoryName(SheetZoom.CopyPathOf(folder, "D:\data\請求.xlsm")))

        Dim longName As String = "D:\data\" & New String("a"c, 240) & ".xlsx"
        Dim shortened As String = SheetZoom.CopyPathOf(folder, longName)
        Assert.AreEqual("book.xlsx", Path.GetFileName(shortened))
        Assert.IsTrue(shortened.Length <= HandlerPreview.LongPathLength)
    End Sub

    ''' <summary>
    ''' 画面から呼ぶ作り方（Prepare）: 写しは folder の下の乱数のフォルダに置く。写さなかった・例外のときは乱数のフォルダを残さない。大きいブックは覚え、
    ''' 次からはファイルを読まずにわけを返す。写しのフォルダは中身ごと消せ、開いているものは消せなかったとして返す。
    ''' </summary>
    <TestMethod>
    Public Sub PreparesCopiesAndCleansUp()
        Dim book As String = CreateWorkbook("book.xlsx")
        Dim info As New FileInfo(book)
        Dim folder As String = Path.Combine(_folder, "sheetzoom")
        Dim prepared As SheetZoomResult = NewZoom().Prepare(book, info.Length, info.LastWriteTimeUtc, folder, 150, CancellationToken.None)
        Assert.AreEqual(SheetZoomProblem.None, prepared.Problem)
        Assert.AreEqual(folder, Path.GetDirectoryName(SheetZoom.CopyFolderOf(prepared.CopyPath)))
        CollectionAssert.AreEqual({SheetZoom.CopyFolderOf(prepared.CopyPath)}, Directory.GetDirectories(folder))

        Dim small As SheetZoom = NewZoom(10)
        Assert.AreEqual(SheetZoomProblem.TooLarge, small.Prepare(book, info.Length, info.LastWriteTimeUtc, folder, 150, CancellationToken.None).Problem)
        Dim encryptedBook As String = Path.Combine(_folder, "encrypted.xlsx")
        File.WriteAllBytes(encryptedBook, New Byte() {&HD0, &HCF, &H11, &HE0})
        Assert.AreEqual(SheetZoomProblem.NotZip, small.Prepare(encryptedBook, 4, DateTime.UtcNow, folder, 150, CancellationToken.None).Problem)
        Assert.ThrowsExactly(Of FileNotFoundException)(Sub() small.Prepare(Path.Combine(_folder, "missing.xlsx"), 1, DateTime.UtcNow, folder, 150, CancellationToken.None))
        CollectionAssert.AreEqual({SheetZoom.CopyFolderOf(prepared.CopyPath)}, Directory.GetDirectories(folder), "写さなかった乱数のフォルダは残さない")
        ' 覚えたので、ファイルを読まない（消してもわけを返す）
        File.Copy(book, book & ".bak")
        File.Delete(book)
        Assert.AreEqual(SheetZoomProblem.TooLarge, small.Prepare(book, info.Length, info.LastWriteTimeUtc, folder, 150, CancellationToken.None).Problem)
        Assert.ThrowsExactly(Of FileNotFoundException)(Sub() small.Prepare(book, info.Length, info.LastWriteTimeUtc, folder, 75, CancellationToken.None))

        Dim held As String = Path.Combine(folder, "abcd0000")
        Directory.CreateDirectory(held)
        Dim missing As String = Path.Combine(folder, "dead0000")
        Using holder As New FileStream(Path.Combine(held, "book.xlsx"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None)
            CollectionAssert.AreEqual({held}, SheetZoom.DeleteCopyFolders({SheetZoom.CopyFolderOf(prepared.CopyPath), held, missing}, NullLog.Instance))
        End Using
        Assert.IsFalse(Directory.Exists(SheetZoom.CopyFolderOf(prepared.CopyPath)))
        Assert.IsTrue(Directory.Exists(held))
        Assert.AreEqual(0, SheetZoom.DeleteCopyFolders({held}, NullLog.Instance).Count)
        Assert.IsFalse(Directory.Exists(held))
    End Sub

    ''' <summary>
    ''' 取り消し（関所の時間切れ・選択替え・倍率替え）は例外で返し、わけを覚えない。写しを残さなかったとき（どのシートも変えられない）は、作った乱数のフォルダも
    ''' 消す。
    ''' </summary>
    <TestMethod>
    Public Sub PrepareLeavesNothingWhenCanceledOrUnchanged()
        Dim book As String = CreateWorkbook("book.xlsx")
        Dim info As New FileInfo(book)
        Dim folder As String = Path.Combine(_folder, "sheetzoom")
        Dim zoom As SheetZoom = NewZoom()
        Using cancellation As New CancellationTokenSource()
            cancellation.Cancel()
            Assert.ThrowsExactly(Of OperationCanceledException)(Sub() zoom.Prepare(book, info.Length, info.LastWriteTimeUtc, folder, 150, cancellation.Token))
        End Using
        Assert.IsFalse(Directory.Exists(folder) AndAlso Directory.GetDirectories(folder).Length > 0, "取り消したら乱数のフォルダを残さない")
        Assert.AreEqual(SheetZoomProblem.None, zoom.RememberedProblem(book, info.Length, info.LastWriteTimeUtc, 150))
        Dim prepared As SheetZoomResult = zoom.Prepare(book, info.Length, info.LastWriteTimeUtc, folder, 150, CancellationToken.None)
        Assert.AreEqual(SheetZoomProblem.None, prepared.Problem)

        Dim utf16 As Byte() = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(Worksheet("<sheetData/>").Replace("UTF-8", "UTF-16"))).ToArray()
        Dim none As String = CreateBook("none.xlsx", New Dictionary(Of String, Object) From {
            {"[Content_Types].xml", ContentTypes()},
            {"xl/worksheets/sheet2.sheet", utf16}})
        Dim noneInfo As New FileInfo(none)
        Dim unchanged As SheetZoomResult = zoom.Prepare(none, noneInfo.Length, noneInfo.LastWriteTimeUtc, folder, 150, CancellationToken.None)
        Assert.AreEqual(SheetZoomProblem.NoSheetViews, unchanged.Problem)
        Assert.IsNull(unchanged.CopyPath)
        CollectionAssert.AreEqual({SheetZoom.CopyFolderOf(prepared.CopyPath)}, Directory.GetDirectories(folder), "写しを残さなかった乱数のフォルダは消す")

        Assert.ThrowsExactly(Of ArgumentException)(Function() SheetZoom.CopyFolderOf(""))
        Assert.ThrowsExactly(Of ArgumentNullException)(Function() SheetZoom.DeleteCopyFolders(Nothing, NullLog.Instance))
    End Sub

    ''' <summary>消すのは、写しの置き場（sheetzoom）の下の 16 進 8 文字のフォルダだけ。ほかのフォルダは中身ごと残し、記録だけする（返さない）。</summary>
    <TestMethod>
    Public Sub DeletesOnlyCopyFolders()
        Dim folder As String = Path.Combine(_folder, SheetZoom.FolderName)
        Dim copy As String = Path.Combine(folder, "0123abcd")
        Dim others As String() = {
            folder,
            Path.Combine(folder, "notacopy"),
            Path.Combine(folder, "0123abcd0"),
            Path.Combine(_folder, "elsewhere", "4567cdef"),
            Path.Combine(folder, "..", "89abcdef")}
        For Each target As String In others.Concat({copy})
            Directory.CreateDirectory(target)
            File.WriteAllText(Path.Combine(target, "keep.txt"), "x")
        Next
        Dim log As New MemoryLog()
        Assert.AreEqual(0, SheetZoom.DeleteCopyFolders(others.Concat({copy, "", "relative\0123abcd"}), log).Count)
        Assert.IsFalse(Directory.Exists(copy))
        For Each target As String In others
            Assert.IsTrue(File.Exists(Path.Combine(target, "keep.txt")), target)
        Next
        Assert.AreEqual(others.Length + 2, log.Entries.Where(Function(entry) entry.Item2.Contains("写しのフォルダでないので、消さない")).Count())

        Assert.IsTrue(SheetZoom.IsCopyFolder(SheetZoom.CopyFolderOf(SheetZoom.CopyPathOf(folder, "C:\data\a.xlsx"))))
        Assert.IsTrue(SheetZoom.IsCopyFolder(Path.Combine(_folder, "SHEETZOOM", "0123ABCD") & "\"))
    End Sub

    ''' <summary>大きい・時間切れのわけだけを、パス（大文字小文字は区別しない）・大きさ・更新日時・倍率ごとに覚える。</summary>
    <TestMethod>
    Public Sub RemembersSlowBooks()
        Dim zoom As SheetZoom = NewZoom()
        Dim time As New DateTime(2026, 12, 18, 1, 2, 3, DateTimeKind.Utc)
        zoom.Remember("D:\data\a.xlsx", 100, time, 50, SheetZoomProblem.TooLarge)
        zoom.Remember("D:\data\b.xlsx", 100, time, 50, SheetZoomProblem.TimedOut)
        zoom.Remember("D:\data\c.xlsx", 100, time, 50, SheetZoomProblem.NotZip)
        Assert.AreEqual(SheetZoomProblem.TooLarge, zoom.RememberedProblem("d:\DATA\A.xlsx", 100, time, 50))
        Assert.AreEqual(SheetZoomProblem.TimedOut, zoom.RememberedProblem("D:\data\b.xlsx", 100, time, 50))
        Assert.AreEqual(SheetZoomProblem.None, zoom.RememberedProblem("D:\data\c.xlsx", 100, time, 50))
        Assert.AreEqual(SheetZoomProblem.None, zoom.RememberedProblem("D:\data\a.xlsx", 101, time, 50))
        Assert.AreEqual(SheetZoomProblem.None, zoom.RememberedProblem("D:\data\a.xlsx", 100, time.AddSeconds(1), 50))
        Assert.AreEqual(SheetZoomProblem.None, zoom.RememberedProblem("D:\data\a.xlsx", 100, time, 75))
    End Sub

    ''' <summary>帯を出すのは OOXML のブックを Excel のハンドラで出すとき。倍率は選べる値にそろえ、表示とわけの文がある。</summary>
    <TestMethod>
    Public Sub ChoosesTargetsAndPercents()
        Dim word As New Guid("84F66100-FF7C-4FB4-B0C0-02CD7FB668FE")
        For Each name As String In {"a.xlsx", "a.XLSM", "a.xltx", "a.xltm"}
            Assert.IsTrue(SheetZoom.IsTarget("D:\" & name, SheetZoom.ExcelHandler), name)
            Assert.IsFalse(SheetZoom.IsTarget("D:\" & name, word), name)
        Next
        For Each name As String In {"a.xls", "a.xlsb", "a.docx", "a"}
            Assert.IsFalse(SheetZoom.IsTarget("D:\" & name, SheetZoom.ExcelHandler), name)
        Next
        CollectionAssert.AreEqual({0, 50, 75, 100, 125, 150, 200}, SheetZoom.Choices.ToArray())
        For Each percent As Integer In SheetZoom.Choices
            Assert.AreEqual(percent, SheetZoom.Normalize(percent))
        Next
        For Each percent As Integer In {-1, 1, 60, 400, Integer.MaxValue}
            Assert.AreEqual(SheetZoom.AsSaved, SheetZoom.Normalize(percent), percent.ToString())
        Next
        Assert.AreEqual("ファイルのまま", SheetZoom.Label(0))
        Assert.AreEqual("150%", SheetZoom.Label(150))
        Dim texts As New HashSet(Of String)()
        For Each problem As SheetZoomProblem In [Enum].GetValues(GetType(SheetZoomProblem))
            Dim text As String = SheetZoom.ProblemText(problem)
            If problem = SheetZoomProblem.None Then
                Assert.AreEqual("", text)
            Else
                Assert.IsTrue(text.Length > 0 AndAlso texts.Add(text), problem.ToString())
            End If
        Next
    End Sub

End Class
