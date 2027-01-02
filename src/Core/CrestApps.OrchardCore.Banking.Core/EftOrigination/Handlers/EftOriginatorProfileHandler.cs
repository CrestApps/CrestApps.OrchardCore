using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Banking.Core.Services;
using CrestApps.OrchardCore.Banking.EftOrigination.Models;
using CrestApps.OrchardCore.Banking.EftOrigination.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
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
    private readonly IEftFileService _files;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="EftOriginatorProfileHandler"/> class.
    /// </summary>
    /// <param name="bankAccounts">The bank accounts.</param>
    /// <param name="profiles">The originators.</param>
    /// <param name="files">Finds the file formats.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public EftOriginatorProfileHandler(
        IBankAccountStore bankAccounts,
        INamedCatalog<EftOriginatorProfile> profiles,
        IEftFileService files,
        IClock clock,
        IStringLocalizer<EftOriginatorProfileHandler> stringLocalizer)
    {
        _bankAccounts = bankAccounts;
        _profiles = profiles;
        _files = files;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override async Task InitializingAsync(InitializingContext<EftOriginatorProfile> context, CancellationToken cancellationToken = default)
    {
        context.Model.CreatedUtc = _clock.UtcNow;
        Populate(context.Model, context.Data);

        await ChooseFormatAsync(context.Model, cancellationToken);
    }

    /// <inheritdoc />
    public override async Task UpdatingAsync(UpdatingContext<EftOriginatorProfile> context, CancellationToken cancellationToken = default)
    {
        context.Model.ModifiedUtc = _clock.UtcNow;
        Populate(context.Model, context.Data);

        await ChooseFormatAsync(context.Model, cancellationToken);
    }

    /// <inheritdoc />
    public override async Task ValidatingAsync(ValidatingContext<EftOriginatorProfile> context, CancellationToken cancellationToken = default)
    {
        var profile = context.Model;
        var others = (await _profiles.GetAllAsync(cancellationToken)).Where(entry => entry.ItemId != profile.ItemId).ToList();

        void Fail(string message, string member)
            => context.Result.Fail(new ValidationResult(message, [member]));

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

        var format = _files.FindFormat(profile.Format);

        if (format is null)
        {
            Fail(string.IsNullOrEmpty(profile.Format) ? S["Choose the file format."] : S["The file format {0} is not on this site.", profile.Format], nameof(EftOriginatorProfile.Format));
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
        else if (format is not null && !format.Reaches(account))
        {
            Fail(S["A file of this format is sent only from an account whose country is {0} and whose currency is {1}.", string.Join(", ", format.Countries), string.Join(", ", format.Currencies)], nameof(EftOriginatorProfile.BankAccountId));
        }
        else if (profile.IsEnabled && others.FirstOrDefault(entry => entry.IsEnabled && entry.BankAccountId == profile.BankAccountId) is { } taken)
        {
            // With two for one account, which one a file is sent with would be a guess.
            Fail(S["{0} already sends files from this account. Turn it off first.", taken.Name], nameof(EftOriginatorProfile.BankAccountId));
        }

        if (format is not null)
        {
            foreach (var result in format.ValidateOriginator(profile))
            {
                context.Result.Fail(result);
            }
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
        profile.BankAccountId = values.BankAccountId?.Trim() ?? profile.BankAccountId;
        profile.Format = values.Format?.Trim() ?? profile.Format;
        profile.MaxFileCredits = Has(nameof(EftOriginatorProfile.MaxFileCredits)) ? values.MaxFileCredits : profile.MaxFileCredits;

        if (json[nameof(EftOriginatorProfile.Properties)] is JsonObject properties)
        {
            PopulateProperties(profile, properties);
        }
    }

    // A format's settings keep the values the recipe leaves out, and every text is trimmed as the editor does.
    private static void PopulateProperties(EftOriginatorProfile profile, JsonObject properties)
    {
        var merged = JsonSerializer.SerializeToNode(profile.Properties)?.AsObject() ?? [];

        foreach (var (name, value) in properties)
        {
            if (value is not JsonObject settings)
            {
                merged[name] = value?.DeepClone();

                continue;
            }

            var current = merged[name] as JsonObject ?? [];

            foreach (var (key, setting) in settings)
            {
                current[key] = setting is JsonValue text && text.TryGetValue<string>(out var typed) ? typed.Trim() : setting?.DeepClone();
            }

            merged[name] = current.DeepClone();
        }

        profile.Properties = merged.Deserialize<Dictionary<string, object>>();
    }

    // Nobody has to choose when only one format reaches the account.
    private async Task ChooseFormatAsync(EftOriginatorProfile profile, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(profile.Format)
            && !string.IsNullOrEmpty(profile.BankAccountId)
            && await _bankAccounts.FindByIdAsync(profile.BankAccountId, cancellationToken) is { } account
            && _files.ListFormats(account) is [var only])
        {
            profile.Format = only.Name;
        }
    }
}
