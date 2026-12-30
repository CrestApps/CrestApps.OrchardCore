using System.Security.Claims;
using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.DataSources.AzureAI.Drivers;
using CrestApps.OrchardCore.AI.DataSources.AzureAI.ViewModels;
using CrestApps.OrchardCore.AI.DataSources.Elasticsearch.Drivers;
using CrestApps.OrchardCore.AI.DataSources.Elasticsearch.Models;
using CrestApps.OrchardCore.AI.DataSources.Elasticsearch.ViewModels;
using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.Tests.Modules.AI.DataSources;

/// <summary>
/// The Azure AI Search and Elasticsearch data source editors keep a stored credential that is left blank only while the
/// data source stays on the server it was entered for.
/// </summary>
public sealed class AIDataSourceAddressChangeTests
{
    private const string Url = "https://search.example.com:9200/a";
    private const string CloudId = "main:ZXhhbXBsZS5jb20kYWJj";
    private const string Stored = "stored";

    private readonly EphemeralDataProtectionProvider _protection = new();

    [Theory]
    [InlineData("https://other.example.net", null, false, null)]
    [InlineData("https://own.search.windows.net/", null, true, Stored)]
    [InlineData("https://other.example.net", "new", true, "new")]
    public async Task AzureAISearch_KeepsTheKeyOnItsServerOnly(string endpoint, string apiKey, bool saves, string expected)
    {
        // Arrange
        var dataSource = new AIDataSource { ItemId = "ds-1", Source = AIDataSourceSourceTypes.AzureAISearch };
        dataSource.Put(new AzureAISearchSourceMetadata
        {
            Endpoint = "https://own.search.windows.net",
            AuthenticationType = AzureAISearchSourceMetadata.ApiKeyAuthenticationType,
            IndexName = "hotels",
            ApiKey = Protect(Stored),
        });

        var driver = new AzureAISearchAIDataSourceDisplayDriver(SecretServices.Create(_protection), CreatePicker(), AIEndpointPolicies.PublicHosts, new PassThroughStringLocalizer<AzureAISearchAIDataSourceDisplayDriver>());
        var context = PostedFormUpdateModel.CreateContext(new EditAzureAISearchAIDataSourceViewModel
        {
            Endpoint = endpoint,
            AuthenticationType = AzureAISearchSourceMetadata.ApiKeyAuthenticationType,
            IndexName = "hotels",
            ApiKey = new SecretInputViewModel { Value = apiKey },
        });

        // Act
        await driver.UpdateAsync(dataSource, context);

        // Assert
        var metadata = dataSource.GetOrCreate<AzureAISearchSourceMetadata>();
        AssertSaved(context, nameof(EditAzureAISearchAIDataSourceViewModel.ApiKey), saves);
        Assert.Equal(expected, Unprotect(metadata.ApiKey));
        Assert.Equal(endpoint, metadata.Endpoint);
    }

    [Theory]
    [InlineData(ElasticsearchSourceMetadata.BasicAuthenticationType, nameof(EditElasticsearchAIDataSourceViewModel.Password))]
    [InlineData(ElasticsearchSourceMetadata.ApiKeyAuthenticationType, nameof(EditElasticsearchAIDataSourceViewModel.ApiKey))]
    [InlineData(ElasticsearchSourceMetadata.KeyIdAndKeyAuthenticationType, nameof(EditElasticsearchAIDataSourceViewModel.ApiKey))]
    [InlineData(ElasticsearchSourceMetadata.Base64ApiKeyAuthenticationType, nameof(EditElasticsearchAIDataSourceViewModel.Base64ApiKey))]
    public async Task Elasticsearch_KeepsEachCredentialOnItsServerOnly(string authenticationType, string field)
    {
        // Act
        var moved = await SaveElasticsearchAsync(authenticationType, new() { Url = Url }, new() { Url = "https://other.example.net:9200/a" });
        var samePath = await SaveElasticsearchAsync(authenticationType, new() { Url = Url }, new() { Url = "https://search.example.com:9200/b" });
        var newSecret = await SaveElasticsearchAsync(authenticationType, new() { Url = Url }, new() { Url = "https://other.example.net:9200/a", Password = NewSecret(), ApiKey = NewSecret(), Base64ApiKey = NewSecret() });

        // Assert
        AssertSaved(moved.Context, field, saves: false);
        Assert.Null(GetSecret(moved.Metadata));
        Assert.Equal("https://other.example.net:9200/a", moved.Metadata.Url);

        AssertSaved(samePath.Context, field, saves: true);
        Assert.Equal(Stored, GetSecret(samePath.Metadata));

        AssertSaved(newSecret.Context, field, saves: true);
        Assert.Equal("new", GetSecret(newSecret.Metadata));
    }

