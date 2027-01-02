using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Agent.Contents;
using CrestApps.OrchardCore.Tests.AI.Access;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Agent.Contents;

/// <summary>
/// The rule of createOrUpdateContentItem checks the items nested in the payload: a caller who may save the page may still
/// not edit, create, pull in or remove every item the payload nests in it or leaves out.
/// </summary>
public sealed class SaveContentItemPolicyTests
{
    private const string ParagraphOther = """{ "ContentItemId": "paragraph-other", "ContentType": "Paragraph" }""";
    private const string QuoteMine = """{ "ContentItemId": "quote-mine", "ContentType": "Quote" }""";
    private const string QuoteOther = """{ "ContentItemId": "quote-other", "ContentType": "Quote" }""";
    private const string SectionMine = """{ "ContentItemId": "section-mine", "ContentType": "Section", "Columns": { "ContentItems": [{ "ContentItemId": "quote-deep", "ContentType": "Quote" }] } }""";
    private const string SectionOther = """{ "ContentItemId": "section-other", "ContentType": "Section", "Columns": { "ContentItems": [{ "ContentItemId": "quote-held", "ContentType": "Quote" }] } }""";
    private const string SectionStandalone = """{ "ContentItemId": "section-standalone", "ContentType": "Section", "Columns": { "ContentItems": [{ "ContentItemId": "quote-inside", "ContentType": "Quote" }] } }""";

    private readonly Mock<IContentManager> _contentManager = new();

    [Theory]
    [InlineData("article-other", false)]
    [InlineData("article-mine", true)]
    [InlineData("made-up", true)]
    public async Task AList_IsOneTheCallerMaySee(string listContentItemId, bool isAllowed)
    {
        // Arrange
        using var services = NestedContentItemTestPage.CreateServices(_contentManager, (_, item) => item.ContentItemId != "article-other");

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(CreateOrUpdateContentTool.TheName, services, new()
        {
            ["contentItem"] = """{ "ContentType": "Article" }""",
            ["listContentItemId"] = listContentItemId,
            ["isDraft"] = true,
        });

        // Assert
        Assert.Equal(isAllowed, decision.IsAllowed);
    }

