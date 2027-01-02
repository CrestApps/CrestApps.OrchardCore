using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Tickets.Changes.Workflows;

/// <summary>
/// Starts when a CAB stage rejected a change.
/// </summary>
public sealed class ChangeRejectedEvent : ChangeEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ChangeRejectedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ChangeRejectedEvent(IStringLocalizer<ChangeRejectedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => TicketsCmdbConstants.Events.ChangeRejected;

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Change Rejected"];
}
