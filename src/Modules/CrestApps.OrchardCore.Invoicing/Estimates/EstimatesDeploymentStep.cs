using CrestApps.OrchardCore.Reports.DataSources;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DataSources;
using OrchardCore.Deployment;
using OrchardCore.Localization;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Estimates;

/// <summary>
/// Exports every estimate.
/// </summary>
public sealed class EstimatesDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    public const string StepName = "Estimates";

    public const string EntriesName = "Estimates";

    private static readonly LocalizationSource _category = LocalizationSource.Create<EstimatesDeploymentStep>("Commerce");
    private static readonly LocalizationSource _title = LocalizationSource.Create<EstimatesDeploymentStep>("Estimates");

    public static string Name => StepName;

    public static LocalizationSource Category => _category;

    public static LocalizationSource Title => _title;
}
