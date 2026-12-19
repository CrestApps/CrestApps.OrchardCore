using System.Net;
using System.Text;
using CrestApps.Core.AI.Claude.Models;
using CrestApps.Core.AI.Claude.Services;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Chat.Claude.Drivers;
using CrestApps.OrchardCore.AI.Chat.Claude.Settings;
using CrestApps.OrchardCore.AI.Chat.Claude.ViewModels;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Entities;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Chat.Claude.Drivers;

/// <summary>
/// The three editors that offer a Claude model ask Claude for its models once a key is set, wherever the key is kept.
/// </summary>
public sealed class ClaudeModelListTests
{
    private const string ModelId = "claude-test-model";

    [Theory]
    [InlineData("protected-key", null, true)]
    [InlineData(null, "Claude.ApiKey", true)]
    [InlineData(null, null, false)]
    public async Task Editors_ListTheModelsOnceAKeyIsSet(string protectedKey, string secretName, bool listsModels)
    {
        var models = await BuildEditorsAsync(protectedKey, secretName, CreateClient());

        Assert.Equal(3, models.Count);
        Assert.All(models, model => Assert.Equal(listsModels, model.IsClaudeConfigured));
        Assert.All(models, model => Assert.Equal(listsModels, model.AvailableModels.Any(item => item.Value == ModelId)));
    }

    // CrestApps.Core refuses options without a key. The editors must still render, or the key could never be entered again.
    [Fact]
    public async Task Editors_WhenTheKeyCannotBeRead_AreStillShown()
    {
        var options = new Mock<IOptionsSnapshot<ClaudeOptions>>();
        options.Setup(snapshot => snapshot.Value).Throws(new OptionsValidationException(string.Empty, typeof(ClaudeOptions), ["The API key is required."]));

        var models = await BuildEditorsAsync(protectedKey: null, "Claude.DeletedKey", new ClaudeClientService(options.Object, Mock.Of<IHttpClientFactory>(), NullLogger<ClaudeClientService>.Instance));

        Assert.Equal(3, models.Count);
        Assert.All(models, model => Assert.Empty(model.AvailableModels));
    }

    private static async Task<List<EditClaudeProfileViewModel>> BuildEditorsAsync(string protectedKey, string secretName, ClaudeClientService client)
    {
        var site = new SiteSettings();
        site.Put(new ClaudeSettings { AuthenticationType = ClaudeAuthenticationType.ApiKey, ProtectedApiKey = protectedKey });
        site.Put(new ClaudeSecretSettings { ApiKeySecretName = secretName });

        var siteService = Mock.Of<ISiteService>(service => service.GetSiteSettingsAsync() == Task.FromResult<ISite>(site));

        IDisplayResult[] editors =
        [
            new AIProfileClaudeDisplayDriver(client, siteService, new PassThroughStringLocalizer<AIProfileClaudeDisplayDriver>()).Edit(new AIProfile(), context: null),
            new AIProfileTemplateClaudeDisplayDriver(client, siteService, new PassThroughStringLocalizer<AIProfileTemplateClaudeDisplayDriver>()).Edit(new AIProfileTemplate(), context: null),
            new ChatInteractionClaudeDisplayDriver(client, siteService, new PassThroughStringLocalizer<ChatInteractionClaudeDisplayDriver>()).Edit(new ChatInteraction(), context: null),
        ];

        var models = new List<EditClaudeProfileViewModel>();

        foreach (var editor in editors)
        {
            models.AddRange(await DisplayResultModels.BuildAsync<EditClaudeProfileViewModel>(editor));
        }

        return models;
    }

    private static ClaudeClientService CreateClient()
    {
        var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent($$"""{ "data": [{ "id": "{{ModelId}}", "type": "model", "display_name": "Test model", "created_at": "2026-01-01T00:00:00Z", "max_input_tokens": 1000, "max_tokens": 1000, "capabilities": null }], "has_more": false, "first_id": "{{ModelId}}", "last_id": "{{ModelId}}" }""", Encoding.UTF8, "application/json"),
        });

        return new ClaudeClientService(
            Mock.Of<IOptionsSnapshot<ClaudeOptions>>(options => options.Value == new ClaudeOptions { ApiKey = "key", BaseUrl = "https://api.anthropic.com" }),
            new StubHttpClientFactory(handler),
            NullLogger<ClaudeClientService>.Instance);
    }
}