    /// <summary>
    /// The parts of a payload for the page that nest an item the caller may not edit.
    /// </summary>
    public static TheoryData<string, string> RefusedParts => new()
    {
        { "an existing item", """ "FlowPart": { "Widgets": [{ "ContentItemId": "quote-other", "ContentType": "Quote" }] } """ },
        { "an existing item after allowed ones", """ "FlowPart": { "Widgets": [{ "ContentItemId": "paragraph-other", "ContentType": "Paragraph" }, { "ContentItemId": "quote-other", "ContentType": "Quote" }] } """ },
        { "an existing item without its type", """ "FlowPart": { "Widgets": [{ "ContentItemId": "quote-other" }] } """ },
        { "names in another case", """ "flowpart": { "WIDGETS": [{ "contentitemid": "quote-other", "contenttype": "Quote" }] } """ },
        { "an ID in another case", """ "FlowPart": { "Widgets": [{ "ContentItemId": "QUOTE-OTHER", "ContentType": "Quote" }] } """ },
        { "the same part twice", """ "flowpart": { "Widgets": [] }, "FlowPart": { "Widgets": [{ "ContentItemId": "quote-other", "ContentType": "Quote" }] } """ },
        { "the same ID property twice", """ "FlowPart": { "Widgets": [{ "contentItemId": "quote-mine", "ContentItemId": "quote-other", "ContentType": "Quote" }] } """ },
        { "an existing item in a zone", """ "WidgetsListPart": { "Widgets": { "Footer": [{ "ContentItemId": "quote-zone", "ContentType": "Quote" }] } } """ },
        { "an existing item in an existing item", """ "FlowPart": { "Widgets": [{ "ContentItemId": "section-mine", "ContentType": "Section", "Columns": { "ContentItems": [{ "ContentItemId": "quote-deep", "ContentType": "Quote" }] } }] } """ },
        { "an existing item moved into a new item", """ "FlowPart": { "Widgets": [{ "ContentType": "Section", "Columns": { "ContentItems": [{ "ContentItemId": "quote-deep", "ContentType": "Quote" }] } }] } """ },
        { "an existing item in an item that claims a type without lists", """ "FlowPart": { "Widgets": [{ "ContentType": "Paragraph", "Columns": { "ContentItems": [{ "ContentItemId": "quote-deep", "ContentType": "Quote" }] } }] } """ },
        { "a forged owner", """ "FlowPart": { "Widgets": [{ "ContentItemId": "quote-other", "ContentType": "Quote", "Owner": "user-1", "Author": "admin" }] } """ },
        { "a forged type", """ "FlowPart": { "Widgets": [{ "ContentItemId": "quote-other", "ContentType": "Paragraph" }] } """ },
        { "an item of its own", """ "FlowPart": { "Widgets": [{ "ContentItemId": "quote-standalone", "ContentType": "Quote" }] } """ },
        { "an item of its own after its ID in another case", """ "FlowPart": { "Widgets": [{ "ContentItemId": "QUOTE-STANDALONE", "ContentType": "Quote" }, { "ContentItemId": "quote-standalone" }] } """ },
        { "an item of its own with a forged type and owner", """ "FlowPart": { "Widgets": [{ "ContentItemId": "quote-standalone", "ContentType": "Paragraph", "Owner": "user-1" }] } """ },
        { "an item of its own of a type that is not securable", """ "FlowPart": { "Widgets": [{ "ContentItemId": "article-other", "ContentType": "Article" }] } """ },
        { "an item nested in an item of its own", """ "FlowPart": { "Widgets": [{ "ContentItemId": "section-standalone", "ContentType": "Section", "Columns": { "ContentItems": [{ "ContentItemId": "quote-inside", "ContentType": "Quote" }] } }] } """ },
    };

    /// <summary>
    /// The parts of a payload for the page that nest only items the caller may save.
    /// </summary>
    public static TheoryData<string, string> AllowedParts => new()
    {
        { "no nested item", """ "TitlePart": { "Title": "About" } """ },
        { "an empty list", """ "FlowPart": { "Widgets": [] } """ },
        { "an existing item of the caller", """ "FlowPart": { "Widgets": [{ "ContentItemId": "quote-mine", "ContentType": "Quote" }] } """ },
        { "an existing item of a type that is not securable", """ "FlowPart": { "Widgets": [{ "ContentItemId": "paragraph-other", "ContentType": "Paragraph" }] } """ },
        { "new items", """ "FlowPart": { "Widgets": [{ "ContentType": "Quote" }, { "ContentType": "Section", "Columns": { "ContentItems": [{ "ContentType": "Quote" }] } }] } """ },
        { "an ID that does not exist", """ "FlowPart": { "Widgets": [{ "ContentItemId": "made-up", "ContentType": "Quote" }] } """ },
        { "an unknown type, which the tool refuses", """ "FlowPart": { "Widgets": [{ "ContentType": "Unknown" }] } """ },
        { "an item of its own of the caller", """ "FlowPart": { "Widgets": [{ "ContentItemId": "article-mine", "ContentType": "Article" }] } """ },
    };

