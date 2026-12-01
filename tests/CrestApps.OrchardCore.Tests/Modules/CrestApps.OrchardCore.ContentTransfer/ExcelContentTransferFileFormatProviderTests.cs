using CrestApps.OrchardCore.ContentTransfer.OpenXml.Services;
using CrestApps.OrchardCore.ContentTransfer.Models;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace CrestApps.OrchardCore.Tests.Modules.ContentTransfer;

public sealed class ExcelContentTransferFileFormatProviderTests
{
    [Fact]
    public void CanHandle_WithXlsxFile_ShouldReturnTrue()
    {
        var provider = new ExcelContentTransferFileFormatProvider();

        var result = provider.CanHandle("items.xlsx");

        Assert.True(result);
    }

    [Fact]
    public void CreateReaderAndWriter_ShouldRoundTripWorkbookContent()
    {
        var provider = new ExcelContentTransferFileFormatProvider();
        using var stream = new MemoryStream();

        using (var writer = provider.CreateWriter(stream, "Content Items"))
        {
            writer.WriteHeader(["Title", "Description"]);
            writer.WriteRow(["Item 1", "Value 1"]);
            writer.Flush();
        }

        stream.Position = 0;

        using var reader = provider.CreateReader(stream);
        var columns = reader.GetColumnNames();
        var rows = reader.ReadRows().ToList();

        Assert.Equal(["Title", "Description"], columns);
        Assert.Single(rows);
        Assert.Equal("Item 1", rows[0][0]);
        Assert.Equal("Value 1", rows[0][1]);
    }

    /// <summary>
    /// SEC-A17: the module's own export writes a long HTML or Markdown body into one cell. With the default limits, a
    /// workbook it exported imports again.
    /// </summary>
    [Fact]
    public void CreateReaderAndWriter_RoundTripACellLongerThanExcelsOwnLimit_WithTheDefaultLimits()
    {
        var provider = new ExcelContentTransferFileFormatProvider();
        var body = new string('x', 40_000);
        using var stream = new MemoryStream();

        using (var writer = provider.CreateWriter(stream, "Content Items"))
        {
            writer.WriteHeader(["Title", "Body"]);
            writer.WriteRow(["Item 1", body]);
            writer.Flush();
        }

        stream.Position = 0;

        using var reader = provider.CreateReader(stream);

        Assert.Equal(body, reader.ReadRows().Single()[1]);
    }

    [Fact]
    public void CanHandle_IgnoresExtensionCase_AndRejectsOtherFormats()
    {
        var provider = new ExcelContentTransferFileFormatProvider();

        Assert.True(provider.CanHandle("items.XLSX"));
        Assert.False(provider.CanHandle("items.csv"));
    }

    [Fact]
    public void CreateReaderAndWriter_ShouldRoundTripSeveralRows_AndCountThem()
    {
        var provider = new ExcelContentTransferFileFormatProvider();
        using var stream = new MemoryStream();

        using (var writer = provider.CreateWriter(stream, "Leads"))
        {
            writer.WriteHeader(["Title", "Phone"]);
            writer.WriteRow(["Item 1", "+17025550101"]);
            writer.WriteRow(["Item 2", "+17025550102"]);
            writer.Flush();
        }

        stream.Position = 0;

        using var reader = provider.CreateReader(stream);
        var rows = reader.ReadRows().ToList();

        Assert.Equal(["Title", "Phone"], reader.GetColumnNames());
        Assert.Equal(2, reader.GetRowCount());
        Assert.Equal(2, rows.Count);
        Assert.Equal(["Item 1", "+17025550101"], rows[0]);
        Assert.Equal(["Item 2", "+17025550102"], rows[1]);
    }

