using System.Globalization;
using CrestApps.OrchardCore.Ach.Models;

namespace CrestApps.OrchardCore.Ach.Services;

/// <summary>
/// Reads Nacha files back into their records, and a bank's return files into returns (addenda type 99, in the layout
/// of a return, a dishonored return or a contested dishonored return) and notifications of change (addenda type 98).
/// </summary>
public sealed class AchFileReader : IAchFileReader
{
    // The shortest addenda a return file may hold: up to the end of the addenda information.
    // The mark some systems end a text file with (Ctrl+Z).
    private const char EndOfFileMark = '\u001A';
    private const int MinAddendaLength = 79;

    /// <inheritdoc />
    public AchFileReadResult Read(string text)
    {
        var result = new AchFileReadResult();
        var file = result.File;
        AchBatch batch = null;
        AchEntryDetail entry = null;
        var fileHeaderRead = false;
        var fileControlRead = false;
        var recordCount = 0;

        foreach (var (lineNumber, line) in Lines(text))
        {
            if (line.Length == 0)
            {
                continue;
            }

            if (line.Length != AchFormat.RecordLength)
            {
                result.Problems.Add($"Line {lineNumber} is {line.Length} characters instead of {AchFormat.RecordLength}.");

                continue;
            }

            // The lines of nines that fill the last block.
            if (line.All(character => character == '9'))
            {
                recordCount++;

                continue;
            }

            recordCount++;

            switch (line[0])
            {
                case '1':
                    fileHeaderRead = true;
                    file.Header = ReadFileHeader(line);
                    break;

                case '5':
                    if (batch is not null)
                    {
                        result.Problems.Add($"Line {lineNumber} starts batch {Field(line, 87, 7)} before the batch before it is closed.");
                    }

                    batch = new AchBatch
                    {
                        Header = ReadBatchHeader(line),
                    };
                    file.Batches.Add(batch);
                    entry = null;
                    break;

                case '6':
                    if (batch is null)
                    {
                        result.Problems.Add($"Line {lineNumber} is an entry outside a batch.");

                        continue;
                    }

                    entry = ReadEntry(line);
                    batch.Entries.Add(entry);
                    break;

                case '7':
                    if (entry is null)
                    {
                        result.Problems.Add($"Line {lineNumber} is an addenda without an entry.");

                        continue;
                    }

                    entry.Addenda.Add(ReadAddenda(line));
                    break;

                case '8':
                    if (batch is null)
                    {
                        result.Problems.Add($"Line {lineNumber} closes a batch that was not opened.");

                        continue;
                    }

                    batch.Control = ReadBatchControl(line);
                    CheckBatch(batch, result.Problems);
                    batch = null;
                    entry = null;
                    break;

                case '9':
                    fileControlRead = true;
                    file.Control = ReadFileControl(line);
                    break;

                default:
                    result.Problems.Add($"Line {lineNumber} is a record of an unknown type {line[0]}.");
                    break;
            }
        }

        if (!fileHeaderRead)
        {
            result.Problems.Add("The file has no file header record.");
        }

        if (batch is not null)
        {
            result.Problems.Add($"Batch {batch.Header.BatchNumber} has no batch control record.");
        }

        if (!fileControlRead)
        {
            result.Problems.Add("The file has no file control record.");
        }
        else
        {
            CheckFile(file, recordCount, result.Problems);
        }

        return result;
    }

