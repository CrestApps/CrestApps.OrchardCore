using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Agent.Contents;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Contents;
using OrchardCore.Json;
using OrchardCore.Security;

namespace CrestApps.OrchardCore.Tests.Agent;

/// <summary>
/// Content the AI creates is owned by the tool's caller only when that caller is the person of the request: work that
/// runs as a service identity or a visitor, such as a post-session task a staff member's click started, never makes
/// that staff member the owner.
/// </summary>
public sealed class CreateOrUpdateContentOwnerTests
{
    private static readonly ClaimsPrincipal _staff = new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "staff-1")], "Identity.Application"));

    [Fact]
    public void ThePersonOfTheRequest_OwnsWhatTheyCreate()
        => Assert.True(CreateOrUpdateContentTool.IsTheRequestsPerson(AIToolCaller.FromPrincipal(_staff), _staff));

    [Fact]
    public void AServiceIdentityOrAVisitor_NeverMakesTheStaffMemberTheOwner()
    {
        Assert.False(CreateOrUpdateContentTool.IsTheRequestsPerson(AIToolCaller.FromPrincipal(AIServiceIdentity.CreatePrincipal("post-session")), _staff));
        Assert.False(CreateOrUpdateContentTool.IsTheRequestsPerson(AIToolCaller.FromPrincipal(null), _staff));
    }

    [Fact]
    public async Task TheModelNamesAnOwner_OnlyForACallerWhoMayChangeTheOwner()
    {
        // Arrange: the editor may edit the item and its owner; the post-session identity may only edit it.
        var editor = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "editor-1")], "Identity.Application"));
        var service = AIServiceIdentity.CreatePrincipal("post-session");
        var item = new ContentItem { ContentItemId = "item-1", ContentType = "Article" };

        var authorization = new Mock<IAuthorizationService>();
        authorization
            .Setup(a => a.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync((ClaimsPrincipal user, object resource, IEnumerable<IAuthorizationRequirement> requirements) =>
            {
                var permission = requirements.OfType<PermissionRequirement>().Single().Permission;
                var granted = ReferenceEquals(user, editor) ||
                    ReferenceEquals(user, service) && permission.Name == CommonPermissions.EditContent.Name;

                return granted ? AuthorizationResult.Success() : AuthorizationResult.Failed();
            });

        await using var provider = new ServiceCollection().AddSingleton(authorization.Object).BuildServiceProvider();

        // Act and Assert
        Assert.True(await CreateOrUpdateContentTool.MayChangeOwnerAsync(provider, editor, item));
        Assert.False(await CreateOrUpdateContentTool.MayChangeOwnerAsync(provider, service, item));
        Assert.False(await CreateOrUpdateContentTool.MayChangeOwnerAsync(provider, null, item));
    }

    /// <summary>
    /// Verifies, by running the tool, that an owner in the payload is ignored on a create and on an update: only the
    /// owner arguments name one, and they need the permission to change it.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("item-1")]
    public async Task TheTool_IgnoresAnOwnerInThePayload(string existingId)
    {
        // Arrange
        var definition = new ContentTypeDefinition("Article", "Article", [], []);
        var definitions = new Mock<IContentDefinitionManager>();
        definitions.Setup(d => d.GetTypeDefinitionAsync("Article")).ReturnsAsync(definition);

        ContentItem published = null;
        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(m => m.NewAsync("Article")).ReturnsAsync(() => new ContentItem { ContentItemId = "new-1", ContentType = "Article", Owner = "staff-1", Author = "staff" });
        contentManager.Setup(m => m.GetAsync("item-1", It.IsAny<VersionOptions>())).ReturnsAsync(() => new ContentItem { ContentItemId = "item-1", ContentType = "Article", Owner = "staff-1", Author = "staff" });
        contentManager.Setup(m => m.ValidateAsync(It.IsAny<ContentItem>())).ReturnsAsync(new ContentValidateResult());
        contentManager.Setup(m => m.PublishAsync(It.IsAny<ContentItem>())).Callback((ContentItem item) => published = item).ReturnsAsync(true);

        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(contentManager.Object)
            .AddSingleton(definitions.Object)
            .AddSingleton<IContentItemPayloadAssistanceService>(new AcceptingPayloads())
            .AddSingleton<IHttpContextAccessor>(new HttpContextAccessor())
            .AddSingleton(Mock.Of<global::YesSql.ISession>())
            .AddSingleton<IAuthorizationService>(new FakeAuthorizationService((_, _) => true))
            .AddSingleton(new ContentItemPreparationService(contentManager.Object, definitions.Object, [], Microsoft.Extensions.Options.Options.Create(new DocumentJsonSerializerOptions())))
            .BuildServiceProvider();

        var payload = new JsonObject
        {
            ["ContentType"] = "Article",
            ["DisplayText"] = "Changed",
            ["Owner"] = "admin-1",
            ["Author"] = "admin",
        };

        if (existingId is not null)
        {
            payload["ContentItemId"] = existingId;
        }

        // Act
        await new CreateOrUpdateContentTool().InvokeAsync(
            new AIFunctionArguments { ["contentItem"] = payload.ToJsonString(), ["isDraft"] = false, ["createAnother"] = true, Services = services },
            TestContext.Current.CancellationToken);

        // Assert
        Assert.NotNull(published);
        Assert.Equal(existingId ?? "new-1", published.ContentItemId);
        Assert.Equal("Changed", published.DisplayText);
        Assert.Equal("staff-1", published.Owner);
        Assert.Equal("staff", published.Author);
    }

    private sealed class AcceptingPayloads : IContentItemPayloadAssistanceService
    {
        public ValueTask<ContentItemPayloadValidationResult> ValidateAsync(ContentTypeDefinition contentDefinition, JsonNode inputNode, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(ContentItemPayloadValidationResult.Success);

        public ValueTask<string> GetGuidanceAsync(ContentTypeDefinition contentDefinition, CancellationToken cancellationToken = default)
            => ValueTask.FromResult<string>(null);
    }
}
