using System.Globalization;
using CrestApps.OrchardCore.Ach.Models;

namespace CrestApps.OrchardCore.Ach.Services;

/// <summary>
/// Writes Nacha files of PPD, CCD and WEB credits and debits. The writer computes the service class codes, the batch
/// numbers, the trace numbers, the offset entries, the entry hashes, the totals and the counts, then formats every
/// record at 94 characters and fills the last block of ten with lines of nines.
/// </summary>
public sealed class AchFileWriter : IAchFileWriter
{
    /// <inheritdoc />
    public AchFileResult Write(AchFileRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var file = new AchFile
        {
            Header = new AchFileHeader
            {
                ImmediateDestination = Digits(request.ImmediateDestination, 9, "immediate destination"),
                ImmediateOrigin = AchFormat.Clean(request.ImmediateOrigin),
                CreationDate = DateOnly.FromDateTime(request.CreatedLocal),
                CreationTime = TimeOnly.FromDateTime(request.CreatedLocal),
                FileIdModifier = request.FileIdModifier,
                ImmediateDestinationName = AchFormat.Clean(request.ImmediateDestinationName),
                ImmediateOriginName = AchFormat.Clean(request.ImmediateOriginName),
                ReferenceCode = AchFormat.Clean(request.ReferenceCode),
            },
        };

        var result = new AchFileResult
        {
            File = file,
        };

        var sequence = 0;
        var usedTraceNumbers = new HashSet<string>(StringComparer.Ordinal);

        // The sequences come from a series the caller keeps per originating bank. A series that is too short is refused:
        // an entry numbered by its place in the file could repeat a trace number of an earlier file.
        string NextTrace(string originatingDfi)
        {
            if (request.TraceSequences.Count > 0 && sequence >= request.TraceSequences.Count)
            {
                throw new ArgumentException($"The file has more entries than its {request.TraceSequences.Count} trace sequences.", nameof(request));
            }

            var value = request.TraceSequences.Count > 0 ? request.TraceSequences[sequence] : sequence + 1;

            sequence++;

            var traceNumber = AchTraceNumbers.Create(originatingDfi, value);

            if (!usedTraceNumbers.Add(traceNumber))
            {
                throw new ArgumentException($"The trace number {traceNumber} is used twice, so a return could not be matched to one entry.", nameof(request));
            }

            return traceNumber;
        }

        var batchNumber = 0;

        foreach (var batchRequest in request.Batches)
        {
            ArgumentNullException.ThrowIfNull(batchRequest);

            batchNumber++;
            file.Batches.Add(WriteBatch(request, batchRequest, batchNumber, NextTrace, result.TraceNumbers));
        }

        file.Control = new AchFileControl
        {
            BatchCount = file.Batches.Count,
            EntryAddendaCount = file.Batches.Sum(batch => batch.Control.EntryAddendaCount),
            EntryHash = file.Batches.Sum(batch => batch.Control.EntryHash) % 10_000_000_000,
            TotalDebitCents = file.Batches.Sum(batch => batch.Control.TotalDebitCents),
            TotalCreditCents = file.Batches.Sum(batch => batch.Control.TotalCreditCents),
        };

        // The file header, each batch's header, entries, addenda and control, and the file control.
        var recordCount = 2 + file.Batches.Sum(batch => 2 + batch.Control.EntryAddendaCount);

        file.Control.BlockCount = (recordCount + AchFormat.BlockingFactor - 1) / AchFormat.BlockingFactor;

        result.Text = Format(file);
        result.TotalCreditCents = file.Control.TotalCreditCents;
        result.TotalDebitCents = file.Control.TotalDebitCents;

        return result;
    }

