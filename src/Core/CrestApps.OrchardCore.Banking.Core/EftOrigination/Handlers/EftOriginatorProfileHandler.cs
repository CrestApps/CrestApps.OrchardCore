using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Banking.Core.Services;
using CrestApps.OrchardCore.Banking.EftOrigination.Models;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Eft;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Banking.EftOrigination.Core.Handlers;

/// <summary>
/// Stamps and checks EFT originators, and reads one from a recipe.
/// </summary>
public sealed class EftOriginatorProfileHandler : CatalogEntryHandlerBase<EftOriginatorProfile>
{
    private const int MaxNameLength = 255;

    private static readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IBankAccountStore _bankAccounts;
    private readonly INamedCatalog<EftOriginatorProfile> _profiles;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="EftOriginatorProfileHandler"/> class.
    /// </summary>
    /// <param name="bankAccounts">The bank accounts.</param>
    /// <param name="profiles">The originators.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public EftOriginatorProfileHandler(
        IBankAccountStore bankAccounts,
        INamedCatalog<EftOriginatorProfile> profiles,
        IClock clock,
        IStringLocalizer<EftOriginatorProfileHandler> stringLocalizer)
    {
        _bankAccounts = bankAccounts;
        _profiles = profiles;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override Task InitializingAsync(InitializingContext<EftOriginatorProfile> context, CancellationToken cancellationToken = default)
    {
        context.Model.CreatedUtc = _clock.UtcNow;
        Populate(context.Model, context.Data);

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task UpdatingAsync(UpdatingContext<EftOriginatorProfile> context, CancellationToken cancellationToken = default)
    {
        context.Model.ModifiedUtc = _clock.UtcNow;
        Populate(context.Model, context.Data);

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override async Task ValidatingAsync(ValidatingContext<EftOriginatorProfile> context, CancellationToken cancellationToken = default)
    {
        var profile = context.Model;
        var others = (await _profiles.GetAllAsync(cancellationToken)).Where(entry => entry.ItemId != profile.ItemId).ToList();

        void Fail(string message, string member)
            => context.Result.Fail(new ValidationResult(message, [member]));

        void CheckLength(string value, int maxLength, string member)
        {
            if (value?.Length > maxLength)
            {
                Fail(S["{0} is longer than the {1} characters a bank file holds.", value, maxLength], member);
            }
        }

        void Require(string value, int maxLength, string member, string missing)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                Fail(missing, member);
            }

            CheckLength(value, maxLength, member);
        }

        if (string.IsNullOrWhiteSpace(profile.Name))
        {
            Fail(S["Name is required."], nameof(EftOriginatorProfile.Name));
        }
        else if (profile.Name.Length > MaxNameLength)
        {
            Fail(S["The name must be at most {0} characters.", MaxNameLength], nameof(EftOriginatorProfile.Name));
        }
        else if (others.Any(entry => string.Equals(entry.Name, profile.Name, StringComparison.OrdinalIgnoreCase)))
        {
            Fail(S["Another EFT originator is named {0}.", profile.Name], nameof(EftOriginatorProfile.Name));
        }

        var account = string.IsNullOrEmpty(profile.BankAccountId) ? null : await _bankAccounts.FindByIdAsync(profile.BankAccountId, cancellationToken);

        if (account is null)
        {
            Fail(S["Choose the business's bank account the files are sent from."], nameof(EftOriginatorProfile.BankAccountId));
        }
        else if (!account.Owner.IsEmpty)
        {
            Fail(S["Files are sent only from the business's own bank accounts."], nameof(EftOriginatorProfile.BankAccountId));
        }
        else if (!BankAccountKinds.IsDeposit(account.Kind))
        {
            Fail(S["Files are sent only from a checking or savings account."], nameof(EftOriginatorProfile.BankAccountId));
        }
        else if (!EftBankAccounts.IsCanadian(account))
        {
            Fail(S["EFT files are sent only from an account in Canada: its country must be CA and its currency CAD."], nameof(EftOriginatorProfile.BankAccountId));
        }
        else if (profile.IsEnabled && others.FirstOrDefault(entry => entry.IsEnabled && entry.BankAccountId == profile.BankAccountId) is { } taken)
        {
            // With two for one account, which one a file is sent with would be a guess.
            Fail(S["{0} already sends files from this account. Turn it off first.", taken.Name], nameof(EftOriginatorProfile.BankAccountId));
        }

        Require(profile.OriginatorId, EftFormat.OriginatorIdLength, nameof(EftOriginatorProfile.OriginatorId), S["Enter the originator ID the bank gave you."]);
        Require(profile.ShortName, EftFormat.ShortNameLength, nameof(EftOriginatorProfile.ShortName), S["Enter the short name for bank statements."]);
        Require(profile.LongName, EftFormat.LongNameLength, nameof(EftOriginatorProfile.LongName), S["Enter the business's full name."]);
        CheckLength(profile.DirectClearerUserId, EftFormat.DirectClearerUserIdLength, nameof(EftOriginatorProfile.DirectClearerUserId));

        if (profile.OriginatorId?.All(char.IsAsciiLetterOrDigit) == false)
        {
            Fail(S["The originator ID has letters and digits only."], nameof(EftOriginatorProfile.OriginatorId));
        }

        if (profile.DestinationDataCentre?.Length != EftFormat.DataCentreLength || !profile.DestinationDataCentre.All(char.IsAsciiDigit))
        {
            Fail(S["Enter the data centre the bank gave you: {0} digits.", EftFormat.DataCentreLength], nameof(EftOriginatorProfile.DestinationDataCentre));
        }

        if (!EftTransactionCodes.IsValid(profile.TransactionCode))
        {
            Fail(S["A transaction code has three digits, 200 or more."], nameof(EftOriginatorProfile.TransactionCode));
        }

        if (profile.FirstFileCreationNumber is < 1 or > EftFormat.MaxFileCreationNumber)
        {
            Fail(S["The first file number must be from 1 to {0}.", EftFormat.MaxFileCreationNumber], nameof(EftOriginatorProfile.FirstFileCreationNumber));
        }

        if (profile.MaxFileCredits is <= 0)
        {
            Fail(S["A limit must be more than zero. Leave it empty for no limit."], nameof(EftOriginatorProfile.MaxFileCredits));
        }
    }

    private static void Populate(EftOriginatorProfile profile, JsonNode data)
    {
        if (data is not JsonObject json || json.Deserialize<EftOriginatorProfile>(_jsonOptions) is not { } values)
        {
            return;
        }

        bool Has(string name)
            => json.ContainsKey(name);

        profile.Name = values.Name?.Trim() ?? profile.Name;
        profile.IsEnabled = Has(nameof(EftOriginatorProfile.IsEnabled)) ? values.IsEnabled : profile.IsEnabled;
        profile.BankAccountId = values.BankAccountId ?? profile.BankAccountId;
        profile.OriginatorId = values.OriginatorId ?? profile.OriginatorId;
        profile.DestinationDataCentre = values.DestinationDataCentre ?? profile.DestinationDataCentre;
        profile.ShortName = values.ShortName ?? profile.ShortName;
        profile.LongName = values.LongName ?? profile.LongName;
        profile.DirectClearerUserId = Has(nameof(EftOriginatorProfile.DirectClearerUserId)) ? values.DirectClearerUserId : profile.DirectClearerUserId;
        profile.TransactionCode = Has(nameof(EftOriginatorProfile.TransactionCode)) ? values.TransactionCode : profile.TransactionCode;
        profile.FirstFileCreationNumber = Has(nameof(EftOriginatorProfile.FirstFileCreationNumber)) ? values.FirstFileCreationNumber : profile.FirstFileCreationNumber;
        profile.MaxFileCredits = Has(nameof(EftOriginatorProfile.MaxFileCredits)) ? values.MaxFileCredits : profile.MaxFileCredits;
    }
}
