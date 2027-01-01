using System.Text;
using CrestApps.OrchardCore.ContentTransfer.FileFormats;
using CrestApps.OrchardCore.ContentTransfer.Models;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.Tests.Modules.ContentTransfer;

public sealed class CsvContentTransferFileFormatProviderTests
{
    [Fact]
    public void CanHandle_WithCsvFile_ShouldReturnTrue()
    {
        var provider = new CsvContentTransferFileFormatProvider();

        var result = provider.CanHandle("items.csv");

        Assert.True(result);
    }

    // SEC-A17 / DRY-12h: the module wrote CSV with its own writer, which left a value that starts like a formula as a
    // formula, so an exported file ran it when opened in a spreadsheet. It now writes through the guarded CsvWriter.
    [Fact]
    public void CreateWriter_GuardsValuesThatStartLikeAFormula()
    {
        var provider = new CsvContentTransferFileFormatProvider();
        using var stream = new MemoryStream();

        using (var writer = provider.CreateWriter(stream, "Ignored"))
        {
            writer.WriteHeader(["Title", "Total"]);
            writer.WriteRow(["=1+1", "-42"]);
            writer.Flush();
        }

        var text = System.Text.Encoding.UTF8.GetString(stream.ToArray()).TrimStart('﻿');

        Assert.Contains("'=1+1", text);
        Assert.Contains(",-42", text);
    }

    [Fact]
    public void CreateReaderAndWriter_ShouldRoundTripCsvContent()
    {
        var provider = new CsvContentTransferFileFormatProvider();
        using var stream = new MemoryStream();

        using (var writer = provider.CreateWriter(stream, "Ignored"))
        {
            writer.WriteHeader(["Title", "Description"]);
            writer.WriteRow(["Item 1", "Line 1,\nLine 2"]);
            writer.Flush();
        }

        stream.Position = 0;

        using var reader = provider.CreateReader(stream);
        var columns = reader.GetColumnNames();
        var rows = reader.ReadRows().ToList();

        Assert.Equal(["Title", "Description"], columns);
        Assert.Single(rows);
        Assert.Equal("Item 1", rows[0][0]);
        Assert.Equal("Line 1,\nLine 2", rows[0][1]);
    }

    [Fact]
    public void CreateReader_KeepsAQuoteInTheMiddleOfACell()
    {
        // Arrange
        var provider = new CsvContentTransferFileFormatProvider();
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("Title,Description\r\nPipe,a 5\" pipe 6\" long\r\nHose,2\" wide\r\n"));

        // Act
        using var reader = provider.CreateReader(stream);
        var rows = reader.ReadRows().ToList();

