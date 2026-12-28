using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.Recipes.Core.Services;
using CrestApps.OrchardCore.Tests.Architecture;
using Json.Schema;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.Recipes.Services;
using OrchardCore.Workflows.Activities;

namespace CrestApps.OrchardCore.Tests.Core.Schemas;

/// <summary>
/// Guards that the recipe schemas describe Orchard Core as the referenced packages ship it: an Orchard Core update that
/// adds a site settings class, a recipe step, a deployment step, a workflow activity, a content part or a content field,
/// or that adds, renames or removes one of their members, fails here until its schema is updated.
/// </summary>
/// <remarks>
/// The test project references the Orchard Core CMS packages for their assemblies only, so every module and theme is next
/// to the tests without being a dependency of the code they test.
/// </remarks>
public sealed class OrchardCoreSchemaCoverageTests
{
    // Settings that no display driver edits, so they are listed here.
    private static readonly string[] _settingsWithoutDriver =
    [
        "AuditTrailUserEventSettings",
        "CorsSettings",
        "MediaTokenSettings",
        "OpenIdSecretSettings",
        "OpenIdServerSettings",
        "OpenIdValidationSettings",
    ];

    // The 'Translations' step is not a named handler: it reads two steps.
    private static readonly string[] _stepsOfUnnamedHandlers = ["Translations", "DynamicDataTranslations"];

    // The models that don't have the name of their handler.
    private static readonly Dictionary<string, string> _modelsOfRecipeSteps = new(StringComparer.Ordinal)
    {
        ["FacebookSettingsStep"] = "FacebookCoreSettingsStepModel",
        ["GitHubAuthenticationSettingsStep"] = "GitHubLoginSettingsStepModel",

        // "LayerStepModel" is one of its layers.
        ["LayerStep"] = "LayersStepModel",
    };

    private static readonly Type[] _stepsOfShippedRecipes =
    [
        typeof(CommandRecipeStep),
        typeof(ContentDefinitionRecipeStep),
        typeof(ContentRecipeStep),
        typeof(CreateOrUpdateIndexProfileRecipeStep),
        typeof(FeatureRecipeStep),
        typeof(MediaProfilesRecipeStep),
        typeof(MediaRecipeStep),
        typeof(RecipesRecipeStep),
        typeof(ReplaceContentDefinitionRecipeStep),
        typeof(RolesRecipeStep),
        typeof(SettingsRecipeStep),
        typeof(ThemesRecipeStep),
        typeof(UsersRecipeStep),
    ];

    // Members that a recipe can't set, or that are described although Orchard Core doesn't declare them.
    private static readonly Dictionary<string, string> _ignoredMembers = new(StringComparer.Ordinal)
    {
        ["SearchSettings.ProviderName"] = "Obsolete and no longer read.",
        ["EmailTask.Body"] = "Obsolete: TextBody and HtmlBody replace it.",
        ["EmailTask.IsHtmlBody"] = "Obsolete: BodyFormat replaces it.",
        ["HttpRequestFilterEvent.ActionName"] = "Stored in RouteValues.",
        ["HttpRequestFilterEvent.AreaName"] = "Stored in RouteValues.",
        ["HttpRequestFilterEvent.ControllerName"] = "Stored in RouteValues.",
        ["UpdateContentTask.ContentItemIdExpression"] = "Never read: the task and its editor use Content.",
        ["JoinTask.Branches"] = "A private property that is stored.",
        ["TimerEvent.StartedUtc"] = "A private property that is stored.",
        ["MediaField.Anchors"] = "Stored by an extension method.",
        ["TaxonomyField.TagNames"] = "Stored by an extension method.",
        ["BagPart.ContentItems"] = "Described with the contained content types.",
        ["FlowPart.Widgets"] = "Described with the contained content types.",
    };

    // The properties the schema of every activity describes.
    private static readonly string[] _sharedActivityProperties = ["ActivityMetadata", "OutputBindings", "ActivityRetryPolicy"];

    // Elements welded on content items or users, which are never attached to a content type.
    private static readonly string[] _elementsNeverAttached = ["FlowMetadata", "WidgetMetadata", "UserNotificationPreferencesPart"];

    private static readonly Lazy<Type[]> _orchardCoreTypes = new(LoadOrchardCoreTypes);

