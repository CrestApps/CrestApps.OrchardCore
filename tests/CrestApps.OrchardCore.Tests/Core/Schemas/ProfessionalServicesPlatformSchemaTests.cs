using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Accounts.Recipes;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Portability;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Recipes;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Recipes;
using CrestApps.OrchardCore.KnowledgeBase.Lifecycle;
using CrestApps.OrchardCore.KnowledgeBase.Recipes;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Dashboard;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Insights;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Recipes;
using CrestApps.OrchardCore.ProfessionalServices.Models;
using CrestApps.OrchardCore.ProfessionalServices.Portal.Models;
using CrestApps.OrchardCore.ProfessionalServices.Portal.Recipes;
using CrestApps.OrchardCore.ProfessionalServices.Recipes;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Recipes;
using CrestApps.OrchardCore.Tickets.Changes.Recipes;
using CrestApps.OrchardCore.Tickets.Changes.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.TimeTracker.Approvals.Payroll;
using CrestApps.OrchardCore.TimeTracker.Approvals.Recipes;
using CrestApps.OrchardCore.Users.Models;
using CrestApps.OrchardCore.Users.Schemas;
using Json.Schema;
using OrchardCore.ContentManagement.Metadata.Models;

namespace CrestApps.OrchardCore.Tests.Core.Schemas;

/// <summary>
/// The schemas of the settings and content parts the Professional Services modules use describe every member of their type, and take the values
/// Orchard Core's serializer writes and the Professional Services recipe ships.
/// </summary>
public sealed class ProfessionalServicesPlatformSchemaTests
{
    private static readonly (ISiteSettingsSchemaDefinition Schema, object Settings)[] _settings =
    [
        (new AccountHealthSettingsSchema(), new AccountHealthSettings { Weights = { ["tickets.open"] = 3 } }),
        (new BillingReviewSettingsSchema(), new BillingReviewSettings()),
        (new ChangeRiskSettingsSchema(), ChangeRiskSettings.CreateDefault()),
        (new ExpenseSettingsSchema(), new ExpenseSettings()),
        (new ProfessionalServicesInsightSettingsSchema(), new ProfessionalServicesInsightSettings()),
        (new ProfessionalServicesSettingsSchema(), new ProfessionalServicesSettings()),
        (new ResourcePlanningSettingsSchema(), new ResourcePlanningSettings()),
        (new SessionPolicySettingsSchema(), new SessionPolicySettings()),
        (new TimeApprovalSettingsSchema(), new TimeApprovalSettings()),
    ];

    private static readonly (IContentSchemaDefinition Schema, object Part)[] _parts =
    [
        (new ChangePartSchemaDefinition(), new ChangePart { RiskAnswers = { ["outage"] = "Yes" }, PlannedStartUtc = new DateTime(2026, 5, 4, 8, 0, 0, DateTimeKind.Utc) }),
        (new KnowledgeArticleLifecyclePartSchemaDefinition(), new KnowledgeArticleLifecyclePart { ReviewDate = new DateOnly(2026, 5, 4) }),
        (new KnowledgeCategoryGovernancePartSchemaDefinition(), new KnowledgeCategoryGovernancePart()),
        (new ProfessionalServicesInsightsWidgetPartSchemaDefinition(), new ProfessionalServicesInsightsWidgetPart()),
        (new ProfessionalServicesPortalAccountPartSchemaDefinition(), new ProfessionalServicesPortalAccountPart()),
        (new SupplierPartSchemaDefinition(), new SupplierPart()),
    ];

    public static TheoryData<string> SettingsNames()
        => [.. _settings.Select(entry => entry.Schema.Name)];

    public static TheoryData<string> PartNames()
        => [.. _parts.Select(entry => entry.Schema.Name)];

    [Theory]
    [MemberData(nameof(SettingsNames))]
    public async Task SettingsSchema_DescribesEveryMember_AndTakesWhatIsStored(string name)
    {
        // Arrange
        var (definition, settings) = _settings.Single(entry => entry.Schema.Name == name);

        // Act
        var schema = (await definition.GetSchemaAsync(TestContext.Current.CancellationToken)).Build();

        // Assert
        AssertDescribes(schema, name, settings);
    }

