using System.Collections;
using System.Reflection;
using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.DataPipelines.Models;
using OrchardCore.DataPipelines.Steps;

namespace CrestApps.OrchardCore.AI.Agent.DataPipelines;

/// <summary>
/// Lists the step types of the data pipeline designer's toolbox by category, with their input and output ports, as the
/// designer's step library does. Given a step type, it describes the settings a step of that type keeps under its
/// Properties, read from the settings type of the step type's <see cref="DataPipelineStepType{TStepType, TSettings}"/> base.
/// </summary>
public sealed class ListDataPipelineStepTypesTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listDataPipelineStepTypes";

    private static readonly DataPipelineStepCategory[] _categories =
    [
        DataPipelineStepCategory.Source,
        DataPipelineStepCategory.Transform,
        DataPipelineStepCategory.File,
        DataPipelineStepCategory.Destination,
    ];

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "stepType": {
          "type": "string",
          "description": "Optional. A step type's name: returns its settings, the fields a step of that type keeps under Properties, instead of the list."
        },
        "category": {
          "type": "string",
          "enum": [
            "Source",
            "Transform",
            "File",
            "Destination"
          ],
          "description": "Only list the step types of this category. Leave it out to list every step type."
        }
      },
      "required": [],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists the data pipeline step types available on this site by category (source, transform, file, destination), with their name, display name, description and input and output ports (records or files, required, accepts many). Give stepType to get the settings a step of that type takes, in the shape saveDataPipelineDraft writes under the step's Properties.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>()
    {
        ["Strict"] = false,
    };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, OrchardCorePermissions.ViewDataPipelines))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        if (arguments.GetFirstValueOrDefault<string>("stepType") is { Length: > 0 } stepTypeName)
        {
            return DescribeSettings(services, stepTypeName.Trim());
        }

        var categoryName = arguments.GetFirstValueOrDefault<string>("category");
        DataPipelineStepCategory? onlyCategory = null;

        if (!string.IsNullOrWhiteSpace(categoryName))
        {
            if (!Enum.TryParse<DataPipelineStepCategory>(categoryName, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
            {
                return $"There is no step category '{categoryName}'. Use Source, Transform, File or Destination.";
            }

            onlyCategory = parsed;
        }

        var descriptors = services.GetService<IOptions<DataPipelineStepTypeOptions>>()?.Value.StepTypes ?? [];
        var localizerFactory = services.GetRequiredService<IStringLocalizerFactory>();
        var categories = new List<object>();
        var total = 0;

        foreach (var category in _categories.Where(category => onlyCategory is null || category == onlyCategory))
        {
            var steps = new List<(string DisplayName, object Step)>();

            foreach (var descriptor in descriptors.Where(descriptor => descriptor.Category == category))
            {
                // The step types are registered as services under their own class, as the step type manager resolves them.
                if (services.GetService(descriptor.Type) is not IDataPipelineStepType stepType)
                {
                    continue;
                }

                var step = new DataPipelineStep { Type = descriptor.Name };
                var displayName = localizerFactory.Localize(descriptor.DisplayName)?.Value ?? descriptor.Name;

                steps.Add((displayName, new
                {
                    name = descriptor.Name,
                    displayName,
                    description = localizerFactory.Localize(descriptor.Description)?.Value,
                    inputs = stepType.GetInputs(step).Select(DescribePort).ToArray(),
                    outputs = stepType.GetOutputs(step).Select(DescribePort).ToArray(),
                }));
            }

            if (steps.Count == 0)
            {
                continue;
            }

            total += steps.Count;

            categories.Add(new
            {
                category = category.ToString(),
                stepTypes = steps
                    .OrderBy(entry => entry.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                    .Select(entry => entry.Step)
                    .ToArray(),
            });
        }

        return AgentToolResults.Json(new
        {
            categories,
            total,
            note = "A step's settings are kept under its Properties: give stepType to get the settings of one step type. Media, email, content items, FTP and SFTP steps are listed only when those features are enabled.",
        });
    }

    private static string DescribeSettings(IServiceProvider services, string name)
    {
        var descriptor = (services.GetService<IOptions<DataPipelineStepTypeOptions>>()?.Value.StepTypes ?? [])
            .FirstOrDefault(candidate => string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase));

        if (descriptor is null)
        {
            return $"There is no step type '{name}'. listDataPipelineStepTypes lists them.";
        }

        var settingsType = FindSettingsType(descriptor.Type);

        return AgentToolResults.Json(new
        {
            stepType = descriptor.Name,
            settingsName = settingsType?.Name,
            settings = settingsType is null ? [] : DescribeProperties(settingsType, depth: 0),
            example = settingsType is null
                ? null
                : new { StepId = "step1", Type = descriptor.Name, Title = (string)null, X = 0, Y = 0, Properties = new Dictionary<string, object> { [settingsType.Name] = new { } } },
            note = "A step keeps its settings under Properties, keyed by the settings name. Passwords and keys (settings named Protected...) are typed on the pipeline's designer page, never in the chat.",
        });
    }

    // A step type with settings derives from DataPipelineStepType<TStepType, TSettings>, which reads and writes them under
    // the step's Properties, keyed by the settings type's name. A step type without settings derives from
    // DataPipelineStepType<TStepType> only.
    private static Type FindSettingsType(Type stepType)
    {
        for (var type = stepType; type is not null && type != typeof(object); type = type.BaseType)
        {
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(DataPipelineStepType<,>))
            {
                return type.GetGenericArguments()[1];
            }
        }

        return null;
    }

    private static object[] DescribeProperties(Type type, int depth)
        => [.. type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.CanRead && property.CanWrite && !DataPipelineToolSupport.IsSecret(property.Name))
            .Select(property => DescribeProperty(property.Name, property.PropertyType, depth))];

    private static object DescribeProperty(string name, Type type, int depth)
    {
        var nullable = Nullable.GetUnderlyingType(type);
        type = nullable ?? type;

        if (type.IsEnum)
        {
            return new { name, type = "string", values = Enum.GetNames(type) };
        }

        if (type == typeof(string))
        {
            return new { name, type = "string" };
        }

        if (type == typeof(bool))
        {
            return new { name, type = "boolean" };
        }

        if (type.IsPrimitive || type == typeof(decimal))
        {
            return new { name, type = "number" };
        }

        if (type == typeof(DateTime) || type == typeof(DateTimeOffset))
        {
            return new { name, type = "string", format = "date-time" };
        }

        var item = type.IsArray
            ? type.GetElementType()
            : type.IsGenericType && typeof(IEnumerable).IsAssignableFrom(type) && type.GetGenericArguments().Length == 1 ? type.GetGenericArguments()[0] : null;

        if (item is not null)
        {
            return new { name, type = "array", items = DescribeProperty("item", item, depth + 1) };
        }

        if (type.IsGenericType && type.GetGenericArguments().Length == 2)
        {
            return new { name, type = "object", keys = "string", values = DescribeProperty("value", type.GetGenericArguments()[1], depth + 1) };
        }

        return depth < 3
            ? new { name, type = "object", properties = DescribeProperties(type, depth + 1) }
            : new { name, type = "object" };
    }

    private static object DescribePort(DataPipelinePort port)
    {
        return new
        {
            name = port.Name,
            displayName = port.DisplayName,
            kind = port.Kind.ToString(),
            isRequired = port.IsRequired,
            allowsMany = port.AllowsMany,
        };
    }
}
