using System.Security.Claims;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Agent.ApiKeys;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
using CrestApps.OrchardCore.AI.Drivers;
using CrestApps.OrchardCore.AI.ViewModels;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Agent.AIConfiguration;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Agent.AIOperations;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.AI.ServiceIdentity;

/// <summary>
/// A browser key lets anyone chat with its profiles, so nobody can use one to open a profile they may not chat with
/// themselves: not by adding the profile, and not by opening a key that names it already any further.
/// </summary>
public sealed class AIApiKeyProfileLockTests
{
    private const string Site = "https://www.example.com";

    private static readonly DateTime _expires = new(2030, 1, 10, 0, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData("open", true)]
    [InlineData("hidden", false)]
    [InlineData("missing", false)]
    public async Task ANewKey_TakesOnlyProfilesTheEditorMayQuery(string profileId, bool saves)
    {
        // Arrange
        var key = new AIApiKey { Kind = AIApiKeyKind.Browser };
        var context = PostedFormUpdateModel.CreateContext(Post(profileId), isNew: true);

        // Act
        await CreateDriver().UpdateAsync(key, context);

        // Assert
        Assert.Equal(saves, context.Updater.ModelState.IsValid);
        Assert.Equal(!saves, HasError(context.Updater.ModelState, nameof(AIApiKeyViewModel.AllowedProfileIds)));
    }

    [Fact]
    public async Task AProfileTheEditorMayNotQuery_IsNotListed_AndIsCounted()
    {
        // Arrange
        var key = CreateKey("open", "hidden");

        // Act
        var models = await DisplayResultModels.BuildAsync<AIApiKeyViewModel>(CreateDriver().Edit(key, PostedFormUpdateModel.CreateContext(null)));

        // Assert
        var model = Assert.Single(models, model => model.AvailableProfiles.Count > 0);
        Assert.Equal(["open"], model.AvailableProfiles.Select(profile => profile.Value));
        Assert.Equal(1, model.HiddenProfileCount);
    }

    /// <summary>
    /// Verifies that saving a key keeps the profile the form could not show, also when every listed profile is replaced.
    /// </summary>
    [Theory]
    [InlineData("open")]
    [InlineData(null)]
    public async Task ASavedProfileTheEditorMayNotQuery_StaysOnTheKey(string posted)
    {
        // Arrange
        var key = CreateKey("open", "hidden");
        var context = PostedFormUpdateModel.CreateContext(Post(posted));
        string[] expected = posted is null ? ["hidden"] : ["open", "hidden"];

        // Act
        await CreateDriver().UpdateAsync(key, context);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        Assert.Equal(expected, key.AllowedProfileIds);
    }

    [Theory]
    [InlineData("nothing", null)]
    [InlineData("disable", null)]
    [InlineData("shorten", null)]
    [InlineData("site with a slash", null)]
    [InlineData("add a site", nameof(AIApiKeyViewModel.AllowedOrigins))]
    [InlineData("enable", nameof(AIApiKeyViewModel.Enabled))]
    [InlineData("extend", nameof(AIApiKeyViewModel.Expires))]
    [InlineData("never expires", nameof(AIApiKeyViewModel.Expires))]
    public async Task AKeyWithAProfileTheEditorMayNotQuery_CanOnlyBeRestricted(string change, string refusedField)
    {
        // Arrange
        var key = CreateKey("open", "hidden");
        key.Enabled = change != "enable";
        var posted = Post("open");
        posted.Enabled = change != "disable";
        posted.AllowedOrigins = change switch
        {
            "add a site" => Site + "\nhttps://evil.example.net",
            "site with a slash" => Site + "/",
            _ => Site,
        };
        posted.Expires = change switch
        {
            "shorten" => _expires.AddDays(-1),
            "extend" => _expires.AddDays(1),
            "never expires" => null,
            _ => _expires,
        };
        var context = PostedFormUpdateModel.CreateContext(posted);

        // Act
        await CreateDriver().UpdateAsync(key, context);

        // Assert
        Assert.Equal(refusedField is null, context.Updater.ModelState.IsValid);
        Assert.True(refusedField is null || HasError(context.Updater.ModelState, refusedField));
    }

