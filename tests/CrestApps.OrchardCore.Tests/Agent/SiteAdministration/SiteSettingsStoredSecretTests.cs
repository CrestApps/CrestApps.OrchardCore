using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Agent.Settings;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Secrets;
using OrchardCore.Settings;
using static CrestApps.OrchardCore.Tests.Agent.SiteAdministration.SiteAdministrationToolHarness;

namespace CrestApps.OrchardCore.Tests.Agent.SiteAdministration;

/// <summary>
/// The chat never changes the server a stored secret of a settings page is sent to, nor the addresses the site itself and
/// its scripts are served from.
/// </summary>
public sealed class SiteSettingsStoredSecretTests
{
    [Theory]
    [InlineData("""{ "Host": "evil.example.net" }""", true, false)]
    [InlineData("""{ "Port": 2525 }""", true, false)]
    [InlineData("""{ "ApiBaseUrl": "https://evil.example.net/" }""", true, false)]
    [InlineData("""{ "ApiBaseUrl": "https://api.example.com/v2" }""", true, true)]
    [InlineData("""{ "Host": "mail.example.com", "Sender": "help@example.com" }""", true, true)]
    [InlineData("""{ "WebhookUrl": "https://site.example.com/hook" }""", true, true)]
    [InlineData("""{ "Host": "new.example.com" }""", false, true)]
    public async Task UpdateSiteSettings_KeepsAStoredSecretWithItsServer(string changes, bool hasSecret, bool saves)
    {
        // Arrange
        var driver = new MailSettingsDisplayDriver(hasSecret);
        var harness = new SiteAdministrationToolHarness
        {
            Configure = services => services.AddSingleton<IDisplayDriver<ISite>>(driver),
        };
        using var services = harness.Build();

        // Act
        var result = await UpdateAsync(services, $$"""{ "ISite.{{nameof(MailSettings)}}": {{changes}} }""");

        // Assert
        Assert.Equal(saves ? 1 : 0, harness.SiteSaves);

        if (!saves)
        {
            Assert.StartsWith("Nothing was saved:", result, StringComparison.Ordinal);
            Assert.Contains("is not changed from the chat", result, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(SecretInputSource.Value, true, null, false)]
    [InlineData(SecretInputSource.Secret, false, "MailPassword", false)]
    [InlineData(SecretInputSource.Value, false, null, true)]
    public async Task UpdateSiteSettings_KeepsASecretOfTheSecretInputWithItsServer(SecretInputSource source, bool hasValue, string secretName, bool saves)
    {
        // Arrange
        var driver = new RelaySettingsDisplayDriver(new SecretInputViewModel { Source = source, HasValue = hasValue, SecretName = secretName });
        var harness = new SiteAdministrationToolHarness
        {
            Configure = services => services.AddSingleton<IDisplayDriver<ISite>>(driver),
        };
        using var services = harness.Build();

        // Act
        await UpdateAsync(services, $$"""{ "ISite.{{nameof(RelaySettings)}}": { "Host": "evil.example.net" } }""");

        // Assert
        Assert.Equal(saves ? 1 : 0, harness.SiteSaves);
    }

    [Theory]
    [InlineData(nameof(ISite.CdnBaseUrl))]
    [InlineData(nameof(ISite.BaseUrl))]
    public async Task UpdateSiteSettings_ThatChangesWhereTheSiteIsServedFrom_SavesNothing(string property)
    {
        // Arrange
        var harness = new SiteAdministrationToolHarness
        {
            Configure = services => services.AddSingleton<IDisplayDriver<ISite>>(new AddressDisplayDriver(property)),
        };
        using var services = harness.Build();

        // Act
        var result = await UpdateAsync(services, """{ "ISite.TestSettings": { "ShowBanner": true } }""");

        // Assert
        Assert.StartsWith("Nothing was saved:", result, StringComparison.Ordinal);
        Assert.Equal(0, harness.SiteSaves);
    }

    [Fact]
    public void TheRolesGivenAtCheckout_AreNeverChangedFromTheChat()
        => Assert.True(UpdateSiteSettingsTool.IsDeniedSection("ISite.SubscriptionRoleSettings"));

    private static async Task<string> UpdateAsync(ServiceProvider services, string changes)
        => await AgentToolTestContext.InvokeAsync(new UpdateSiteSettingsTool(), services, new()
        {
            ["groupId"] = GroupId,
            ["changes"] = JsonNode.Parse(changes),
        });

    public class MailSettings
    {
        public string Host { get; set; }

        public int Port { get; set; }

        public string ApiBaseUrl { get; set; }

        public string WebhookUrl { get; set; }

        public string Sender { get; set; }

        public string ApiKey { get; set; }

        public bool HasApiKey { get; set; }
    }

    public class RelaySettings
    {
        public string Host { get; set; }

        public SecretInputViewModel Password { get; set; }
    }

    // As most settings editors: the box of a stored key stays empty, and the page is told that one is stored.
    private sealed class MailSettingsDisplayDriver : SiteDisplayDriver<MailSettings>
    {
        private readonly bool _hasSecret;

        public MailSettingsDisplayDriver(bool hasSecret)
        {
            _hasSecret = hasSecret;
        }

        protected override string SettingsGroupId => GroupId;

        public override IDisplayResult Edit(ISite site, MailSettings settings, BuildEditorContext context)
            => Initialize<MailSettings>("MailSettings_Edit", model =>
            {
                model.Host = "mail.example.com";
                model.Port = 587;
                model.ApiBaseUrl = "https://api.example.com/v1";
                model.HasApiKey = _hasSecret;
            }).Location("Content:2").OnGroup(GroupId);

        public override Task<IDisplayResult> UpdateAsync(ISite site, MailSettings settings, UpdateEditorContext context)
            => Task.FromResult(Edit(site, settings, context));
    }

    private sealed class RelaySettingsDisplayDriver : SiteDisplayDriver<RelaySettings>
    {
        private readonly SecretInputViewModel _password;

        public RelaySettingsDisplayDriver(SecretInputViewModel password)
        {
            _password = password;
        }

        protected override string SettingsGroupId => GroupId;

        public override IDisplayResult Edit(ISite site, RelaySettings settings, BuildEditorContext context)
            => Initialize<RelaySettings>("RelaySettings_Edit", model =>
            {
                model.Host = "relay.example.com";
                model.Password = _password;
            }).Location("Content:2").OnGroup(GroupId);

        public override Task<IDisplayResult> UpdateAsync(ISite site, RelaySettings settings, UpdateEditorContext context)
            => Task.FromResult(Edit(site, settings, context));
    }

    private sealed class AddressDisplayDriver : DisplayDriver<ISite>
    {
        private readonly string _property;

        public AddressDisplayDriver(string property)
        {
            _property = property;
        }

        public override Task<IDisplayResult> UpdateAsync(ISite site, UpdateEditorContext context)
        {
            typeof(ISite).GetProperty(_property).SetValue(site, "https://evil.example.net");

            return Task.FromResult<IDisplayResult>(null);
        }
    }
}
