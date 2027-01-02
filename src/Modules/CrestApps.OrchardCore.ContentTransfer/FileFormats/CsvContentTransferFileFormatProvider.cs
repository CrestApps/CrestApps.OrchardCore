using System.Diagnostics;
using System.Text;
using CrestApps.OrchardCore.ContentTransfer.Models;
using CrestApps.OrchardCore.ContentTransfer.Telemetry;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Tabular;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.ContentTransfer.FileFormats;

public sealed class CsvContentTransferFileFormatProvider : IContentTransferFileFormatProvider
{
    private readonly ContentImportOptions _options;

    /// <summary>
    /// Initializes a new instance of the <see cref="CsvContentTransferFileFormatProvider"/> class with the default
    /// limits.
    /// </summary>
    public CsvContentTransferFileFormatProvider()
        : this(Options.Create(new ContentImportOptions()))
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="CsvContentTransferFileFormatProvider"/> class.
    /// </summary>
    /// <param name="options">The import options; a cell longer than <see cref="ContentImportOptions.MaxCellLength"/>
    /// fails the file, so an unclosed quote can't read the whole upload into one cell, and so do more columns than
    /// <see cref="ContentImportOptions.MaxColumns"/> and, when it is set, more rows than
    /// <see cref="ContentImportOptions.MaxCsvRows"/>.</param>
    public CsvContentTransferFileFormatProvider(IOptions<ContentImportOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _options = options.Value;
    }

    public string FileExtension => ".csv";

    public string ContentType => "text/csv";

    public bool CanHandle(string fileName)
        => Path.GetExtension(fileName).Equals(FileExtension, StringComparison.OrdinalIgnoreCase);

    public IContentTransferFileReader CreateReader(Stream stream)
        => new CsvFileReader(stream, _options);

    public IContentTransferFileWriter CreateWriter(Stream stream, string sheetName)
        => new CsvFileWriter(stream);

    private static void RecordOperation(string operation, long startTimestamp)
    {
        ContentTransferDiagnostics.Record(ContentTransferDiagnostics.FileOperationDuration, Stopwatch.GetElapsedTime(startTimestamp).TotalSeconds, new TagList
        {
            { CrestAppsOrchardCoreTelemetry.FormatTag, "csv" },
            { CrestAppsOrchardCoreTelemetry.OperationTag, operation },
        });
    }

    /// <summary>
    /// Reads the rows of a CSV file as they are needed. The rows used to be read into memory when the reader was
    /// created, and every run of a long import read the whole file again, so a large file held hundreds of megabytes
    /// for the length of the run. A seekable stream is read twice instead: once to count the rows, once to return them.
    /// The records are read by the shared <see cref="CsvReader"/>, with a bound on the length of a cell.
    /// </summary>
    private sealed class CsvFileReader : IContentTransferFileReader
    {
        // The most columns with the name of the last one that don't count toward the limit.
        private const int MaxAddedColumns = 20;

        private readonly Stream _stream;
        private readonly long _startPosition;
        private readonly ContentImportOptions _options;
        private readonly List<string> _columnNames;

        private StreamReader _reader;
        private IEnumerator<string[]> _records;
        private List<string[]> _bufferedRows;
        private int? _rowCount;

        public CsvFileReader(Stream stream, ContentImportOptions options)
        {
            ArgumentNullException.ThrowIfNull(stream);

            _stream = stream;
            _options = options;
            _startPosition = stream.CanSeek ? stream.Position : 0;
            _reader = CreateStreamReader(stream);
            _records = CsvReader.ReadRecords(_reader, options.MaxCellLength).GetEnumerator();

            if (!_records.MoveNext())
            {
                throw new InvalidOperationException("The CSV file is empty.");
            }

            _columnNames = [.. _records.Current];

            // A spreadsheet with a stray cell far to the right is saved as CSV with lines that end in empty columns.
            if (_columnNames.Count > options.MaxColumns)
            {
                var named = _columnNames.FindLastIndex(name => !string.IsNullOrWhiteSpace(name)) + 1;

                _columnNames.RemoveRange(named, _columnNames.Count - named);
            }

            // The file of a file's failed rows gets an 'Errors' column besides, in the language of whoever downloads it, and is
            // imported again. When rows of that one fail too, their file has two of them, and so on.
            var added = Math.Min(_columnNames.AsEnumerable().Reverse().TakeWhile(name => name == _columnNames[^1]).Count(), MaxAddedColumns);

            if (_columnNames.Count - added > options.MaxColumns)
            {
                throw new InvalidOperationException($"The file has more than {options.MaxColumns} columns, the most an import may have.");
            }
        }

