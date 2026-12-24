using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Agent.Flows;
using CrestApps.OrchardCore.Tests.Agent.Contents;
using CrestApps.OrchardCore.Tests.AI.Access;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tests.Agent.Flows;

/// <summary>
/// The rule of saveNestedContentItem and removeNestedContentItem checks more than the nested item they name: the items that
/// hold it, the ones nested in the payload, and the ones that are removed with it.
/// </summary>
public sealed class EditNestedContentItemPolicyTests
{
    private readonly Mock<IContentManager> _contentManager = new();

    /// <summary>
    /// The arguments of saveNestedContentItem that change, create or remove an item the caller may not.
    /// </summary>
    public static TheoryData<string, string, string, string> RefusedSaves => new()
    {
        { "a new section with another user's item of its own", null, null, """{ "ContentType": "Section", "Columns": { "ContentItems": [{ "ContentItemId": "article-other", "ContentType": "Article" }] } }""" },
        { "a new section with another user's item of the page", null, null, """{ "ContentType": "Section", "Columns": { "ContentItems": [{ "ContentItemId": "quote-other", "ContentType": "Quote" }] } }""" },
        { "a rewrite of another user's item in the caller's section", "section-mine", null, """{ "Columns": { "ContentItems": [{ "ContentItemId": "quote-deep", "ContentType": "Quote" }] } }""" },
        { "the same without the ID", "section-mine", null, """{ "Columns": { "ContentItems": [{ "ContentType": "Quote" }] } }""" },
        { "an empty list for the caller's section", "section-mine", null, """{ "Columns": { "ContentItems": [] } }""" },
        { "an empty list in another case", "section-mine", null, """{ "columns": { "CONTENTITEMS": [] } }""" },
        { "another user's item", "quote-other", null, """{ "TitlePart": { "Title": "Changed" } }""" },
        { "another user's item with a forged owner", "quote-other", null, """{ "Owner": "user-1" }""" },
        { "another user's item in the caller's section", "quote-deep", null, """{ "TitlePart": { "Title": "Changed" } }""" },
        { "the caller's item in another user's section", "quote-held", null, """{ "TitlePart": { "Title": "Changed" } }""" },
        { "a new item in another user's section", null, "section-other", """{ "ContentType": "Quote" }""" },
        { "the caller's item moved into another user's section", "quote-mine", "section-other", """{ }""" },
    };

    /// <summary>
    /// The arguments of saveNestedContentItem that change, create or remove only items the caller may.
    /// </summary>
    public static TheoryData<string, string, string, string> AllowedSaves => new()
    {
        { "a new item", null, null, """{ "ContentType": "Quote" }""" },
        { "a new section with a new item", null, null, """{ "ContentType": "Section", "Columns": { "ContentItems": [{ "ContentType": "Quote" }] } }""" },
        { "a new section with the caller's item of its own", null, null, """{ "ContentType": "Section", "Columns": { "ContentItems": [{ "ContentItemId": "article-mine", "ContentType": "Article" }] } }""" },
        { "a new item in the caller's section", null, "section-mine", """{ "ContentType": "Quote" }""" },
        { "the caller's item", "quote-mine", null, """{ "TitlePart": { "Title": "Changed" } }""" },
        { "an item of a type that is not securable", "paragraph-other", null, """{ "TitlePart": { "Title": "Changed" } }""" },
        { "the caller's section without its list", "section-mine", null, """{ "TitlePart": { "Title": "Changed" } }""" },
        { "a nested item that does not exist, which the tool says", "made-up", null, """{ "TitlePart": { "Title": "Changed" } }""" },
    };

    [Theory]
    [MemberData(nameof(RefusedSaves))]
    public async Task ASave_ThatTouchesAnItemTheCallerMayNotChange_IsRefused(string scenario, string nestedContentItemId, string parentNestedContentItemId, string contentItem)
    {
        // Act
        var decision = await SaveAsync(nestedContentItemId, parentNestedContentItemId, contentItem);

        // Assert
        Assert.False(decision.IsAllowed, $"The call saved {scenario}.");
    }

    [Theory]
    [MemberData(nameof(AllowedSaves))]
    public async Task ASave_ThatTouchesOnlyItemsTheCallerMayChange_IsAllowed(string scenario, string nestedContentItemId, string parentNestedContentItemId, string contentItem)
    {
        // Act
        var decision = await SaveAsync(nestedContentItemId, parentNestedContentItemId, contentItem);

        // Assert
        Assert.True(decision.IsAllowed, $"The call was refused for {scenario}.");
    }

    [Theory]
    [InlineData("quote-mine", true)]
    [InlineData("paragraph-other", true)]
    [InlineData("made-up", true)]
    [InlineData("quote-other", false)]
    [InlineData("quote-deep", false)]
    [InlineData("quote-held", false)]
    [InlineData("section-mine", false)]
    [InlineData("section-other", false)]
    public async Task ARemoval_NeedsThePermissionToDeleteTheItemAndWhatItHolds_AndToEditWhatHoldsIt(string nestedContentItemId, bool isAllowed)
    {
        // Arrange
        using var services = NestedContentItemTestPage.CreateServices(_contentManager, NestedContentItemTestPage.MayChangePagesAndTheirOwn);

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(RemoveNestedContentItemTool.TheName, services, new()
        {
            ["contentItemId"] = NestedContentItemTestPage.Id,
            ["nestedContentItemId"] = nestedContentItemId,
        });

        // Assert
        Assert.Equal(isAllowed, decision.IsAllowed);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{ "ContentType": "Quote" }""")]
    public async Task ARemoval_IsCheckedTheSame_WhenTheCallAlsoSendsAContentItem(string contentItem)
    {
        // Arrange
        using var services = NestedContentItemTestPage.CreateServices(_contentManager, NestedContentItemTestPage.MayChangePagesAndTheirOwn);

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(RemoveNestedContentItemTool.TheName, services, new()
        {
            ["contentItemId"] = NestedContentItemTestPage.Id,
            ["nestedContentItemId"] = "quote-other",
            ["contentItem"] = contentItem,
        });

        // Assert
        Assert.False(decision.IsAllowed);
    }

    [Fact]
    public async Task ANewItem_IsCheckedForEveryContentTypeItClaims()
    {
        // Arrange
        using var services = NestedContentItemTestPage.CreateServices(_contentManager, (_, item) => item.ContentType != "Quote");

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(SaveNestedContentItemTool.TheName, services, new()
        {
            ["contentItemId"] = NestedContentItemTestPage.Id,
            ["contentItem"] = """{ "contentType": "Paragraph", "ContentType": "Quote" }""",
        });

        // Assert
        Assert.False(decision.IsAllowed);
    }

    private async Task<AIToolAccessDecision> SaveAsync(string nestedContentItemId, string parentNestedContentItemId, string contentItem)
    {
        using var services = NestedContentItemTestPage.CreateServices(_contentManager, NestedContentItemTestPage.MayChangePagesAndTheirOwn);

        var arguments = new Dictionary<string, object>
        {
            ["contentItemId"] = NestedContentItemTestPage.Id,
            ["contentItem"] = contentItem,
        };

        if (nestedContentItemId is not null)
        {
            arguments["nestedContentItemId"] = nestedContentItemId;
        }

        if (parentNestedContentItemId is not null)
        {
            arguments["parentNestedContentItemId"] = parentNestedContentItemId;
        }

        return await AIToolAccessTestServices.DecideAsync(SaveNestedContentItemTool.TheName, services, arguments);
    }
}