        // Assert
        Assert.Equal(2, rows.Count);
        Assert.Equal("a 5\" pipe 6\" long", rows[0][1]);
        Assert.Equal("2\" wide", rows[1][1]);
    }

    [Fact]
    public void DRY_12h_AnExport_GuardsCellsASpreadsheetWouldRunAsAFormula()
    {
        var provider = new CsvContentTransferFileFormatProvider();
        using var stream = new MemoryStream();

        using (var writer = provider.CreateWriter(stream, "Ignored"))
        {
            writer.WriteHeader(["Title", "Price"]);
            writer.WriteRow(["=HYPERLINK(\"http://evil.example\",\"Click\")", "-5.00"]);
            writer.Flush();
        }

        var text = Encoding.UTF8.GetString(stream.ToArray());

        Assert.Contains("\"'=HYPERLINK(", text, StringComparison.Ordinal);
        Assert.Contains(",-5.00", text, StringComparison.Ordinal);
    }

    [Fact]
    public void DRY_12h_AGuardedCell_ImportsAsTheOriginalValue()
    {
        var provider = new CsvContentTransferFileFormatProvider();
        using var stream = new MemoryStream();

        using (var writer = provider.CreateWriter(stream, "Ignored"))
        {
            writer.WriteHeader(["Title", "Note"]);
            writer.WriteRow(["=1+1", "'quoted on purpose"]);
            writer.Flush();
        }

        stream.Position = 0;

        using var reader = provider.CreateReader(stream);
        var row = reader.ReadRows().Single();

        Assert.Equal("=1+1", row[0]);
        Assert.Equal("'quoted on purpose", row[1]);
    }

    /// <summary>
    /// SEC-A17: a value that itself starts with an apostrophe and a formula character must come back unchanged. The
    /// reader takes off one leading apostrophe in front of a formula character, so the writer adds one to such a value
    /// as well, and the removal is never ambiguous.
    /// </summary>
    [Theory]
    [InlineData("'@home' explained")]
    [InlineData("'-ism")]
    [InlineData("'=' operator")]
    [InlineData("''=x")]
    public void SEC_A17_AValueThatStartsWithAnApostropheAndAFormulaCharacter_RoundTrips(string value)
    {
        var provider = new CsvContentTransferFileFormatProvider();
        using var stream = new MemoryStream();

        using (var writer = provider.CreateWriter(stream, "Ignored"))
        {
            writer.WriteHeader(["Title"]);
            writer.WriteRow([value]);
            writer.Flush();
        }

        stream.Position = 0;

        using var reader = provider.CreateReader(stream);

        Assert.Equal(value, reader.ReadRows().Single()[0]);
    }

    /// <summary>
    /// SEC-A17: a quote that is never closed used to read the rest of the file into one cell. The cell limit stops it.
    /// </summary>
    [Fact]
    public void SEC_A17_AnUnclosedQuote_StopsAtTheCellLimit()
    {
        var provider = new CsvContentTransferFileFormatProvider(Microsoft.Extensions.Options.Options.Create(new CrestApps.OrchardCore.ContentTransfer.Models.ContentImportOptions { MaxCellLength = 100 }));
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("Title\r\n\"never closed" + string.Concat(Enumerable.Repeat("\r\nmore text", 50))));

        using var reader = provider.CreateReader(stream);

        Assert.Throws<InvalidOperationException>(() => reader.ReadRows().ToList());
    }

    [Fact]
    public void CreateReader_CountsAndReadsRowsAgain_FromASeekableStream()
    {
        // Arrange
        var provider = new CsvContentTransferFileFormatProvider();
        using var stream = new CountingStream(Encoding.UTF8.GetPreamble()
            .Concat(Encoding.UTF8.GetBytes("Name,Notes\nAda,\"line one\nline \"\"two\"\"\"\nGrace,\n\nAlan,last\n"))
            .ToArray());

        // Act
        using var reader = provider.CreateReader(stream);
        var count = reader.GetRowCount();
        var rows = reader.ReadRows().ToList();
        var rowsAgain = reader.ReadRows().ToList();

        // Assert
        Assert.Equal(["Name", "Notes"], reader.GetColumnNames());
        Assert.Equal(4, count);
        Assert.Equal(4, rows.Count);
        Assert.Equal("Ada", rows[0][0]);
        Assert.Equal("line one\nline \"two\"", rows[0][1]);
        Assert.Equal("Grace", rows[1][0]);
        Assert.Null(rows[2][0]);
        Assert.Equal(["Alan", "last"], rows[3]);
        Assert.Equal(4, rowsAgain.Count);
        Assert.Equal("Alan", rowsAgain[3][0]);
    }

    [Fact]
    public void CreateReader_DoesNotReadTheRowsAhead()
    {
        // Arrange
        // Every row used to be read into memory when the reader was created, and each run of a long import created
        // a reader, so a large file was held in memory for as long as the run lasted.
        var provider = new CsvContentTransferFileFormatProvider();
        var content = new StringBuilder("Name,Phone\n");

        for (var i = 0; i < 20_000; i++)
        {
            content.Append("Lead ").Append(i).Append(",555-000-").Append(i.ToString("D4")).Append('\n');
        }

        using var stream = new CountingStream(Encoding.UTF8.GetBytes(content.ToString()));

        // Act
        using var reader = provider.CreateReader(stream);
        var readByCreation = stream.BytesRead;
        var count = reader.GetRowCount();
        string[] first = null;
        var read = 0;

        foreach (var row in reader.ReadRows())
        {
            first ??= row;
            read++;
        }

        // Assert
        Assert.True(readByCreation < stream.Length / 2, $"Creating the reader read {readByCreation} of {stream.Length} bytes.");
        Assert.Equal(20_000, count);
        Assert.Equal(20_000, read);
        Assert.Equal(["Lead 0", "555-000-0000"], first);
    }

    [Fact]
    public void CreateReader_ReadsAStreamThatCannotSeek()
    {
        // Arrange
        var provider = new CsvContentTransferFileFormatProvider();
        using var stream = new CountingStream(Encoding.UTF8.GetBytes("Name\nAda\nGrace\n"), canSeek: false);

        // Act
        using var reader = provider.CreateReader(stream);
        var count = reader.GetRowCount();
        var rows = reader.ReadRows().Select(row => row[0]).ToList();

        // Assert
        Assert.Equal(2, count);
        Assert.Equal(["Ada", "Grace"], rows);
    }

    private sealed class CountingStream(byte[] buffer, bool canSeek = true) : MemoryStream(buffer)
    {
        public long BytesRead { get; private set; }

        public override bool CanSeek => canSeek && base.CanSeek;

        public override long Position
        {
            get => base.Position;
            set
            {
                if (!canSeek)
                {
                    throw new NotSupportedException();
                }

                base.Position = value;
            }
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = base.Read(buffer, offset, count);
            BytesRead += read;

            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            var read = base.Read(buffer);
            BytesRead += read;

            return read;
        }
    }

    // #1800: a file larger than a spreadsheet can be is imported as CSV, so its rows are limited only when a site asks for it.
    [Theory]
    [InlineData(0, true)]
    [InlineData(3, true)]
    [InlineData(2, false)]
    public void GetRowCount_RefusesAFileWithMoreRowsThanTheSiteAllows(int maxCsvRows, bool isRead)
    {
        // Arrange
        var provider = new CsvContentTransferFileFormatProvider(Options.Create(new ContentImportOptions { MaxCsvRows = maxCsvRows, MaxRows = 1 }));
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("Title\nOne\nTwo\nThree\n"));
        using var reader = provider.CreateReader(stream);

        // Act: an import counts the rows; a file in another layout, such as a store's product export, is read whole instead.
        var counted = Record.Exception(() => reader.GetRowCount());
        var read = Record.Exception(() => reader.ReadRows().Count());

        // Assert
        var expected = isRead ? null : "The file has more than 2 rows, the most an import may have.";
        Assert.Equal(expected, counted?.Message);
        Assert.Equal(expected, read?.Message);
    }

    [Fact]
    public void CreateReader_WithTheColumnLimitLifted_ReadsAFile()
    {
        // Arrange
        var provider = new CsvContentTransferFileFormatProvider(Options.Create(new ContentImportOptions { MaxColumns = int.MaxValue }));
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("Title,Body\nOne,Two\n"));

        // Act
        using var reader = provider.CreateReader(stream);

        // Assert
        Assert.Equal(["Title", "Body"], reader.GetColumnNames());
    }

    // A spreadsheet with a stray space far to the right is saved as CSV with thousands of empty columns.
    [Fact]
    public void CreateReader_ReadsAFileWhoseLinesEndInEmptyColumns()
    {
        // Arrange
        var empty = new string(',', 3_000);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes($"Title,Body{empty} \nOne,Two{empty}\n"));

        // Act
        using var reader = new CsvContentTransferFileFormatProvider().CreateReader(stream);

        // Assert
        Assert.Equal(["Title", "Body"], reader.GetColumnNames());
        Assert.Equal(["One", "Two"], Assert.Single(reader.ReadRows()));
    }

    // #1800: only a workbook's columns were limited, so a CSV file with any number of columns was read. The file of a file's
    // failed rows, which has an 'Errors' column more each time its rows fail again, is read as well.
    [Theory]
    [InlineData(1_000, 0, true)]
    [InlineData(1_001, 0, true)]
    [InlineData(1_002, 0, false)]
    [InlineData(1_000, 1, true)]
    [InlineData(1_000, 2, true)]
    [InlineData(1_000, 20, true)]
    [InlineData(1_000, 21, false)]
    [InlineData(1_001, 1, false)]
    public void CreateReader_RefusesAFileWithMoreColumnsThanAnImportMayHave(int columns, int errorColumns, bool isRead)
    {
        // Arrange
        var provider = new CsvContentTransferFileFormatProvider();
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(string.Join(',', Enumerable.Range(1, columns).Select(column => "C" + column).Concat(Enumerable.Repeat("Errors", errorColumns))) + "\n1\n"));

        // Act
        var exception = Record.Exception(() => provider.CreateReader(stream).Dispose());

        // Assert
        Assert.Equal(isRead, exception is null);
        Assert.Equal(isRead ? null : "The file has more than 1000 columns, the most an import may have.", exception?.Message);
    }
}