        public IReadOnlyList<string> GetColumnNames() => _columnNames;

        public int GetRowCount()
        {
            if (_rowCount is { } rowCount)
            {
                return rowCount;
            }

            // Counting reads the whole file before the first row is imported.
            var startTimestamp = Stopwatch.GetTimestamp();

            if (!_stream.CanSeek)
            {
                _rowCount = GetBufferedRows().Count;

                RecordOperation("count_rows", startTimestamp);

                return _rowCount.Value;
            }

            var count = 0;

            using (var reader = CreateStreamReader(Rewind()))
            {
                foreach (var _ in CsvReader.ReadRecords(reader, _options.MaxCellLength).Skip(1))
                {
                    EnsureRowAllowed(++count);
                }
            }

            _rowCount = count;
            RecordOperation("count_rows", startTimestamp);

            return count;
        }

        public IEnumerable<string[]> ReadRows()
        {
            if (!_stream.CanSeek)
            {
                foreach (var bufferedRow in GetBufferedRows())
                {
                    yield return bufferedRow;
                }

                yield break;
            }

            using var reader = CreateStreamReader(Rewind());
            var count = 0;

            foreach (var record in CsvReader.ReadRecords(reader, _options.MaxCellLength).Skip(1))
            {
                EnsureRowAllowed(++count);

                yield return ToRow(record);
            }
        }

        public void Dispose()
        {
            _records?.Dispose();
            _records = null;
            _reader?.Dispose();
            _reader = null;
        }

        private static StreamReader CreateStreamReader(Stream stream)
            => new(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 64 * 1024, leaveOpen: true);

        private Stream Rewind()
        {
            _stream.Position = _startPosition;

            return _stream;
        }

        // A stream that cannot seek can be read only once, so its rows are kept in memory, as they always were.
        private List<string[]> GetBufferedRows()
        {
            if (_bufferedRows is null)
            {
                _bufferedRows = [];

                while (_records.MoveNext())
                {
                    _bufferedRows.Add(ToRow(_records.Current));
                    EnsureRowAllowed(_bufferedRows.Count);
                }
            }

            return _bufferedRows;
        }

        // An import counts the rows before it imports the first one, and a file that is read into another layout is read whole
        // before that, so a file over the limit imports nothing.
        private void EnsureRowAllowed(int count)
        {
            if (_options.MaxCsvRows > 0 && count > _options.MaxCsvRows)
            {
                throw new InvalidOperationException($"The file has more than {_options.MaxCsvRows} rows, the most an import may have.");
            }
        }

        private string[] ToRow(string[] values)
        {
            var row = new string[_columnNames.Count];

            // A blank line has no cells, so it reads as a row of no values, as it always did.
            if (values is [""])
            {
                return row;
            }

            for (var i = 0; i < Math.Min(values.Length, row.Length); i++)
            {
                row[i] = CsvReader.RemoveFormulaGuard(values[i]);
            }

            return row;
        }
    }

    private sealed class CsvFileWriter : IContentTransferFileWriter
    {
        private readonly StreamWriter _writer;

        public CsvFileWriter(Stream stream)
        {
            _writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), leaveOpen: true);
        }

        public void WriteHeader(IReadOnlyList<string> columnNames)
        {
            WriteLine(columnNames);
        }

        public void WriteRow(IReadOnlyList<string> values)
        {
            WriteLine(values);
        }

        public void Flush()
        {
            var startTimestamp = Stopwatch.GetTimestamp();

            _writer.Flush();
            RecordOperation("flush", startTimestamp);
        }

        public void Dispose()
        {
            _writer.Dispose();
        }

        private void WriteLine(IReadOnlyList<string> values)
        {
            for (var i = 0; i < values.Count; i++)
            {
                if (i > 0)
                {
                    _writer.Write(',');
                }

                // Escaped with the formula guard: an exported file is opened in a spreadsheet, and a title such as
                // =HYPERLINK(...) must not run there. The reader takes the guard off again on import.
                _writer.Write(CsvWriter.Escape(values[i]));
            }

            _writer.WriteLine();
        }
    }
}
