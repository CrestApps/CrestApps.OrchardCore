using CrestApps.OrchardCore.DataConnectors.Recipes;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.DataConnectors.Deployments;

/// <summary>
/// Represents a deployment step that exports data connections, without their secrets.
/// </summary>
public sealed class DataConnectionDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<DataConnectionDeploymentStep>("Data");
    private static readonly LocalizationSource _title = LocalizationSource.Create<DataConnectionDeploymentStep>("Data connections");

    /// <inheritdoc />
    public static string Name => DataConnectionStep.StepKey;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;

    /// <summary>
    /// Gets or sets a value indicating whether every connection is exported.
    /// </summary>
    public bool IncludeAll { get; set; } = true;

    /// <summary>
    /// Gets or sets the identifiers of the connections exported when <see cref="IncludeAll"/> is off.
    /// </summary>
    public string[] ItemIds { get; set; } = [];
}

/// <summary>
/// Represents a deployment step that exports connected data sets, without the rows they imported.
/// </summary>
public sealed class ConnectedDataSetDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<ConnectedDataSetDeploymentStep>("Data");
    private static readonly LocalizationSource _title = LocalizationSource.Create<ConnectedDataSetDeploymentStep>("Connected data sets");

    /// <inheritdoc />
    public static string Name => ConnectedDataSetStep.StepKey;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;

    /// <summary>
    /// Gets or sets a value indicating whether every data set is exported.
    /// </summary>
    public bool IncludeAll { get; set; } = true;

    /// <summary>
    /// Gets or sets the identifiers of the data sets exported when <see cref="IncludeAll"/> is off.
    /// </summary>
    public string[] ItemIds { get; set; } = [];
}