    [Fact]
    public async Task EverySiteSettingsType_HasASchemaWithItsMembers()
    {
        // Arrange
        var schemas = new Dictionary<string, JsonElement>(StringComparer.Ordinal);

        foreach (var definition in CreateDefinitions<ISiteSettingsSchemaDefinition>())
        {
            schemas[definition.Name] = GetJson(await definition.GetSchemaAsync(TestContext.Current.CancellationToken));
        }

        var settingsTypes = _orchardCoreTypes.Value
            .Select(type => GetGenericBaseArgument(type, typeof(SiteDisplayDriver<>)))
            .Concat(_orchardCoreTypes.Value.Where(type => _settingsWithoutDriver.Contains(type.Name)))
            .Where(type => type is not null && !type.IsGenericParameter)
            .Distinct()
            .ToArray();

        // Guards the scan itself.
        Assert.True(settingsTypes.Length > 50, $"Only {settingsTypes.Length} settings types were found.");

        // Act
        var failures = new List<string>();

        foreach (var type in settingsTypes)
        {
            if (!schemas.TryGetValue(type.Name, out var schema))
            {
                failures.Add($"{type.FullName} has no ISiteSettingsSchemaDefinition.");

                continue;
            }

            CompareMembers(type.Name, GetMembers(type), GetPropertyNames(schema), failures);
            CompareEnums(type, schema, failures);
        }

        // Assert
        AssertNone(failures);
    }

    [Fact]
    public void EveryRecipeStep_HasASchema()
    {
        // Arrange
        // The names must have the casing of the handlers, which deployment plans export: JSON schemas don't ignore it.
        var schemaNames = CreateDefinitions<IRecipeStep>()
            .Select(step => step.Name)
            .ToHashSet(StringComparer.Ordinal);

        var stepName = typeof(NamedRecipeStepHandler).GetField("StepName", BindingFlags.Instance | BindingFlags.NonPublic);

        var stepNames = FindImplementations(typeof(NamedRecipeStepHandler))
            .Select(type => (string)stepName.GetValue(Create(type)))
            .Concat(_stepsOfUnnamedHandlers)
            .ToArray();

        // Guards the scan itself, and the handlers that are not named ones.
        Assert.True(stepNames.Length > 50, $"Only {stepNames.Length} recipe steps were found.");
        Assert.Equal(
            ["TranslationsStep"],
            FindImplementations(typeof(IRecipeStepHandler)).Where(type => !type.IsSubclassOf(typeof(NamedRecipeStepHandler))).Select(type => type.Name));

        // Act
        var failures = stepNames
            .Where(name => !schemaNames.Contains(name))
            .Select(name => $"The recipe step '{name}' has no IRecipeStep schema.");

        // Assert
        AssertNone(failures);
    }

    [Fact]
    public async Task EveryRecipeStep_DescribesThePropertiesItsHandlerReads()
    {
        // Arrange
        var schemas = CreateDefinitions<IRecipeStep>().ToDictionary(step => step.Name, StringComparer.Ordinal);
        var stepName = typeof(NamedRecipeStepHandler).GetField("StepName", BindingFlags.Instance | BindingFlags.NonPublic);

        // A handler reads its step as a model, which has the name of the handler with a suffix.
        var models = _orchardCoreTypes.Value
            .Where(type => type.Name.EndsWith("StepModel", StringComparison.Ordinal))
            .ToLookup(type => type.Name, StringComparer.Ordinal);
        var failures = new List<string>();
        var compared = 0;

        // Act
        foreach (var handler in FindImplementations(typeof(NamedRecipeStepHandler)))
        {
            var modelName = _modelsOfRecipeSteps.GetValueOrDefault(handler.Name, $"{handler.Name}Model");
            var model = models[modelName].FirstOrDefault(type => type.Assembly == handler.Assembly);

            if (model is null)
            {
                continue;
            }

            var name = (string)stepName.GetValue(Create(handler));
            var schema = (await schemas[name].GetSchemaAsync(TestContext.Current.CancellationToken)).Root.Source;
            var described = GetPropertyNames(schema).ToArray();

            // A property is read whatever its casing.
            failures.AddRange(GetMembers(model)
                .Select(member => member.Name)
                .Except(described, StringComparer.OrdinalIgnoreCase)
                .Select(member => $"The schema of the '{name}' step doesn't describe '{member}'."));

            compared++;
        }

        // Assert
        // Guards the scan itself.
        Assert.True(compared > 20, $"Only {compared} recipe steps were compared.");
        AssertNone(failures);
    }

