using System.Buffers;
using System.Diagnostics;
using System.IO.Compression;
using CrestApps.OrchardCore.ContentTransfer.Telemetry;
using CrestApps.OrchardCore.Diagnostics;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using CrestApps.OrchardCore.ContentTransfer.Models;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.ContentTransfer.OpenXml.Services;

public sealed class ExcelContentTransferFileFormatProvider : IContentTransferFileFormatProvider
{
    private readonly ContentImportOptions _options;

    /// <summary>
    /// Initializes a new instance of the <see cref="ExcelContentTransferFileFormatProvider"/> class with the default
    /// limits.
    /// </summary>
    public ExcelContentTransferFileFormatProvider()
        : this(Options.Create(new ContentImportOptions()))
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ExcelContentTransferFileFormatProvider"/> class.
    /// </summary>
    /// <param name="options">The import options, which hold the limits of a file.</param>
    public ExcelContentTransferFileFormatProvider(IOptions<ContentImportOptions> options)
    {
        _options = options.Value;
    }

    public string FileExtension => ".xlsx";

    public string ContentType => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public bool CanHandle(string fileName)
        => Path.GetExtension(fileName).Equals(FileExtension, StringComparison.OrdinalIgnoreCase);

    public IContentTransferFileReader CreateReader(Stream stream)
        => new ExcelFileReader(stream, _options);

    public IContentTransferFileWriter CreateWriter(Stream stream, string sheetName)
        => new ExcelFileWriter(stream, sheetName);

    private static void RecordOperation(string operation, long startTimestamp)
    {
        ContentTransferDiagnostics.Record(ContentTransferDiagnostics.FileOperationDuration, Stopwatch.GetElapsedTime(startTimestamp).TotalSeconds, new TagList
        {
            { CrestAppsOrchardCoreTelemetry.FormatTag, "xlsx" },
            { CrestAppsOrchardCoreTelemetry.OperationTag, operation },
        });
    }

    /// <summary>
    /// Reads the first worksheet with <see cref="OpenXmlReader"/> so only the cells of one row are held in memory at a
    /// time. The row count is taken in one pass when the reader opens and every <see cref="ReadRows"/> call streams the
    /// sheet again. Before the workbook opens, its decompressed size is checked against
    /// <see cref="ContentImportOptions.MaxDecompressedSize"/> and <see cref="ContentImportOptions.MaxCompressionRatio"/>.
    /// </summary>
    private sealed class ExcelFileReader : IContentTransferFileReader
    {
        private const string NoDataMessage = "Unable to find a tab in the file that contains data.";

        private readonly SpreadsheetDocument _document;
        private readonly WorksheetPart _worksheetPart;
        private readonly List<string> _sharedStrings;
        private readonly List<string> _columnNames;
        private readonly int _rowCount;
        private readonly int _maxCellLength;
        private readonly int _maxCellsPerRow;

        public ExcelFileReader(Stream stream, ContentImportOptions options)
        {
            _maxCellLength = options.MaxCellLength;
            _maxCellsPerRow = options.MaxCellsPerRow;

            // Opening reads the shared strings and counts the rows of the sheet before the first row is imported.
            var startTimestamp = Stopwatch.GetTimestamp();

            EnsureDecompressedSizeWithinLimits(stream, options.MaxDecompressedSize, options.MaxCompressionRatio);

            _document = SpreadsheetDocument.Open(stream, false);
            var workbookPart = _document.WorkbookPart
                ?? throw new InvalidOperationException("Unable to read the uploaded file.");

            var firstSheet = workbookPart.Workbook.Descendants<Sheet>().FirstOrDefault()
                ?? throw new InvalidOperationException(NoDataMessage);

            _worksheetPart = (WorksheetPart)workbookPart.GetPartById(firstSheet.Id);
            _sharedStrings = ReadSharedStrings(workbookPart.GetPartsOfType<SharedStringTablePart>().FirstOrDefault(), options.MaxSharedStrings, options.MaxSharedStringCharacters, _maxCellLength);

            List<(int ColumnIndex, Cell Cell)> headerCells;
            using (var reader = OpenXmlReader.Create(_worksheetPart))
            {
                headerCells = ReadRowCells(reader, int.MaxValue).FirstOrDefault()
                    ?? throw new InvalidOperationException(NoDataMessage);
            }

            var columnNames = new List<string>();
            foreach (var (columnIndex, cell) in headerCells)
            {
                var columnName = GetCellValue(cell)?.Trim() ?? string.Empty;

                // A header cell that names a far column would otherwise add a name for every column before it, and
                // header cells that repeat a reference would otherwise add a name each.
                if (columnIndex < 0 || columnIndex >= options.MaxColumns || columnNames.Count >= options.MaxColumns)
                {
                    throw new InvalidOperationException($"The file has more than {options.MaxColumns} columns, the most an import may have.");
                }

                while (columnNames.Count < columnIndex)
                {
                    columnNames.Add("Col " + (columnNames.Count + 1));
                }

                if (string.IsNullOrEmpty(columnName))
                {
                    columnName = "Col " + (columnIndex + 1);
                }

                columnNames.Add(columnName);
            }

            _columnNames = columnNames;
            _rowCount = Math.Max(CountRows(_worksheetPart) - 1, 0);

            if (_rowCount > options.MaxRows)
            {
                throw new InvalidOperationException($"The file has more than {options.MaxRows} rows, the most an import may have.");
            }
            RecordOperation("open", startTimestamp);
        }

