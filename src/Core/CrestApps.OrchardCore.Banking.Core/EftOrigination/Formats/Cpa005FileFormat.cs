using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;
using CrestApps.Core;
using CrestApps.OrchardCore.Banking.EftOrigination.Models;
using CrestApps.OrchardCore.Banking.EftOrigination.Services;
using CrestApps.OrchardCore.Eft;
using CrestApps.OrchardCore.Eft.Models;
using CrestApps.OrchardCore.Eft.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Banking.EftOrigination.Core.Formats;

/// <summary>
/// Canada's files: Payments Canada Standard 005 (CPA 005), in Canadian dollars.
/// </summary>
public sealed class Cpa005FileFormat : IEftFileFormat
{
    private static readonly LocalizationSource _displayName = LocalizationSource.Create<Cpa005FileFormat>("Canada (CPA 005)");
    private static readonly string[] _countries = [BankingConstants.Countries.Canada];
    private static readonly string[] _currencies = ["CAD"];

    private readonly ICpa005FileWriter _writer;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="Cpa005FileFormat"/> class.
    /// </summary>
    /// <param name="writer">Writes the file.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public Cpa005FileFormat(ICpa005FileWriter writer, IStringLocalizer<Cpa005FileFormat> stringLocalizer)
    {
        _writer = writer;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public string Name => EftOriginationConstants.Formats.Cpa005;

    /// <inheritdoc />
    [JsonIgnore]
    public LocalizationSource DisplayName => _displayName;

    /// <inheritdoc />
    public IReadOnlyCollection<string> Countries => _countries;

    /// <inheritdoc />
    public IReadOnlyCollection<string> Currencies => _currencies;

    /// <inheritdoc />
    public IReadOnlyList<ValidationResult> ValidateOriginator(EftOriginatorProfile originator)
    {
        ArgumentNullException.ThrowIfNull(originator);

        var settings = SettingsOf(originator);
        var results = new List<ValidationResult>();

        void Fail(string message, string member)
            => results.Add(new ValidationResult(message, [member]));

        void CheckText(string value, int maxLength, string member, string missing)
        {
            if (value?.Length > maxLength || AsciiText.Fold(value).Length > maxLength)
            {
                Fail(S["{0} is longer than the {1} characters a bank file holds.", value, maxLength], member);
            }
            else if (string.IsNullOrWhiteSpace(value))
            {
                if (missing is not null)
                {
                    Fail(missing, member);
                }
            }
            else if (!AsciiText.Fold(value).All(character => character is >= ' ' and <= '~'))
            {
                Fail(S["Write {0} in letters A to Z. A bank file holds no others.", value], member);
            }
        }

        CheckText(settings.OriginatorId, Cpa005Format.OriginatorIdLength, nameof(settings.OriginatorId), S["Enter the originator ID the bank gave you."]);
        CheckText(settings.ShortName, Cpa005Format.ShortNameLength, nameof(settings.ShortName), S["Enter the short name for bank statements."]);
        CheckText(settings.LongName, Cpa005Format.LongNameLength, nameof(settings.LongName), S["Enter the business's full name."]);
        CheckText(settings.DirectClearerUserId, Cpa005Format.DirectClearerUserIdLength, nameof(settings.DirectClearerUserId), null);
        CheckText(settings.FirstLine, Cpa005Format.RecordLength, nameof(settings.FirstLine), null);

        if (settings.OriginatorId is { Length: > 0 and <= Cpa005Format.OriginatorIdLength } && !string.IsNullOrWhiteSpace(settings.OriginatorId) && !settings.OriginatorId.All(char.IsAsciiLetterOrDigit))
        {
            Fail(S["The originator ID has letters and digits only."], nameof(settings.OriginatorId));
        }

        if (settings.DestinationDataCentre?.Length != Cpa005Format.DataCentreLength || !settings.DestinationDataCentre.All(char.IsAsciiDigit))
        {
            Fail(S["Enter the data centre the bank gave you: {0} digits.", Cpa005Format.DataCentreLength], nameof(settings.DestinationDataCentre));
        }

        if (!Cpa005TransactionCodes.IsValid(settings.TransactionCode))
        {
            Fail(S["A transaction code has three digits, 200 or more."], nameof(settings.TransactionCode));
        }

        if (settings.FirstFileCreationNumber is < 1 or > Cpa005Format.MaxFileCreationNumber)
        {
            Fail(S["The first file number must be from 1 to {0}.", Cpa005Format.MaxFileCreationNumber], nameof(settings.FirstFileCreationNumber));
        }

        if (!string.IsNullOrEmpty(settings.TestFileNumber) && (settings.TestFileNumber.Length != Cpa005Format.FileCreationNumberLength || !settings.TestFileNumber.All(char.IsAsciiLetterOrDigit)))
        {
            Fail(S["The number of a test file has {0} letters or digits, such as TEST.", Cpa005Format.FileCreationNumberLength], nameof(settings.TestFileNumber));
        }

        if (settings.MaxDaysAhead is < 1 or > Cpa005Format.MaxDaysAhead)
        {
            Fail(S["The days ahead must be from 1 to {0}.", Cpa005Format.MaxDaysAhead], nameof(settings.MaxDaysAhead));
        }

        return results;
    }

    /// <inheritdoc />
    public EftNumbering GetNumbering(EftOriginatorProfile originator)
    {
        ArgumentNullException.ThrowIfNull(originator);

        // Accounts that share an originator id share its numbers.
        var settings = SettingsOf(originator);

        return new EftNumbering($"{settings.OriginatorId?.ToUpperInvariant()}:{settings.DestinationDataCentre}", settings.FirstFileCreationNumber, Cpa005Format.MaxFileCreationNumber);
    }

    /// <inheritdoc />
    public string CheckArrivalDate(EftOriginatorProfile originator, DateOnly date, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(originator);

        var maxDaysAhead = MaxDaysAheadOf(SettingsOf(originator));

        return date > today.AddDays(maxDaysAhead)
            ? S["The bank takes a payment at most {0} days ahead. Choose {1} or an earlier day.", maxDaysAhead, today.AddDays(maxDaysAhead).ToString("d", CultureInfo.CurrentCulture)]
            : null;
    }

    /// <inheritdoc />
    public IReadOnlyList<string> Validate(EftFileContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return [.. _writer.Validate(Describe(context)).Select(error => error.Value)];
    }

    /// <inheritdoc />
    public EftFile Write(EftFileContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var request = Describe(context);
        var file = _writer.Write(request);

        if (!file.Succeeded)
        {
            return EftFile.Failed([.. file.Errors.Select(error => error.Value)]);
        }

        return new EftFile
        {
            Content = Encoding.ASCII.GetBytes(file.Content),
            FileName = context.IsTest
                ? string.Create(CultureInfo.InvariantCulture, $"eft-{context.CreationDate:yyyyMMdd}-test.txt")
                : string.Create(CultureInfo.InvariantCulture, $"eft-{context.CreationDate:yyyyMMdd}-{context.Number:0000}.txt"),
        };
    }

    private static Cpa005FileRequest Describe(EftFileContext context)
    {
        var settings = SettingsOf(context.Originator);

        return new Cpa005FileRequest
        {
            OriginatorId = settings.OriginatorId,
            DestinationDataCentre = settings.DestinationDataCentre,
            FileCreationNumber = context.Number,
            TestFileNumber = context.IsTest ? settings.TestFileNumber : null,
            FirstLine = settings.FirstLine,
            MaxDaysAhead = MaxDaysAheadOf(settings),
            IsOneDirection = settings.IsOneDirection,
            CreationDate = context.CreationDate,
            Currency = context.Currency,
            ShortName = settings.ShortName,
            LongName = settings.LongName,
            DirectClearerUserId = settings.DirectClearerUserId,
            ReturnInstitutionNumber = context.Account.RoutingNumber,
            ReturnAccountNumber = context.AccountNumber,
            Payments = [.. context.Payments.Select(payment => new Cpa005Payment
            {
                Direction = payment.IsDebit ? EftDirection.Debit : EftDirection.Credit,
                TransactionCode = TransactionCodeOf(payment.Purpose) ?? settings.TransactionCode,
                Amount = payment.Amount,
                FundsDate = payment.Date,
                InstitutionNumber = payment.Account.RoutingNumber,
                AccountNumber = payment.AccountNumber,
                Name = payment.Name,
                CrossReference = payment.Reference,
            })],
        };
    }

    private static string TransactionCodeOf(string purpose)
        => purpose switch
        {
            BankPaymentPurposes.Payroll => Cpa005TransactionCodes.Payroll,
            BankPaymentPurposes.Dividend => Cpa005TransactionCodes.Dividend,
            BankPaymentPurposes.Rent => Cpa005TransactionCodes.Rent,
            BankPaymentPurposes.Bill => Cpa005TransactionCodes.BillPayment,
            BankPaymentPurposes.Expense => Cpa005TransactionCodes.Expense,
            BankPaymentPurposes.Supplier => Cpa005TransactionCodes.AccountsPayable,
            _ => null,
        };

    private static int MaxDaysAheadOf(Cpa005OriginatorSettings settings)
        => settings.MaxDaysAhead ?? Cpa005Format.MaxDaysAhead;

    private static Cpa005OriginatorSettings SettingsOf(EftOriginatorProfile originator)
        => originator.TryGet<Cpa005OriginatorSettings>(out var settings) && settings is not null ? settings : new Cpa005OriginatorSettings();
}
