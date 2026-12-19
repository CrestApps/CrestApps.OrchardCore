using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Handlers;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Rates.Core.Services;

/// <summary>
/// Stamps rate cards and checks them for the editor and recipes alike: a name, a currency, a known scope with its
/// record, dates in order, amounts of zero or more, lines that name a known role or stage (a multiplier a stage), one
/// line per role and stage, and an active card that overlaps no other active card of its scope and currency.
/// </summary>
internal sealed class RateCardHandler : AuditedCatalogEntryHandlerBase<RateCard>
{
    private readonly RateCardStore _store;
    private readonly IWorkRoleManager _workRoles;
    private readonly ITimeStageManager _stages;
    private readonly RateScopeOptions _scopes;

    internal readonly IStringLocalizer S;

    public RateCardHandler(
        RateCardStore store,
        IWorkRoleManager workRoles,
        ITimeStageManager stages,
        IOptions<RateScopeOptions> scopes,
        IHttpContextAccessor httpContextAccessor,
        IClock clock,
        IStringLocalizer<RateCardHandler> stringLocalizer)
        : base(httpContextAccessor, clock)
    {
        _store = store;
        _workRoles = workRoles;
        _stages = stages;
        _scopes = scopes.Value;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override async Task InitializedAsync(InitializedContext<RateCard> context, CancellationToken cancellationToken = default)
    {
        await base.InitializedAsync(context, cancellationToken);

        if (context.Model.EffectiveFrom == default)
        {
            context.Model.EffectiveFrom = DateOnly.FromDateTime(Clock.UtcNow);
        }

        Normalize(context.Model);
    }

    /// <inheritdoc/>
    public override async Task UpdatingAsync(UpdatingContext<RateCard> context, CancellationToken cancellationToken = default)
    {
        await base.UpdatingAsync(context, cancellationToken);
        Normalize(context.Model);
    }

    /// <inheritdoc/>
    public override async Task ValidatingAsync(ValidatingContext<RateCard> context, CancellationToken cancellationToken = default)
    {
        var card = context.Model;

        Normalize(card);

        if (string.IsNullOrEmpty(card.Name))
        {
            context.Result.Fail(new ValidationResult(S["Enter a name."], [nameof(RateCard.Name)]));
        }

        if (card.Currency is not { Length: 3 } || !card.Currency.All(char.IsAsciiLetterUpper))
        {
            context.Result.Fail(new ValidationResult(S["Enter the three-letter code of the currency, such as USD."], [nameof(RateCard.Currency)]));
        }

        if (!IsDefault(card.ScopeKind))
        {
            if (!_scopes.Scopes.ContainsKey(card.ScopeKind))
            {
                context.Result.Fail(new ValidationResult(S["The scope {0} isn't available. Turn on the feature that adds it, or choose another scope.", card.ScopeKind], [nameof(RateCard.ScopeKind)]));
            }
            else if (card.Scope.IsEmpty)
            {
                context.Result.Fail(new ValidationResult(S["Choose what the card applies to."], [nameof(RateCard.Scope)]));
            }
        }

        if (card.EffectiveTo is { } to && to < card.EffectiveFrom)
        {
            context.Result.Fail(new ValidationResult(S["The last day can't be before the first day."], [nameof(RateCard.EffectiveTo)]));
        }

        if (card.DefaultRate is < 0)
        {
            context.Result.Fail(new ValidationResult(S["The default rate can't be below zero."], [nameof(RateCard.DefaultRate)]));
        }

        await ValidateLinesAsync(card, context, cancellationToken);

        if (card.Status == RateCardStatus.Active
            && context.Result.Succeeded
            && await _store.ListOverlappingAsync(card, cancellationToken) is [var other, ..])
        {
            context.Result.Fail(new ValidationResult(
                S["The active card {0} has the same scope and currency and overlaps these dates. Retire it, or change the dates of one of them.", other.Name],
                [nameof(RateCard.EffectiveFrom)]));
        }
    }

    private async Task ValidateLinesAsync(RateCard card, ValidatingContext<RateCard> context, CancellationToken cancellationToken)
    {
        var seen = new HashSet<(string, string)>();
        var knownRoles = new Dictionary<string, bool>(StringComparer.Ordinal);
        var knownStages = new Dictionary<string, bool>(StringComparer.Ordinal);

        foreach (var line in card.Lines)
        {
            if (line.WorkRoleId is null && line.TimeStageId is null)
            {
                context.Result.Fail(new ValidationResult(S["Each line needs a work role, a stage or both. Use the default rate for any work."], [nameof(RateCard.Lines)]));

                continue;
            }

            if (line.Kind == RateLineKind.Multiplier && line.TimeStageId is null)
            {
                context.Result.Fail(new ValidationResult(S["A multiplier multiplies a role's rate for a stage, so it needs a stage."], [nameof(RateCard.Lines)]));
            }

            if (line.Value < 0)
            {
                context.Result.Fail(new ValidationResult(S["Rates and multipliers can't be below zero."], [nameof(RateCard.Lines)]));
            }

            if (!seen.Add((line.WorkRoleId, line.TimeStageId)))
            {
                context.Result.Fail(new ValidationResult(S["Two lines have the same work role and stage. Keep one."], [nameof(RateCard.Lines)]));
            }

            if (line.WorkRoleId is { } roleId && !await IsKnownAsync(knownRoles, roleId, async id => await _workRoles.FindByIdAsync(id, cancellationToken) is not null))
            {
                context.Result.Fail(new ValidationResult(S["A line has the work role {0}, which doesn't exist.", roleId], [nameof(RateCard.Lines)]));
            }

            if (line.TimeStageId is { } stageId && !await IsKnownAsync(knownStages, stageId, async id => await _stages.FindByIdAsync(id, cancellationToken) is not null))
            {
                context.Result.Fail(new ValidationResult(S["A line has the stage {0}, which doesn't exist in the time tracker.", stageId], [nameof(RateCard.Lines)]));
            }
        }
    }

    private static async Task<bool> IsKnownAsync(Dictionary<string, bool> known, string id, Func<string, Task<bool>> findAsync)
    {
        if (!known.TryGetValue(id, out var exists))
        {
            exists = await findAsync(id);
            known[id] = exists;
        }

        return exists;
    }

    private static bool IsDefault(string scopeKind)
        => string.Equals(scopeKind, RatesConstants.ScopeKinds.Default, StringComparison.OrdinalIgnoreCase);

    private static void Normalize(RateCard card)
    {
        card.Name = card.Name?.Trim();
        card.Description = string.IsNullOrWhiteSpace(card.Description) ? null : card.Description.Trim();
        card.Currency = string.IsNullOrWhiteSpace(card.Currency) ? null : card.Currency.Trim().ToUpperInvariant();
        card.ScopeKind = string.IsNullOrWhiteSpace(card.ScopeKind) ? RatesConstants.ScopeKinds.Default : card.ScopeKind.Trim();

        if (IsDefault(card.ScopeKind))
        {
            card.ScopeKind = RatesConstants.ScopeKinds.Default;
            card.Scope = default;
        }

        card.Lines ??= [];

        foreach (var line in card.Lines)
        {
            line.WorkRoleId = string.IsNullOrWhiteSpace(line.WorkRoleId) ? null : line.WorkRoleId.Trim();
            line.TimeStageId = string.IsNullOrWhiteSpace(line.TimeStageId) ? null : line.TimeStageId.Trim();
        }
    }
}