        public IReadOnlyList<string> GetColumnNames() => _columnNames;

        public int GetRowCount() => _rowCount;

        public IEnumerable<string[]> ReadRows()
        {
            var columnCount = _columnNames.Count;

            using var reader = OpenXmlReader.Create(_worksheetPart);

            // Only the cells under a column are loaded; the others are counted against the per-row cap and passed over.
            foreach (var rowCells in ReadRowCells(reader, columnCount).Skip(1))
            {
                var values = new string[columnCount];

                foreach (var (colIndex, cell) in rowCells)
                {
                    values[colIndex] = GetCellValue(cell);
                }

                yield return values;
            }
        }

        public void Dispose()
        {
            _document.Dispose();
        }

        /// <summary>
        /// Checks the decompressed size of the workbook before it opens: first the sizes its archive declares, then the
        /// bytes each part really decompresses to, read through a fixed buffer, so a part that understates its size
        /// cannot get past the limit either. The stream is left where it was.
        /// </summary>
        private static void EnsureDecompressedSizeWithinLimits(Stream stream, long maxDecompressedSize, int maxCompressionRatio)
        {
            const long RatioCheckedFromSize = 1_048_576;

            var tooLargeMessage = $"The file takes more than {maxDecompressedSize} bytes once decompressed, the most an import may take.";
            var start = stream.Position;

            try
            {
                using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);

                long declaredSize = 0;

                foreach (var entry in archive.Entries)
                {
                    declaredSize += entry.Length;

                    if (entry.Length > maxDecompressedSize || declaredSize > maxDecompressedSize)
                    {
                        throw new InvalidOperationException(tooLargeMessage);
                    }

                    if (maxCompressionRatio > 0
                        && entry.Length >= RatioCheckedFromSize
                        && entry.Length / Math.Max(entry.CompressedLength, 1) > maxCompressionRatio)
                    {
                        throw new InvalidOperationException($"A part of the file grows more than {maxCompressionRatio} times when decompressed, the most an import allows.");
                    }
                }

                var buffer = ArrayPool<byte>.Shared.Rent(81_920);

                try
                {
                    long actualSize = 0;

                    foreach (var entry in archive.Entries)
                    {
                        using var entryStream = entry.Open();

                        long entrySize = 0;
                        int read;

                        while ((read = entryStream.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            entrySize += read;
                            actualSize += read;

                            if (entrySize > entry.Length || actualSize > maxDecompressedSize)
                            {
                                throw new InvalidOperationException(tooLargeMessage);
                            }
                        }
                    }
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(buffer);
                }
            }
            catch (Exception ex) when (ex is InvalidDataException or NotSupportedException)
            {
                throw new InvalidOperationException("Unable to read the uploaded file.", ex);
            }
            finally
            {
                stream.Position = start;
            }
        }