    [Fact]
    public void CreateReader_ShouldResolveSharedStrings_IncludingRichTextRuns()
    {
        using var stream = CreateWorkbook(
            ["Name", "Notes"],
            [
                Row(1, SharedCell("A1", 0), SharedCell("B1", 1)),
                Row(2, SharedCell("A2", 2), SharedCell("B2", 3)),
            ]);

        using var reader = new ExcelContentTransferFileFormatProvider().CreateReader(stream);
        var rows = reader.ReadRows().ToList();

        Assert.Equal(["Name", "Notes"], reader.GetColumnNames());
        Assert.Single(rows);
        Assert.Equal("Jane Doe", rows[0][0]);
        Assert.Equal("Bold and plain", rows[0][1]);
    }

    [Fact]
    public void CreateReader_ShouldFillHeaderGaps_AndPlaceCellsByReference()
    {
        using var stream = CreateWorkbook(
            [],
            [
                // The header skips column B and leaves column D blank.
                Row(1, InlineCell("A1", "First"), InlineCell("C1", "Third"), InlineCell("D1", "  ")),
                Row(2, InlineCell("B2", "only b"), NumberCell("D2", "42")),
                Row(3, InlineCell("A3", "a"), InlineCell("C3", "c"), InlineCell("F3", "beyond the header")),
            ]);

        using var reader = new ExcelContentTransferFileFormatProvider().CreateReader(stream);
        var rows = reader.ReadRows().ToList();

        Assert.Equal(["First", "Col 2", "Third", "Col 4"], reader.GetColumnNames());
        Assert.Equal(2, reader.GetRowCount());
        Assert.Equal([null, "only b", null, "42"], rows[0]);
        Assert.Equal(["a", null, "c", null], rows[1]);
    }

    [Fact]
    public void CreateReader_ShouldCountAndStreamEveryRow_AndAllowReadingTwice()
    {
        const int dataRows = 5_000;
        var sheetRows = new List<Row>
        {
            Row(1, InlineCell("A1", "Id"), InlineCell("B1", "Phone")),
        };

        for (var i = 1; i <= dataRows; i++)
        {
            var rowIndex = (uint)(i + 1);
            sheetRows.Add(Row(rowIndex, NumberCell("A" + rowIndex, i.ToString()), InlineCell("B" + rowIndex, "+1702555" + i.ToString("D4"))));
        }

        using var stream = CreateWorkbook([], sheetRows);
        using var reader = new ExcelContentTransferFileFormatProvider().CreateReader(stream);

        Assert.Equal(dataRows, reader.GetRowCount());

        // A resumed import skips the rows it already processed; the reader must stream from the start each time.
        var firstPass = reader.ReadRows().Take(3).ToList();
        var secondPass = reader.ReadRows().ToList();

        Assert.Equal(["1", "+17025550001"], firstPass[0]);
        Assert.Equal(dataRows, secondPass.Count);
        Assert.Equal([dataRows.ToString(), "+1702555" + dataRows.ToString("D4")], secondPass[^1]);
    }

    [Fact]
    public void CreateReader_WithHeaderOnly_ShouldReturnNoRows()
    {
        using var stream = CreateWorkbook([], [Row(1, InlineCell("A1", "Title"))]);

        using var reader = new ExcelContentTransferFileFormatProvider().CreateReader(stream);

        Assert.Equal(["Title"], reader.GetColumnNames());
        Assert.Equal(0, reader.GetRowCount());
        Assert.Empty(reader.ReadRows());
    }

    // SEC-A17: a header cell whose reference names a far column made the reader add a name for every column before it,
    // and the shared strings and cells had no bound. The limits come from ContentImportOptions.
    [Fact]
    public void CreateReader_RefusesAHeaderBeyondTheColumnLimit()
    {
        using var stream = CreateWorkbook([], [Row(1, InlineCell("A1", "First"), InlineCell("ZZZ1", "Far"))]);
        var provider = new ExcelContentTransferFileFormatProvider(Microsoft.Extensions.Options.Options.Create(new CrestApps.OrchardCore.ContentTransfer.Models.ContentImportOptions { MaxColumns = 100 }));

        var exception = Assert.Throws<InvalidOperationException>(() => provider.CreateReader(stream));

        Assert.Contains("100", exception.Message);
    }

