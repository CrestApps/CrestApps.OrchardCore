using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Tickets.Changes.Workflows;

/// <summary>
/// Starts whenever a change moves to another state.
/// </summary>
public sealed class ChangeStateChangedEvent : ChangeEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ChangeStateChangedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ChangeStateChangedEvent(IStringLocalizer<ChangeStateChangedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => TicketsCmdbConstants.Events.ChangeStateChanged;

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Change State Changed"];
}
