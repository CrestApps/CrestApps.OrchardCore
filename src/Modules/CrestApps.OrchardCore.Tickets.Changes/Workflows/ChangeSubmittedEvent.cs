using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Tickets.Changes.Workflows;

/// <summary>
/// Starts when a change is submitted.
/// </summary>
public sealed class ChangeSubmittedEvent : ChangeEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ChangeSubmittedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ChangeSubmittedEvent(IStringLocalizer<ChangeSubmittedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => TicketsCmdbConstants.Events.ChangeSubmitted;

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Change Submitted"];
}
