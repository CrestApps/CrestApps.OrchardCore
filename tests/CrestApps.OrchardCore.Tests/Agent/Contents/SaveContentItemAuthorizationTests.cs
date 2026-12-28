using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Agent.Contents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Builders;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Json;
using OrchardCore.Security.Permissions;
using YSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Agent.Contents;

/// <summary>
/// The tool that saves a content item checks it again with the content the model gave, nested items included, before
/// anything is saved. The rule of the tool ran before that content was merged.
/// </summary>
public sealed class SaveContentItemAuthorizationTests
{
    private readonly Mock<IContentManager> _contentManager = new();

    private readonly Mock<YSession> _session = new();

    private readonly ContentItem _stored = new() { ContentItemId = "page-1", ContentItemVersionId = "v1", ContentType = "Page", DisplayText = "About", Latest = true, Published = true };

    public static TheoryData<string> PayloadsWithANestedQuote =>
    [
        """{ "ContentType": "Page", "FlowPart": { "Widgets": [ { "ContentType": "Quote" } ] } }""",
        """{ "ContentType": "Page", "Other": { "Items": [ { "Deep": { "contentType": "Quote" } } ] } }""",
        """{ "ContentItemId": "page-1", "FlowPart": { "Widgets": [ { "ContentType": "Quote" } ] } }""",
        """{ "ContentItemId": "page-1", "Other": { "Items": [ { "Deep": { "contentType": "Quote" } } ] } }""",
    ];

    [Theory]
    [MemberData(nameof(PayloadsWithANestedQuote))]
    public async Task ANestedItemOfASecurableType_TheCallerMayNotEdit_SavesNothing(string payload)
    {
        // Arrange: the caller may edit every page, but no quote.
        using var services = CreateServices((_, resource) => (resource as ContentItem)?.ContentType != "Quote");

        // Act
        var result = await SaveAsync(services, payload, isDraft: true);

        // Assert
        Assert.Equal(ContentItemEditAuthorization.Refusal, result);
        VerifyNothingSaved();
    }

    [Theory]
    [MemberData(nameof(PayloadsWithANestedQuote))]
    public async Task TheItem_IsAuthorizedWithTheContentOfTheCall(string payload)
    {
        // Arrange: as Orchard Core's rule for Liquid, which refuses an item by the types of the items nested in it and
        // finds them by a property named exactly ContentType.
        using var services = CreateServices((_, resource) =>
            resource is not ContentItem { ContentType: "Page" } page ||
            !((JsonObject)page.Content).ToJsonString().Contains("\"ContentType\":\"Quote\"", StringComparison.Ordinal));

        // Act
        var result = await SaveAsync(services, payload, isDraft: true);

        // Assert
        Assert.Equal(ContentItemEditAuthorization.Refusal, result);
        VerifyNothingSaved();
    }

    [Theory]
    [InlineData("""{ "ContentType": "Page", "DisplayText": "New" }""")]
    [InlineData("""{ "ContentItemId": "page-1", "DisplayText": "New" }""")]
    public async Task PublishingTheItem_NeedsToPublishItWithTheContentOfTheCall(string payload)
    {
        // Arrange
        using var services = CreateServices((permission, resource) => permission.Name != "PublishContent" || (resource as ContentItem)?.DisplayText != "New");

        // Act
        var result = await SaveAsync(services, payload, isDraft: false);

        // Assert
        Assert.Equal(ContentItemEditAuthorization.Refusal, result);
        VerifyNothingSaved();
    }