    [Fact]
    public async Task AKeyWhoseProfilesTheEditorMayQuery_CanBeOpenedFurther()
    {
        // Arrange: a deleted profile holds nobody back.
        var key = CreateKey("open", "deleted");
        key.Enabled = false;
        var posted = Post("open");
        posted.Expires = null;
        posted.AllowedOrigins = Site + "\nhttps://shop.example.com";
        var context = PostedFormUpdateModel.CreateContext(posted);

        // Act
        await CreateDriver().UpdateAsync(key, context);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        Assert.Equal(["open"], key.AllowedProfileIds);
    }

    /// <summary>
    /// Verifies that the AI tool holds a browser key to the same rule.
    /// </summary>
    [Theory]
    [InlineData(false, "enabled", true, false)]
    [InlineData(true, "removeExpiry", true, false)]
    [InlineData(true, "enabled", false, true)]
    public async Task TheAITool_OnlyRestrictsAKeyWithAProfileTheUserMayNotQuery(bool wasEnabled, string argument, bool value, bool saves)
    {
        // Arrange
        var harness = new AIOperationsToolHarness { Authorize = (permission, _) => permission.Name != AIPermissions.QueryAnyAIProfile.Name };
        harness.AddProfile("hidden", "hidden");
        var expiresUtc = AIOperationsToolHarness.UtcNow.AddDays(10);
        harness.AddApiKey("browser-1", AIApiKeyKind.Browser, key =>
        {
            key.Enabled = wasEnabled;
            key.ExpiresUtc = expiresUtc;
            key.AllowedProfileIds = ["hidden"];
        });
        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveAIApiKeyTool(), services, new() { ["apiKeyId"] = "browser-1", [argument] = value });

        // Assert
        Assert.Equal(saves ? 1 : 0, harness.UpdatedApiKeys.Count);
        Assert.Equal(!saves, result.Contains("a profile the user may not chat with", StringComparison.Ordinal));
    }

    private static bool HasError(ModelStateDictionary modelState, string field)
        => modelState.TryGetValue(field, out var entry) && entry.Errors.Count > 0;

    private static AIApiKey CreateKey(params string[] profileIds)
        => new()
        {
            ItemId = "k1",
            Name = "Site chat",
            Kind = AIApiKeyKind.Browser,
            Enabled = true,
            ExpiresUtc = _expires,
            Scopes = [AIApiKeys.Scopes.Chat],
            AllowedOrigins = [Site],
            AllowedProfileIds = [.. profileIds],
        };

    private static AIApiKeyViewModel Post(string profileId)
        => new()
        {
            Name = "Site chat",
            Kind = AIApiKeyKind.Browser,
            Enabled = true,
            Expires = _expires,
            AllowedOrigins = Site,
            AllowedProfileIds = profileId is null ? null : [profileId],
        };

    private static AIApiKeyDisplayDriver CreateDriver()
    {
        var profiles = new InMemoryProfileManager();
        profiles.Add(new AIProfile { ItemId = "open", Name = "open" });
        profiles.Add(new AIProfile { ItemId = "hidden", Name = "hidden" });

        var clock = new Mock<ILocalClock>();
        clock.Setup(c => c.ConvertToUtcAsync(It.IsAny<DateTime>())).ReturnsAsync((DateTime local) => DateTime.SpecifyKind(local, DateTimeKind.Utc));

        var services = AIServiceIdentityTests.CreateServices();
        var editor = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "editor")], "Identity.Application"));

        return new AIApiKeyDisplayDriver(
            services.GetRequiredService<AIServiceIdentityRoles>(),
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = editor, RequestServices = services } },
            profiles,
            new FakeAuthorizationService((permission, resource) => permission.Name == AIPermissions.QueryAnyAIProfile.Name && resource is AIProfile { ItemId: "open" }),
            clock.Object,
            Mock.Of<INotifier>(),
            Microsoft.Extensions.Options.Options.Create(new AIToolDefinitionOptions()),
            new PassThroughStringLocalizer<AIApiKeyDisplayDriver>(),
            Mock.Of<IHtmlLocalizer<AIApiKeyDisplayDriver>>());
    }
}