    [Fact]
    public void CreateReader_RefusesMoreSharedStringsThanTheLimit()
    {
        using var stream = CreateWorkbook(["Name", "Notes"], [Row(1, SharedCell("A1", 0), SharedCell("B1", 1))]);
        var provider = new ExcelContentTransferFileFormatProvider(Microsoft.Extensions.Options.Options.Create(new CrestApps.OrchardCore.ContentTransfer.Models.ContentImportOptions { MaxSharedStrings = 2 }));

        Assert.Throws<InvalidOperationException>(() => provider.CreateReader(stream));
    }

    [Fact]
    public void ReadRows_RefusesACellLongerThanTheLimit()
    {
        using var stream = CreateWorkbook([], [Row(1, InlineCell("A1", "Name")), Row(2, InlineCell("A2", new string('x', 50)))]);
        var provider = new ExcelContentTransferFileFormatProvider(Microsoft.Extensions.Options.Options.Create(new CrestApps.OrchardCore.ContentTransfer.Models.ContentImportOptions { MaxCellLength = 10 }));
        using var reader = provider.CreateReader(stream);

        Assert.Throws<InvalidOperationException>(() => reader.ReadRows().ToList());
    }

    [Fact]
    public void CreateReader_RefusesMoreRowsThanTheLimit()
    {
        using var stream = CreateWorkbook([], [Row(1, InlineCell("A1", "Name")), Row(2, InlineCell("A2", "a")), Row(3, InlineCell("A3", "b")), Row(4, InlineCell("A4", "c"))]);
        var provider = new ExcelContentTransferFileFormatProvider(Microsoft.Extensions.Options.Options.Create(new CrestApps.OrchardCore.ContentTransfer.Models.ContentImportOptions { MaxRows = 2 }));

        Assert.Throws<InvalidOperationException>(() => provider.CreateReader(stream));
    }

    [Fact]
    public void CreateReader_WithEmptySheet_ShouldThrow()
    {
        using var stream = CreateWorkbook([], []);

        var exception = Assert.Throws<InvalidOperationException>(() => new ExcelContentTransferFileFormatProvider().CreateReader(stream));

        Assert.Equal("Unable to find a tab in the file that contains data.", exception.Message);
    }

    // SEC-A17 round 5: the shared strings were capped in count and per string but not in total, a row was loaded whole
    // with no cell cap, and the decompressed size of the workbook had no bound.
    [Fact]
    public void CreateReader_RefusesSharedStringsLongerInTotalThanTheLimit()
    {
        // "Name", "Notes", "Jane Doe" and "Bold and plain" hold 31 characters together; each is under the cell limit.
        using var stream = CreateWorkbook(["Name", "Notes"], [Row(1, SharedCell("A1", 0), SharedCell("B1", 1))]);
        var provider = CreateProvider(new ContentImportOptions { MaxSharedStringCharacters = 20 });

        var exception = Assert.Throws<InvalidOperationException>(() => provider.CreateReader(stream));

        Assert.Contains("shared strings", exception.Message);
    }

    [Fact]
    public void CreateReader_ReadsSharedStringsWithinTheTotalLimit()
    {
        using var stream = CreateWorkbook(["Name", "Notes"], [Row(1, SharedCell("A1", 0), SharedCell("B1", 1))]);
        var provider = CreateProvider(new ContentImportOptions { MaxSharedStringCharacters = 31 });

        using var reader = provider.CreateReader(stream);

        Assert.Equal(["Name", "Notes"], reader.GetColumnNames());
    }

    [Fact]
    public void ReadRows_RefusesARowWithMoreCellsThanTheLimit()
    {
        // The extra cells sit past the header's columns, which the reader never keeps, so only the cap stops them.
        var cells = Enumerable.Range(0, 10).Select(i => InlineCell(GetColumnName(i + 3) + "2", "x")).ToArray();
        using var stream = CreateWorkbook([], [Row(1, InlineCell("A1", "Name"), InlineCell("B1", "Notes")), Row(2, cells)]);
        var provider = CreateProvider(new ContentImportOptions { MaxCellsPerRow = 5 });
        using var reader = provider.CreateReader(stream);

        var exception = Assert.Throws<InvalidOperationException>(() => reader.ReadRows().ToList());

        Assert.Contains("5 cells", exception.Message);
    }

