using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Resources.Workflows;

/// <summary>
/// Starts when a person removes the link between two records.
/// </summary>
public sealed class RecordLinkRemovedEvent : RecordLinkEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RecordLinkRemovedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RecordLinkRemovedEvent(IStringLocalizer<RecordLinkRemovedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override string Name => nameof(RecordLinkRemovedEvent);

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Record Link Removed"];
}