    /// <inheritdoc />
    public string Format(AchFile file)
    {
        ArgumentNullException.ThrowIfNull(file);

        var header = file.Header ?? new AchFileHeader();
        var control = file.Control ?? new AchFileControl();
        var lines = new List<string>
        {
            Record(
                "1",
                Left(header.PriorityCode, 2),
                " " + Left(header.ImmediateDestination, 9),
                Right(header.ImmediateOrigin, 10),
                header.CreationDate.ToString("yyMMdd", CultureInfo.InvariantCulture),
                header.CreationTime?.ToString("HHmm", CultureInfo.InvariantCulture) ?? Left(string.Empty, 4),
                header.FileIdModifier.ToString(),
                "094",
                "10",
                "1",
                Left(header.ImmediateDestinationName, 23),
                Left(header.ImmediateOriginName, 23),
                Left(header.ReferenceCode, 8)),
        };

        foreach (var batch in file.Batches)
        {
            var batchHeader = batch.Header;
            var batchControl = batch.Control;

            lines.Add(Record(
                "5",
                Left(batchHeader.ServiceClassCode, 3),
                Left(batchHeader.CompanyName, 16),
                Left(batchHeader.CompanyDiscretionaryData, 20),
                Left(batchHeader.CompanyIdentification, 10),
                Left(batchHeader.SecCode, 3),
                Left(batchHeader.CompanyEntryDescription, 10),
                Left(batchHeader.CompanyDescriptiveDate, 6),
                batchHeader.EffectiveDate?.ToString("yyMMdd", CultureInfo.InvariantCulture) ?? Left(string.Empty, 6),
                Left(batchHeader.SettlementDate, 3),
                Left(batchHeader.OriginatorStatusCode, 1),
                Left(batchHeader.OriginatingDfi, 8),
                Zero(batchHeader.BatchNumber, 7)));

            foreach (var entry in batch.Entries)
            {
                lines.Add(Record(
                    "6",
                    Left(entry.TransactionCode, 2),
                    Left(entry.ReceivingDfi, 8),
                    entry.CheckDigit == default ? " " : entry.CheckDigit.ToString(),
                    Left(entry.AccountNumber, 17),
                    Zero(entry.AmountCents, 10),
                    Left(entry.IndividualId, 15),
                    Left(entry.IndividualName, 22),
                    Left(entry.DiscretionaryData, 2),
                    entry.Addenda.Count > 0 ? "1" : "0",
                    Left(entry.TraceNumber, 15)));

                foreach (var addenda in entry.Addenda)
                {
                    lines.Add(addenda.TypeCode == AchAddenda.PaymentRelatedType || addenda.Record is null
                        ? Record(
                            "7",
                            Left(addenda.TypeCode, 2),
                            Left(addenda.PaymentRelatedInformation, 80),
                            Zero(addenda.SequenceNumber, 4),
                            Left(addenda.EntryDetailSequenceNumber, 7))
                        : Record(Left(addenda.Record, AchFormat.RecordLength)));
                }
            }

            lines.Add(Record(
                "8",
                Left(batchControl.ServiceClassCode, 3),
                Zero(batchControl.EntryAddendaCount, 6),
                Zero(batchControl.EntryHash % 10_000_000_000, 10),
                Zero(batchControl.TotalDebitCents, 12),
                Zero(batchControl.TotalCreditCents, 12),
                Left(batchControl.CompanyIdentification, 10),
                Left(batchControl.MessageAuthenticationCode, 19),
                Left(string.Empty, 6),
                Left(batchControl.OriginatingDfi, 8),
                Zero(batchControl.BatchNumber, 7)));
        }

        lines.Add(Record(
            "9",
            Zero(control.BatchCount, 6),
            Zero(control.BlockCount, 6),
            Zero(control.EntryAddendaCount, 8),
            Zero(control.EntryHash % 10_000_000_000, 10),
            Zero(control.TotalDebitCents, 12),
            Zero(control.TotalCreditCents, 12),
            Left(string.Empty, 39)));

        while (lines.Count % AchFormat.BlockingFactor != 0)
        {
            lines.Add(new string('9', AchFormat.RecordLength));
        }

        return string.Join(AchFormat.LineBreak, lines) + AchFormat.LineBreak;
    }

