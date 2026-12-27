using System.Globalization;
using System.Text;
using CrestApps.OrchardCore.Eft.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Eft.Services;

/// <summary>
/// Writes the records of a file: the header (A), the credits (C) and debits (D) six to a record, and the totals (Z).
/// </summary>
public sealed class EftFileWriter : IEftFileWriter
{
    // Banks refuse a payment dated more than 30 days before its file.
    private const int MaxDaysPast = 30;

    private const long MaxTotalCents = 99_999_999_999_999;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="EftFileWriter"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public EftFileWriter(IStringLocalizer<EftFileWriter> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public EftFileResult Write(EftFileRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (Check(request) is { Count: > 0 } errors)
        {
            return new EftFileResult { Errors = errors };
        }

        var origin = Text(request.OriginatorId, EftFormat.OriginatorIdLength) + Number(request.FileCreationNumber, 4);
        var records = new List<string>
        {
            Record('A', 1, origin + Date(request.CreationDate) + request.DestinationDataCentre + new string(' ', 20) + request.Currency.ToUpperInvariant()),
        };

        // A record holds payments of one direction only.
        foreach (var group in request.Payments.GroupBy(payment => payment.Direction).OrderBy(group => group.Key))
        {
            foreach (var payments in group.Chunk(EftFormat.SegmentsPerRecord))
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

        return new EftFileResult
        {
            Content = string.Concat(records.Select(record => record + "\r\n")),
            CreditTotal = creditTotal,
            DebitTotal = debitTotal,
        };
    }

    private List<LocalizedString> Check(EftFileRequest request)
    {
        var errors = new List<LocalizedString>();

        if (!Fits(request.OriginatorId, EftFormat.OriginatorIdLength))
        {
            errors.Add(S["The originator ID must have 1 to {0} characters.", EftFormat.OriginatorIdLength]);
        }

        if (request.DestinationDataCentre?.Length != EftFormat.DataCentreLength || !request.DestinationDataCentre.All(char.IsAsciiDigit))
        {
            errors.Add(S["The data centre must have {0} digits.", EftFormat.DataCentreLength]);
        }

        if (request.FileCreationNumber is < 1 or > EftFormat.MaxFileCreationNumber)
        {
            errors.Add(S["The file creation number must be from 1 to {0}.", EftFormat.MaxFileCreationNumber]);
        }

        if (request.Currency?.ToUpperInvariant() is not ("CAD" or "USD"))
        {
            errors.Add(S["An EFT file holds Canadian or United States dollars only."]);
        }

        if (!Fits(request.ShortName, EftFormat.ShortNameLength))
        {
            errors.Add(S["The originator's short name must have 1 to {0} characters.", EftFormat.ShortNameLength]);
        }

        if (!Fits(request.LongName, EftFormat.LongNameLength))
        {
            errors.Add(S["The originator's name must have 1 to {0} characters.", EftFormat.LongNameLength]);
        }

        if (Clean(request.DirectClearerUserId).Length > EftFormat.DirectClearerUserIdLength)
        {
            errors.Add(S["The user ID at the bank must have at most {0} characters.", EftFormat.DirectClearerUserIdLength]);
        }

        if (!CanadianInstitutionNumbers.TryNormalize(request.ReturnInstitutionNumber, out _) || !Fits(request.ReturnAccountNumber, EftFormat.AccountNumberLength))
        {
            errors.Add(S["Returned payments must go to a Canadian bank account."]);
        }

        if (request.Payments.Count == 0)
        {
            errors.Add(S["The file has no payment."]);
        }

        foreach (var payment in request.Payments)
        {
            CheckPayment(request, payment, errors);
        }

        if (errors.Count == 0 && request.Payments.GroupBy(payment => payment.Direction).Any(group => Cents(group.Sum(payment => payment.Amount)) > MaxTotalCents))
        {
            errors.Add(S["The total is more than one file holds."]);
        }

        return errors;
    }

    private void CheckPayment(EftFileRequest request, EftPayment payment, List<LocalizedString> errors)
    {
        // A name written only in letters a bank file has no room for, such as Greek ones, leaves nothing to print.
        var name = Clean(payment.Name);

        if (name.Length == 0)
        {
            errors.Add(S["{0}: write the name in letters A to Z. A bank file holds no others.", string.IsNullOrWhiteSpace(payment.Name) ? "?" : payment.Name]);
        }

        if (payment.Amount <= 0 || payment.Amount > EftFormat.MaxAmount || decimal.Round(payment.Amount, 2) != payment.Amount)
        {
            errors.Add(S["{0}: the amount must be more than zero, in whole cents, and at most {1}.", name, EftFormat.MaxAmount]);
        }

        if (!EftTransactionCodes.IsValid(payment.TransactionCode))
        {
            errors.Add(S["{0}: the transaction code must have three digits, 200 or more.", name]);
        }

        if (!CanadianInstitutionNumbers.TryNormalize(payment.InstitutionNumber, out _))
        {
            errors.Add(S["{0}: the bank account has no Canadian transit and institution number.", name]);
        }

        if (!Fits(payment.AccountNumber, EftFormat.AccountNumberLength))
        {
            errors.Add(S["{0}: the account number must have 1 to {1} characters.", name, EftFormat.AccountNumberLength]);
        }

        if (Clean(payment.CrossReference).Length > EftFormat.CrossReferenceLength)
        {
            errors.Add(S["{0}: the reference must have at most {1} characters.", name, EftFormat.CrossReferenceLength]);
        }

        if (payment.FundsDate < request.CreationDate.AddDays(-MaxDaysPast))
        {
            errors.Add(S["{0}: the date is more than {1} days before the file.", name, MaxDaysPast]);
        }
    }

    private static string Segment(EftFileRequest request, EftPayment payment)
    {
        CanadianInstitutionNumbers.TryNormalize(payment.InstitutionNumber, out var institution);
        CanadianInstitutionNumbers.TryNormalize(request.ReturnInstitutionNumber, out var returnInstitution);

        return new StringBuilder(EftFormat.SegmentLength)
            .Append(payment.TransactionCode)
            .Append(Number(Cents(payment.Amount), 10))
            .Append(Date(payment.FundsDate))
            .Append(institution)
            .Append(Text(payment.AccountNumber, EftFormat.AccountNumberLength))
            .Append('0', 22) // The item trace number, which the bank fills in.
            .Append('0', 3) // The first transaction code of a returned payment.
            .Append(Text(request.ShortName, EftFormat.ShortNameLength))
            .Append(Text(payment.Name, EftFormat.LongNameLength))
            .Append(Text(request.LongName, EftFormat.LongNameLength))
            .Append(Text(request.DirectClearerUserId, EftFormat.DirectClearerUserIdLength))
            .Append(Text(payment.CrossReference, EftFormat.CrossReferenceLength))
            .Append(returnInstitution)
            .Append(Text(request.ReturnAccountNumber, EftFormat.AccountNumberLength))
            .Append(Text(payment.Sundry, EftFormat.SundryLength))
            .Append(' ', 24) // Filler (22) and the settlement code (2), which banks use between themselves.
            .Append('0', 11) // The fields a bank found wrong in a refused payment.
            .ToString();
    }

    private static string Record(char type, int number, string body)
        => (type + Number(number, 9) + body).PadRight(EftFormat.RecordLength);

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

    // Accented letters lose their accents, and what a bank file can't hold is dropped.
    private static string Clean(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var text = new StringBuilder(value.Length);

        foreach (var character in value.Normalize(NormalizationForm.FormD))
        {
            if (character is >= ' ' and <= '~')
            {
                text.Append(character);
            }
            else if (character is '\u2018' or '\u2019')
            {
                text.Append('\'');
            }
            else if (character is '\u2013' or '\u2014')
            {
                text.Append('-');
            }
        }

        return text.ToString().Trim();
    }
}
