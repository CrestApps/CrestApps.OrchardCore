using CrestApps.Core.Services;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.StateMachines;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Rates.Core.Services;

/// <summary>
/// Manages rate cards: activates, retires, copies and deletes them by the card's life cycle (Draft, Active, Retired).
/// </summary>
public sealed class RateCardManager : CatalogManager<RateCard>, IRateCardManager
{
    /// <summary>
    /// The moves a card's status may make: a draft becomes active, an active card is retired.
    /// </summary>
    public static readonly TransitionTable<RateCardStatus> Transitions = new(new Dictionary<RateCardStatus, RateCardStatus[]>
    {
        [RateCardStatus.Draft] = [RateCardStatus.Active],
        [RateCardStatus.Active] = [RateCardStatus.Retired],
        [RateCardStatus.Retired] = [],
    });

    private readonly RateCardStore _store;
    private readonly IEnumerable<IRateUsage> _usages;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="RateCardManager"/> class.
    /// </summary>
    public RateCardManager(
        RateCardStore store,
        IEnumerable<CrestApps.Core.Services.ICatalogEntryHandler<RateCard>> handlers,
        IEnumerable<IRateUsage> usages,
        IStringLocalizer<RateCardManager> stringLocalizer,
        ILogger<CatalogManager<RateCard>> logger)
        : base(store, handlers, logger)
    {
        _store = store;
        _usages = usages;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> ActivateAsync(RateCard card, CancellationToken cancellationToken = default)
        => await MoveAsync(card, RateCardStatus.Active, cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> RetireAsync(RateCard card, CancellationToken cancellationToken = default)
        => await MoveAsync(card, RateCardStatus.Retired, cancellationToken);

    /// <inheritdoc/>
    public async Task<RateCard> CopyAsync(RateCard card, string name, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(card);

        var copy = await NewAsync(cancellationToken: cancellationToken);

        copy.Name = string.IsNullOrWhiteSpace(name) ? card.Name : name.Trim();
        copy.Description = card.Description;
        copy.Currency = card.Currency;
        copy.ScopeKind = card.ScopeKind;
        copy.Scope = card.Scope;
        copy.EffectiveFrom = card.EffectiveFrom;
        copy.EffectiveTo = card.EffectiveTo;
        copy.DefaultRate = card.DefaultRate;
        copy.Status = RateCardStatus.Draft;
        copy.Lines = card.Lines.Select(line => new RateLine
        {
            WorkRoleId = line.WorkRoleId,
            TimeStageId = line.TimeStageId,
            Kind = line.Kind,
            Value = line.Value,
        }).ToList();

        await CreateAsync(copy, cancellationToken);

        return copy;
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<string>> GetUsagesAsync(RateCard card, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(card);

        return RateUsages.GetAsync(_usages, new RecordRef(RatesConstants.RecordKinds.RateCard, card.ItemId), cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> TryDeleteAsync(RateCard card, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(card);

        if (card.Status == RateCardStatus.Active)
        {
            return [S["An active card can't be deleted: retire it instead."]];
        }

        var uses = await GetUsagesAsync(card, cancellationToken);

        if (uses.Count == 0)
        {
            await DeleteAsync(card, cancellationToken);
        }

        return uses;
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<RateCard>> ListInForceAsync(IEnumerable<(string ScopeKind, RecordRef Scope)> scopes, DateOnly date, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scopes);

        return _store.ListInForceAsync(scopes.Select(scope => RateCardScopes.Key(scope.ScopeKind, scope.Scope)).Distinct(StringComparer.Ordinal).ToArray(), date, cancellationToken);
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<RateCard>> ListByScopeAsync(string scopeKind, RecordRef scope, CancellationToken cancellationToken = default)
        => _store.ListByScopeAsync(RateCardScopes.Key(scopeKind, scope), cancellationToken);

    private async Task<IReadOnlyList<string>> MoveAsync(RateCard card, RateCardStatus status, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(card);

        if (!Transitions.CanMove(card.Status, status))
        {
            return [status == RateCardStatus.Active
                ? S["Only a draft card can be activated. Copy a retired card to use its rates again."]
                : S["Only an active card can be retired."]];
        }

        var previous = card.Status;

        card.Status = status;

        var validation = await ValidateAsync(card, cancellationToken);

        if (!validation.Succeeded)
        {
            card.Status = previous;

            return validation.Errors.Select(error => error.ErrorMessage).ToList();
        }

        await UpdateAsync(card, cancellationToken: cancellationToken);

        return [];
    }
}
