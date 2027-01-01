using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Recipes;
using CrestApps.OrchardCore.Taxation.Services;
using Json.Schema;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Taxation.Deployments;

/// <summary>
/// Exports every withholding certificate.
/// </summary>
public sealed class IncomeTaxCertificateDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<IncomeTaxCertificateDeploymentStep>("Taxation");
    private static readonly LocalizationSource _title = LocalizationSource.Create<IncomeTaxCertificateDeploymentStep>("Withholding certificates");

    /// <inheritdoc />
    public static string Name => TaxationConstants.IncomeTaxCertificateRecipeStepName;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}

internal sealed class IncomeTaxCertificateDeploymentSource : CatalogDeploymentSource<IncomeTaxCertificateDeploymentStep, IncomeTaxCertificate>
{
    public IncomeTaxCertificateDeploymentSource(IIncomeTaxCertificateManager manager)
        : base(IncomeTaxCertificateRecipeStep.EntriesName, manager)
    {
    }

    protected override IEnumerable<IncomeTaxCertificate> Order(IEnumerable<IncomeTaxCertificate> entries)
        => entries.OrderBy(entry => entry.Jurisdiction, StringComparer.Ordinal).ThenBy(entry => entry.EffectiveFrom);
}

internal sealed class IncomeTaxCertificateDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(IncomeTaxCertificateDeploymentStep);

    protected override string DisplayText => "Withholding certificates";

    protected override string Description => "Exports every withholding certificate, with its lines.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