    [Theory]
    [MemberData(nameof(PartNames))]
    public async Task PartSchema_DescribesEveryMember_AndTakesWhatIsStored(string name)
    {
        // Arrange
        var (definition, part) = _parts.Single(entry => entry.Schema.Name == name);
        var context = new ContentPartSchemaContext
        {
            ContentTypePartDefinition = new ContentTypePartDefinition(name, new ContentPartDefinition(name), []),
        };

        // Act
        var schema = (await ((IContentPartSchemaDefinition)definition).GetPartSchemaAsync(context, TestContext.Current.CancellationToken)).Build();

        // Assert
        Assert.Equal(ContentDefinitionSchemaType.Part, definition.Type);
        AssertDescribes(schema, name, part);
    }

    [Fact]
    public async Task SettingsSchemas_TakeTheProfessionalServicesRecipe()
    {
        // Arrange
        var step = ReadProfessionalServicesRecipe()["steps"].AsArray().Single(entry => entry["name"].GetValue<string>() == "Settings" && entry[nameof(ProfessionalServicesInsightSettings)] is not null);
        var described = _settings.Where(entry => step[entry.Schema.Name] is not null).ToArray();

        // Assert
        Assert.Contains(described, entry => entry.Schema.Name == nameof(SessionPolicySettings));

        foreach (var (definition, _) in described)
        {
            var schema = (await definition.GetSchemaAsync(TestContext.Current.CancellationToken)).Build();

            Assert.True(schema.Evaluate(JsonSerializer.SerializeToElement(step[definition.Name])).IsValid, $"The schema refuses the {definition.Name} of the Professional Services recipe.");
        }
    }

    [Theory]
    [InlineData(nameof(SessionPolicySettings), """{ "IdleMinutes": -1 }""")]
    [InlineData(nameof(SessionPolicySettings), """{ "LockoutMinutes": 1441 }""")]
    [InlineData(nameof(AccountHealthSettings), """{ "Weights": { "tickets.open": 11 } }""")]
    [InlineData(nameof(ProfessionalServicesSettings), """{ "TimeApprovalPeriod": "Yearly" }""")]
    [InlineData(nameof(ResourcePlanningSettings), """{ "DefaultWorkDays": [ "Someday" ] }""")]
    public async Task SettingsSchema_RefusesAValueTheEditorRefuses(string name, string json)
    {
        // Arrange
        var definition = _settings.Single(entry => entry.Schema.Name == name).Schema;
        var schema = (await definition.GetSchemaAsync(TestContext.Current.CancellationToken)).Build();

        // Assert
        using var document = JsonDocument.Parse(json);

        Assert.False(schema.Evaluate(document.RootElement).IsValid);
    }

    private static void AssertDescribes(JsonSchema schema, string name, object value)
    {
        var type = value.GetType();
        var properties = JsonNode.Parse(schema.Root.Source.GetRawText())["properties"].AsObject();

        // The step and the content item store the object under the name of its type.
        Assert.Equal(type.Name, name);

        // A part inherits the members of every content part, which its schema leaves out.
        Assert.Equal(
            type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Select(property => property.Name).Order(StringComparer.Ordinal),
            properties.Select(property => property.Key).Order(StringComparer.Ordinal));
        Assert.All(properties, property => Assert.False(string.IsNullOrWhiteSpace(property.Value["description"]?.GetValue<string>()), $"{name}.{property.Key} has no description."));
        Assert.True(schema.Evaluate(JsonSerializer.SerializeToElement(value, type, JOptions.Default)).IsValid, $"The schema refuses a stored {name}.");
    }

    private static JsonObject ReadProfessionalServicesRecipe()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "CrestApps.OrchardCore.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);

        return JsonNode.Parse(File.ReadAllText(Path.Combine(directory.FullName, "src", "Modules", "CrestApps.OrchardCore.ProfessionalServices", "Recipes", "professional-services.recipe.json"))).AsObject();
    }
}
