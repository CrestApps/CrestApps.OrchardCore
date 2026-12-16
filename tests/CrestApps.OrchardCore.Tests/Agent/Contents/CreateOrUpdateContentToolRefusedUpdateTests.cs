using System.Text.Json.Nodes;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.AI.Agent.Contents;
using CrestApps.OrchardCore.Tests.Calendars;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.ContentManagement.Records;
using OrchardCore.DisplayManagement.ModelBinding;
using YesSql;
using YesSql.Sql;
using YSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Agent.Contents;

/// <summary>
/// The content manager saves an update before it can be validated, so the content tool told the caller that a change was
/// refused and kept it in the draft, which <c>publishContentItem</c> then published. With Orchard Core's content manager and
/// a real database: a refused change leaves the item as it was, and the rest of the chat message is saved.
/// </summary>
public sealed class CreateOrUpdateContentToolRefusedUpdateTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARefusedUpdate_IsNotKept_AndCantBePublished_AndTheRestOfTheMessageIsSaved(bool versionable)
    {
        // Arrange
        await using var harness = await CreateAsync(versionable);
        var itemId = await harness.RunAsync(async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var item = await contentManager.NewAsync("Article");
            item.DisplayText = "Original";
            await contentManager.CreateAsync(item, VersionOptions.Published);

            return item.ContentItemId;
        });

        // Act: the tool calls of one chat message share one scope, and so one session.
        var (refused, published) = await harness.RunAsync(async services =>
        {
            await SaveAsync(services, """{ "ContentType": "Article", "DisplayText": "Earlier" }""");
            var update = await SaveAsync(services, $$"""{ "ContentItemId": "{{itemId}}", "ContentType": "Article", "DisplayText": "Refused" }""");
            var publish = await InvokeAsync(new PublishContentTool(), services, new() { ["contentItemId"] = itemId });
            await SaveAsync(services, """{ "ContentType": "Article", "DisplayText": "Later" }""");

            return (update, publish);
        });

        // Assert
        var stored = await StoredAsync(harness);

        Assert.Contains("It can't be called that.", refused, StringComparison.Ordinal);
        Assert.StartsWith("Unable to find a content item", published, StringComparison.Ordinal);
        Assert.Equal(["Earlier", "Later", "Original"], stored.Select(item => item.DisplayText).Order(StringComparer.Ordinal));
        Assert.All(stored, item => Assert.True(item.Published && item.Latest));
    }

    [Fact]
    public async Task AnAllowedUpdate_IsPublished()
    {
        // Arrange
        await using var harness = await CreateAsync(versionable: true);
        var itemId = await harness.RunAsync(async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var item = await contentManager.NewAsync("Article");
            item.DisplayText = "Original";
            await contentManager.CreateAsync(item, VersionOptions.Published);

            return item.ContentItemId;
        });

        // Act
        await harness.RunAsync(services => SaveAsync(services, $$"""{ "ContentItemId": "{{itemId}}", "ContentType": "Article", "DisplayText": "Changed" }"""));

        // Assert
        var stored = await StoredAsync(harness);

        Assert.Equal("Changed", Assert.Single(stored, item => item.Published).DisplayText);
        Assert.Equal("Original", Assert.Single(stored, item => !item.Published).DisplayText);
    }

    private static Task<string> SaveAsync(IServiceProvider services, string contentItem)
        => InvokeAsync(new CreateOrUpdateContentTool(), services, new() { ["contentItem"] = contentItem, ["isDraft"] = false });

    private static async Task<string> InvokeAsync(AIFunction tool, IServiceProvider services, Dictionary<string, object> arguments)
        => (await tool.InvokeAsync(new AIFunctionArguments(arguments) { Services = services }, TestContext.Current.CancellationToken))?.ToString();

    private static Task<List<ContentItem>> StoredAsync(CalendarTestHarness harness)
        => harness.RunAsync(async services => (await services.GetRequiredService<YSession>().Query<ContentItem, ContentItemIndex>().ListAsync(TestContext.Current.CancellationToken)).ToList(), commit: false);

    private static Task<CalendarTestHarness> CreateAsync(bool versionable)
    {
        var article = new ContentTypeDefinition("Article", "Article", [], new JsonObject
        {
            ["ContentTypeSettings"] = new JsonObject { ["Versionable"] = versionable, ["Draftable"] = true },
        });
        var definitions = new Mock<IContentDefinitionManager>();
        definitions.Setup(manager => manager.GetTypeDefinitionAsync("Article")).ReturnsAsync(article);

        var ids = new Mock<global::OrchardCore.Entities.IIdGenerator>();
        ids.Setup(generator => generator.GenerateUniqueId()).Returns(global::OrchardCore.IdGenerator.GenerateId);

        return CalendarTestHarness.CreateAsync(
            services => services
                .AddAgentToolPermissions()
                .AddSingleton<IAuthorizationService>(new FakeAuthorizationService((_, _) => true))
                .AddSingleton(Mock.Of<IUserAccessor>(accessor => accessor.User == CalendarTestHarness.User("editor")))
                .AddSingleton(Mock.Of<IHttpContextAccessor>())
                .AddSingleton<IContentItemPayloadAssistanceService>(new ValidPayload())
                .AddSingleton(definitions.Object)
                .AddSingleton(Mock.Of<IUpdateModelAccessor>())
                .AddSingleton<global::OrchardCore.Entities.IIdGenerator>(ids.Object)
                .AddSingleton<IContentItemIdGenerator, DefaultContentItemIdGenerator>()
                .AddScoped<IContentManagerSession, DefaultContentManagerSession>()
                .AddScoped<IContentManager, DefaultContentManager>()
                .AddScoped<IContentHandler, RefusesAName>()
                .AddScoped<ContentItemPreparationService>(),
            CreateSchemaAsync,
            [new ContentItemIndexProvider()]);
    }

    private static Task CreateSchemaAsync(ISchemaBuilder schema)
        => schema.CreateMapIndexTableAsync<ContentItemIndex>(table => table
            .Column<string>("ContentItemId", column => column.WithLength(26))
            .Column<string>("ContentItemVersionId", column => column.WithLength(26))
            .Column<bool>("Latest")
            .Column<bool>("Published")
            .Column<string>("ContentType", column => column.WithLength(255))
            .Column<DateTime>("ModifiedUtc", column => column.Nullable())
            .Column<DateTime>("PublishedUtc", column => column.Nullable())
            .Column<DateTime>("CreatedUtc", column => column.Nullable())
            .Column<string>("Owner", column => column.Nullable().WithLength(255))
            .Column<string>("Author", column => column.Nullable().WithLength(255))
            .Column<string>("DisplayText", column => column.Nullable().WithLength(255)));

    // Stands for any check made when an item is validated, such as who may change a product's vendor.
    private sealed class RefusesAName : ContentHandlerBase
    {
        public override Task ValidatingAsync(ValidateContentContext context)
        {
            if (context.ContentItem.DisplayText == "Refused")
            {
                context.Fail("It can't be called that.");
            }

            return Task.CompletedTask;
        }
    }

    private sealed class ValidPayload : IContentItemPayloadAssistanceService
    {
        public ValueTask<ContentItemPayloadValidationResult> ValidateAsync(ContentTypeDefinition contentDefinition, JsonNode inputNode, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(new ContentItemPayloadValidationResult(true, [], [], null));

        public ValueTask<string> GetGuidanceAsync(ContentTypeDefinition contentDefinition, CancellationToken cancellationToken = default)
            => ValueTask.FromResult("Send the whole item.");
    }
}
