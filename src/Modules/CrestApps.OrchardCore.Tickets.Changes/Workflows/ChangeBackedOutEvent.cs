using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Tickets.Changes.Workflows;

/// <summary>
/// Starts when a change failed and was backed out.
/// </summary>
public sealed class ChangeBackedOutEvent : ChangeEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ChangeBackedOutEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ChangeBackedOutEvent(IStringLocalizer<ChangeBackedOutEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => TicketsCmdbConstants.Events.ChangeBackedOut;

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Change Backed Out"];
}
