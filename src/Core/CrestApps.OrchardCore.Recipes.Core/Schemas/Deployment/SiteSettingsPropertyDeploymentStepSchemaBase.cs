using System.Text.RegularExpressions;
using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;

/// <summary>
/// Describes the payload of the Orchard Core deployment steps that export one settings object of the site,
/// <c>SiteSettingsPropertyDeploymentStep&lt;TModel&gt;</c>.
/// </summary>
public abstract partial class SiteSettingsPropertyDeploymentStepSchemaBase : DeploymentStepSchemaDefinitionBase
{
    /// <summary>
    /// Gets the name of the exported settings object, for example <c>AdminSettings</c>.
    /// </summary>
    protected abstract string SettingsName { get; }

    /// <inheritdoc />
    public override string StepType => $"{SettingsName}_SiteSettingsPropertyDeploymentStep";

    /// <inheritdoc />
    protected override string DisplayText
    {
        get
        {
            var words = WordBoundary().Split(SettingsName);

            return string.Join(' ', words.Select((word, index) => index == 0 || word.All(char.IsUpper) ? word : word.ToLowerInvariant()));
        }
    }

    /// <inheritdoc />
    protected override string Description => $"Exports the '{SettingsName}' object of the site settings as a 'Settings' recipe step.";

    /// <inheritdoc />
    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];

    [GeneratedRegex("(?<=[a-z])(?=[A-Z])")]
    private static partial Regex WordBoundary();
}