    [Theory]
    [InlineData(typeof(AzureADSettingsRecipeStep), "AzureADSettings", """{ "DisplayName": "Entra", "AppId": "id", "TenantId": "tenant", "CallbackPath": "/signin", "SaveTokens": true }""")]
    [InlineData(typeof(MicrosoftAccountSettingsRecipeStep), "MicrosoftAccountSettings", """{ "AppId": "id", "AppSecretSecretName": "Microsoft.AppSecret", "SaveTokens": true }""")]
    [InlineData(typeof(OpenIdServerSettingsRecipeStep), "OpenIdServerSettings", """{ "AccessTokenFormat": "JsonWebToken", "EnableTokenEndpoint": true }""")]
    [InlineData(typeof(OpenIdValidationSettingsRecipeStep), "OpenIdValidationSettings", """{ "Tenant": "Default" }""")]
    public async Task SettingsSteps_DescribeTheNestedObjectOfDeploymentPlans(Type stepType, string name, string settings)
    {
        // Arrange
        var schema = await ((IRecipeStep)Create(stepType)).GetSchemaAsync(TestContext.Current.CancellationToken);
        var nestedProperties = GetPropertyNames(schema.Root.Source.GetProperty("properties").GetProperty(name)).ToArray();

        using var values = JsonDocument.Parse(settings);
        using var nested = JsonDocument.Parse($$"""{ "name": "{{name}}", "{{name}}": {{settings}} }""");
        using var invalid = JsonDocument.Parse($$"""{ "name": "{{name}}", "{{name}}": "text" }""");

        // Act & Assert
        Assert.All(values.RootElement.EnumerateObject(), property => Assert.Contains(property.Name, nestedProperties));
        Assert.True(schema.Evaluate(nested.RootElement).IsValid);
        Assert.False(schema.Evaluate(invalid.RootElement).IsValid);
    }

    [Fact]
    public async Task ShippedRecipes_AreAcceptedByTheSchemasOfOrchardCoreSteps()
    {
        // Arrange
        var schemas = new Dictionary<string, JsonSchema>(StringComparer.OrdinalIgnoreCase);

        foreach (var type in _stepsOfShippedRecipes)
        {
            var step = (IRecipeStep)Create(type);
            schemas[step.Name] = await step.GetSchemaAsync(TestContext.Current.CancellationToken);
        }

        var root = Path.Combine(ProjectReferenceRulesTests.FindRepositoryRoot(), "src");
        var recipes = Directory.EnumerateFiles(root, "*.recipe.json", SearchOption.AllDirectories)
            .Where(path => !path.Split(Path.DirectorySeparatorChar).Any(folder => folder is "bin" or "obj" or "node_modules"));
        var failures = new List<string>();
        var evaluated = 0;

        // Act
        foreach (var path in recipes)
        {
            using var recipe = JsonDocument.Parse(
                await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken),
                new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });

