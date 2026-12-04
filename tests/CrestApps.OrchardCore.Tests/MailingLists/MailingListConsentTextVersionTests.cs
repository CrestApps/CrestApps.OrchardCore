using System.Text.Json.Nodes;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.MailingLists.Core.Services;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using Microsoft.AspNetCore.Http;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.MailingLists;

/// <summary>
/// A list's consent text gets a new version whenever its wording changes, however the list is saved: from the editor, a
/// recipe or code. Each member's proof of consent says which version they agreed to.
/// </summary>
public sealed class MailingListConsentTextVersionTests
{
    [Fact]
    public async Task AFirstWording_IsVersionOne()
    {
        // Arrange
        var list = new MailingList { ItemId = "list1", Name = "news", ConsentText = "Send me news." };

        // Act
        await Handler().CreatingAsync(new CreatingContext<MailingList>(list), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(1, list.ConsentTextVersion);
    }

    [Fact]
    public async Task ANewWording_SavedWithoutTheEditor_IsANewVersion()
    {
        // Arrange
        var handler = Handler();
        var list = new MailingList { ItemId = "list1", Name = "news", ConsentText = "Send me news." };
        await handler.CreatingAsync(new CreatingContext<MailingList>(list), TestContext.Current.CancellationToken);

        // Act: a recipe changes the wording.
        list.ConsentText = "Send me news and offers.";
        await handler.UpdatingAsync(new UpdatingContext<MailingList>(list, new JsonObject()), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(2, list.ConsentTextVersion);
    }

    [Fact]
    public async Task ANewWording_FromARecipeThatSendsTheListsProperties_IsANewVersion()
    {
        // Arrange
        var handler = Handler();
        var list = new MailingList { ItemId = "list1", Name = "news", ConsentText = "Send me news." };
        await handler.CreatingAsync(new CreatingContext<MailingList>(list), TestContext.Current.CancellationToken);

        // Act: the recipe's properties replace the list's, without the marker of its wording.
        var recipe = JsonNode.Parse("""{ "ConsentText": "Send me news and offers.", "Properties": { "SomethingElse": { "On": true } } }""").AsObject();
        await handler.UpdatingAsync(new UpdatingContext<MailingList>(list, recipe), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("Send me news and offers.", list.ConsentText);
        Assert.Equal(2, list.ConsentTextVersion);
    }

    [Fact]
    public async Task TheSameWording_SavedAgain_KeepsItsVersion()
    {
        // Arrange
        var handler = Handler();
        var list = new MailingList { ItemId = "list1", Name = "news", ConsentText = "Send me news." };
        await handler.CreatingAsync(new CreatingContext<MailingList>(list), TestContext.Current.CancellationToken);

        // Act
        await handler.UpdatingAsync(new UpdatingContext<MailingList>(list, new JsonObject()), TestContext.Current.CancellationToken);
        await handler.UpdatingAsync(new UpdatingContext<MailingList>(list, new JsonObject()), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(1, list.ConsentTextVersion);
    }

    [Fact]
    public async Task AListDeployedFromAnotherSite_KeepsTheVersionItCameWith()
    {
        // Arrange: exported at version 3, with the wording that version was given for.
        var source = Handler();
        var exported = new MailingList { ItemId = "list1", Name = "news", ConsentText = "Version one." };
        await source.CreatingAsync(new CreatingContext<MailingList>(exported), TestContext.Current.CancellationToken);
        exported.ConsentText = "Version two.";
        await source.UpdatingAsync(new UpdatingContext<MailingList>(exported, new JsonObject()), TestContext.Current.CancellationToken);
        exported.ConsentText = "Version three.";
        await source.UpdatingAsync(new UpdatingContext<MailingList>(exported, new JsonObject()), TestContext.Current.CancellationToken);

        var imported = new MailingList { ItemId = "list1", Name = "news", ConsentText = exported.ConsentText, ConsentTextVersion = exported.ConsentTextVersion, Properties = new Dictionary<string, object>(exported.Properties) };

        // Act
        await Handler().CreatingAsync(new CreatingContext<MailingList>(imported), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(3, imported.ConsentTextVersion);
    }

    [Fact]
    public async Task AListDeployedFromASiteWhereItsWordingIsAtAnEarlierVersion_NeverGoesBack()
    {
        // Arrange: this site is at version 3; the other site has another wording at version 1.
        var handler = Handler();
        var list = new MailingList { ItemId = "list1", Name = "news", ConsentText = "One." };
        await handler.CreatingAsync(new CreatingContext<MailingList>(list), TestContext.Current.CancellationToken);
        list.ConsentText = "Two.";
        await handler.UpdatingAsync(new UpdatingContext<MailingList>(list, new JsonObject()), TestContext.Current.CancellationToken);
        list.ConsentText = "Three.";
        await handler.UpdatingAsync(new UpdatingContext<MailingList>(list, new JsonObject()), TestContext.Current.CancellationToken);

        var other = new MailingList { ItemId = "list1", Name = "news", ConsentText = "Elsewhere." };
        await Handler().CreatingAsync(new CreatingContext<MailingList>(other), TestContext.Current.CancellationToken);
        var deployed = JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(new
        {
            other.ConsentText,
            other.ConsentTextVersion,
            Properties = other.Properties,
        })).AsObject();

        // Act
        await handler.UpdatingAsync(new UpdatingContext<MailingList>(list, deployed), TestContext.Current.CancellationToken);

        // Assert: a new wording takes the next version here, so version 1 never names two wordings.
        Assert.Equal("Elsewhere.", list.ConsentText);
        Assert.Equal(4, list.ConsentTextVersion);
    }

    private static MailingListHandler Handler()
        => new(
            store: null,
            settingsValidators: [],
            steps: null,
            providers: null,
            Mock.Of<IHttpContextAccessor>(),
            Mock.Of<IClock>(clock => clock.UtcNow == new DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc)),
            new PassThroughStringLocalizer<MailingListHandler>());
}