    /// <summary>
    /// The parts of a payload for the page that remove a stored nested item the caller may not delete.
    /// </summary>
    public static TheoryData<string, string> RefusedRemovals => new()
    {
        { "an item left out of the list", Widgets(ParagraphOther, QuoteMine, SectionMine, SectionOther) },
        { "an item sent without its ID", Widgets(ParagraphOther, QuoteMine, """{ "ContentType": "Quote" }""", SectionMine, SectionOther) },
        { "an empty list", Widgets() },
        { "an empty list in another case", """ "flowpart": { "WIDGETS": [] } """ },
        { "the list twice", $$""" "flowpart": { "Widgets": [] }, {{Widgets(ParagraphOther, QuoteMine, QuoteOther, SectionMine, SectionOther)}} """ },
        { "an item whose ID property is there twice", Widgets(ParagraphOther, QuoteMine, """{ "contentItemId": "quote-other", "ContentItemId": "made-up", "ContentType": "Quote" }""", SectionMine, SectionOther) },
        { "an empty zone", """ "WidgetsListPart": { "Widgets": { "Footer": [] } } """ },
        { "an item of the caller that holds it", Widgets(ParagraphOther, QuoteMine, QuoteOther, SectionOther) },
        { "an item of the caller sent without its list", Widgets(ParagraphOther, QuoteMine, QuoteOther, """{ "ContentItemId": "section-mine", "ContentType": "Section" }""", SectionOther) },
        { "an item of the caller sent with an empty list", Widgets(ParagraphOther, QuoteMine, QuoteOther, """{ "ContentItemId": "section-mine", "ContentType": "Section", "Columns": { "ContentItems": [] } }""", SectionOther) },
        { "an item put in a part that its holder does not have", Widgets($$"""{ "ContentItemId": "paragraph-other", "ContentType": "Paragraph", "Columns": { "ContentItems": [{{QuoteOther}}] } }""", QuoteMine, SectionMine, SectionOther) },
        { "an item put in a part named in another case and then in the list again", Widgets(ParagraphOther, QuoteMine, $$"""{ "ContentType": "Section", "columns": { "ContentItems": [{{QuoteOther}}] } }""", QuoteOther, SectionMine, SectionOther) },
        { "an item put in a part named in another case", Widgets(ParagraphOther, QuoteMine, SectionMine, SectionOther, $$"""{ "ContentType": "Section", "columns": { "ContentItems": [{{QuoteOther}}] } }""") },
        { "an item put in a list that the part does not have", Widgets(ParagraphOther, QuoteMine, SectionMine, SectionOther, $$"""{ "ContentType": "Section", "Columns": { "Widgets": [{{QuoteOther}}] } }""") },
        { "an item put in a zone that the page does not have", $$"""{{Widgets(ParagraphOther, QuoteMine, SectionMine, SectionOther)}}, "WidgetsListPart": { "Widgets": { "Sidebar": [{{QuoteOther}}] } } """ },
        { "an item that gets another content type", Widgets(ParagraphOther, QuoteMine, """{ "ContentItemId": "quote-other", "ContentType": "Paragraph" }""", SectionMine, SectionOther) },
        { "an item of its own sent twice, the second time with an empty list", Widgets(ParagraphOther, QuoteMine, QuoteOther, SectionMine, SectionOther, SectionStandalone, """{ "ContentItemId": "section-standalone", "ContentType": "Section", "Columns": { "ContentItems": [] } }""") },
        { "an empty list of an item of its own", Widgets(ParagraphOther, QuoteMine, QuoteOther, SectionMine, SectionOther, """{ "ContentItemId": "section-standalone", "ContentType": "Section", "Columns": { "ContentItems": [] } }""") },
    };