    [Fact]
    public void CreateReader_RefusesAHeaderWithMoreCellsThanTheLimit()
    {
        var cells = Enumerable.Range(0, 10).Select(i => InlineCell(GetColumnName(i + 1) + "1", "Column " + i)).ToArray();
        using var stream = CreateWorkbook([], [Row(1, cells)]);
        var provider = CreateProvider(new ContentImportOptions { MaxCellsPerRow = 5 });

        Assert.Throws<InvalidOperationException>(() => provider.CreateReader(stream));
    }

    [Fact]
    public void CreateReader_RefusesHeaderCellsThatRepeatAReferenceBeyondTheColumnLimit()
    {
        // Every cell names A1, so none is past the column limit by its reference, but each added a column name.
        var cells = Enumerable.Range(0, 10).Select(i => InlineCell("A1", "Column " + i)).ToArray();
        using var stream = CreateWorkbook([], [Row(1, cells)]);
        var provider = CreateProvider(new ContentImportOptions { MaxColumns = 3 });

        Assert.Throws<InvalidOperationException>(() => provider.CreateReader(stream));
    }

    [Fact]
    public void ReadRows_KeepsAnEmptyRow_AndReadsTheRowsAfterIt()
    {
        using var stream = CreateWorkbook([], [Row(1, InlineCell("A1", "Name"), InlineCell("B1", "Notes")), Row(2), Row(3, InlineCell("B3", "after"))]);

        using var reader = new ExcelContentTransferFileFormatProvider().CreateReader(stream);
        var rows = reader.ReadRows().ToList();

        Assert.Equal(2, reader.GetRowCount());
        Assert.Equal(2, rows.Count);
        Assert.Equal([null, null], rows[0]);
        Assert.Equal([null, "after"], rows[1]);
    }

    [Fact]
    public void CreateReader_RefusesAWorkbookLargerThanTheDecompressedLimit()
    {
        using var stream = CreateWorkbook([], [Row(1, InlineCell("A1", "Name")), Row(2, InlineCell("A2", "Jane Doe"))]);
        var provider = CreateProvider(new ContentImportOptions { MaxDecompressedSize = 500 });

        var exception = Assert.Throws<InvalidOperationException>(() => provider.CreateReader(stream));

        Assert.Contains("decompressed", exception.Message);
    }

    [Fact]
    public void CreateReader_RefusesAPartThatGrowsPastTheCompressionRatio_WithTheDefaultLimits()
    {
        // Four million repeated characters, in a cell past the header's columns, compress about a thousand times over.
        using var stream = CreateWorkbook([], [Row(1, InlineCell("A1", "Name")), Row(2, InlineCell("A2", "Jane Doe"), InlineCell("Z2", new string('x', 4_000_000)))]);

        var exception = Assert.Throws<InvalidOperationException>(() => new ExcelContentTransferFileFormatProvider().CreateReader(stream));

        Assert.Contains("100 times", exception.Message);
    }

    [Fact]
    public void CreateReader_RefusesAnArchiveThatUnderstatesThePartSizes()
    {
        using var stream = CreateWorkbook([], [Row(1, InlineCell("A1", "Name")), Row(2, InlineCell("A2", new string('y', 5_000)))]);

        // The archive now claims each worksheet decompresses to 10 bytes, under any limit, while it holds far more.
        UnderstateEntrySizes(stream, "worksheets/", 10);

        Assert.Throws<InvalidOperationException>(() => new ExcelContentTransferFileFormatProvider().CreateReader(stream));
    }

    [Fact]
    public void CreateReader_RefusesAFileThatIsNotAnArchive()
    {
        using var stream = new MemoryStream("Name,Notes\r\nJane,Doe\r\n"u8.ToArray());

        Assert.Throws<InvalidOperationException>(() => new ExcelContentTransferFileFormatProvider().CreateReader(stream));
    }

