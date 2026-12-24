using System.Text.RegularExpressions;
using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Orchestration;
using CrestApps.Core.AI.ResponseHandling;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Drivers;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.DisplayManagement.Handlers;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Drivers;

/// <summary>
/// The editor of a profile template has two descriptions: the template's own and, for an agent, the one other
/// assistants read to decide when to call it. Both boxes were posted under one name, so the agent's text was lost and
/// the template's was saved in its place.
/// </summary>
public sealed partial class ProfileTemplateDisplayDriverTests
{
    private const string TemplateDescription = "Starts a billing agent.";
    private const string AgentDescription = "Answers questions about invoices.";

    [Fact]
    public async Task UpdateEditorAsync_WhenTheProfileIsAnAgent_KeepsBothDescriptions()
    {
        // Arrange
        var template = CreateTemplate();

        // Act
        await SaveAsync(template, AIProfileType.Agent, TemplateDescription, AgentDescription);

        // Assert
        Assert.Equal(TemplateDescription, template.Description);
        Assert.Equal(AgentDescription, template.GetOrCreate<ProfileTemplateMetadata>().Description);
    }

    /// <summary>
    /// An agent without a description is never offered to another assistant, so a blank box takes the template's.
    /// </summary>
    [Fact]
    public async Task UpdateEditorAsync_WhenTheAgentDescriptionIsBlank_UsesTheTemplateDescription()
    {
        // Arrange
        var template = CreateTemplate();

        // Act
        await SaveAsync(template, AIProfileType.Agent, TemplateDescription, " ");

        // Assert
        Assert.Equal(TemplateDescription, template.GetOrCreate<ProfileTemplateMetadata>().Description);
    }

    /// <summary>
    /// The agent's box is hidden for the other profile types, so what it still holds must not reach their profiles.
    /// </summary>
    [Theory]
    [InlineData(AIProfileType.Chat)]
    [InlineData(AIProfileType.Utility)]
    [InlineData(AIProfileType.TemplatePrompt)]
    public async Task UpdateEditorAsync_WhenTheProfileIsNotAnAgent_UsesTheTemplateDescription(AIProfileType profileType)
    {
        // Arrange
        var template = CreateTemplate();

        // Act
        await SaveAsync(template, profileType, TemplateDescription, AgentDescription);

        // Assert
        Assert.Equal(TemplateDescription, template.Description);
        Assert.Equal(TemplateDescription, template.GetOrCreate<ProfileTemplateMetadata>().Description);
    }

    /// <summary>
    /// The fields of both views are posted with the same prefix, so a name used in both is one field to the binder and
    /// one element id to the labels.
    /// </summary>
    [Theory]
    [InlineData("AIProfileTemplateGeneralFields.Edit.cshtml")]
    [InlineData("AIProfileTemplateProfileFields.Edit.cshtml")]
    public void ProfileFieldsView_SharesNoFieldNameWithTheTemplateFieldsView(string viewName)
    {
        // Act
        var shared = GetFieldNames("AIProfileTemplateFields.Edit.cshtml").Intersect(GetFieldNames(viewName), StringComparer.OrdinalIgnoreCase);

        // Assert
        Assert.Empty(shared);
    }

    /// <summary>
    /// The profiles made from the template take its instructions, so a filter that isn't available is named on the field.
    /// </summary>
    [Fact]
    public async Task UpdateEditorAsync_WhenTheInstructionsUseAnUnknownFilter_NamesItOnTheField()
    {
        // Arrange
        var context = BoundFormUpdateModel.CreateContext(("AIProfileTemplate.SystemMessage", "Help {{ User.UserName | markdownify }}."));
        IDisplayDriver<AIProfileTemplate> driver = new ProfileTemplateDisplayDriver(
            Options.Create(new OrchestratorOptions()),
            Mock.Of<IChatResponseHandlerResolver>(),
            new PassThroughStringLocalizer<ProfileTemplateDisplayDriver>());

        // Act
        await driver.UpdateEditorAsync(CreateTemplate(), context);

        // Assert
        var error = Assert.Single(context.Updater.ModelState["AIProfileTemplate.SystemMessage"].Errors);
        Assert.Contains("markdownify", error.ErrorMessage, StringComparison.Ordinal);
    }

    private static AIProfileTemplate CreateTemplate()
        => new()
        {
            ItemId = "template-1",
            Name = "billing",
            Source = AITemplateSources.Profile,
        };

    private static async Task SaveAsync(AIProfileTemplate template, AIProfileType profileType, string templateDescription, string agentDescription)
    {
        var context = BoundFormUpdateModel.CreateContext(
            ("AIProfileTemplate.DisplayText", "Billing"),
            ("AIProfileTemplate.Description", templateDescription),
            ("AIProfileTemplate.ProfileType", profileType.ToString()),
            ("AIProfileTemplate.AgentDescription", agentDescription));

        // The order the features register them in.
        IDisplayDriver<AIProfileTemplate>[] drivers =
        [
            new AIProfileTemplateDisplayDriver(
                Mock.Of<INamedCatalog<AIProfileTemplate>>(),
                Mock.Of<IAuthorizationService>(),
                Mock.Of<IHttpContextAccessor>(),
                new PassThroughStringLocalizer<ProfileTemplateDisplayDriver>()),
            new ProfileTemplateDisplayDriver(
                Options.Create(new OrchestratorOptions()),
                Mock.Of<IChatResponseHandlerResolver>(),
                new PassThroughStringLocalizer<ProfileTemplateDisplayDriver>()),
        ];

        foreach (var driver in drivers)
        {
            await driver.UpdateEditorAsync(template, context);
        }

        Assert.True(context.Updater.ModelState.IsValid);
    }

    private static List<string> GetFieldNames(string viewName)
    {
        var view = File.ReadAllText(Path.Combine(FindRepositoryRoot(), "src", "Modules", "CrestApps.OrchardCore.AI", "Views", viewName));
        var names = FieldRegex().Matches(view).Select(match => match.Groups["name"].Value).ToList();

        Assert.NotEmpty(names);

        return names;
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "src"))
                && Directory.Exists(Path.Combine(directory.FullName, "tests", "CrestApps.OrchardCore.Tests")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Unable to locate the repository root from the test assembly location.");
    }

    [GeneratedRegex("""<(?:input|select|textarea)\b[^>]*\basp-for="(?<name>\w+)"[^>]*>""")]
    private static partial Regex FieldRegex();
}