        private static List<string> ReadSharedStrings(SharedStringTablePart sharedStringTablePart, int maxSharedStrings, long maxSharedStringCharacters, int maxCellLength)
        {
            if (sharedStringTablePart == null)
            {
                return null;
            }

            var sharedStrings = new List<string>();
            long totalCharacters = 0;

            using var reader = OpenXmlReader.Create(sharedStringTablePart);

            while (reader.Read())
            {
                if (reader.ElementType == typeof(SharedStringItem) && reader.IsStartElement)
                {
                    if (sharedStrings.Count >= maxSharedStrings)
                    {
                        throw new InvalidOperationException($"The file has more than {maxSharedStrings} shared strings, the most an import may have.");
                    }

                    // Loading one item keeps the text identical to the item's InnerText, rich-text runs included. All of
                    // them are held while the file is read, so each is held to the cell limit as well.
                    var text = reader.LoadCurrentElement().InnerText;

                    if (text.Length > maxCellLength)
                    {
                        throw new InvalidOperationException($"A cell of the file holds more than {maxCellLength} characters, the most an import may have.");
                    }

                    totalCharacters += text.Length;

                    if (totalCharacters > maxSharedStringCharacters)
                    {
                        throw new InvalidOperationException($"The shared strings of the file hold more than {maxSharedStringCharacters} characters, the most an import may have.");
                    }

                    sharedStrings.Add(text);
                }
            }

            return sharedStrings;
        }

        /// <summary>
        /// Reads the rows of the sheet data one at a time and, for each, loads its cells one by one, never the whole
        /// row. A cell whose column index is <paramref name="keepBelow"/> or more is passed over without being loaded.
        /// A row with more than <see cref="ContentImportOptions.MaxCellsPerRow"/> cells fails the file.
        /// </summary>
        private IEnumerable<List<(int ColumnIndex, Cell Cell)>> ReadRowCells(OpenXmlReader reader, int keepBelow)
        {
            if (!MoveToSheetData(reader))
            {
                yield break;
            }

            List<(int ColumnIndex, Cell Cell)> cells = null;
            var cellCount = 0;
            var moved = reader.Read();

            while (moved)
            {
                if (reader.ElementType == typeof(SheetData) && reader.IsEndElement)
                {
                    yield break;
                }

                if (reader.ElementType == typeof(Row))
                {
                    if (reader.IsStartElement)
                    {
                        cells = [];
                        cellCount = 0;
                    }
                    else if (reader.IsEndElement && cells is not null)
                    {
                        yield return cells;

                        cells = null;
                    }
                }
                else if (cells is not null && reader.ElementType == typeof(Cell) && reader.IsStartElement)
                {
                    if (++cellCount > _maxCellsPerRow)
                    {
                        throw new InvalidOperationException($"A row of the file has more than {_maxCellsPerRow} cells, the most an import may have.");
                    }

                    var columnIndex = GetColumnIndexFromCellReference(GetReferenceAttribute(reader));

                    if (columnIndex >= 0 && columnIndex < keepBelow)
                    {
                        // Loading the cell leaves the reader on the node that follows it, so the loop must not step again.
                        cells.Add((columnIndex, (Cell)reader.LoadCurrentElement()));
                        moved = !reader.EOF;

                        continue;
                    }
                }

                moved = reader.Read();
            }
        }

        private static string GetReferenceAttribute(OpenXmlReader reader)
        {
            foreach (var attribute in reader.Attributes)
            {
                if (attribute.LocalName == "r" && string.IsNullOrEmpty(attribute.NamespaceUri))
                {
                    return attribute.Value;
                }
            }

            return null;
        }

        private static int CountRows(WorksheetPart worksheetPart)
        {
            using var reader = OpenXmlReader.Create(worksheetPart);

            if (!MoveToSheetDataFirstChild(reader))
            {
                return 0;
            }

            var count = 0;

            do
            {
                if (reader.ElementType == typeof(Row) && reader.IsStartElement)
                {
                    count++;
                }
            }
            while (reader.ReadNextSibling());

            return count;
        }