            foreach (var step in recipe.RootElement.GetProperty("steps").EnumerateArray())
            {
                var name = step.GetProperty("name").GetString();

                if (!schemas.TryGetValue(name, out var schema))
                {
                    continue;
                }

                evaluated++;

                if (!schema.Evaluate(step).IsValid)
                {
                    failures.Add($"The schema of the '{name}' step refuses {Path.GetFileName(path)}.");
                }
            }
        }

        // Assert
        Assert.True(evaluated > 50, $"Only {evaluated} steps were evaluated.");
        AssertNone(failures);
    }

    [Fact]
    public async Task EveryDeploymentStep_HasASchemaWithItsMembers()
    {
        // Arrange
        var schemas = new Dictionary<string, DeploymentStepSchema>(StringComparer.Ordinal);

        foreach (var definition in CreateDefinitions<IDeploymentStepSchemaDefinition>())
        {
            schemas[definition.StepType] = await definition.GetStepSchemaAsync(
                new DeploymentStepSchemaContext { StepType = definition.StepType },
                TestContext.Current.CancellationToken);
        }

        var stepTypes = FindImplementations(typeof(DeploymentStep))
            .Where(type => type != typeof(UnknownDeploymentStep))
            .ToArray();

        // Guards the scan itself.
        Assert.True(stepTypes.Length > 50, $"Only {stepTypes.Length} deployment steps were found.");

        // Act
        var failures = new List<string>();

        foreach (var type in stepTypes)
        {
            if (!schemas.TryGetValue(type.Name, out var schema))
            {
                failures.Add($"{type.FullName} has no IDeploymentStepSchemaDefinition.");

                continue;
            }

            CompareMembers(
                type.Name,
                GetMembers(type).Where(member => member.DeclaringType != typeof(DeploymentStep)),
                schema.Properties.Select(property => property.Name),
                failures);
        }

        // Assert
        AssertNone(failures);
    }

    [Fact]
    public async Task EveryWorkflowActivity_HasASchemaWithItsMembers()
    {
        // Arrange
        var schemas = new Dictionary<string, WorkflowActivitySchema>(StringComparer.Ordinal);

        foreach (var definition in CreateDefinitions<IWorkflowActivitySchemaDefinition>())
        {
            schemas[definition.Name] = await definition.GetActivitySchemaAsync(
                CreateActivityContext(definition.Name),
                TestContext.Current.CancellationToken);
        }

        var shared = typeof(Activity).GetProperties().Select(property => property.Name).ToHashSet(StringComparer.Ordinal);
        var activityTypes = FindImplementations(typeof(IActivity))
            .Where(type => type.Name != "MissingActivity")
            .ToArray();

        // Guards the scan itself.
        Assert.True(activityTypes.Length > 60, $"Only {activityTypes.Length} workflow activities were found.");

        // Act
        var failures = new List<string>();

        foreach (var type in activityTypes)
        {
            var name = ((IActivity)RuntimeHelpers.GetUninitializedObject(type)).Name;

            if (!schemas.TryGetValue(name, out var schema))
            {
                failures.Add($"{type.FullName} has no IWorkflowActivitySchemaDefinition.");

                continue;
            }

            CompareMembers(
                name,
                GetMembers(type).Where(member => !shared.Contains(member.Name)),
                GetPropertyNames(GetJson(schema.Properties)).Except(_sharedActivityProperties),
                failures);
        }

        // Assert
        AssertNone(failures);
    }

    [Fact]
    public async Task EveryContentPartAndField_HasASchemaWithItsMembers()
    {
        // Arrange
        var definitions = CreateDefinitions<IContentSchemaDefinition>().ToLookup(definition => definition.Name, StringComparer.Ordinal);
        var shared = new[] { typeof(ContentPart), typeof(ContentField) }
            .SelectMany(type => type.GetProperties())
            .Select(property => property.Name)
            .ToHashSet(StringComparer.Ordinal);

        var elementTypes = FindImplementations(typeof(ContentPart))
            .Concat(FindImplementations(typeof(ContentField)))
            .Where(type => type != typeof(ContentPart) && type != typeof(ContentField))
            .Where(type => type.Namespace != "OrchardCore.DisplayManagement.Generated" && !_elementsNeverAttached.Contains(type.Name))
            .ToArray();

        // Guards the scan itself.
        Assert.True(elementTypes.Length > 55, $"Only {elementTypes.Length} content parts and fields were found.");

        // Act
        var failures = new List<string>();

        foreach (var type in elementTypes)
        {
            if (!definitions.Contains(type.Name))
            {
                failures.Add($"{type.FullName} has no IContentSchemaDefinition.");

                continue;
            }

            foreach (var definition in definitions[type.Name])
            {
                var schema = definition.Type == ContentDefinitionSchemaType.Part
                    ? await GetElementSchemaAsync(definition, "IContentPartSchemaDefinition", "GetPartSchemaAsync", CreatePartContext(type.Name))
                    : await GetElementSchemaAsync(definition, "IContentFieldSchemaDefinition", "GetFieldSchemaAsync", CreateFieldContext(type.Name));

                CompareMembers(
                    type.Name,
                    GetMembers(type).Where(member => !shared.Contains(member.Name)),
                    GetPropertyNames(GetJson(schema)),
                    failures);
            }
        }

        // Assert
        AssertNone(failures);
    }

    [Fact]
    public async Task EveryPartAndFieldSettingsType_IsDescribedWithItsMembers()
    {
        // Arrange
        var types = _orchardCoreTypes.Value
            .Where(type => type.IsPublic && type.Name.EndsWith("Settings", StringComparison.Ordinal))
            .ToLookup(type => type.Name, StringComparer.Ordinal);
        var failures = new List<string>();
        var compared = 0;

        // Act
        foreach (var definition in CreateDefinitions<IContentSchemaDefinition>())
        {
            var json = GetJson(await definition.GetSettingsSchemaAsync(TestContext.Current.CancellationToken));

            if (!json.TryGetProperty("properties", out var settings))
            {
                continue;
            }

            foreach (var property in settings.EnumerateObject())
            {
                foreach (var type in types[property.Name])
                {
                    CompareMembers(type.Name, GetMembers(type), GetPropertyNames(property.Value), failures);
                    CompareEnums(type, property.Value, failures);
                    compared++;
                }
            }
        }

        // Assert
        Assert.True(compared > 40, $"Only {compared} settings types were compared.");
        AssertNone(failures);
    }

    private static void CompareMembers(
        string typeName,
        IEnumerable<PropertyInfo> members,
        IEnumerable<string> described,
        List<string> failures)
    {
        var memberNames = members
            .Select(member => member.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name ?? member.Name)
            .ToHashSet(StringComparer.Ordinal);
        var describedNames = described.ToHashSet(StringComparer.Ordinal);

        failures.AddRange(memberNames
            .Except(describedNames)
            .Where(name => !_ignoredMembers.ContainsKey($"{typeName}.{name}"))
            .Select(name => $"The schema of {typeName} doesn't describe '{name}'."));

        failures.AddRange(describedNames
            .Except(memberNames)
            .Where(name => !_ignoredMembers.ContainsKey($"{typeName}.{name}"))
            .Select(name => $"The schema of {typeName} describes '{name}', which Orchard Core doesn't have."));
    }

    private static void CompareEnums(Type type, JsonElement schema, List<string> failures)
    {
        foreach (var member in GetMembers(type))
        {
            var enumType = Nullable.GetUnderlyingType(member.PropertyType) ?? member.PropertyType;

            // A flags enum is described by a pattern, as its values can be combined.
            if (!enumType.IsEnum || enumType.IsDefined(typeof(FlagsAttribute)) ||
                !schema.GetProperty("properties").TryGetProperty(member.Name, out var property))
            {
                continue;
            }

            var values = GetEnumNames(property).ToHashSet(StringComparer.Ordinal);

            if (!values.SetEquals(Enum.GetNames(enumType)))
            {
                failures.Add($"The schema of {type.Name}.{member.Name} allows [{string.Join(", ", values)}] instead of [{string.Join(", ", Enum.GetNames(enumType))}].");
            }
        }
    }

    // An enum that also accepts numbers has one alternative for the names and one for the numbers.
    private static IEnumerable<string> GetEnumNames(JsonElement schema)
    {
        if (schema.TryGetProperty("anyOf", out var alternatives))
        {
            return alternatives.EnumerateArray().SelectMany(GetEnumNames);
        }

        return schema.TryGetProperty("enum", out var values)
            ? values.EnumerateArray().Where(value => value.ValueKind == JsonValueKind.String).Select(value => value.GetString())
            : [];
    }

    // The members written to the JSON of the type.
    private static IEnumerable<PropertyInfo> GetMembers(Type type)
        => type
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.GetIndexParameters().Length == 0 &&
                (property.SetMethod is { IsPublic: true } || typeof(IList).IsAssignableFrom(property.PropertyType)) &&
                property.GetCustomAttribute<JsonIgnoreAttribute>() is not { Condition: JsonIgnoreCondition.Always })
            .DistinctBy(property => property.Name);

    private static IEnumerable<string> GetPropertyNames(JsonElement schema)
        => schema.TryGetProperty("properties", out var properties)
            ? properties.EnumerateObject().Select(property => property.Name)
            : [];

    // The interfaces that describe the content of parts and fields are internal.
    private static ValueTask<JsonSchemaBuilder> GetElementSchemaAsync(IContentSchemaDefinition definition, string interfaceName, string methodName, object context)
        => (ValueTask<JsonSchemaBuilder>)definition.GetType()
            .GetInterface(interfaceName)
            .GetMethod(methodName)
            .Invoke(definition, [context, TestContext.Current.CancellationToken]);

    private static JsonElement GetJson(JsonSchemaBuilder builder)
        => builder.Build().Root.Source;

    private static WorkflowActivitySchemaContext CreateActivityContext(string name)
        => new()
        {
            ActivityName = name,
            IsEvent = false,
            IsTask = true,
        };

    private static ContentPartSchemaContext CreatePartContext(string name)
        => new()
        {
            ContentTypePartDefinition = new ContentTypePartDefinition(name, new ContentPartDefinition(name), []),
        };

    private static ContentFieldSchemaContext CreateFieldContext(string name)
        => new()
        {
            ContentTypePartDefinition = new ContentTypePartDefinition("Part", new ContentPartDefinition("Part"), []),
            ContentPartFieldDefinition = new ContentPartFieldDefinition(new ContentFieldDefinition(name), name, []),
        };

    private static void AssertNone(IEnumerable<string> failures)
        => Assert.True(!failures.Any(), string.Join(Environment.NewLine, failures.Order(StringComparer.Ordinal)));

    // The schemas of Orchard Core's own objects all live in this library.
    private static T[] CreateDefinitions<T>()
        => typeof(ISiteSettingsSchemaDefinition).Assembly
            .GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && typeof(T).IsAssignableFrom(type))

            // A startup creates this one with the part or field it adds settings to, for a CrestApps settings type.
            .Where(type => type != typeof(ContentSettingsSchemaDefinition))
            .Select(type => (T)Create(type))
            .ToArray();

    private static Type[] FindImplementations(Type contract)
        => _orchardCoreTypes.Value
            .Where(type => type is { IsClass: true, IsAbstract: false, ContainsGenericParameters: false } && contract.IsAssignableFrom(type))
            .ToArray();

    private static Type GetGenericBaseArgument(Type type, Type genericBase)
    {
        for (var current = type.BaseType; !type.IsAbstract && current is not null; current = current.BaseType)
        {
            if (current.IsGenericType && current.GetGenericTypeDefinition() == genericBase)
            {
                return current.GetGenericArguments()[0];
            }
        }

        return null;
    }

    private static object Create(Type type)
    {
        var constructor = type
            .GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .OrderBy(candidate => candidate.GetParameters().Length)
            .First();

        return constructor.Invoke(constructor.GetParameters().Select(parameter => CreateArgument(parameter.ParameterType)).ToArray());
    }

    private static object CreateArgument(Type type)
    {
        if (type == typeof(string))
        {
            return "Name";
        }

        if (type == typeof(IEnumerable<ISiteSettingsSchemaDefinition>))
        {
            return CreateDefinitions<ISiteSettingsSchemaDefinition>();
        }

        if (type == typeof(IEnumerable<IContentSchemaDefinition>))
        {
            return CreateDefinitions<IContentSchemaDefinition>();
        }

        if (type == typeof(IContentItemSchemaService))
        {
            return new ContentItemSchemaService((IContentDefinitionManager)CreateArgument(typeof(IContentDefinitionManager)), CreateDefinitions<IContentSchemaDefinition>());
        }

        if (!type.IsInterface)
        {
            return null;
        }

        var mock = (Mock)Activator.CreateInstance(typeof(Mock<>).MakeGenericType(type));
        mock.DefaultValue = DefaultValue.Mock;

        // A schema builder has no constructor a mock can call.
        mock.SetReturnsDefault(new ValueTask<JsonSchemaBuilder>(new JsonSchemaBuilder()));

        return mock.Object;
    }

    private static Type[] LoadOrchardCoreTypes()
        => Directory.EnumerateFiles(AppContext.BaseDirectory, "OrchardCore*.dll")
            .Append(Path.Combine(AppContext.BaseDirectory, "TheAdmin.dll"))
            .Select(path => Assembly.Load(AssemblyName.GetAssemblyName(path)))
            .Where(assembly => !assembly.IsDynamic)
            .SelectMany(GetLoadableTypes)
            .ToArray();

    // Some modules have types that derive from packages the tests don't use.
    private static Type[] GetLoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            return exception.Types.Where(type => type is not null).ToArray();
        }
    }
}
