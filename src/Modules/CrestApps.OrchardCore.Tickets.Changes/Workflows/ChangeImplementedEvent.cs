using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Tickets.Changes.Workflows;

/// <summary>
/// Starts when a change is implemented.
/// </summary>
public sealed class ChangeImplementedEvent : ChangeEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ChangeImplementedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ChangeImplementedEvent(IStringLocalizer<ChangeImplementedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => TicketsCmdbConstants.Events.ChangeImplemented;

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Change Implemented"];
}