    /// <summary>
    /// The parts of a payload for the page that remove nothing, or only stored nested items the caller may delete.
    /// </summary>
    public static TheoryData<string, string> AllowedRemovals => new()
    {
        { "nothing", Widgets(ParagraphOther, QuoteMine, QuoteOther, SectionMine, SectionOther) },
        { "an item of the caller", Widgets(ParagraphOther, QuoteOther, SectionMine, SectionOther) },
        { "an item of a type that is not securable", Widgets(QuoteMine, QuoteOther, SectionMine, SectionOther) },
        { "nothing, in another order", Widgets(SectionOther, SectionMine, QuoteOther, QuoteMine, ParagraphOther) },
        { "nothing, with an item moved into another", Widgets(ParagraphOther, QuoteMine, """{ "ContentItemId": "section-mine", "ContentType": "Section", "Columns": { "ContentItems": [{ "ContentItemId": "quote-deep" }, { "ContentItemId": "quote-other" }] } }""", SectionOther) },
        { "the item of the caller that held a moved item", Widgets(ParagraphOther, QuoteMine, QuoteOther, """{ "ContentItemId": "quote-deep", "ContentType": "Quote" }""", SectionOther) },
        { "nothing, with an item also put in a part that its holder does not have", Widgets($$"""{ "ContentItemId": "paragraph-other", "ContentType": "Paragraph", "Columns": { "ContentItems": [{{QuoteOther}}] } }""", QuoteMine, QuoteOther, SectionMine, SectionOther) },
        { "nothing, with an item moved into a zone", $$"""{{Widgets(ParagraphOther, QuoteMine, SectionMine, SectionOther)}}, "WidgetsListPart": { "Widgets": { "Header": [{{QuoteOther}}] } } """ },
        { "nothing, with an item of its own", Widgets(ParagraphOther, QuoteMine, QuoteOther, SectionMine, SectionOther, SectionStandalone) },
        { "nothing, with an item of its own that claims another type", Widgets(ParagraphOther, QuoteMine, QuoteOther, SectionMine, SectionOther, SectionStandalone.Replace("Section", "Paragraph", StringComparison.Ordinal)) },
        { "nothing, with another zone", """ "WidgetsListPart": { "Widgets": { "Header": [] } } """ },
        { "nothing, without the list", """ "FlowPart": { } """ },
        { "nothing, with null for the part", """ "FlowPart": null """ },
        { "nothing, with null for the list", """ "FlowPart": { "Widgets": null } """ },
        { "nothing, with an object for the list", """ "FlowPart": { "Widgets": { } } """ },
    };

    [Theory]
    [MemberData(nameof(RefusedParts))]
    public async Task APayload_ThatNestsAnItemTheCallerMayNotEdit_IsRefused(string scenario, string parts)
    {
        // Arrange
        using var services = CreateServices(MayEditPagesAndTheirOwn);

        // Act
        var decision = await DecideAsync(services, "\"ContentItemId\": \"page-1\"", parts);

        // Assert
        Assert.False(decision.IsAllowed, $"The call ran with {scenario}.");
        VerifyNoDraftIsMade();
    }

    [Theory]
    [MemberData(nameof(AllowedParts))]
    public async Task APayload_ThatNestsOnlyItemsTheCallerMaySave_IsAllowed(string scenario, string parts)
    {
        // Arrange
        using var services = CreateServices(MayEditPagesAndTheirOwn);

        // Act
        var decision = await DecideAsync(services, "\"ContentItemId\": \"page-1\"", parts);

        // Assert
        Assert.True(decision.IsAllowed, $"The call was refused with {scenario}.");
        VerifyNoDraftIsMade();
    }

    [Theory]
    [InlineData("\"ContentItemId\": \"page-1\"", """{ "ContentType": "Quote" }""")]
    [InlineData("\"ContentType\": \"Page\"", """{ "ContentType": "Quote" }""")]
    [InlineData("\"ContentType\": \"Page\"", """{ "contentType": "quote", "Owner": "other" }""")]
    [InlineData("\"ContentType\": \"Page\"", """{ "contentType": "Paragraph", "ContentType": "Quote" }""")]
    [InlineData("\"ContentType\": \"Page\"", """{ "ContentType": "Section", "Columns": { "ContentItems": [{ "ContentType": "Quote" }] } }""")]
    [InlineData("\"ContentItemId\": \"page-1\"", """{ "ContentItemId": "paragraph-other", "ContentType": "Quote" }""")]
    public async Task ANewNestedItem_OfASecurableTypeTheCallerMayNotCreate_IsRefused(string page, string nestedItem)
    {
        // Arrange
        using var services = CreateServices(MayNotEditQuotes);

        // Act
        var decision = await DecideAsync(services, page, $$""" "FlowPart": { "Widgets": [{{nestedItem}}] } """);

        // Assert
        Assert.False(decision.IsAllowed);

        var (_, resource) = Assert.Single(Checks(services), check => check.Permission == "EditContent" && check.Resource is ContentItem { ContentType: "Quote" });
        var checkedItem = Assert.IsType<ContentItem>(resource);

        Assert.Equal(AgentToolTestContext.UserId, checkedItem.Owner);
        Assert.Null(checkedItem.ContentItemId);
        VerifyNoDraftIsMade();
    }

