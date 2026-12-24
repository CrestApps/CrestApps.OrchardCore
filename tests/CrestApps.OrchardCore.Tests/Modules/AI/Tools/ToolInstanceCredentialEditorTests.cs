using CrestApps.Core;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.AI.Tooling.Instances;
using CrestApps.Core.AI.Tooling.Instances.Documentation;
using CrestApps.OrchardCore.AI.Tools.Drivers;
using CrestApps.OrchardCore.AI.ViewModels;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.SigningKeys;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.DataProtection;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Tools;

/// <summary>
/// Covers the credentials of the HTTP API and Algolia tool editors.
/// </summary>
public sealed class ToolInstanceCredentialEditorTests
{
    private readonly EphemeralDataProtectionProvider _protection = new();
    private readonly InMemorySecretManager _secrets = new();

    // The access token was issued for the old client secret: kept, the tool would go on using it.
    [Theory]
    [InlineData("Api.NewSecret", false)]
    [InlineData("Api.ClientSecret", true)]
    public async Task HttpApi_ChoosingAnotherSecret_DropsTheCachedToken(string secretName, bool keepsToken)
    {
        await _secrets.SaveSecretAsync("Api.ClientSecret", new TextSecret { Text = "old" });
        await _secrets.SaveSecretAsync("Api.NewSecret", new TextSecret { Text = "new" });

        var instance = new AIToolInstance { Source = HttpApiRequestToolConstants.SourceName };
        instance.Put(new HttpApiRequestToolSettings { BaseUrl = "https://api.example.com", AuthenticationType = HttpApiRequestAuthenticationType.OAuth2, TokenEndpoint = "https://login.example.com/token" });
        instance.SetSecretName(nameof(HttpApiRequestToolSettings.ClientSecret), "Api.ClientSecret");
        instance.Put(new HttpApiRequestTokenState { AccessToken = "cached" });

        var context = CreateContext(new HttpApiRequestToolInstanceViewModel
        {
            BaseUrl = "https://api.example.com",
            AuthenticationType = HttpApiRequestAuthenticationType.OAuth2,
            TokenEndpoint = "https://login.example.com/token",
            ClientId = "client",
            ClientSecret = Choose(secretName),
        });

        await CreateHttpDriver().UpdateAsync(instance, context);

        Assert.True(context.Updater.ModelState.IsValid);
        Assert.Equal(secretName, instance.GetStoredSecret(nameof(HttpApiRequestToolSettings.ClientSecret), null).SecretName);
        Assert.Equal(keepsToken, instance.TryGet<HttpApiRequestTokenState>(out _));
    }

    // A token was issued for the server it was asked for. Another server, or another token endpoint, never gets it, not even
    // when no secret is stored whose move would be refused.
    [Theory]
    [InlineData("https://api.example.com/v2", "https://login.example.com/token", true)]
    [InlineData("https://api.other.example.com", "https://login.example.com/token", false)]
    [InlineData("https://api.example.com", "https://login.other.example.com/token", false)]
    public async Task HttpApi_MovingToAnotherServer_DropsTheCachedToken(string baseUrl, string tokenEndpoint, bool keepsToken)
    {
        var instance = new AIToolInstance { Source = HttpApiRequestToolConstants.SourceName };
        instance.Put(new HttpApiRequestToolSettings
        {
            BaseUrl = "https://api.example.com",
            AuthenticationType = HttpApiRequestAuthenticationType.OAuth2,
            TokenEndpoint = "https://login.example.com/token",
            ClientId = "client",
        });
        instance.Put(new HttpApiRequestTokenState { AccessToken = "cached" });

        var context = CreateContext(new HttpApiRequestToolInstanceViewModel
        {
            BaseUrl = baseUrl,
            AuthenticationType = HttpApiRequestAuthenticationType.OAuth2,
            TokenEndpoint = tokenEndpoint,
            ClientId = "client",
        });

        await CreateHttpDriver().UpdateAsync(instance, context);

        Assert.Equal(keepsToken, instance.TryGet<HttpApiRequestTokenState>(out _));
    }

    [Fact]
    public async Task HttpApi_ChangingTheAuthenticationType_DropsTheOtherCredentials()
    {
        await _secrets.SaveSecretAsync("Api.ApiKey", new TextSecret { Text = "key" });

        var instance = new AIToolInstance { Source = HttpApiRequestToolConstants.SourceName };
        instance.Put(new HttpApiRequestToolSettings { AuthenticationType = HttpApiRequestAuthenticationType.Bearer });
        instance.SetSecretName(nameof(HttpApiRequestToolSettings.BearerToken), "Api.Token");

        var context = CreateContext(new HttpApiRequestToolInstanceViewModel
        {
            BaseUrl = "https://api.example.com",
            AuthenticationType = HttpApiRequestAuthenticationType.ApiKey,
            ApiKey = Choose("Api.ApiKey"),
        });

        await CreateHttpDriver().UpdateAsync(instance, context);

        Assert.True(context.Updater.ModelState.IsValid);
        Assert.Equal("Api.ApiKey", instance.GetStoredSecret(nameof(HttpApiRequestToolSettings.ApiKey), null).SecretName);
        Assert.Null(instance.GetStoredSecret(nameof(HttpApiRequestToolSettings.BearerToken), null).SecretName);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Algolia_ASecretCountsAsTheRequiredKey(bool choosesSecret)
    {
        await _secrets.SaveSecretAsync("Algolia.SearchApiKey", new TextSecret { Text = "key" });

        var instance = new AIToolInstance { Source = DocumentationToolConstants.AlgoliaSourceName };
        var context = CreateContext(new AlgoliaDocumentationToolInstanceViewModel
        {
            ApplicationId = "app",
            IndexName = "docs",
            ApiKey = choosesSecret ? Choose("Algolia.SearchApiKey") : new SecretInputViewModel(),
        });

        await new AlgoliaDocumentationToolInstanceDisplayDriver(SecretServices.Create(_protection, _secrets), new PassThroughStringLocalizer<AlgoliaDocumentationToolInstanceDisplayDriver>()).UpdateAsync(instance, context);

        Assert.Equal(choosesSecret, context.Updater.ModelState.IsValid);
        Assert.Equal(choosesSecret, instance.GetStoredSecret(nameof(AlgoliaDocumentationToolSettings.ApiKey), null).IsSet);
    }

    private HttpApiRequestToolInstanceDisplayDriver CreateHttpDriver()
        => new(SecretServices.Create(_protection, _secrets), AIEndpointPolicies.PublicHosts, new PassThroughStringLocalizer<HttpApiRequestToolInstanceDisplayDriver>());

    private static SecretInputViewModel Choose(string secretName)
        => new() { Source = SecretInputSource.Secret, SecretName = secretName };

    private static UpdateEditorContext CreateContext(object submitted)
        => new(null, string.Empty, false, string.Empty, null, null, new FakeUpdateModel(submitted));
}
