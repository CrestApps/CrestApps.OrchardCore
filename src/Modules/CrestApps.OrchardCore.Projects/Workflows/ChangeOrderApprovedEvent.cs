using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Projects.Workflows;

/// <summary>Starts when a change order is approved and added to its project's budget. Input: ProjectId, ChangeOrderId, Number, Title, DecidedBy.</summary>
public sealed class ChangeOrderApprovedEvent(IStringLocalizer<ChangeOrderApprovedEvent> stringLocalizer) : ProjectsEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ChangeOrderApprovedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Change Order Approved"];
}
