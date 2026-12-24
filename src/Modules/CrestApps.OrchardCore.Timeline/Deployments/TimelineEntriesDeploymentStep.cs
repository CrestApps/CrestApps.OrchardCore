using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Timeline.Deployments;

/// <summary>
/// Exports the timeline entries of some kinds of records.
/// </summary>
public sealed class TimelineEntriesDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<TimelineEntriesDeploymentStep>("Content");
    private static readonly LocalizationSource _title = LocalizationSource.Create<TimelineEntriesDeploymentStep>("Timeline entries");

    /// <inheritdoc />
    public static string Name => TimelineConstants.RecipeStepName;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;

    /// <summary>
    /// Gets or sets the record kinds whose entries are exported, comma-separated, such as <c>WorkOrder,Order</c>.
    /// </summary>
    public string SubjectKinds { get; set; }
}