    /// <inheritdoc />
    public AchReturnFileReadResult ReadReturns(string text)
    {
        var result = new AchReturnFileReadResult();
        var counts = new ReturnFileCounts(result);
        AchEntryDetail entry = null;

        foreach (var (lineNumber, line) in Lines(text))
        {
            if (line.Length == 0)
            {
                continue;
            }

            counts.Add(line);

            if (line[0] == '6')
            {
                entry = line.Length >= AchFormat.RecordLength ? ReadEntry(line) : null;

                continue;
            }

            if (line[0] != '7')
            {
                continue;
            }

            if (line.Length < MinAddendaLength)
            {
                result.AddProblem(new AchReturnFileProblem { Kind = AchReturnFileProblemKind.ShortAddenda, Number = lineNumber });

                continue;
            }

            var type = line.Substring(1, 2);
            var code = line.Substring(3, 3).Trim();
            var trace = line.Substring(6, 15).Trim();

            if (type == AchAddenda.ReturnType)
            {
                result.Returns.Add(ReadReturn(line, code, trace, entry));
            }
            else if (type == AchAddenda.ChangeType)
            {
                var correctedData = line.Substring(35, 29).TrimEnd();

                result.Notices.Add(new AchNotificationOfChange
                {
                    OriginalTraceNumber = trace,
                    ChangeCode = code,
                    OriginalReceivingDfi = Field(line, 27, 8),
                    CorrectedData = correctedData,
                    Correction = ReadCorrection(code, correctedData),
                    AddendaTraceNumber = Field(line, 79, 15),
                    Entry = entry,
                });
            }
        }

        counts.Complete();

        return result;
    }

    /// <inheritdoc />
    public AchChangeCorrection ReadCorrection(string changeCode, string correctedData)
    {
        var data = (correctedData ?? string.Empty).PadRight(29);

        return changeCode switch
        {
            "C01" => new AchChangeCorrection { AccountNumber = Value(data.Substring(0, 17)) },
            "C02" => new AchChangeCorrection { RoutingNumber = Value(data.Substring(0, 9)) },
            "C03" => new AchChangeCorrection { RoutingNumber = Value(data.Substring(0, 9)), AccountNumber = Value(data.Substring(12, 17)) },
            "C04" => new AchChangeCorrection { IndividualName = Value(data.Substring(0, 22)) },
            "C05" => new AchChangeCorrection { TransactionCode = Value(data.Substring(0, 2)) },
            "C06" => new AchChangeCorrection { AccountNumber = Value(data.Substring(0, 17)), TransactionCode = Value(data.Substring(20, 2)) },
            "C07" => new AchChangeCorrection { RoutingNumber = Value(data.Substring(0, 9)), AccountNumber = Value(data.Substring(9, 17)), TransactionCode = Value(data.Substring(26, 2)) },
            "C08" => new AchChangeCorrection { ReceivingDfiIdentification = Value(data) },
            "C09" => new AchChangeCorrection { IndividualId = Value(data.Substring(0, 22)) },
            "C10" => new AchChangeCorrection { CompanyName = Value(data.Substring(0, 16)) },
            "C11" => new AchChangeCorrection { CompanyIdentification = Value(data.Substring(0, 10)) },
            "C12" => new AchChangeCorrection { CompanyName = Value(data.Substring(0, 16)), CompanyIdentification = Value(data.Substring(16, 10)) },
            "C13" => new AchChangeCorrection(),
            _ => null,
        };
    }

    private static AchReturn ReadReturn(string line, string code, string trace, AchEntryDetail entry)
    {
        var kind = AchReturnCodes.KindOf(code);

        var returned = new AchReturn
        {
            OriginalTraceNumber = trace,
            ReturnCode = code,
            Kind = kind,
            OriginalReceivingDfi = Field(line, 27, 8),
            AddendaTraceNumber = Field(line, 79, 15),
            Entry = entry,
        };

        switch (kind)
        {
            case AchReturnKind.Dishonored:
                // 36-38 reserved, 39-53 return trace number, 54-56 return settlement date, 57-58 return reason code,
                // 59-79 addenda information.
                returned.ReturnTraceNumber = Value(Field(line, 38, 15));
                returned.OriginalReturnCode = ReturnCode(Field(line, 56, 2));
                returned.AddendaInformation = Value(Field(line, 58, 21));
                break;

            case AchReturnKind.Contested:
                // 22-27 date the original entry was returned, 36-38 original settlement date, 39-53 return trace number,
                // 54-56 return settlement date, 57-58 return reason code, 59-73 dishonored return trace number, 74-76
                // dishonored return settlement date, 77-78 dishonored return reason code.
                returned.ReturnTraceNumber = Value(Field(line, 38, 15));
                returned.OriginalReturnCode = ReturnCode(Field(line, 56, 2));
                returned.DishonoredReturnTraceNumber = Value(Field(line, 58, 15));
                returned.DishonoredReturnCode = ReturnCode(Field(line, 76, 2));
                break;

            default:
                // 22-27 date of death, 36-79 addenda information.
                returned.DateOfDeath = Date(Field(line, 21, 6));
                returned.AddendaInformation = Value(Field(line, 35, 44));
                break;
        }

        return returned;
    }