    [Fact]
    public async Task AnUpdate_ThatIsNotValid_IsUndone_AndKeepsTheOtherWorkOfTheMessage()
    {
        // Arrange: the copy is valid, and the handlers of the update make the item invalid.
        var invalid = new ContentValidateResult();
        invalid.Fail(new ValidationResult("A title is required."));
        _contentManager.SetupSequence(manager => manager.ValidateAsync(It.IsAny<ContentItem>()))
            .ReturnsAsync(new ContentValidateResult())
            .ReturnsAsync(invalid);
        using var services = CreateServices((_, _) => true);

        // Act
        var result = await SaveAsync(services, """{ "ContentItemId": "page-1", "DisplayText": "New" }""", isDraft: true);

        // Assert
        Assert.Contains("A title is required.", result, StringComparison.Ordinal);
        _session.Verify(session => session.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        _session.Verify(session => session.ResetAsync(), Times.Once);
        _contentManager.Verify(manager => manager.SaveDraftAsync(It.IsAny<ContentItem>()), Times.Never);
        _contentManager.Verify(manager => manager.PublishAsync(It.IsAny<ContentItem>()), Times.Never);
    }

    /// <summary>
    /// Verifies that content a content type has no place for is refused, even for someone who may do everything: Orchard Core
    /// asks for the permission to manage Liquid by the parts of the type, but keeps every part, so the Liquid would run once
    /// the part is added. The same holds for an item nested in the page, and for a name given twice in different casing.
    /// </summary>
    [Theory]
    [InlineData("""{ "ContentType": "Page", "LiquidPart": { "Liquid": "{{ 1 }}" } }""", "LiquidPart")]
    [InlineData("""{ "ContentItemId": "page-1", "liquidpart": { "liquid": "{{ 1 }}" } }""", "liquidpart")]
    [InlineData("""{ "ContentType": "Page", "FlowPart": { "Body": { "Liquid": "{{ 1 }}" } } }""", "Body")]
    [InlineData("""{ "ContentType": "Page", "FlowPart": { "Widgets": [ { "ContentType": "Quote", "LiquidPart": { "Liquid": "{{ 1 }}" } } ] } }""", "LiquidPart")]
    [InlineData("""{ "ContentType": "Page", "FlowPart": { "Widgets": [ { "ContentType": "Gone", "LiquidPart": { "Liquid": "{{ 1 }}" } } ] } }""", "Gone")]
    [InlineData("""{ "ContentType": "Page", "FlowPart": { "Widgets": [ { "ContentType": "Quote", "contentType": "Page" } ] } }""", "contentType")]
    public async Task ContentTheTypeHasNoPlaceFor_SavesNothing(string payload, string named)
    {
        // Arrange
        using var services = CreateServices((_, _) => true);

        // Act
        var result = await SaveAsync(services, payload, isDraft: true);

        // Assert
        Assert.StartsWith("Nothing was saved", result, StringComparison.Ordinal);
        Assert.Contains($"'{named}'", result, StringComparison.Ordinal);
        VerifyNothingSaved();
    }

    private static Task<string> SaveAsync(IServiceProvider services, string payload, bool isDraft)
        => AgentToolTestContext.InvokeAsync(new CreateOrUpdateContentTool(), services, new()
        {
            ["contentItem"] = payload,
            ["isDraft"] = isDraft,
        });

    // Asking for the draft of a published item already queues a new version to be saved.
    private void VerifyNothingSaved()
    {
        _contentManager.Verify(manager => manager.GetAsync(It.IsAny<string>(), VersionOptions.DraftRequired), Times.Never);
        _contentManager.Verify(manager => manager.CreateAsync(It.IsAny<ContentItem>(), It.IsAny<VersionOptions>()), Times.Never);
        _contentManager.Verify(manager => manager.UpdateAsync(It.IsAny<ContentItem>()), Times.Never);
        _contentManager.Verify(manager => manager.SaveDraftAsync(It.IsAny<ContentItem>()), Times.Never);
        _contentManager.Verify(manager => manager.PublishAsync(It.IsAny<ContentItem>()), Times.Never);

        Assert.Equal("About", _stored.DisplayText);
        Assert.DoesNotContain("Quote", ((JsonObject)_stored.Content).ToJsonString(), StringComparison.Ordinal);
    }

    private ServiceProvider CreateServices(Func<Permission, object, bool> authorize)
    {
        var definitions = new[]
        {
            new ContentTypeDefinitionBuilder().WithName("Page").WithPart("FlowPart").Build(),
            new ContentTypeDefinitionBuilder().WithName("Quote").Stereotype("Widget").Securable().Build(),
        };

        var definitionManager = new Mock<IContentDefinitionManager>();
        definitionManager
            .Setup(manager => manager.GetTypeDefinitionAsync(It.IsAny<string>()))
            .ReturnsAsync((string name) => definitions.FirstOrDefault(definition => string.Equals(definition.Name, name, StringComparison.OrdinalIgnoreCase)));

        _contentManager.Setup(manager => manager.NewAsync(It.IsAny<string>())).ReturnsAsync((string type) => new ContentItem { ContentItemId = "new-" + type, ContentType = type });
        _contentManager.Setup(manager => manager.GetAsync("page-1", VersionOptions.Latest)).ReturnsAsync(_stored);
        _contentManager.Setup(manager => manager.GetAsync("page-1", VersionOptions.DraftRequired)).ReturnsAsync(() => _stored.Clone());

        var services = AgentToolTestContext.CreateServices(authorize: authorize);

        services.AddSingleton(_contentManager.Object);
        services.AddSingleton(definitionManager.Object);
        services.AddSingleton(_session.Object);
        services.AddSingleton<IContentItemPayloadAssistanceService>(new AcceptingPayloads());
        services.AddSingleton(new ContentItemPreparationService(_contentManager.Object, definitionManager.Object, [], Options.Create(new DocumentJsonSerializerOptions())));

        return services.BuildServiceProvider();
    }

    private sealed class AcceptingPayloads : IContentItemPayloadAssistanceService
    {
        public ValueTask<ContentItemPayloadValidationResult> ValidateAsync(ContentTypeDefinition contentDefinition, JsonNode inputNode, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(ContentItemPayloadValidationResult.Success);

        public ValueTask<string> GetGuidanceAsync(ContentTypeDefinition contentDefinition, CancellationToken cancellationToken = default)
            => ValueTask.FromResult("Guidance.");
    }
}
