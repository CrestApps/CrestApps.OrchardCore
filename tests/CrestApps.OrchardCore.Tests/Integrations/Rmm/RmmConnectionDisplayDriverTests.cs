using CrestApps.Core.Services;
using CrestApps.OrchardCore.DataConnectors.Models;
using CrestApps.OrchardCore.DataConnectors.Services;
using CrestApps.OrchardCore.Integrations.Rmm;
using CrestApps.OrchardCore.Integrations.Rmm.Drivers;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using CrestApps.OrchardCore.Integrations.Rmm.ViewModels;
using CrestApps.OrchardCore.Tests.DataConnectors.AI;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.SigningKeys;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.Tests.Integrations.Rmm;

/// <summary>
/// The webhook key box of the RMM connection editor: the key is kept with the data connection, protected or as the name
/// of a secret, and a key entered where it can't be kept is reported.
/// </summary>
public sealed class RmmConnectionDisplayDriverTests
{
    private const string TypedKey = "typed-key";
    private const string SecretName = "Rmm.WebhookKey";

    private readonly EphemeralDataProtectionProvider _protection = new();
    private readonly InMemorySecretManager _siteSecrets = new();
    private readonly FakeDataConnectionStore _dataConnections = new();
    private readonly DataConnectionSecretManager _secrets;
    private readonly DataConnection _first = new() { ItemId = "first" };
    private readonly DataConnection _second = new() { ItemId = "second" };

    public RmmConnectionDisplayDriverTests()
    {
        _dataConnections.Add(_first);
        _dataConnections.Add(_second);
        _secrets = new DataConnectionSecretManager(SecretServices.Create(_protection, _siteSecrets), NullLogger<DataConnectionSecretManager>.Instance);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("deleted")]
    public async Task AKeyTyped_WithoutADataConnection_IsAnError(string dataConnectionId)
    {
        var modelState = await SaveAsync(new RmmConnection { DataConnectionId = dataConnectionId }, dataConnectionId, Typed());

        Assert.Contains("Choose a data connection", Assert.Single(modelState.Values.SelectMany(entry => entry.Errors)).ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(_dataConnections.Updated);
    }

    [Fact]
    public async Task NoKey_WithoutADataConnection_IsNoErrorOfTheKey()
    {
        Assert.True((await SaveAsync(new RmmConnection(), dataConnectionId: null, new SecretInputViewModel())).IsValid);
    }

    [Fact]
    public async Task AKeyTyped_IsKeptProtectedWithTheChosenDataConnection()
    {
        var modelState = await SaveAsync(new RmmConnection(), "first", Typed(" " + TypedKey + " "));

        Assert.True(modelState.IsValid);
        Assert.Equal(TypedKey, Read(_first));
        Assert.DoesNotContain(TypedKey, _secrets.GetStored(_first, RmmConstants.WebhookSecretName).ProtectedValue, StringComparison.Ordinal);
        Assert.Equal(["first"], _dataConnections.Updated);
    }

    [Fact]
    public async Task AnEmptyBox_KeepsTheKey_AndSavesNothing()
    {
        _secrets.Set(_first, RmmConstants.WebhookSecretName, "saved-key");

        var modelState = await SaveAsync(new RmmConnection { DataConnectionId = "first" }, "first", new SecretInputViewModel());

        Assert.True(modelState.IsValid);
        Assert.Equal("saved-key", Read(_first));
        Assert.Empty(_dataConnections.Updated);
    }

    [Fact]
    public async Task AChosenSecret_IsKeptByItsName()
    {
        await _siteSecrets.SaveSecretAsync(SecretName, new TextSecret { Text = "secret-key" });

        var modelState = await SaveAsync(new RmmConnection(), "first", Chosen());

        Assert.True(modelState.IsValid);
        Assert.Equal(SecretName, _secrets.GetStored(_first, RmmConstants.WebhookSecretName).SecretName);
        Assert.Equal("secret-key", Read(_first));
    }

    [Fact]
    public async Task Remove_RemovesTheKey()
    {
        _secrets.Set(_first, RmmConstants.WebhookSecretName, "saved-key");

        await SaveAsync(new RmmConnection { DataConnectionId = "first" }, "first", new SecretInputViewModel(), remove: true);

        Assert.False(_secrets.Has(_first, RmmConstants.WebhookSecretName));
        Assert.Equal(["first"], _dataConnections.Updated);
    }

    [Fact]
    public async Task AnotherDataConnection_KeepsItsOwnKey_UnlessOneIsEntered()
    {
        await _siteSecrets.SaveSecretAsync(SecretName, new TextSecret { Text = "secret-key" });
        await SaveAsync(new RmmConnection(), "first", Chosen());
        _secrets.Set(_second, RmmConstants.WebhookSecretName, "second-key");

        // The box still shows the first connection's secret, and its Remove checkbox is about that one.
        await SaveAsync(new RmmConnection { DataConnectionId = "first" }, "second", Chosen(), remove: true);

        Assert.Equal("second-key", Read(_second));
        Assert.Equal("secret-key", Read(_first));

        await SaveAsync(new RmmConnection { DataConnectionId = "first" }, "second", Typed());

        Assert.Equal(TypedKey, Read(_second));
        Assert.Equal("secret-key", Read(_first));
    }

    private static SecretInputViewModel Typed(string value = TypedKey)
        => new() { Value = value };

    private static SecretInputViewModel Chosen()
        => new() { Source = SecretInputSource.Secret, SecretName = SecretName };

    private string Read(DataConnection dataConnection)
        => _secrets.CreateReader(dataConnection).Get(RmmConstants.WebhookSecretName);

    private async Task<ModelStateDictionary> SaveAsync(RmmConnection connection, string dataConnectionId, SecretInputViewModel key, bool remove = false)
    {
        var context = PostedFormUpdateModel.CreateContext(new RmmConnectionViewModel
        {
            Name = "Monitoring",
            DataConnectionId = dataConnectionId,
            WebhookKey = key,
            RemoveWebhookKey = remove,
        });
        var driver = new RmmConnectionDisplayDriver(
            [],
            Mock.Of<ICatalog<TicketDesk>>(),
            _dataConnections,
            _secrets,
            Mock.Of<IServiceProvider>(),
            Mock.Of<IHttpContextAccessor>(),
            Mock.Of<LinkGenerator>(),
            Mock.Of<IStringLocalizerFactory>(),
            new PassThroughStringLocalizer<RmmConnectionDisplayDriver>());

        await driver.UpdateAsync(connection, context);

        return context.Updater.ModelState;
    }
}