    private static ExcelContentTransferFileFormatProvider CreateProvider(ContentImportOptions options)
        => new(Microsoft.Extensions.Options.Options.Create(options));

    private static string GetColumnName(int columnNumber)
    {
        var name = string.Empty;

        while (columnNumber > 0)
        {
            var modulo = (columnNumber - 1) % 26;
            name = (char)('A' + modulo) + name;
            columnNumber = (columnNumber - modulo) / 26;
        }

        return name;
    }

    /// <summary>
    /// Rewrites the uncompressed size that the central directory and the local header of each matching entry declare.
    /// </summary>
    private static void UnderstateEntrySizes(MemoryStream stream, string nameContains, uint declaredSize)
    {
        var bytes = stream.ToArray();
        var patched = 0;

        for (var i = 0; i + 46 <= bytes.Length; i++)
        {
            // Central directory file header: signature, then the uncompressed size at 24 and the local header offset at 42.
            if (BitConverter.ToUInt32(bytes, i) != 0x02014b50)
            {
                continue;
            }

            var nameLength = BitConverter.ToUInt16(bytes, i + 28);
            var name = System.Text.Encoding.UTF8.GetString(bytes, i + 46, nameLength);

            if (!name.Contains(nameContains, StringComparison.Ordinal))
            {
                continue;
            }

            BitConverter.GetBytes(declaredSize).CopyTo(bytes, i + 24);

            var localHeader = (int)BitConverter.ToUInt32(bytes, i + 42);
            BitConverter.GetBytes(declaredSize).CopyTo(bytes, localHeader + 22);
            patched++;
        }

        Assert.True(patched > 0);

        stream.SetLength(0);
        stream.Write(bytes);
        stream.Position = 0;
    }

    private static MemoryStream CreateWorkbook(string[] headerSharedStrings, IEnumerable<Row> rows)
    {
        var stream = new MemoryStream();

        using (var document = SpreadsheetDocument.Create(stream, SpreadsheetDocumentType.Workbook))
        {
            var workbookPart = document.AddWorkbookPart();
            workbookPart.Workbook = new Workbook();

            if (headerSharedStrings.Length > 0)
            {
                var sharedStringPart = workbookPart.AddNewPart<SharedStringTablePart>();
                var table = new SharedStringTable();

                foreach (var text in headerSharedStrings)
                {
                    table.Append(new SharedStringItem(new Text(text)));
                }

                table.Append(new SharedStringItem(new Text("Jane Doe")));
                table.Append(new SharedStringItem(
                    new Run(new RunProperties(new Bold()), new Text("Bold")),
                    new Run(new Text(" and plain") { Space = SpaceProcessingModeValues.Preserve })));

                sharedStringPart.SharedStringTable = table;
            }

            var worksheetPart = workbookPart.AddNewPart<WorksheetPart>();
            worksheetPart.Worksheet = new Worksheet(new SheetData(rows));

            workbookPart.Workbook.AppendChild(new Sheets()).Append(new Sheet()
            {
                Id = workbookPart.GetIdOfPart(worksheetPart),
                SheetId = 1,
                Name = "Sheet1",
            });

            workbookPart.Workbook.Save();
        }

        stream.Position = 0;

        return stream;
    }

    private static Row Row(uint rowIndex, params Cell[] cells)
        => new(cells) { RowIndex = rowIndex };

    private static Cell SharedCell(string reference, int index)
        => new()
        {
            CellReference = reference,
            DataType = CellValues.SharedString,
            CellValue = new CellValue(index.ToString()),
        };

    private static Cell InlineCell(string reference, string value)
        => new()
        {
            CellReference = reference,
            DataType = CellValues.String,
            CellValue = new CellValue(value),
        };

    private static Cell NumberCell(string reference, string value)
        => new()
        {
            CellReference = reference,
            CellValue = new CellValue(value),
        };
}
