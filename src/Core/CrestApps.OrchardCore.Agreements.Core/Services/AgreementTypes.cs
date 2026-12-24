using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Agreements.Core.Services;

/// <summary>
/// Stores agreement types in the agreements' collection.
/// </summary>
public sealed class AgreementTypeStore : DocumentCatalog<AgreementType, AgreementTypeIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementTypeStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public AgreementTypeStore(ISession session)
        : base(session)
    {
        CollectionName = AgreementsConstants.CollectionName;
    }
}

/// <summary>
/// Manages agreement types; their handlers check them.
/// </summary>
public sealed class AgreementTypeManager : CatalogManager<AgreementType>, IAgreementTypeManager
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementTypeManager"/> class.
    /// </summary>
    public AgreementTypeManager(AgreementTypeStore store, IEnumerable<ICatalogEntryHandler<AgreementType>> handlers, ILogger<CatalogManager<AgreementType>> logger)
        : base(store, handlers, logger)
    {
    }
}

/// <summary>
/// Stamps and checks agreement types: a name, a kind somebody registered, a rounding agreements can have, and
/// entitlements the balance can compute.
/// </summary>
internal sealed class AgreementTypeHandler : CatalogEntryHandlerBase<AgreementType>
{
    private readonly IEnumerable<IAgreementKind> _kinds;
    private readonly AgreementBillingOptions _billing;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    public AgreementTypeHandler(IEnumerable<IAgreementKind> kinds, IOptions<AgreementBillingOptions> billing, IClock clock, IStringLocalizer<AgreementTypeHandler> stringLocalizer)
    {
        _kinds = kinds;
        _billing = billing.Value;
        _clock = clock;
        S = stringLocalizer;
    }

    public override Task InitializingAsync(InitializingContext<AgreementType> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);