    private static AchBatch WriteBatch(
        AchFileRequest request,
        AchBatchRequest batchRequest,
        int batchNumber,
        Func<string, string> nextTrace,
        Dictionary<string, string> traceNumbers)
    {
        if (!AchSecCodes.IsSupported(batchRequest.SecCode))
        {
            throw new ArgumentException($"The Standard Entry Class {batchRequest.SecCode} is not one this library writes.", nameof(request));
        }

        if (batchRequest.Entries.Count == 0)
        {
            throw new ArgumentException($"Batch {batchNumber} has no entries.", nameof(request));
        }

        if (string.IsNullOrWhiteSpace(batchRequest.CompanyEntryDescription))
        {
            throw new ArgumentException("The company entry description is required.", nameof(request));
        }

        if (batchRequest.Offset is not null)
        {
            CheckAccountNumber(batchRequest.Offset.AccountNumber, "the offset");
        }

        if (batchRequest.IsSameDay)
        {
            if (batchRequest.EffectiveDate != DateOnly.FromDateTime(request.CreatedLocal))
            {
                throw new ArgumentException("A same-day batch settles the day the file is made: its effective date must be that day.", nameof(request));
            }

            if (batchRequest.Entries.FirstOrDefault(entry => !entry.IsPrenote && entry.AmountCents > AchFormat.SameDayEntryLimitCents) is { } tooLarge)
            {
                throw new ArgumentException($"The entry {tooLarge.Key} is over the same-day limit of {AchFormat.SameDayEntryLimitCents} cents.", nameof(request));
            }
        }

        var originatingDfi = Digits(batchRequest.OriginatingDfi, 8, "originating bank");
        var companyIdentification = AchFormat.Clean(batchRequest.CompanyIdentification);
        var batch = new AchBatch();
        long credits = 0;
        long debits = 0;
        var hasCredits = false;
        var hasDebits = false;

        foreach (var entryRequest in batchRequest.Entries)
        {
            ArgumentNullException.ThrowIfNull(entryRequest);

            if (entryRequest.AmountCents < 0)
            {
                throw new ArgumentException($"The amount of {entryRequest.Key} is negative.", nameof(request));
            }

            CheckAccountNumber(entryRequest.AccountNumber, entryRequest.Key);

            var entry = Entry(
                AchTransactionCodes.For(entryRequest.AccountType, entryRequest.IsDebit, entryRequest.IsPrenote),
                Digits(entryRequest.RoutingNumber, 9, "routing number of " + entryRequest.Key),
                entryRequest.AccountNumber,
                entryRequest.IsPrenote ? 0 : entryRequest.AmountCents,
                entryRequest.IndividualId,
                entryRequest.Name,
                entryRequest.DiscretionaryData,
                nextTrace(originatingDfi));

            if (!string.IsNullOrEmpty(entryRequest.PaymentRelatedInformation))
            {
                entry.Addenda.Add(new AchAddenda
                {
                    TypeCode = AchAddenda.PaymentRelatedType,
                    PaymentRelatedInformation = AchFormat.Clean(entryRequest.PaymentRelatedInformation),
                    SequenceNumber = 1,
                    EntryDetailSequenceNumber = entry.TraceNumber.Substring(8),
                });
            }

            batch.Entries.Add(entry);

            if (!string.IsNullOrEmpty(entryRequest.Key) && !traceNumbers.TryAdd(entryRequest.Key, entry.TraceNumber))
            {
                throw new ArgumentException($"The key {entryRequest.Key} names two entries, so a return could not be matched to one.", nameof(request));
            }

            if (entryRequest.IsDebit)
            {
                hasDebits = true;
                debits += entry.AmountCents;
            }
            else
            {
                hasCredits = true;
                credits += entry.AmountCents;
            }
        }

        if (batchRequest.Offset is { } offset && credits != debits)
        {
            // The offset takes from the originator's account what the credits send out, or puts back what the debits take.
            var offsetIsDebit = credits > debits;
            var amount = Math.Abs(credits - debits);

            batch.Entries.Add(Entry(
                AchTransactionCodes.For(offset.AccountType, offsetIsDebit, isPrenote: false),
                Digits(offset.RoutingNumber, 9, "offset routing number"),
                offset.AccountNumber,
                amount,
                offset.IndividualId,
                offset.Name,
                null,
                nextTrace(originatingDfi)));

            if (offsetIsDebit)
            {
                hasDebits = true;
                debits += amount;
            }
            else
            {
                hasCredits = true;
                credits += amount;
            }
        }

        var serviceClassCode = batchRequest.ServiceClassCode ?? AchServiceClassCodes.For(hasCredits, hasDebits);

        if ((serviceClassCode == AchServiceClassCodes.CreditsOnly && hasDebits) ||
            (serviceClassCode == AchServiceClassCodes.DebitsOnly && hasCredits) ||
            serviceClassCode is not (AchServiceClassCodes.Mixed or AchServiceClassCodes.CreditsOnly or AchServiceClassCodes.DebitsOnly))
        {
            throw new ArgumentException($"The service class code {serviceClassCode} does not allow the entries of batch {batchNumber}.", nameof(request));
        }

        batch.Header = new AchBatchHeader
        {
            ServiceClassCode = serviceClassCode,
            CompanyName = AchFormat.Clean(batchRequest.CompanyName),
            CompanyDiscretionaryData = AchFormat.Clean(batchRequest.CompanyDiscretionaryData),
            CompanyIdentification = companyIdentification,
            SecCode = batchRequest.SecCode,
            CompanyEntryDescription = AchFormat.Clean(batchRequest.CompanyEntryDescription),
            CompanyDescriptiveDate = AchFormat.Clean(batchRequest.CompanyDescriptiveDate),
            EffectiveDate = batchRequest.EffectiveDate,
            OriginatingDfi = originatingDfi,
            BatchNumber = batchNumber,
        };

        batch.Control = new AchBatchControl
        {
            ServiceClassCode = serviceClassCode,
            EntryAddendaCount = batch.Entries.Sum(entry => 1 + entry.Addenda.Count),
            EntryHash = batch.Entries.Sum(entry => long.Parse(entry.ReceivingDfi, CultureInfo.InvariantCulture)) % 10_000_000_000,
            TotalDebitCents = debits,
            TotalCreditCents = credits,
            CompanyIdentification = companyIdentification,
            OriginatingDfi = originatingDfi,
            BatchNumber = batchNumber,
        };

        return batch;
    }