    [Fact]
    public async Task ANewNestedItem_IsFoundAtAnyDepth()
    {
        // Arrange
        using var services = CreateServices(MayNotEditQuotes);
        var nestedItem = """{ "ContentType": "Quote" }""";

        for (var depth = 0; depth < 12; depth++)
        {
            nestedItem = $$"""{ "ContentType": "Section", "Columns": { "ContentItems": [{{nestedItem}}] } }""";
        }

        // Act
        var decision = await DecideAsync(services, "\"ContentType\": \"Page\"", $$""" "FlowPart": { "Widgets": [{{nestedItem}}] } """);

        // Assert
        Assert.False(decision.IsAllowed);
    }

    [Theory]
    [InlineData(true, "EditContent")]
    [InlineData(false, "EditContent,PublishContent")]
    public async Task AnExistingNestedItem_IsCheckedAsItIsStored_AndOnlyThePageNeedsThePermissionToPublish(bool isDraft, string pagePermissions)
    {
        // Arrange
        using var services = CreateServices((_, _) => true);

        // Act
        var decision = await DecideAsync(
            services,
            "\"ContentItemId\": \"page-1\"",
            """ "FlowPart": { "Widgets": [{ "ContentItemId": "quote-other", "ContentType": "Quote", "Owner": "user-1" }] } """,
            isDraft);

        // Assert
        Assert.True(decision.IsAllowed);

        var checks = Checks(services).ToLookup(check => ((ContentItem)check.Resource).ContentItemId);

        Assert.Equal(pagePermissions.Split(','), checks["page-1"].Select(check => check.Permission));

        var (permission, resource) = Assert.Single(checks["quote-other"]);
        var checkedItem = Assert.IsType<ContentItem>(resource);

        Assert.Equal("EditContent", permission);
        Assert.Equal("other", checkedItem.Owner);
        Assert.Equal("Quote", checkedItem.ContentType);
        VerifyNoDraftIsMade();
    }

    [Fact]
    public async Task TheRefusal_IsTheSame_WhetherOrNotTheNestedItemExists()
    {
        // Arrange
        using var services = CreateServices(MayNotEditQuotes);

        // Act
        var existing = await DecideAsync(services, "\"ContentItemId\": \"page-1\"", """ "FlowPart": { "Widgets": [{ "ContentItemId": "quote-standalone", "ContentType": "Quote" }] } """);
        var missing = await DecideAsync(services, "\"ContentItemId\": \"page-1\"", """ "FlowPart": { "Widgets": [{ "ContentItemId": "made-up", "ContentType": "Quote" }] } """);

        // Assert
        Assert.False(existing.IsAllowed);
        Assert.False(missing.IsAllowed);
        Assert.Equal(missing.Reason, existing.Reason);
    }

    [Theory]
    [MemberData(nameof(RefusedRemovals))]
    public async Task APayload_ThatRemovesAnItemTheCallerMayNotDelete_IsRefused(string scenario, string parts)
    {
        // Arrange
        using var services = CreateServices(MayRemoveOnlyTheirOwn);

        // Act
        var decision = await DecideAsync(services, "\"ContentItemId\": \"page-1\"", parts);

        // Assert
        Assert.False(decision.IsAllowed, $"The call ran with {scenario}.");

        var (permission, resource) = Checks(services)[^1];

        Assert.Equal("DeleteContent", permission);
        Assert.Equal("other", Assert.IsType<ContentItem>(resource).Owner);
        VerifyNoDraftIsMade();
    }

