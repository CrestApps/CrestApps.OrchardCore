using System.Text.Json.Nodes;
using CrestApps.OrchardCore.MailingLists.Core.Services;
using CrestApps.OrchardCore.MailingLists.Recipes;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Documents;
using OrchardCore.Recipes.Models;

namespace CrestApps.OrchardCore.Tests.MailingLists;

/// <summary>
/// A recipe's Settings step that sets how the proof of consent keeps addresses asks for the members' addresses to be kept
/// the new way, as the settings editor does; any other step asks for nothing.
/// </summary>
public sealed class MailingListConsentSettingsRecipeEventsTests
{
    [Fact]
    public async Task ASettingsStep_ThatSetsTheAddressMode_AsksForTheAddressesToBeKeptTheNewWay()
    {
        // Arrange
        var (handler, document) = Handler();

        // Act
        await handler.RecipeStepExecutedAsync(Step("Settings", "MailingListConsentSettings"));

        // Assert
        Assert.True(document.Pending.ContainsKey(MailingListConsentAddressesStep.StepName));
    }

    [Theory]
    [InlineData("Settings", "SmtpSettings")]
    [InlineData("MailingLists", "MailingListConsentSettings")]
    public async Task AnyOtherStep_AsksForNothing(string name, string property)
    {
        // Arrange
        var (handler, document) = Handler();

        // Act
        await handler.RecipeStepExecutedAsync(Step(name, property));

        // Assert
        Assert.Empty(document.Pending);
    }

    private static RecipeExecutionContext Step(string name, string property)
        => new()
        {
            Name = name,
            Step = new JsonObject { ["name"] = name, [property] = new JsonObject { ["RemoteAddressMode"] = "Hashed" } },
        };

    private static (MailingListConsentSettingsRecipeEvents Handler, ResumableStepsDocument Document) Handler()
    {
        var document = new ResumableStepsDocument();
        var documents = new Mock<IDocumentManager<ResumableStepsDocument>>();
        documents.Setup(manager => manager.GetOrCreateMutableAsync(It.IsAny<Func<Task<ResumableStepsDocument>>>())).ReturnsAsync(document);
        var services = new ServiceCollection().AddSingleton(new ResumableSteps(documents.Object)).BuildServiceProvider();

        return (new MailingListConsentSettingsRecipeEvents(() => services), document);
    }
}
