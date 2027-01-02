using System.Globalization;
using System.Text;
using CrestApps.OrchardCore.Eft.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Eft.Services;

/// <summary>
/// Writes the records of a file: the header (A), the credits (C) and debits (D) six to a record, and the totals (Z).
/// </summary>
public sealed class Cpa005FileWriter : ICpa005FileWriter
{
    private const long MaxTotalCents = 99_999_999_999_999;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="Cpa005FileWriter"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public Cpa005FileWriter(IStringLocalizer<Cpa005FileWriter> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public IReadOnlyList<LocalizedString> Validate(Cpa005FileRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return Check(request, needsAccountNumbers: false);
    }

    /// <inheritdoc />
    public Cpa005FileResult Write(Cpa005FileRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (Check(request, needsAccountNumbers: true) is { Count: > 0 } errors)
        {
            return new Cpa005FileResult { Errors = errors };
        }

        var origin = Text(request.OriginatorId, Cpa005Format.OriginatorIdLength) + FileNumber(request);
        var records = new List<string>
        {
            Record('A', 1, origin + Date(request.CreationDate) + request.DestinationDataCentre + new string(' ', 20) + request.Currency.ToUpperInvariant()),
        };

        // A record holds payments of one direction only.
        foreach (var group in request.Payments.GroupBy(payment => payment.Direction).OrderBy(group => group.Key))
        {
            foreach (var payments in group.Chunk(Cpa005Format.SegmentsPerRecord))
            {
                records.Add(Record(
                    group.Key == EftDirection.Credit ? 'C' : 'D',
                    records.Count + 1,
                    origin + string.Concat(payments.Select(payment => Segment(request, payment)))));
            }
        }

        var credits = request.Payments.Where(payment => payment.Direction == EftDirection.Credit).ToList();
        var debits = request.Payments.Where(payment => payment.Direction == EftDirection.Debit).ToList();
        var creditTotal = credits.Sum(payment => payment.Amount);
        var debitTotal = debits.Sum(payment => payment.Amount);

        // The zeros at the end are the totals of error corrections, which only banks send.
        records.Add(Record('Z', records.Count + 1, origin
            + Number(Cents(debitTotal), 14)
            + Number(debits.Count, 8)
            + Number(Cents(creditTotal), 14)
            + Number(credits.Count, 8)
            + new string('0', 44)));

        return new Cpa005FileResult
        {
            Content = (string.IsNullOrEmpty(request.FirstLine) ? string.Empty : request.FirstLine + "\r\n") + string.Concat(records.Select(record => record + "\r\n")),
            CreditTotal = creditTotal,
            DebitTotal = debitTotal,
        };
    }

    private List<LocalizedString> Check(Cpa005FileRequest request, bool needsAccountNumbers)
    {
        var errors = new List<LocalizedString>();

        if (!Fits(request.OriginatorId, Cpa005Format.OriginatorIdLength))
        {
            errors.Add(S["The originator ID must have 1 to {0} characters.", Cpa005Format.OriginatorIdLength]);
        }

        if (request.DestinationDataCentre?.Length != Cpa005Format.DataCentreLength || !request.DestinationDataCentre.All(char.IsAsciiDigit))
        {
            errors.Add(S["The data centre must have {0} digits.", Cpa005Format.DataCentreLength]);
        }

        if (request.FileCreationNumber is < 1 or > Cpa005Format.MaxFileCreationNumber)
        {
            errors.Add(S["The file creation number must be from 1 to {0}.", Cpa005Format.MaxFileCreationNumber]);
        }

        if (!string.IsNullOrEmpty(request.TestFileNumber) && (request.TestFileNumber.Length != Cpa005Format.FileCreationNumberLength || !request.TestFileNumber.All(char.IsAsciiLetterOrDigit)))
        {
            errors.Add(S["The number of a test file must have {0} letters or digits.", Cpa005Format.FileCreationNumberLength]);
        }

        if (!string.IsNullOrEmpty(request.FirstLine) && (request.FirstLine.Length > Cpa005Format.RecordLength || !request.FirstLine.All(IsPrintable)))
        {
            errors.Add(S["The first line must be one line of plain characters, {0} at most.", Cpa005Format.RecordLength]);
        }

        if (request.IsOneDirection && request.Payments.Select(payment => payment.Direction).Distinct().Count() > 1)
        {
            errors.Add(S["The bank takes money sent and money collected only in files of their own."]);
        }

        if (request.Currency?.ToUpperInvariant() is not ("CAD" or "USD"))
        {
            errors.Add(S["An EFT file holds Canadian or United States dollars only."]);
        }

        if (!Fits(request.ShortName, Cpa005Format.ShortNameLength))
        {
            errors.Add(S["The originator's short name must have 1 to {0} characters.", Cpa005Format.ShortNameLength]);
        }

        if (!Fits(request.LongName, Cpa005Format.LongNameLength))
        {
            errors.Add(S["The originator's name must have 1 to {0} characters.", Cpa005Format.LongNameLength]);
        }

        if (Clean(request.DirectClearerUserId).Length > Cpa005Format.DirectClearerUserIdLength)
        {
            errors.Add(S["The user ID at the bank must have at most {0} characters.", Cpa005Format.DirectClearerUserIdLength]);
        }

        if (!CanadianInstitutionNumbers.TryNormalize(request.ReturnInstitutionNumber, out _) || !FitsAccount(request.ReturnAccountNumber, needsAccountNumbers))
        {
            errors.Add(S["Returned payments must go to a Canadian bank account."]);
        }

        if (request.Payments.Count == 0)
        {
            errors.Add(S["The file has no payment."]);
        }

        foreach (var payment in request.Payments)
        {
            CheckPayment(request, payment, needsAccountNumbers, errors);
        }

        if (errors.Count == 0 && request.Payments.GroupBy(payment => payment.Direction).Any(group => Cents(group.Sum(payment => payment.Amount)) > MaxTotalCents))
        {
            errors.Add(S["The total is more than one file holds."]);
        }

        return errors;
    }

    private void CheckPayment(Cpa005FileRequest request, Cpa005Payment payment, bool needsAccountNumbers, List<LocalizedString> errors)
    {
        // A name written only in letters a bank file has no room for, such as Greek ones, leaves nothing to print.
        var name = Clean(payment.Name);

        if (name.Length == 0)
        {
            errors.Add(S["{0}: write the name in letters A to Z. A bank file holds no others.", string.IsNullOrWhiteSpace(payment.Name) ? "?" : payment.Name]);
        }

        if (payment.Amount <= 0 || payment.Amount > Cpa005Format.MaxAmount || decimal.Round(payment.Amount, 2) != payment.Amount)
        {
            errors.Add(S["{0}: the amount must be more than zero, in whole cents, and at most {1}.", name, Cpa005Format.MaxAmount]);
        }

        if (!Cpa005TransactionCodes.IsValid(payment.TransactionCode))
        {
            errors.Add(S["{0}: the transaction code must have three digits, 200 or more.", name]);
        }

        if (!CanadianInstitutionNumbers.TryNormalize(payment.InstitutionNumber, out _))
        {
            errors.Add(S["{0}: the bank account has no Canadian transit and institution number.", name]);
        }

        if (!FitsAccount(payment.AccountNumber, needsAccountNumbers))
        {
            errors.Add(S["{0}: the account number must have 1 to {1} characters.", name, Cpa005Format.AccountNumberLength]);
        }

        if (Clean(payment.CrossReference).Length > Cpa005Format.CrossReferenceLength)
        {
            errors.Add(S["{0}: the reference must have at most {1} characters.", name, Cpa005Format.CrossReferenceLength]);
        }

        var maxDaysPast = payment.Direction == EftDirection.Debit ? Cpa005Format.MaxDebitDaysPast : Cpa005Format.MaxCreditDaysPast;

        if (payment.FundsDate < request.CreationDate.AddDays(-maxDaysPast))
        {
            errors.Add(S["{0}: the date is more than {1} days before the file.", name, maxDaysPast]);
        }

        if (payment.FundsDate > request.CreationDate.AddDays(request.MaxDaysAhead))
        {
            errors.Add(S["{0}: the date is more than {1} days after the file.", name, request.MaxDaysAhead]);
        }
    }

    private static string Segment(Cpa005FileRequest request, Cpa005Payment payment)
    {
        CanadianInstitutionNumbers.TryNormalize(payment.InstitutionNumber, out var institution);
        CanadianInstitutionNumbers.TryNormalize(request.ReturnInstitutionNumber, out var returnInstitution);

        return new StringBuilder(Cpa005Format.SegmentLength)
            .Append(payment.TransactionCode)
            .Append(Number(Cents(payment.Amount), 10))
            .Append(Date(payment.FundsDate))
            .Append(institution)
            .Append(Text(payment.AccountNumber, Cpa005Format.AccountNumberLength))
            .Append('0', 22) // The item trace number, which the bank fills in.
            .Append('0', 3) // The first transaction code of a returned payment.
            .Append(Text(request.ShortName, Cpa005Format.ShortNameLength))
            .Append(Text(payment.Name, Cpa005Format.LongNameLength))
            .Append(Text(request.LongName, Cpa005Format.LongNameLength))
            .Append(Text(string.IsNullOrWhiteSpace(request.DirectClearerUserId) ? request.OriginatorId : request.DirectClearerUserId, Cpa005Format.DirectClearerUserIdLength)) // Banks that ask for none of their own expect the originator ID.
            .Append(Text(payment.CrossReference, Cpa005Format.CrossReferenceLength))
            .Append(returnInstitution)
            .Append(Text(request.ReturnAccountNumber, Cpa005Format.AccountNumberLength))
            .Append(Text(payment.Sundry, Cpa005Format.SundryLength))
            .Append(' ', 24) // Filler (22) and the settlement code (2), which banks use between themselves.
            .Append('0', 11) // The fields a bank found wrong in a refused payment.
            .ToString();
    }

    private static string Record(char type, int number, string body)
        => (type + Number(number, 9) + body).PadRight(Cpa005Format.RecordLength);

    private static string FileNumber(Cpa005FileRequest request)
        => string.IsNullOrEmpty(request.TestFileNumber) ? Number(request.FileCreationNumber, Cpa005Format.FileCreationNumberLength) : request.TestFileNumber;

    private static string Date(DateOnly date)
        => string.Create(CultureInfo.InvariantCulture, $"0{date.Year % 100:00}{date.DayOfYear:000}");

    private static string Number(long value, int length)
        => value.ToString(CultureInfo.InvariantCulture).PadLeft(length, '0');

    private static long Cents(decimal amount)
        => decimal.ToInt64(amount * 100);

    // A payee's name can be longer than the file holds; everything else was checked.
    private static string Text(string value, int length)
    {
        var text = Clean(value);

        return (text.Length > length ? text.Substring(0, length) : text).PadRight(length);
    }

    private static bool Fits(string value, int maxLength)
    {
        var length = Clean(value).Length;

        return length > 0 && length <= maxLength;
    }

    private static bool FitsAccount(string value, bool isNeeded)
        => (!isNeeded && string.IsNullOrEmpty(value)) || Fits(value, Cpa005Format.AccountNumberLength);

    private static bool IsPrintable(char character)
        => character is >= ' ' and <= '~';

    /// <summary>
    /// Writes text as a file holds it: letters without accents, and nothing it has no room for.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns>The text, or an empty string.</returns>
    internal static string Clean(string value)
        => new string([.. AsciiText.Fold(value).Where(IsPrintable)]).Trim();
}
