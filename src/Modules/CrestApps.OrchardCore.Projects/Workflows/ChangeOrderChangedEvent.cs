using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Projects.Workflows;

/// <summary>Starts when a change order is added, changed, moves on its life cycle or is removed. Input: ProjectId, ChangeOrderId, Number, Title, Status, Change.</summary>
public sealed class ChangeOrderChangedEvent(IStringLocalizer<ChangeOrderChangedEvent> stringLocalizer) : ProjectsEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ChangeOrderChangedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Change Order Changed"];
}
