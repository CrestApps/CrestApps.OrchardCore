using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Resources.Workflows;

/// <summary>
/// Starts when a person links two records.
/// </summary>
public sealed class RecordLinkCreatedEvent : RecordLinkEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RecordLinkCreatedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RecordLinkCreatedEvent(IStringLocalizer<RecordLinkCreatedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override string Name => nameof(RecordLinkCreatedEvent);

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Record Link Created"];
}