    [Theory]
    [MemberData(nameof(AllowedRemovals))]
    public async Task APayload_ThatRemovesOnlyItemsTheCallerMayDelete_IsAllowed(string scenario, string parts)
    {
        // Arrange
        using var services = CreateServices(MayRemoveOnlyTheirOwn);

        // Act
        var decision = await DecideAsync(services, "\"ContentItemId\": \"page-1\"", parts);

        // Assert
        Assert.True(decision.IsAllowed, $"The call was refused when it removes {scenario}.");
        VerifyNoDraftIsMade();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnItemOfItsOwn_ThatTheDatabaseFindsByAnotherText_IsRefused(bool isSentTwice)
    {
        // Arrange
        using var services = CreateServices(MayRemoveOnlyTheirOwn);
        var section = """{ "ContentItemId": "section-standalone ", "ContentType": "Section", "Columns": { "ContentItems": [] } }""";
        var parts = isSentTwice
            ? Widgets(ParagraphOther, QuoteMine, QuoteOther, SectionMine, SectionOther, SectionStandalone, section)
            : Widgets(ParagraphOther, QuoteMine, QuoteOther, SectionMine, SectionOther, section);

        // Act
        var decision = await DecideAsync(services, "\"ContentItemId\": \"page-1\"", parts);

        // Assert
        Assert.False(decision.IsAllowed);
        VerifyNoDraftIsMade();
    }

    [Fact]
    public async Task TheItemsAPayloadNames_AreReadInOneQuery()
    {
        // Arrange
        using var services = CreateServices((_, _) => true);

        // Act
        await DecideAsync(services, "\"ContentItemId\": \"page-1\"", Widgets(ParagraphOther, QuoteMine, QuoteOther, SectionMine, SectionOther));

        // Assert
        _contentManager.Verify(manager => manager.GetAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<VersionOptions>()), Times.Once);
        _contentManager.Verify(manager => manager.GetAsync(It.Is<string>(contentItemId => contentItemId != "page-1"), It.IsAny<VersionOptions>()), Times.Never);
    }

    // The caller may remove every item, and edit every page and elsewhere only their own items.
    private static bool MayEditPagesAndTheirOwn(Permission permission, ContentItem item)
        => permission.Name == "DeleteContent" || NestedContentItemTestPage.MayChangePagesAndTheirOwn(permission, item);

    // The caller may edit every item, and remove only their own.
    private static bool MayRemoveOnlyTheirOwn(Permission permission, ContentItem item)
        => permission.Name != "DeleteContent" || item.Owner == AgentToolTestContext.UserId;

    // The caller may do anything but edit or create a quote.
    private static bool MayNotEditQuotes(Permission permission, ContentItem item)
        => permission.Name == "DeleteContent" || item.ContentType != "Quote";

    private static string Widgets(params string[] widgets)
        => $$""" "FlowPart": { "Widgets": [{{string.Join(", ", widgets)}}] } """;

    private static async Task<AIToolAccessDecision> DecideAsync(IServiceProvider services, string page, string parts, bool isDraft = true)
    {
        return await AIToolAccessTestServices.DecideAsync(CreateOrUpdateContentTool.TheName, services, new()
        {
            ["contentItem"] = $"{{ {page}, {parts} }}",
            ["isDraft"] = isDraft,
        });
    }

    private static List<(string Permission, object Resource)> Checks(IServiceProvider services)
        => services.GetRequiredService<FakeAuthorizationService>().Checks;

    // Asking for a required draft already queues a new version to be saved.
    private void VerifyNoDraftIsMade()
        => _contentManager.Verify(manager => manager.GetAsync(It.IsAny<string>(), VersionOptions.DraftRequired), Times.Never);

    private ServiceProvider CreateServices(Func<Permission, ContentItem, bool> authorize)
        => NestedContentItemTestPage.CreateServices(_contentManager, authorize);
}
