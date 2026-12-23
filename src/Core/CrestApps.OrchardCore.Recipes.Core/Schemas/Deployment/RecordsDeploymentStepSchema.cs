using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;

/// <summary>
/// Describes a deployment step that exports stored records or settings and has no other options than which records it
/// exports.
/// </summary>
public sealed class RecordsDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    private readonly string _displayText;
    private readonly string _description;
    private readonly string _selectionProperty;

    /// <summary>
    /// Initializes a new instance of the <see cref="RecordsDeploymentStepSchema"/> class.
    /// </summary>
    /// <param name="stepType">The deployment step's CLR type name.</param>
    /// <param name="displayText">The step's name.</param>
    /// <param name="description">What the step exports.</param>
    /// <param name="selectionProperty">The member that lists the records to export, or <see langword="null"/> when the step exports everything.</param>
    public RecordsDeploymentStepSchema(string stepType, string displayText, string description, string selectionProperty)
    {
        ArgumentException.ThrowIfNullOrEmpty(stepType);

        StepType = stepType;
        _displayText = displayText;
        _description = description;
        _selectionProperty = selectionProperty;
    }

    /// <inheritdoc/>
    public override string StepType { get; }

    /// <inheritdoc/>
    protected override string DisplayText => _displayText;

    /// <inheritdoc/>
    protected override string Description => _description;

    /// <inheritdoc/>
    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => _selectionProperty is null
            ? []
            :
            [
                ("IncludeAll", DeploymentSchemaBuilders.Boolean("Whether every record is exported. When false, only the ones listed are.")),
                (_selectionProperty, DeploymentSchemaBuilders.StringArray(_selectionProperty.EndsWith("Names", StringComparison.Ordinal)
                    ? "The names of the records to export when IncludeAll is false."
                    : "The ids of the records to export when IncludeAll is false.")),
            ];
}