    // An account number is never written blank or cut to its field: the money would go to another account or none.
    private static void CheckAccountNumber(string accountNumber, string owner)
    {
        var length = AchFormat.CleanAccountNumber(accountNumber).Length;

        if (length == 0)
        {
            throw new ArgumentException($"The account number of {owner} is missing.");
        }

        if (length > AchFormat.MaxAccountNumberLength)
        {
            throw new ArgumentException($"The account number of {owner} is longer than {AchFormat.MaxAccountNumberLength} characters.");
        }
    }

    private static AchEntryDetail Entry(string code, string routing, string account, long amount, string individualId, string name, string discretionaryData, string trace)
        => new()
        {
            TransactionCode = code,
            ReceivingDfi = routing.Substring(0, 8),
            CheckDigit = routing[8],
            AccountNumber = AchFormat.CleanAccountNumber(account),
            AmountCents = amount,
            IndividualId = AchFormat.Clean(individualId),
            IndividualName = AchFormat.Clean(name),
            DiscretionaryData = AchFormat.Clean(discretionaryData),
            TraceNumber = trace,
        };

    private static string Record(params string[] fields)
    {
        var record = string.Concat(fields);

        if (record.Length != AchFormat.RecordLength)
        {
            throw new InvalidOperationException($"A bank file record is {record.Length} characters instead of {AchFormat.RecordLength}.");
        }

        return record;
    }

    private static string Digits(string value, int length, string what)
    {
        var digits = new string((value ?? string.Empty).Where(char.IsAsciiDigit).ToArray());

        if (digits.Length != length)
        {
            throw new ArgumentException($"The {what} must have {length} digits.");
        }

        return digits;
    }

    private static string Left(string value, int length)
    {
        value ??= string.Empty;

        return value.Length >= length ? value.Substring(0, length) : value.PadRight(length);
    }

    private static string Right(string value, int length)
    {
        value ??= string.Empty;

        return value.Length >= length ? value.Substring(value.Length - length) : value.PadLeft(length);
    }

    private static string Zero(long value, int length)
    {
        var text = value.ToString(CultureInfo.InvariantCulture);

        if (text.Length > length)
        {
            throw new ArgumentException($"The number {value} does not fit in {length} digits.");
        }

        return text.PadLeft(length, '0');
    }
}
