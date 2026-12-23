using System.Text.Json.Serialization;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Theming.Deployments;

/// <summary>
/// Exports the color schemes of the site's theme.
/// </summary>
public sealed class ThemeSchemesDeploymentStep : DeploymentStep
{
    /// <summary>
    /// The name of the step, and of the recipe step that imports it.
    /// </summary>
    public const string StepName = "ThemeSchemes";

    /// <summary>
    /// The name of the member of the recipe step that holds the schemes.
    /// </summary>
    public const string EntriesName = "Schemes";

    private static readonly LocalizationSource _category = LocalizationSource.Create<ThemeSchemesDeploymentStep>("Design");
    private static readonly LocalizationSource _title = LocalizationSource.Create<ThemeSchemesDeploymentStep>("Color schemes of the site theme");

    /// <inheritdoc />
    public override string Name => StepName;

    /// <inheritdoc />
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc />
    [JsonIgnore]
    public override LocalizationSource Title => _title;
}