    private static AchFileHeader ReadFileHeader(string line)
        => new()
        {
            PriorityCode = Field(line, 1, 2),
            ImmediateDestination = Field(line, 3, 10).Trim(),
            ImmediateOrigin = Field(line, 13, 10).Trim(),
            CreationDate = Date(Field(line, 23, 6)) ?? default,
            CreationTime = TimeOnly.TryParseExact(Field(line, 29, 4), "HHmm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : null,
            FileIdModifier = line[33],
            ImmediateDestinationName = Field(line, 40, 23).Trim(),
            ImmediateOriginName = Field(line, 63, 23).Trim(),
            ReferenceCode = Field(line, 86, 8).Trim(),
        };

    private static AchBatchHeader ReadBatchHeader(string line)
        => new()
        {
            ServiceClassCode = Field(line, 1, 3),
            CompanyName = Field(line, 4, 16).Trim(),
            CompanyDiscretionaryData = Field(line, 20, 20).Trim(),
            CompanyIdentification = Field(line, 40, 10).Trim(),
            SecCode = Field(line, 50, 3),
            CompanyEntryDescription = Field(line, 53, 10).Trim(),
            CompanyDescriptiveDate = Field(line, 63, 6).Trim(),
            EffectiveDate = Date(Field(line, 69, 6)),
            SettlementDate = Field(line, 75, 3).Trim(),
            OriginatorStatusCode = Field(line, 78, 1),
            OriginatingDfi = Field(line, 79, 8),
            BatchNumber = Number(Field(line, 87, 7)),
        };

    private static AchEntryDetail ReadEntry(string line)
        => new()
        {
            TransactionCode = Field(line, 1, 2),
            ReceivingDfi = Field(line, 3, 8),
            CheckDigit = line[11],
            AccountNumber = Field(line, 12, 17).Trim(),
            AmountCents = LongNumber(Field(line, 29, 10)),
            IndividualId = Field(line, 39, 15).Trim(),
            IndividualName = Field(line, 54, 22).Trim(),
            DiscretionaryData = Field(line, 76, 2).Trim(),
            TraceNumber = Field(line, 79, 15).Trim(),
        };

    private static AchAddenda ReadAddenda(string line)
    {
        var type = Field(line, 1, 2);

        return type == AchAddenda.PaymentRelatedType
            ? new AchAddenda
            {
                TypeCode = type,
                PaymentRelatedInformation = Field(line, 3, 80).Trim(),
                SequenceNumber = Number(Field(line, 83, 4)),
                EntryDetailSequenceNumber = Field(line, 87, 7),
            }
            : new AchAddenda
            {
                TypeCode = type,
                Record = line,
            };
    }

    private static AchBatchControl ReadBatchControl(string line)
        => new()
        {
            ServiceClassCode = Field(line, 1, 3),
            EntryAddendaCount = Number(Field(line, 4, 6)),
            EntryHash = LongNumber(Field(line, 10, 10)),
            TotalDebitCents = LongNumber(Field(line, 20, 12)),
            TotalCreditCents = LongNumber(Field(line, 32, 12)),
            CompanyIdentification = Field(line, 44, 10).Trim(),
            MessageAuthenticationCode = Field(line, 54, 19).Trim(),
            OriginatingDfi = Field(line, 79, 8),
            BatchNumber = Number(Field(line, 87, 7)),
        };

    private static AchFileControl ReadFileControl(string line)
        => new()
        {
            BatchCount = Number(Field(line, 1, 6)),
            BlockCount = Number(Field(line, 7, 6)),
            EntryAddendaCount = Number(Field(line, 13, 8)),
            EntryHash = LongNumber(Field(line, 21, 10)),
            TotalDebitCents = LongNumber(Field(line, 31, 12)),
            TotalCreditCents = LongNumber(Field(line, 43, 12)),
        };

    private static void CheckBatch(AchBatch batch, IList<string> problems)
    {
        var number = batch.Header.BatchNumber;
        var control = batch.Control;
        var count = batch.Entries.Sum(entry => 1 + entry.Addenda.Count);
        var hash = batch.Entries.Sum(entry => LongNumber(entry.ReceivingDfi)) % 10_000_000_000;
        var debits = batch.Entries.Where(entry => AchTransactionCodes.IsDebit(entry.TransactionCode)).Sum(entry => entry.AmountCents);
        var credits = batch.Entries.Where(entry => AchTransactionCodes.IsCredit(entry.TransactionCode)).Sum(entry => entry.AmountCents);

        if (control.EntryAddendaCount != count)
        {
            problems.Add($"Batch {number} counts {control.EntryAddendaCount} entry and addenda records but holds {count}.");
        }

        if (control.EntryHash != hash)
        {
            problems.Add($"The entry hash of batch {number} is {control.EntryHash} instead of {hash}.");
        }

        if (control.TotalDebitCents != debits || control.TotalCreditCents != credits)
        {
            problems.Add($"The totals of batch {number} do not match its entries.");
        }

        if (control.ServiceClassCode != batch.Header.ServiceClassCode || control.BatchNumber != number)
        {
            problems.Add($"The control of batch {number} does not match its header.");
        }
    }

    private static void CheckFile(AchFile file, int recordCount, IList<string> problems)
    {
        var control = file.Control;

        if (control.BatchCount != file.Batches.Count)
        {
            problems.Add($"The file control counts {control.BatchCount} batches but the file holds {file.Batches.Count}.");
        }

        if (control.EntryAddendaCount != file.Batches.Sum(batch => batch.Control.EntryAddendaCount))
        {
            problems.Add("The file control's entry and addenda count does not match its batches.");
        }

        if (control.EntryHash != file.Batches.Sum(batch => batch.Control.EntryHash) % 10_000_000_000)
        {
            problems.Add("The file control's entry hash does not match its batches.");
        }

        if (control.TotalDebitCents != file.Batches.Sum(batch => batch.Control.TotalDebitCents) ||
            control.TotalCreditCents != file.Batches.Sum(batch => batch.Control.TotalCreditCents))
        {
            problems.Add("The file control's totals do not match its batches.");
        }

        if (recordCount % AchFormat.BlockingFactor != 0 || control.BlockCount != recordCount / AchFormat.BlockingFactor)
        {
            problems.Add($"The file holds {recordCount} records, which is not the {control.BlockCount} blocks of ten its control counts.");
        }
    }

    // Each record with its line number. A file without line breaks is cut into records of 94 characters, also when a line
    // break or an end-of-file mark follows the last one.
    private static IEnumerable<(int LineNumber, string Line)> Lines(string text)
    {
        text = (text ?? string.Empty).TrimEnd('\r', '\n', EndOfFileMark);

        if (!text.Contains('\n', StringComparison.Ordinal) && text.Length > AchFormat.RecordLength && text.Length % AchFormat.RecordLength == 0)
        {
            for (var index = 0; index < text.Length / AchFormat.RecordLength; index++)
            {
                yield return (index + 1, text.Substring(index * AchFormat.RecordLength, AchFormat.RecordLength));
            }

            yield break;
        }

        var lineNumber = 0;

        foreach (var raw in text.Split('\n'))
        {
            lineNumber++;

            yield return (lineNumber, raw.TrimEnd('\r'));
        }
    }

    private static string Field(string line, int start, int length)
    {
        if (start >= line.Length)
        {
            return string.Empty;
        }

        return line.Substring(start, Math.Min(length, line.Length - start));
    }

    private static string Value(string text)
        => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static string ReturnCode(string digits)
        => string.IsNullOrWhiteSpace(digits) ? null : "R" + digits.Trim();

    private static DateOnly? Date(string text)
        => DateOnly.TryParseExact(text, "yyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    private static int Number(string text)
        => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : 0;

    private static long LongNumber(string text)
        => long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : 0;

    /// <summary>
    /// Counts the records of a return file against its controls, so a file that was cut or lost records never looks
    /// complete. A bank may send several files as one: each is checked on its own.
    /// </summary>
    private sealed class ReturnFileCounts
    {
        private readonly AchReturnFileReadResult _result;

        private bool _isFileOpen;
        private bool _hasFileControl;
        private int? _batchNumber;
        private int _batchRecords;
        private int _batches;
        private int _fileRecords;

        public ReturnFileCounts(AchReturnFileReadResult result)
        {
            _result = result;
        }

        public void Add(string line)
        {
            switch (line[0])
            {
                case '1':
                    if (_isFileOpen)
                    {
                        ReportMissingFileControl();
                    }

                    _isFileOpen = true;
                    break;

                case '5':
                    CheckBatchIsClosed();
                    _isFileOpen = true;
                    _batchNumber = Number(Field(line, 87, 7));
                    _batchRecords = 0;
                    _batches++;
                    break;

                case '6':
                case '7':
                    _isFileOpen = true;
                    _batchRecords++;
                    _fileRecords++;
                    break;

                case '8':
                    CloseBatch(line);
                    break;

                // The lines of nines that fill the last block are not a control.
                case '9' when !IsFiller(line):
                    CloseFile(line);
                    break;
            }
        }

        public void Complete()
        {
            if (_isFileOpen || !_hasFileControl)
            {
                ReportMissingFileControl();
            }
        }

        // Some banks end a line of nines with spaces or a control character.
        private static bool IsFiller(string line)
        {
            var length = line.Length;

            while (length > 0 && (line[length - 1] == ' ' || char.IsControl(line[length - 1])))
            {
                length--;
            }

            return line.AsSpan(0, length).IndexOfAnyExcept('9') < 0;
        }

        private void CloseBatch(string line)
        {
            _isFileOpen = true;

            if (_batchNumber is not { } number)
            {
                _result.AddProblem(new AchReturnFileProblem { Kind = AchReturnFileProblemKind.UnopenedBatch, Number = Number(Field(line, 87, 7)) });

                return;
            }

            var counted = Number(Field(line, 4, 6));

            if (counted != _batchRecords)
            {
                _result.AddProblem(new AchReturnFileProblem { Kind = AchReturnFileProblemKind.BatchRecordCount, Number = number, Counted = counted, Found = _batchRecords });
            }

            _batchNumber = null;
        }

        private void CloseFile(string line)
        {
            CheckBatchIsClosed();

            var batches = Number(Field(line, 1, 6));
            var records = Number(Field(line, 13, 8));

            if (batches != _batches)
            {
                _result.AddProblem(new AchReturnFileProblem { Kind = AchReturnFileProblemKind.FileBatchCount, Counted = batches, Found = _batches });
            }

            if (records != _fileRecords)
            {
                _result.AddProblem(new AchReturnFileProblem { Kind = AchReturnFileProblemKind.FileRecordCount, Counted = records, Found = _fileRecords });
            }

            _hasFileControl = true;
            StartFile();
        }

        private void ReportMissingFileControl()
        {
            CheckBatchIsClosed();
            _result.AddProblem(new AchReturnFileProblem { Kind = AchReturnFileProblemKind.MissingFileControl });
            StartFile();
        }

        private void CheckBatchIsClosed()
        {
            if (_batchNumber is { } number)
            {
                _result.AddProblem(new AchReturnFileProblem { Kind = AchReturnFileProblemKind.MissingBatchControl, Number = number });
                _batchNumber = null;
            }
        }

        private void StartFile()
        {
            _isFileOpen = false;
            _batches = 0;
            _fileRecords = 0;
        }
    }
}
