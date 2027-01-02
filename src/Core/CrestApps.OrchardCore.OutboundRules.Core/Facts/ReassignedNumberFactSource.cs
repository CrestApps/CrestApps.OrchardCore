using CrestApps.OrchardCore.Consent.Grants;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Data.Parameters;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Models;

namespace CrestApps.OrchardCore.OutboundRules.Core.Facts;

/// <summary>
/// Says whether the number went to somebody else since the person agreed. An answer on record, of a database or an
/// imported file, is used while it is fresh enough; then the database is asked again.
/// </summary>
public sealed class ReassignedNumberFactSource : IOutboundFactSource
{
    private const int DefaultAnswerDays = 30;

    private readonly IReassignedNumberStore _store;
    private readonly IEnumerable<IReassignedNumberProvider> _providers;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReassignedNumberFactSource"/> class.
    /// </summary>
    /// <param name="store">The answers on record.</param>
    /// <param name="providers">The databases.</param>
    public ReassignedNumberFactSource(
        IReassignedNumberStore store,
        IEnumerable<IReassignedNumberProvider> providers)
    {
        _store = store;
        _providers = providers;
    }

    /// <inheritdoc/>
    public IReadOnlyCollection<string> Keys { get; } =
    [
        OutboundFactKeys.ReassignedNumber,
    ];

    /// <inheritdoc/>
    public async Task<IReadOnlyCollection<OutboundFact>> CollectAsync(OutboundFactContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var consents = await context.GetFactAsync(OutboundFactKeys.ConsentGrants, cancellationToken);

        if (consents.State == OutboundFactState.Unavailable)
        {
            return [OutboundFact.Unavailable(OutboundFactKeys.ReassignedNumber, "The consents couldn't be read.")];
        }

        if (FindConsentDay(context, consents.As<ConsentGrantsFact>()) is not { } since)
        {
            return [OutboundFact.Unknown(OutboundFactKeys.ReassignedNumber, "No consent on record says since when the number is the person's.")];
        }

        var number = context.Request.Destination;
        var answer = await _store.FindAsync(number.Value, since, cancellationToken);

        if (answer is not null && context.NowUtc - answer.AskedUtc <= TimeSpan.FromDays(GetMaximumAnswerDays(context)))
        {
            return [Create(answer)];
        }

        foreach (var provider in _providers)
        {
            if (!await provider.IsAvailableAsync(cancellationToken))
            {
                continue;
            }

            // An answer costs money, and a preview is of many numbers: it says what is known.
            if (context.IsPreview)
            {
                return [OutboundFact.Unknown(OutboundFactKeys.ReassignedNumber, "The database is asked when the contact is made.")];
            }

            var record = new ReassignedNumberRecord
            {
                Number = number.Value,
                Since = since,
                Answer = await provider.AskAsync(number, since, cancellationToken),
                AskedUtc = context.NowUtc,
            };

            await _store.SaveAsync(record, cancellationToken);

            return [Create(record, provider.GetType().Name)];
        }

        return [OutboundFact.Unknown(OutboundFactKeys.ReassignedNumber, "No database of reassigned numbers is set up.")];
    }

    private static OutboundFact Create(ReassignedNumberRecord record, string source = null)
        => OutboundFact.Known(OutboundFactKeys.ReassignedNumber, new ReassignedNumberFact
        {
            Answer = record.Answer,
            Since = record.Since,
            AskedUtc = record.AskedUtc,
        }, source);

    // The latest consent: the person confirmed the number then.
    private static DateOnly? FindConsentDay(OutboundFactContext context, ConsentGrantsFact consents)
    {
        var given = (consents?.Grants ?? [])
            .Where(grant => grant.RevokedUtc is null && string.Equals(grant.Channel, context.Request.Channel, StringComparison.OrdinalIgnoreCase) && grant.Kind != ConsentGrantKind.Implied)
            .Select(grant => (DateTime?)grant.GivenUtc)
            .Max();

        return given is null ? null : DateOnly.FromDateTime(given.Value);
    }

    private static int GetMaximumAnswerDays(OutboundFactContext context)
        => context.RuleSet.Definitions
            .Where(definition => definition.Family == OutboundRuleFamilies.ReassignedNumber)
            .Select(definition => definition.GetVersion(DateOnly.FromDateTime(context.NowUtc))?.GetParameters<ReassignedNumberParameters>().MaximumAnswerDays)
            .Min() ?? DefaultAnswerDays;
}
