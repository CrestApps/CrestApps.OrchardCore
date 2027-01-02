using CrestApps.OrchardCore.Consent.Core.Services;
using CrestApps.OrchardCore.Consent.Grants;
using CrestApps.OrchardCore.OutboundRules.Facts;

namespace CrestApps.OrchardCore.OutboundRules.Core.Facts;

/// <summary>
/// Gives the consents on record for the number. A consent is for a number, so one the person gave for another number
/// isn't among them, and one whose wording was changed after it was recorded proves nothing and is left out.
/// </summary>
public sealed class ConsentGrantsFactSource : IOutboundFactSource
{
    private readonly IConsentGrantService _grants;

    /// <summary>
    /// Initializes a new instance of the <see cref="ConsentGrantsFactSource"/> class.
    /// </summary>
    /// <param name="grants">The consent records.</param>
    public ConsentGrantsFactSource(IConsentGrantService grants)
    {
        _grants = grants;
    }

    /// <inheritdoc/>
    public IReadOnlyCollection<string> Keys { get; } =
    [
        OutboundFactKeys.ConsentGrants,
    ];

    /// <inheritdoc/>
    public async Task<IReadOnlyCollection<OutboundFact>> CollectAsync(OutboundFactContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var grants = await _grants.FindAsync(context.Request.Destination.Value, cancellationToken);

        return
        [
            OutboundFact.Known(OutboundFactKeys.ConsentGrants, new ConsentGrantsFact
            {
                Grants = [.. grants.Where(ConsentWording.IsIntact).Select(grant => new ConsentGrantFact
                {
                    GrantId = grant.ItemId,
                    Kind = grant.Kind,
                    Basis = grant.Basis,
                    Channel = grant.Channel,
                    Purposes = grant.Purposes,
                    Technologies = grant.Technologies,
                    Seller = grant.Seller,
                    GivenUtc = grant.GivenUtc,
                    EndsUtc = grant.EndsUtc,
                    RevokedUtc = grant.RevokedUtc,
                })],
            }),
        ];
    }
}
