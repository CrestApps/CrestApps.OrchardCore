using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Rates.Workflows;

/// <summary>
/// Starts a workflow when a rate card is added, changed, activated, retired or removed.
/// </summary>
public sealed class RateCardChangedEvent : RatesEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RateCardChangedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RateCardChangedEvent(IStringLocalizer<RateCardChangedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => nameof(RateCardChangedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Rate Card Changed"];
}