        return Task.CompletedTask;
    }

    public override Task InitializedAsync(InitializedContext<AgreementType> context, CancellationToken cancellationToken = default)
    {
        if (context.Model.CreatedUtc == default)
        {
            context.Model.CreatedUtc = _clock.UtcNow;
        }

        context.Model.Entitlements ??= [];

        return Task.CompletedTask;
    }

    public override Task UpdatingAsync(UpdatingContext<AgreementType> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        context.Model.ModifiedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    public override Task ValidatingAsync(ValidatingContext<AgreementType> context, CancellationToken cancellationToken = default)
    {
        var type = context.Model;
        type.Name = type.Name?.Trim();

        if (string.IsNullOrWhiteSpace(type.Name))
        {
            context.Result.Fail(new ValidationResult(S["The name is required."], [nameof(AgreementType.Name)]));
        }

        if (!AgreementKindRules.IsKnown(_kinds, type.Kind))
        {
            context.Result.Fail(new ValidationResult(S["Choose a kind of agreement."], [nameof(AgreementType.Kind)]));
        }
        else if (!AgreementBillingRules.Offers(_billing, type.Kind))
        {
            context.Result.Fail(new ValidationResult(S["This kind of agreement needs a feature that bills it, and none is on."], [nameof(AgreementType.Kind)]));
        }

        foreach (var error in AgreementBillingRules.Validate(type.Entitlements, null, null, null, _billing, S, nameof(AgreementType.Entitlements), null))
        {
            context.Result.Fail(error);
        }

        if (!AgreementsConstants.RoundingMinutes.Contains(type.RoundingMinutes))
        {
            context.Result.Fail(new ValidationResult(S["Round time to none, 6, 15 or 30 minutes."], [nameof(AgreementType.RoundingMinutes)]));
        }

        if (type.TermMonths is < 1 or > 120)
        {
            context.Result.Fail(new ValidationResult(S["An agreement runs between 1 and 120 months, or until cancelled."], [nameof(AgreementType.TermMonths)]));
        }

        if (type.RenewalPolicy?.TermMonths is < 1 or > AgreementsConstants.MaxRenewalMonths)
        {
            context.Result.Fail(new ValidationResult(S["The renewal term is between 1 and {0} months.", AgreementsConstants.MaxRenewalMonths], [nameof(AgreementType.RenewalPolicy)]));
        }

        if (type.RenewalPolicy is { } policy && Math.Abs(policy.UpliftPercent) > AgreementsConstants.MaxUpliftPercent)
        {
            context.Result.Fail(new ValidationResult(S["The renewal uplift is between -{0}% and {0}%.", AgreementsConstants.MaxUpliftPercent], [nameof(AgreementType.RenewalPolicy)]));
        }

        if (type.RenewalPolicy is { AutoRenew: true, ByProposal: true })
        {
            context.Result.Fail(new ValidationResult(S["The agreement renews on its own or by a proposal, not both."], [nameof(AgreementType.RenewalPolicy)]));
        }

        foreach (var entitlement in type.Entitlements ?? [])
        {
            if (string.IsNullOrWhiteSpace(entitlement.Id))
            {
                entitlement.Id = Guid.NewGuid().ToString("n")[..12];
            }

            if (EntitlementCalculator.Validate(entitlement, type.RoundingMinutes) is not null)
            {
                context.Result.Fail(new ValidationResult(S["An entitlement of the type can't be computed; check its amount and what carries over."], [nameof(AgreementType.Entitlements)]));
            }
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// The rules of agreement kinds.
/// </summary>
public static class AgreementKindRules
{
    /// <summary>
    /// Tells whether a kind was registered.
    /// </summary>
    /// <param name="kinds">The registered kinds.</param>
    /// <param name="kind">The kind.</param>
    /// <returns>Whether it is known.</returns>
    public static bool IsKnown(IEnumerable<IAgreementKind> kinds, string kind)
        => !string.IsNullOrWhiteSpace(kind) && (kinds ?? []).Any(candidate => string.Equals(candidate.Name, kind, StringComparison.Ordinal));
}

/// <summary>
/// Makes new agreements from agreement types.
/// </summary>
public sealed class AgreementTypeService : IAgreementTypeService
{
    private static readonly JsonSerializerOptions _copyOptions = new();

    private readonly IAgreementTypeManager _types;
    private readonly IAgreementManager _agreements;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementTypeService"/> class.
    /// </summary>
    /// <param name="types">The agreement types.</param>
    /// <param name="agreements">The agreements.</param>
    public AgreementTypeService(IAgreementTypeManager types, IAgreementManager agreements)
    {
        _types = types;
        _agreements = agreements;
    }

    /// <inheritdoc/>
    public async Task<Agreement> NewFromTypeAsync(string typeId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(typeId) || await _types.FindByIdAsync(typeId, cancellationToken) is not { } type)
        {
            return null;
        }

        var agreement = await _agreements.NewAsync(cancellationToken: cancellationToken);
        Apply(type, agreement);

        return agreement;
    }

    /// <summary>
    /// Copies a type's template onto an agreement: its kind, term, renewal, rounding, currency and a copy of its entitlements with
    /// new ids. The agreement keeps no link to change with the type except <see cref="Agreement.TypeId"/>.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="agreement">The agreement.</param>
    public static void Apply(AgreementType type, Agreement agreement)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(agreement);

        agreement.TypeId = type.ItemId;
        agreement.Kind = type.Kind;
        agreement.Name ??= type.Name;
        agreement.Currency = type.Currency ?? agreement.Currency;
        agreement.Hours ??= new AgreementHours();
        agreement.Hours.Kind = AgreementHoursKind.None;
        agreement.Hours.RoundingMinutes = type.RoundingMinutes;

        if (type.TermMonths is { } months)
        {
            agreement.EndDate = agreement.StartDate.AddMonths(months).AddDays(-1);
        }

        agreement.RenewalPolicy = new AgreementRenewalPolicy
        {
            AutoRenew = type.RenewalPolicy?.AutoRenew ?? false,
            ByProposal = type.RenewalPolicy?.ByProposal ?? false,
            UpliftPercent = type.RenewalPolicy?.UpliftPercent ?? 0,
            TermMonths = type.RenewalPolicy?.TermMonths,
        };

        // The ids are the agreement's own, and the same each time the type is applied: the form is filled from the type when
        // it opens and again when it is posted, and finds its entitlements by them.
        agreement.Entitlements = [.. (type.Entitlements ?? []).Select((entitlement, position) =>
        {
            var copy = JsonSerializer.Deserialize<AgreementEntitlement>(JsonSerializer.Serialize(entitlement, _copyOptions), _copyOptions);
            copy.Id = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{type.ItemId}:{entitlement.Id ?? position.ToString(CultureInfo.InvariantCulture)}")))[..12];
            copy.Purchases = [];

            return copy;
        })];
        agreement.CoverageRules = JsonSerializer.Deserialize<List<CoverageRule>>(JsonSerializer.Serialize(type.CoverageRules ?? [], _copyOptions), _copyOptions);
        agreement.Additions = [.. JsonSerializer.Deserialize<List<AgreementAddition>>(JsonSerializer.Serialize(type.Additions ?? [], _copyOptions), _copyOptions).Select(addition =>
        {
            addition.Id = Guid.NewGuid().ToString("n")[..12];

            return addition;
        })];
    }
}