    [Theory]
    [InlineData("other:b3RoZXIuZXhhbXBsZS5uZXQkeHl6", null, false)]
    [InlineData(null, "https://other.example.net:9200", false)]
    [InlineData(" main:ZXhhbXBsZS5jb20kYWJj ", null, true)]
    public async Task Elasticsearch_TreatsTheCloudIdAsAnAddress(string cloudId, string url, bool saves)
    {
        // Act
        var saved = await SaveElasticsearchAsync(ElasticsearchSourceMetadata.ApiKeyAuthenticationType, new() { CloudId = CloudId }, new() { CloudId = cloudId, Url = url });

        // Assert
        AssertSaved(saved.Context, nameof(EditElasticsearchAIDataSourceViewModel.ApiKey), saves);
        Assert.Equal(saves ? Stored : null, GetSecret(saved.Metadata));
    }

    [Fact]
    public async Task Elasticsearch_MovingFromAUrlToACloudId_AsksForTheKeyAgain()
    {
        // Act
        var saved = await SaveElasticsearchAsync(ElasticsearchSourceMetadata.ApiKeyAuthenticationType, new() { Url = Url }, new() { CloudId = CloudId });

        // Assert
        AssertSaved(saved.Context, nameof(EditElasticsearchAIDataSourceViewModel.ApiKey), saves: false);
        Assert.Null(GetSecret(saved.Metadata));
    }

    private async Task<(UpdateEditorContext Context, ElasticsearchSourceMetadata Metadata)> SaveElasticsearchAsync(
        string authenticationType,
        ElasticsearchSourceMetadata stored,
        EditElasticsearchAIDataSourceViewModel posted)
    {
        stored.EnvironmentType = GetEnvironmentType(stored.CloudId);
        stored.AuthenticationType = authenticationType;
        stored.IndexName = "articles";
        stored.Username = "elastic";
        stored.ApiKeyId = "id";
        stored.Password = Protect(Stored);
        stored.ApiKey = Protect(Stored);
        stored.Base64ApiKey = Protect(Stored);

        var dataSource = new AIDataSource { ItemId = "ds-2", Source = AIDataSourceSourceTypes.Elasticsearch };
        dataSource.Put(stored);

        posted.EnvironmentType = GetEnvironmentType(posted.CloudId);
        posted.AuthenticationType = authenticationType;
        posted.IndexName = "articles";
        posted.Username = "elastic";
        posted.ApiKeyId = "id";

        var driver = new ElasticsearchAIDataSourceDisplayDriver(SecretServices.Create(_protection), Options.Create(new ElasticsearchDataSourceOptions()), CreatePicker(), AIEndpointPolicies.PublicHosts, new PassThroughStringLocalizer<ElasticsearchAIDataSourceDisplayDriver>());
        var context = PostedFormUpdateModel.CreateContext(posted);

        await driver.UpdateAsync(dataSource, context);

        return (context, dataSource.GetOrCreate<ElasticsearchSourceMetadata>());
    }

    private static SecretInputViewModel NewSecret()
        => new() { Value = "new" };

    private static string GetEnvironmentType(string cloudId)
        => cloudId is null ? ElasticsearchSourceMetadata.SelfManagedEnvironmentType : ElasticsearchSourceMetadata.CloudHostedEnvironmentType;

    // The editor stores only the credential of the chosen authentication type.
    private string GetSecret(ElasticsearchSourceMetadata metadata)
        => Unprotect(metadata.Password ?? metadata.ApiKey ?? metadata.Base64ApiKey);

    private static void AssertSaved(UpdateEditorContext context, string field, bool saves)
    {
        Assert.Equal(saves, context.Updater.ModelState.IsValid);

        if (!saves)
        {
            var error = Assert.Single(context.Updater.ModelState[field].Errors);
            Assert.StartsWith("The address changed to another server", error.ErrorMessage, StringComparison.Ordinal);
        }
    }

    private string Protect(string value)
        => _protection.CreateProtector(AIDataSourceProtectionConstants.SourceSecretPurpose).Protect(value);

    private string Unprotect(string value)
        => string.IsNullOrEmpty(value) ? null : _protection.CreateProtector(AIDataSourceProtectionConstants.SourceSecretPurpose).Unprotect(value);

    private static AIDataSourceConnectionPicker CreatePicker()
    {
        var authorization = new Mock<IAuthorizationService>();
        authorization
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync(AuthorizationResult.Success());

        var accessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity("test")) } };

        return new AIDataSourceConnectionPicker(authorization.Object, accessor, new PassThroughStringLocalizer<AIDataSourceConnectionPicker>(), Mock.Of<IDataConnectionResolver>());
    }
}
