using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Rates.Workflows;

/// <summary>
/// Starts when a work role is added, changed or removed.
/// </summary>
public sealed class WorkRoleChangedEvent : RatesEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="WorkRoleChangedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public WorkRoleChangedEvent(IStringLocalizer<WorkRoleChangedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => nameof(WorkRoleChangedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Work Role Changed"];
}
