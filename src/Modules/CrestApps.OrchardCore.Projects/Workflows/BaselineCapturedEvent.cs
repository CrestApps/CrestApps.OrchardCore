using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Projects.Workflows;

/// <summary>Starts when a baseline of a project is captured. Input: ProjectId, Number, Name, BaselineId, BaselineName.</summary>
public sealed class BaselineCapturedEvent(IStringLocalizer<BaselineCapturedEvent> stringLocalizer) : ProjectsEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(BaselineCapturedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Baseline Captured"];
}
