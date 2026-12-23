using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Ach.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.Core.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Core.Handlers;

/// <summary>
/// Stamps and checks originator profiles, and reads one from a recipe.
/// </summary>
public sealed class AchOriginatorProfileHandler : CatalogEntryHandlerBase<AchOriginatorProfile>
{
    private const int MaxNameLength = 255;

    private static readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web);

    // The account is read from its store, not its manager: the manager's handlers read profiles.
    private readonly IBankAccountStore _bankAccounts;
    private readonly INamedCatalog<AchOriginatorProfile> _profiles;
    private readonly IEnumerable<IBankRoutingValidator> _routingValidators;
    private readonly IEnumerable<IAchFileTransport> _transports;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AchOriginatorProfileHandler"/> class.
    /// </summary>
    /// <param name="bankAccounts">The bank accounts.</param>
    /// <param name="profiles">The profiles.</param>
    /// <param name="routingValidators">The checks of routing numbers.</param>
    /// <param name="transports">The ways files go to the bank.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AchOriginatorProfileHandler(
        IBankAccountStore bankAccounts,
        INamedCatalog<AchOriginatorProfile> profiles,
        IEnumerable<IBankRoutingValidator> routingValidators,
        IEnumerable<IAchFileTransport> transports,
        IClock clock,
        IStringLocalizer<AchOriginatorProfileHandler> stringLocalizer)
    {
        _bankAccounts = bankAccounts;
        _profiles = profiles;
        _routingValidators = routingValidators;
        _transports = transports;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override Task InitializingAsync(InitializingContext<AchOriginatorProfile> context, CancellationToken cancellationToken = default)
    {
        context.Model.CreatedUtc = _clock.UtcNow;
        Populate(context.Model, context.Data);

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task UpdatingAsync(UpdatingContext<AchOriginatorProfile> context, CancellationToken cancellationToken = default)
    {
        context.Model.ModifiedUtc = _clock.UtcNow;
        Populate(context.Model, context.Data);

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override async Task ValidatingAsync(ValidatingContext<AchOriginatorProfile> context, CancellationToken cancellationToken = default)
    {
        var profile = context.Model;

        void Fail(string message, string member)
            => context.Result.Fail(new ValidationResult(message, [member]));

        var others = (await _profiles.GetAllAsync(cancellationToken)).Where(entry => entry.ItemId != profile.ItemId).ToList();

        if (string.IsNullOrWhiteSpace(profile.Name))
        {
            Fail(S["Name is required."], nameof(AchOriginatorProfile.Name));
        }
        else if (profile.Name.Length > MaxNameLength)
        {
            Fail(S["The name must be at most {0} characters.", MaxNameLength], nameof(AchOriginatorProfile.Name));
        }
        else if (others.Any(entry => string.Equals(entry.Name, profile.Name, StringComparison.OrdinalIgnoreCase)))
        {
            Fail(S["Another ACH originator is named {0}.", profile.Name], nameof(AchOriginatorProfile.Name));
        }

        var account = string.IsNullOrEmpty(profile.BankAccountId) ? null : await _bankAccounts.FindByIdAsync(profile.BankAccountId, cancellationToken);

        if (account is null)
        {
            Fail(S["Choose the business's bank account the files are sent from."], nameof(AchOriginatorProfile.BankAccountId));
        }
        else if (!account.Owner.IsEmpty)
        {
            Fail(S["Files are sent only from the business's own bank accounts."], nameof(AchOriginatorProfile.BankAccountId));
        }
        else if (!BankAccountKinds.IsDeposit(account.Kind))
        {
            Fail(S["Files are sent only from a checking or savings account."], nameof(AchOriginatorProfile.BankAccountId));
        }
        else if (profile.IsEnabled && others.FirstOrDefault(entry => entry.IsEnabled && entry.BankAccountId == profile.BankAccountId) is { } taken)
        {
            // One origin per account: with two, which one a file is sent with would be a guess.
            Fail(S["{0} already sends files from this account. Turn it off first.", taken.Name], nameof(AchOriginatorProfile.BankAccountId));
        }

        RequireText(profile.ImmediateOrigin, 10, nameof(AchOriginatorProfile.ImmediateOrigin), S["Enter the immediate origin the bank gave you."]);
        RequireText(profile.CompanyIdentification, 10, nameof(AchOriginatorProfile.CompanyIdentification), S["Enter the company identification the bank gave you."]);
        RequireText(profile.CompanyName, 16, nameof(AchOriginatorProfile.CompanyName), S["Enter the company name the payee's bank statement shows."]);
        LimitText(profile.ImmediateOriginName, 23, nameof(AchOriginatorProfile.ImmediateOriginName));
        LimitText(profile.ImmediateDestinationName, 23, nameof(AchOriginatorProfile.ImmediateDestinationName));
        LimitText(profile.CompanyDiscretionaryData, 20, nameof(AchOriginatorProfile.CompanyDiscretionaryData));
        LimitText(profile.CompanyEntryDescription, 10, nameof(AchOriginatorProfile.CompanyEntryDescription));
        CheckRouting(profile.ImmediateDestination, nameof(AchOriginatorProfile.ImmediateDestination));
        CheckRouting(profile.OriginatingRoutingNumber, nameof(AchOriginatorProfile.OriginatingRoutingNumber));
        CheckLimit(profile.MaxFileCredits, nameof(AchOriginatorProfile.MaxFileCredits));
        CheckLimit(profile.MaxDayCredits, nameof(AchOriginatorProfile.MaxDayCredits));
        CheckLimit(profile.MaxFileDebits, nameof(AchOriginatorProfile.MaxFileDebits));
        CheckLimit(profile.MaxDayDebits, nameof(AchOriginatorProfile.MaxDayDebits));
        CheckRate(profile.UnauthorizedReturnRateLimit, nameof(AchOriginatorProfile.UnauthorizedReturnRateLimit));
        CheckRate(profile.AdministrativeReturnRateLimit, nameof(AchOriginatorProfile.AdministrativeReturnRateLimit));
        CheckRate(profile.OverallReturnRateLimit, nameof(AchOriginatorProfile.OverallReturnRateLimit));

        if (!string.IsNullOrEmpty(profile.TransportName) && !_transports.Any(transport => string.Equals(transport.Name, profile.TransportName, StringComparison.Ordinal)))
        {
            Fail(S["The way files are sent, {0}, is not available on this site.", profile.TransportName], nameof(AchOriginatorProfile.TransportName));
        }

        void RequireText(string value, int maxLength, string member, string missing)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                Fail(missing, member);
            }
            else
            {
                LimitText(value, maxLength, member);
            }
        }

        void LimitText(string value, int maxLength, string member)
        {
            if (value?.Length > maxLength)
            {
                Fail(S["{0} is longer than the {1} characters a bank file holds.", value, maxLength], member);
            }
        }

        void CheckRouting(string value, string member)
        {
            if (!string.IsNullOrWhiteSpace(value) && !AchRoutingNumbers.IsValid(_routingValidators, value))
            {
                Fail(S["{0} is not a valid routing number. Check each digit.", value], member);
            }
        }

        void CheckLimit(decimal? value, string member)
        {
            if (value is <= 0)
            {
                Fail(S["A limit must be more than zero. Leave it empty for no limit."], member);
            }
        }

        void CheckRate(decimal value, string member)
        {
            if (value is < 0 or > 100)
            {
                Fail(S["Enter a return rate between 0 and 100 percent."], member);
            }
        }
    }

    private static void Populate(AchOriginatorProfile profile, JsonNode data)
    {
        if (data is not JsonObject json || json.Deserialize<AchOriginatorProfile>(_jsonOptions) is not { } values)
        {
            return;
        }

        bool Has(string name)
            => json.ContainsKey(name);

        profile.Name = values.Name?.Trim() ?? profile.Name;
        profile.IsEnabled = Has(nameof(AchOriginatorProfile.IsEnabled)) ? values.IsEnabled : profile.IsEnabled;
        profile.BankAccountId = values.BankAccountId ?? profile.BankAccountId;
        profile.OriginatingRoutingNumber = Has(nameof(AchOriginatorProfile.OriginatingRoutingNumber)) ? values.OriginatingRoutingNumber : profile.OriginatingRoutingNumber;
        profile.ImmediateDestination = Has(nameof(AchOriginatorProfile.ImmediateDestination)) ? values.ImmediateDestination : profile.ImmediateDestination;
        profile.ImmediateDestinationName = Has(nameof(AchOriginatorProfile.ImmediateDestinationName)) ? values.ImmediateDestinationName : profile.ImmediateDestinationName;
        profile.ImmediateOrigin = values.ImmediateOrigin ?? profile.ImmediateOrigin;
        profile.ImmediateOriginName = Has(nameof(AchOriginatorProfile.ImmediateOriginName)) ? values.ImmediateOriginName : profile.ImmediateOriginName;
        profile.CompanyName = values.CompanyName ?? profile.CompanyName;
        profile.CompanyIdentification = values.CompanyIdentification ?? profile.CompanyIdentification;
        profile.CompanyDiscretionaryData = Has(nameof(AchOriginatorProfile.CompanyDiscretionaryData)) ? values.CompanyDiscretionaryData : profile.CompanyDiscretionaryData;
        profile.CompanyEntryDescription = Has(nameof(AchOriginatorProfile.CompanyEntryDescription)) ? values.CompanyEntryDescription : profile.CompanyEntryDescription;
        profile.IncludeOffset = Has(nameof(AchOriginatorProfile.IncludeOffset)) ? values.IncludeOffset : profile.IncludeOffset;
        profile.AllowSameDay = Has(nameof(AchOriginatorProfile.AllowSameDay)) ? values.AllowSameDay : profile.AllowSameDay;
        profile.TransportName = Has(nameof(AchOriginatorProfile.TransportName)) ? values.TransportName : profile.TransportName;
        profile.MaxFileCredits = Has(nameof(AchOriginatorProfile.MaxFileCredits)) ? values.MaxFileCredits : profile.MaxFileCredits;
        profile.MaxDayCredits = Has(nameof(AchOriginatorProfile.MaxDayCredits)) ? values.MaxDayCredits : profile.MaxDayCredits;
        profile.MaxFileDebits = Has(nameof(AchOriginatorProfile.MaxFileDebits)) ? values.MaxFileDebits : profile.MaxFileDebits;
        profile.MaxDayDebits = Has(nameof(AchOriginatorProfile.MaxDayDebits)) ? values.MaxDayDebits : profile.MaxDayDebits;
        profile.UnauthorizedReturnRateLimit = Has(nameof(AchOriginatorProfile.UnauthorizedReturnRateLimit)) ? values.UnauthorizedReturnRateLimit : profile.UnauthorizedReturnRateLimit;
        profile.AdministrativeReturnRateLimit = Has(nameof(AchOriginatorProfile.AdministrativeReturnRateLimit)) ? values.AdministrativeReturnRateLimit : profile.AdministrativeReturnRateLimit;
        profile.OverallReturnRateLimit = Has(nameof(AchOriginatorProfile.OverallReturnRateLimit)) ? values.OverallReturnRateLimit : profile.OverallReturnRateLimit;
    }
}