        private static bool MoveToSheetData(OpenXmlReader reader)
        {
            while (reader.Read())
            {
                if (reader.ElementType == typeof(SheetData) && reader.IsStartElement)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool MoveToSheetDataFirstChild(OpenXmlReader reader)
        {
            while (reader.Read())
            {
                if (reader.ElementType == typeof(SheetData) && reader.IsStartElement)
                {
                    return reader.ReadFirstChild();
                }
            }

            return false;
        }

        private string GetCellValue(Cell cell)
        {
            var value = GetRawCellValue(cell);

            if (value is not null && value.Length > _maxCellLength)
            {
                throw new InvalidOperationException($"A cell of the file holds more than {_maxCellLength} characters, the most an import may have.");
            }

            return value;
        }

        private string GetRawCellValue(Cell cell)
        {
            if (cell.DataType != null && cell.DataType.Value == CellValues.SharedString
                && _sharedStrings != null)
            {
                if (int.TryParse(cell.InnerText, out var index) && index >= 0 && index < _sharedStrings.Count)
                {
                    return _sharedStrings[index];
                }
            }

            return cell.CellValue?.Text ?? cell.InnerText;
        }

        private static int GetColumnIndexFromCellReference(string cellReference)
        {
            long columnIndex = 0;

            foreach (var ch in cellReference ?? string.Empty)
            {
                if (char.IsLetter(ch))
                {
                    columnIndex = (columnIndex * 26) + (char.ToUpperInvariant(ch) - 'A' + 1);

                    // A reference past any real column must not wrap around to a small or negative index.
                    if (columnIndex > int.MaxValue)
                    {
                        return int.MaxValue;
                    }
                }
                else
                {
                    break;
                }
            }

            return (int)columnIndex - 1;
        }
    }

    private sealed class ExcelFileWriter : IContentTransferFileWriter
    {
        private readonly SpreadsheetDocument _document;
        private readonly SheetData _sheetData;
        private readonly WorkbookPart _workbookPart;
        private uint _currentRowIndex = 1;
        private int _columnCount;

        public ExcelFileWriter(Stream stream, string sheetName)
        {
            _document = SpreadsheetDocument.Create(stream, SpreadsheetDocumentType.Workbook);
            _workbookPart = _document.AddWorkbookPart();
            _workbookPart.Workbook = new Workbook();

            var worksheetPart = _workbookPart.AddNewPart<WorksheetPart>();
            worksheetPart.Worksheet = new Worksheet(new SheetData());

            var sheets = _workbookPart.Workbook.AppendChild(new Sheets());
            var truncatedName = sheetName?.Length > 31 ? sheetName[..31] : sheetName;
            var sheet = new Sheet()
            {
                Id = _workbookPart.GetIdOfPart(worksheetPart),
                SheetId = 1,
                Name = truncatedName,
            };
            sheets.Append(sheet);

            _sheetData = worksheetPart.Worksheet.GetFirstChild<SheetData>();
        }

        public void WriteHeader(IReadOnlyList<string> columnNames)
        {
            _columnCount = columnNames.Count;
            var headerRow = new Row() { RowIndex = _currentRowIndex };
            _sheetData.Append(headerRow);

            for (var i = 0; i < columnNames.Count; i++)
            {
                var cell = new Cell()
                {
                    CellReference = GetCellReference((uint)(i + 1), _currentRowIndex),
                    DataType = CellValues.String,
                    CellValue = new CellValue(columnNames[i]),
                };
                headerRow.Append(cell);
            }

            _currentRowIndex++;
        }

        public void WriteRow(IReadOnlyList<string> values)
        {
            var row = new Row() { RowIndex = _currentRowIndex };
            _sheetData.Append(row);

            for (var i = 0; i < values.Count && i < _columnCount; i++)
            {
                var cell = new Cell()
                {
                    CellReference = GetCellReference((uint)(i + 1), _currentRowIndex),
                    DataType = CellValues.String,
                    CellValue = new CellValue(values[i] ?? string.Empty),
                };
                row.Append(cell);
            }

            _currentRowIndex++;
        }

        public void Flush()
        {
            var startTimestamp = Stopwatch.GetTimestamp();

            _workbookPart.Workbook.Save();
            RecordOperation("flush", startTimestamp);
        }

        public void Dispose()
        {
            // The workbook is written to the stream when the document closes.
            var startTimestamp = Stopwatch.GetTimestamp();

            _document.Dispose();
            RecordOperation("close", startTimestamp);
        }

        private static string GetCellReference(uint columnIndex, uint rowIndex)
        {
            var columnName = string.Empty;
            var dividend = columnIndex;

            while (dividend > 0)
            {
                var modulo = (dividend - 1) % 26;
                columnName = Convert.ToChar(65 + modulo) + columnName;
                dividend = (dividend - modulo) / 26;
            }

            return columnName + rowIndex;
        }
    }
}
