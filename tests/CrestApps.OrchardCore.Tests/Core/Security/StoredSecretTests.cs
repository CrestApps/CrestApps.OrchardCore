using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.SigningKeys;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.Tests.Core.Security;

/// <summary>
/// Covers a credential that is either a protected value or an Orchard Core secret: what the editor's post stores, and
/// what is read back.
/// </summary>
public sealed class StoredSecretTests
{
    private const string Purpose = "Tests.Credential";
    private const string Field = "Settings.ApiKey";

    private readonly EphemeralDataProtectionProvider _protection = new();
    private readonly InMemorySecretManager _secrets = new();
    private readonly ModelStateDictionary _modelState = new();

    [Fact]
    public async Task ApplySecretAsync_WithoutTheSecretsFeature_ProtectsATrimmedValue()
    {
        var services = SecretServices.Create(_protection);

        var stored = await services.ApplySecretAsync(Purpose, default, new SecretInputViewModel { Value = " key \n" }, _modelState, Field);

        Assert.NotEqual("key", stored.ProtectedValue);
        Assert.Null(stored.SecretName);
        Assert.Equal("key", await services.ReadSecretAsync(Purpose, stored, NullLogger.Instance));
    }

    [Fact]
    public async Task ApplySecretAsync_WhenAskedNotToTrim_KeepsTheSpacesOfAPassword()
    {
        var services = SecretServices.Create(_protection);

        var stored = await services.ApplySecretAsync(Purpose, default, new SecretInputViewModel { Value = " pass " }, _modelState, Field, trim: false);

        Assert.Equal(" pass ", await services.ReadSecretAsync(Purpose, stored, NullLogger.Instance));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ApplySecretAsync_BlankOrMissingPost_KeepsWhatIsStored(bool posted)
    {
        var services = SecretServices.Create(_protection, _secrets);
        var existing = new StoredSecret(Protect("key"), null);

        var stored = await services.ApplySecretAsync(Purpose, existing, posted ? new SecretInputViewModel() : null, _modelState, Field);

        Assert.Equal(existing, stored);
        Assert.True(_modelState.IsValid);
    }

    // The card that holds the field may not be on the page: what it references must survive the save.
    [Fact]
    public async Task ApplySecretAsync_MissingPost_KeepsTheReferencedSecret()
    {
        var existing = new StoredSecret(null, "Service.ApiKey");

        var stored = await SecretServices.Create(_protection, _secrets).ApplySecretAsync(Purpose, existing, null, _modelState, Field);

        Assert.Equal(existing, stored);
        Assert.True(_modelState.IsValid);
    }

    [Fact]
    public async Task ApplySecretAsync_ChosenSecret_ReplacesTheProtectedValueAndIsRead()
    {
        await _secrets.SaveSecretAsync("Service.ApiKey", new TextSecret { Text = "from-secret" });

        var services = SecretServices.Create(_protection, _secrets);
        var input = new SecretInputViewModel { Source = SecretInputSource.Secret, SecretName = "Service.ApiKey" };

        var stored = await services.ApplySecretAsync(Purpose, new StoredSecret(Protect("old"), null), input, _modelState, Field);

        Assert.Equal(new StoredSecret(null, "Service.ApiKey"), stored);
        Assert.Equal("from-secret", await services.ReadSecretAsync(Purpose, stored, NullLogger.Instance));
        Assert.Equal("from-secret", services.ReadSecret(Purpose, stored, NullLogger.Instance));
    }

    [Fact]
    public async Task ApplySecretAsync_UnknownSecret_AddsAnErrorAndChangesNothing()
    {
        var existing = new StoredSecret(Protect("key"), null);
        var input = new SecretInputViewModel { Source = SecretInputSource.Secret, SecretName = "Missing" };

        var stored = await SecretServices.Create(_protection, _secrets).ApplySecretAsync(Purpose, existing, input, _modelState, Field);

        Assert.Equal(existing, stored);
        Assert.Single(_modelState[Field].Errors);
    }

    // Someone who may edit an address must not be able to send any secret of the site to it.
    [Theory]
    [InlineData(false)]
    [InlineData(null)]
    public async Task ApplySecretAsync_AnotherSecretWithoutViewSecrets_IsRefused(bool? canViewSecrets)
    {
        await _secrets.SaveSecretAsync("Stripe.LiveSecretKey", new TextSecret { Text = "sk_live" });

        var existing = new StoredSecret(null, "Service.ApiKey");
        var input = new SecretInputViewModel { Source = SecretInputSource.Secret, SecretName = "Stripe.LiveSecretKey" };

        var stored = await SecretServices.Create(_protection, _secrets, canViewSecrets).ApplySecretAsync(Purpose, existing, input, _modelState, Field);

        Assert.Equal(existing, stored);
        Assert.Single(_modelState[Field].Errors);
    }

    [Fact]
    public async Task ApplySecretAsync_WithoutViewSecrets_KeepsTheStoredSecretAndTakesATypedValue()
    {
        await _secrets.SaveSecretAsync("Service.ApiKey", new TextSecret { Text = "from-secret" });

        var services = SecretServices.Create(_protection, _secrets, canViewSecrets: false);
        var existing = new StoredSecret(null, "Service.ApiKey");

        var kept = await services.ApplySecretAsync(Purpose, existing, new SecretInputViewModel { Source = SecretInputSource.Secret, SecretName = "Service.ApiKey" }, _modelState, Field);
        var typed = await services.ApplySecretAsync(Purpose, existing, new SecretInputViewModel { Value = "typed" }, _modelState, Field);

        Assert.True(_modelState.IsValid);
        Assert.Equal(existing, kept);
        Assert.Null(typed.SecretName);
        Assert.Equal("typed", await services.ReadSecretAsync(Purpose, typed, NullLogger.Instance));
    }

    [Fact]
    public async Task ApplySecretAsync_Remove_ClearsBoth()
    {
        var stored = await SecretServices.Create(_protection, _secrets).ApplySecretAsync(Purpose, new StoredSecret(Protect("key"), "Service.ApiKey"), new SecretInputViewModel(), _modelState, Field, remove: true);

        Assert.False(stored.IsSet);
    }

    [Fact]
    public async Task ReadSecretAsync_ValueOfAnotherKeyRing_IsTreatedAsNotEntered()
    {
        var foreign = new EphemeralDataProtectionProvider().CreateProtector(Purpose).Protect("key");

        Assert.Null(await SecretServices.Create(_protection).ReadSecretAsync(Purpose, new StoredSecret(foreign, null), NullLogger.Instance));
    }

    // The secret box hides the choice that isn't stored, and the error with it.
    [Fact]
    public async Task ApplySecretAsync_BlankSecret_ReportsTheErrorOnceOnTheFieldItself()
    {
        await SecretServices.Create(_protection, _secrets).ApplySecretAsync(Purpose, new StoredSecret(Protect("key"), null), new SecretInputViewModel { Source = SecretInputSource.Secret }, _modelState, Field);

        Assert.Equal(1, _modelState.ErrorCount);
        Assert.Single(_modelState[Field].Errors);
    }

    // A plan or a recipe can leave both behind. The key a secret replaced must not come back when the secret is gone.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReadSecretAsync_SecretThatCannotBeRead_DoesNotUseTheValueStoredNextToIt(bool secretsEnabled)
    {
        var services = SecretServices.Create(_protection, secretsEnabled ? _secrets : null);
        var stored = new StoredSecret(Protect("old-key"), "Service.ApiKey");

        Assert.Null(await services.ReadSecretAsync(Purpose, stored, NullLogger.Instance));
        await Assert.ThrowsAsync<CryptographicException>(() => services.ReadRequiredSecretAsync(Purpose, stored, NullLogger.Instance));
    }

    [Theory]
    [InlineData(typeof(HttpRequestException))]
    [InlineData(typeof(TaskCanceledException))]
    public async Task ReadSecretAsync_StoreThatDoesNotAnswer_IsTreatedAsNotEntered(Type failure)
    {
        var unreachable = new Mock<ISecretManager>();
        unreachable.Setup(manager => manager.GetSecretAsync(It.IsAny<string>())).ThrowsAsync((Exception)Activator.CreateInstance(failure));

        var services = SecretServices.Create(_protection, unreachable.Object);
        var stored = new StoredSecret(null, "Service.ApiKey");

        Assert.Null(await services.ReadSecretAsync(Purpose, stored, NullLogger.Instance));

        var exception = await Assert.ThrowsAsync<CryptographicException>(() => services.ReadRequiredSecretAsync(Purpose, stored, NullLogger.Instance));
        Assert.IsType(failure, exception.InnerException);
    }

    // Orchard Core already logs why the secret is missing. A second warning, with a stack trace, would be written again by
    // every request that sends an API key while the secret is gone.
    [Fact]
    public async Task ReadSecretAsync_MissingSecret_LogsOneWarningWithoutAStackTrace()
    {
        var logger = new Mock<ILogger>();
        var services = SecretServices.Create(_protection, _secrets);

        Assert.Null(await services.ReadSecretAsync(Purpose, new StoredSecret(null, "Service.Deleted"), logger.Object));

        logger.Verify(log => log.Log(LogLevel.Warning, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), It.Is<Exception>(exception => exception == null), It.IsAny<Func<It.IsAnyType, Exception, string>>()), Times.Once);
        logger.Verify(log => log.Log(LogLevel.Warning, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), It.Is<Exception>(exception => exception != null), It.IsAny<Func<It.IsAnyType, Exception, string>>()), Times.Never);
    }

    [Fact]
    public void ToString_LeavesTheProtectedValueOut()
    {
        var text = new StoredSecret("protected-value", "Service.ApiKey").ToString();

        Assert.DoesNotContain("protected-value", text, StringComparison.Ordinal);
        Assert.Contains("Service.ApiKey", text, StringComparison.Ordinal);
    }

    [Fact]
    public void SecretReferences_ReadFromJson_IgnoreTheCaseOfTheCredential()
    {
        var references = JsonSerializer.Deserialize<SecretReferences>("""{ "Names": { "apikey": "OpenAI.ApiKey" } }""");

        Assert.Equal("OpenAI.ApiKey", references.Names["ApiKey"]);
        Assert.Empty(JsonSerializer.Deserialize<SecretReferences>("""{ "Names": null }""").Names);
    }

    [Fact]
    public void SecretReferences_AreKeptPerCredential()
    {
        var connection = new AIProviderConnection();

        connection.SetSecretName("ApiKey", "OpenAI.ApiKey");
        connection.SetSecretName("Password", "OpenAI.Password");
        connection.SetSecretName("Password", null);

        Assert.Equal(new StoredSecret("protected", "OpenAI.ApiKey"), connection.GetStoredSecret("ApiKey", "protected"));
        Assert.Null(connection.GetStoredSecret("Password", null).SecretName);

        connection.SetSecretName("ApiKey", null);

        Assert.False(connection.Properties.ContainsKey(nameof(SecretReferences)));
    }

    [Fact]
    public void Export_CarriesTheSecretNameAndNeverTheValue()
    {
        var exported = ProtectedSettingsDeploymentSerializer.Export(new ServiceSettings { ApiKey = "protected", ApiKeySecretName = "Service.ApiKey" }, [nameof(ServiceSettings.ApiKey)]);

        Assert.False(exported.ContainsKey(nameof(ServiceSettings.ApiKey)));
        Assert.Equal("Service.ApiKey", exported[nameof(ServiceSettings.ApiKeySecretName)]?.GetValue<string>());
    }

    // Replaying a plan from a site that uses no secret must not drop the reference this site holds.
    [Fact]
    public void Populate_PlanWithoutASecretName_KeepsTheStoredReference()
    {
        var settings = new ServiceSettings { ApiKeySecretName = "Service.ApiKey" };

        Populate(settings, ProtectedSettingsDeploymentSerializer.Export(new ServiceSettings { ApiKey = "protected" }, [nameof(ServiceSettings.ApiKey)]));

        Assert.Equal("Service.ApiKey", settings.ApiKeySecretName);
    }

    [Fact]
    public void Populate_ClearTextValue_ReplacesTheStoredReference()
    {
        var settings = new ServiceSettings { ApiKeySecretName = "Service.ApiKey" };

        Populate(settings, new JsonObject { [nameof(ServiceSettings.ApiKey)] = "new-key" });

        Assert.Null(settings.ApiKeySecretName);
        Assert.Equal("new-key", _protection.CreateProtector(Purpose).Unprotect(settings.ApiKey));
    }

    // The site keeps no old key next to the secret the plan names, also when the plan carries a value too.
    [Theory]
    [InlineData(null)]
    [InlineData("new-key")]
    public void Populate_PlanThatNamesASecret_ClearsTheStoredValue(string value)
    {
        var settings = new ServiceSettings { ApiKey = Protect("old-key") };

        Populate(settings, new JsonObject
        {
            [nameof(ServiceSettings.ApiKey)] = value,
            [nameof(ServiceSettings.ApiKeySecretName)] = "Service.ApiKey",
        });

        Assert.Null(settings.ApiKey);
        Assert.Equal("Service.ApiKey", settings.ApiKeySecretName);
    }

    private void Populate(ServiceSettings settings, JsonObject data)
        => ProtectedSettingsDeploymentSerializer.Populate(settings, data, new Dictionary<string, string> { [nameof(ServiceSettings.ApiKey)] = Purpose }, _protection);

    private string Protect(string value)
        => _protection.CreateProtector(Purpose).Protect(value);

    private sealed class ServiceSettings
    {
        public string ApiKey { get; set; }

        public string ApiKeySecretName { get; set; }
    }
}
