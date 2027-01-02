using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Claude.Models;
using CrestApps.Core.AI.Claude.Services;
using CrestApps.Core.AI.Copilot.Models;
using CrestApps.OrchardCore.AI.Chat.Claude;
using CrestApps.OrchardCore.AI.Chat.Claude.Drivers;
using CrestApps.OrchardCore.AI.Chat.Claude.ViewModels;
using CrestApps.OrchardCore.AI.Chat.Copilot;
using CrestApps.OrchardCore.AI.Chat.Copilot.Drivers;
using CrestApps.OrchardCore.AI.Chat.Copilot.Services;
using CrestApps.OrchardCore.AI.Chat.Copilot.Settings;
using CrestApps.OrchardCore.AI.Chat.Copilot.ViewModels;
using CrestApps.OrchardCore.Asterisk.Drivers;
using CrestApps.OrchardCore.Asterisk.Models;
using CrestApps.OrchardCore.Asterisk.Services;
using CrestApps.OrchardCore.Asterisk.ViewModels;
using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.DataConnectors.Connectors.Http;
using CrestApps.OrchardCore.DataConnectors.Drivers;
using CrestApps.OrchardCore.DataConnectors.Http;
using CrestApps.OrchardCore.DataConnectors.Models;
using CrestApps.OrchardCore.DataConnectors.Services;
using CrestApps.OrchardCore.DataConnectors.ViewModels;
using CrestApps.OrchardCore.Stripe.Core;
using CrestApps.OrchardCore.Stripe.Drivers;
using CrestApps.OrchardCore.Stripe.Models;
using CrestApps.OrchardCore.Stripe.Services;
using CrestApps.OrchardCore.Stripe.ViewModels;
using CrestApps.OrchardCore.Telephony.Models;
using CrestApps.OrchardCore.Telnyx.Drivers;
using CrestApps.OrchardCore.Telnyx.Models;
using CrestApps.OrchardCore.Telnyx.Services;
using CrestApps.OrchardCore.Telnyx.ViewModels;
using CrestApps.OrchardCore.Tests.DataConnectors.AI;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Framework.Mvc;
using CrestApps.OrchardCore.Tests.OutboundRules;
using CrestApps.OrchardCore.Tests.SigningKeys;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Entities;
using OrchardCore.Environment.Options;
using OrchardCore.Environment.Shell;
using OrchardCore.Secrets;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Core.Security;

/// <summary>
/// Covers the way from an editor to the code that uses the credential, with the Secrets feature on and off: what the
/// editor stores, and what the provider then gets.
/// </summary>
public sealed class SecretSettingsEditorTests
{
    private const string SecretName = "Provider.Credential";

    // Stripe refuses a key without its prefix; to the others it is a credential as any other.
    private const string SecretValue = "sk_live_secret";
    private const string TypedValue = "sk_live_typed";

    // These read the credential into options that live until the settings are saved.
    private static readonly string[] _optionsEditors = ["Stripe", "Telnyx voice", "Telnyx SMS", "Copilot"];

    private static readonly Dictionary<string, Func<Editor>> _editors = new()
    {
        ["Stripe"] = () => new StripeEditor(),
        ["Telnyx voice"] = () => new TelnyxEditor(),
        ["Telnyx SMS"] = () => new TelnyxSmsEditor(),
        ["Asterisk"] = () => new AsteriskEditor(),
        ["Claude"] = () => new ClaudeEditor(),
        ["Copilot"] = () => new CopilotEditor(),
        ["HTTP data connection"] = () => new HttpConnectionEditor(),
    };

    public static TheoryData<string> Editors
        => [.. _editors.Keys];

    public static TheoryData<string> OptionsEditors
        => [.. _optionsEditors];

    private readonly EphemeralDataProtectionProvider _protection = new();
    private readonly InMemorySecretManager _secrets = new();

    [Theory]
    [MemberData(nameof(Editors))]
    public async Task ChosenSecret_IsStoredByItsNameAndUsed_UntilItIsDeleted(string name)
    {
        var editor = CreateEditor(name);

        await ChooseSecretAsync(editor);

        Assert.Contains(SecretName, editor.Stored(), StringComparison.Ordinal);
        Assert.DoesNotContain(SecretValue, editor.Stored(), StringComparison.Ordinal);
        Assert.Equal(SecretValue, await editor.ReadAsync());

        // Saving the page again with the secret it shows changes nothing.
        var stored = editor.Stored();

        Assert.True((await editor.SaveAsync(Choose())).IsValid);
        Assert.Equal(stored, editor.Stored());

        await _secrets.RemoveSecretAsync(SecretName);

        Assert.True(string.IsNullOrEmpty(await editor.ReadAsync()));
    }

    [Theory]
    [MemberData(nameof(Editors))]
    public async Task SecretsTurnedOff_ABlankSaveKeepsTheName_AndATypedValueReplacesIt(string name)
    {
        var editor = CreateEditor(name);

        await ChooseSecretAsync(editor);

        editor.Services = SecretServices.Create(_protection);

        Assert.True(string.IsNullOrEmpty(await editor.ReadAsync()));

        Assert.True((await editor.SaveAsync(new SecretInputViewModel())).IsValid);
        Assert.Contains(SecretName, editor.Stored(), StringComparison.Ordinal);

        Assert.True((await editor.SaveAsync(new SecretInputViewModel { Value = TypedValue })).IsValid);
        Assert.DoesNotContain(SecretName, editor.Stored(), StringComparison.Ordinal);
        Assert.DoesNotContain(TypedValue, editor.Stored(), StringComparison.Ordinal);
        Assert.Equal(TypedValue, await editor.ReadAsync());
    }

    [Theory]
    [MemberData(nameof(OptionsEditors))]
    public async Task SavingThePageAgain_RefreshesTheOptions_SoAChangedSecretIsUsed(string name)
    {
        var editor = CreateEditor(name);

        await ChooseSecretAsync(editor);

        editor.Notifier.Invocations.Clear();

        Assert.True((await editor.SaveAsync(Choose())).IsValid);
        Assert.NotEmpty(editor.Notifier.Invocations);
    }

    // Not asynchronous: the request the services are created with would end with the method.
    private Editor CreateEditor(string name)
    {
        var editor = _editors[name]();

        editor.Services = SecretServices.Create(_protection, _secrets);

        return editor;
    }

    private async Task ChooseSecretAsync(Editor editor)
    {
        await _secrets.SaveSecretAsync(SecretName, new TextSecret { Text = SecretValue });

        Assert.True((await editor.SaveAsync(Choose())).IsValid);
    }

    private static SecretInputViewModel Choose()
        => new() { Source = SecretInputSource.Secret, SecretName = SecretName };

    private abstract class Editor
    {
        public IServiceProvider Services { get; set; }

        public Mock<IOptionsUpdateNotifier> Notifier { get; } = new() { DefaultValue = DefaultValue.Mock };

        public abstract Task<ModelStateDictionary> SaveAsync(SecretInputViewModel posted);

        public abstract string Stored();

        public abstract Task<string> ReadAsync();
    }

    // The site is written to JSON and read back after each save, as it is in the database: a site keeps the settings objects
    // it handed out, so only what was saved counts.
    private abstract class SettingsEditor<TSettings> : Editor
        where TSettings : class, new()
    {
        protected SiteSettings Site { get; private set; } = new();

        protected ISiteService SiteService
            => Mock.Of<ISiteService>(service => service.GetSiteSettingsAsync() == Task.FromResult<ISite>(Site));

        protected abstract object CreatePost(SecretInputViewModel posted);

        protected abstract SiteDisplayDriver<TSettings> CreateDriver();

        public override async Task<ModelStateDictionary> SaveAsync(SecretInputViewModel posted)
        {
            var settings = Site.GetOrCreate<TSettings>();
            var context = PostedFormUpdateModel.CreateContext(CreatePost(posted));

            await CreateDriver().UpdateAsync(Site, settings, context);

            Site.Put(settings);
            Site = new SiteSettings { Properties = JsonNode.Parse(Site.Properties.ToJsonString()).AsObject() };

            return context.Updater.ModelState;
        }

        public override string Stored()
            => Site.Properties.ToJsonString();

        // The request the services were created with: the accessor holds one request for the whole test.
        protected IHttpContextAccessor HttpContextAccessor
            => Services.GetRequiredService<IHttpContextAccessor>();

        protected static IAuthorizationService AuthorizationService
        {
            get
            {
                var authorizationService = new Mock<IAuthorizationService>();

                authorizationService
                    .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
                    .ReturnsAsync(AuthorizationResult.Success());

                return authorizationService.Object;
            }
        }

        protected static TestShellConfiguration ShellConfiguration
            => new(new ConfigurationBuilder().Build());

        protected static T Configure<T>(IConfigureOptions<T> configuration)
            where T : class, new()
        {
            var options = new T();

            configuration.Configure(options);

            return options;
        }
    }

    private sealed class StripeEditor : SettingsEditor<StripeSettings>
    {
        protected override object CreatePost(SecretInputViewModel posted)
            => new StripeSettingsViewModel { IsLive = true, LivePrivateSecret = posted };

        protected override SiteDisplayDriver<StripeSettings> CreateDriver()
            => new StripeSettingsDisplayDriver(AuthorizationService, HttpContextAccessor, Services, Notifier.Object, Options.Create(new StripeConfigurationOptions()), new PassThroughStringLocalizer<StripeSettingsDisplayDriver>());

        public override Task<string> ReadAsync()
            => Task.FromResult(Configure(new StripeOptionsConfiguration(SiteService, Services, Options.Create(new StripeConfigurationOptions()), NullLogger<StripeOptionsConfiguration>.Instance)).ApiKey);
    }

    private sealed class TelnyxEditor : SettingsEditor<TelnyxSettings>
    {
        protected override object CreatePost(SecretInputViewModel posted)
            => new TelnyxSettingsViewModel { IsEnabled = true, ApiKey = posted };

        protected override SiteDisplayDriver<TelnyxSettings> CreateDriver()
            => new TelnyxSettingsDisplayDriver(Notifier.Object, HttpContextAccessor, AuthorizationService, new EphemeralDataProtectionProvider(), Services, Mock.Of<INotifier>(), [], Mock.Of<IHtmlLocalizer<TelnyxSettingsDisplayDriver>>(), new PassThroughStringLocalizer<TelnyxSettingsDisplayDriver>());

        public override Task<string> ReadAsync()
            => Task.FromResult(Configure(new TelnyxOptionsConfigurations(SiteService, Services, NullLogger<TelnyxOptionsConfigurations>.Instance)).ApiKey);
    }

    private sealed class TelnyxSmsEditor : SettingsEditor<TelnyxSmsSettings>
    {
        protected override object CreatePost(SecretInputViewModel posted)
            => new TelnyxSmsSettingsViewModel { IsEnabled = true, ApiKey = posted };

        protected override SiteDisplayDriver<TelnyxSmsSettings> CreateDriver()
            => new TelnyxSmsSettingsDisplayDriver(AuthorizationService, new EphemeralDataProtectionProvider(), Services, Notifier.Object, HttpContextAccessor, new PassThroughStringLocalizer<TelnyxSmsSettingsDisplayDriver>());

        public override Task<string> ReadAsync()
            => Task.FromResult(Configure(new TelnyxSmsOptionsConfiguration(ShellConfiguration, SiteService, Services, NullLogger<TelnyxSmsOptionsConfiguration>.Instance)).ApiKey);
    }

    private sealed class AsteriskEditor : SettingsEditor<AsteriskSettings>
    {
        protected override object CreatePost(SecretInputViewModel posted)
            => new AsteriskSettingsViewModel
            {
                IsEnabled = true,
                BaseUrl = "https://pbx.example.com/ari",
                UserName = "ari-user",
                ApplicationName = "crestapps",
                EndpointTemplate = "PJSIP/{number}@phones",
                Password = posted,
            };

        protected override SiteDisplayDriver<AsteriskSettings> CreateDriver()
            => new AsteriskSettingsDisplayDriver(Notifier.Object, HttpContextAccessor, AuthorizationService, Services, Mock.Of<INotifier>(), [], Mock.Of<IHtmlLocalizer<AsteriskSettingsDisplayDriver>>(), new PassThroughStringLocalizer<AsteriskSettingsDisplayDriver>());

        // The password the PBX gets with a call.
        public override async Task<string> ReadAsync()
        {
            var handler = new StubHttpMessageHandler(HttpStatusCode.OK, """{ "id": "call-1" }""");
            var gate = new AsteriskAriApplicationGate(new AsteriskAriApplicationOwnershipRegistry(NullLogger<AsteriskAriApplicationOwnershipRegistry>.Instance), new ShellSettings { Name = "Default" });
            var provider = new AsteriskTelephonyProvider(SiteService, Services, new StubHttpClientFactory(handler), gate, new StubClock(), RedactorProviderFactory.Create(), TestOutbound.Allowing.Legs, NullLogger<AsteriskTelephonyProvider>.Instance, new PassThroughStringLocalizer<AsteriskTelephonyProvider>());

            await provider.DialAsync(new DialRequest { To = "+17025550101", Leg = TestOutbound.LegTo("+17025550101") }, TestContext.Current.CancellationToken);

            return handler.Requests.FirstOrDefault()?.Headers.Authorization?.Parameter is { } parameter
                ? Encoding.UTF8.GetString(Convert.FromBase64String(parameter)).Split(':')[1]
                : null;
        }
    }

    private sealed class ClaudeEditor : SettingsEditor<ClaudeSettings>
    {
        protected override object CreatePost(SecretInputViewModel posted)
            => new ClaudeSettingsViewModel { AuthenticationType = ClaudeAuthenticationType.ApiKey, ApiKey = posted };

        protected override SiteDisplayDriver<ClaudeSettings> CreateDriver()
            => new ClaudeSettingsDisplayDriver(
                HttpContextAccessor,
                AuthorizationService,
                Services,
                AIEndpointPolicies.PublicHosts,
                new ClaudeClientService(Mock.Of<IOptionsSnapshot<ClaudeOptions>>(), Mock.Of<IHttpClientFactory>(), NullLogger<ClaudeClientService>.Instance),
                new PassThroughStringLocalizer<ClaudeSettingsDisplayDriver>());

        public override Task<string> ReadAsync()
            => Task.FromResult(Configure(new ClaudeOptionsConfiguration(ShellConfiguration, SiteService, Services, NullLogger<ClaudeOptionsConfiguration>.Instance)).ApiKey);
    }

    private sealed class CopilotEditor : SettingsEditor<CopilotSettings>
    {
        protected override object CreatePost(SecretInputViewModel posted)
            => new CopilotSettingsViewModel { AuthenticationType = CopilotAuthenticationType.GitHubOAuth, ClientId = "client", ClientSecret = posted };

        protected override SiteDisplayDriver<CopilotSettings> CreateDriver()
            => new CopilotSettingsDisplayDriver(
                HttpContextAccessor,
                AuthorizationService,
                Services,
                AIEndpointPolicies.PublicHosts,
                new CopilotCallbackUrlProvider(SiteService, HttpContextAccessor, Mock.Of<LinkGenerator>(), NullLogger<CopilotCallbackUrlProvider>.Instance),
                Notifier.Object,
                Mock.Of<IHtmlLocalizer<CopilotSettingsDisplayDriver>>(),
                new PassThroughStringLocalizer<CopilotSettingsDisplayDriver>());

        public override Task<string> ReadAsync()
            => Task.FromResult(Configure(new CopilotOptionsConfiguration(ShellConfiguration, SiteService, Services, NullLogger<CopilotOptionsConfiguration>.Instance)).ClientSecret);
    }

    private sealed class HttpConnectionEditor : Editor
    {
        private readonly DataConnection _connection = new() { ItemId = "connection", Connector = HttpApiDataConnector.Name };

        private DataConnectionSecretManager SecretManager
            => new(Services, NullLogger<DataConnectionSecretManager>.Instance);

        public override async Task<ModelStateDictionary> SaveAsync(SecretInputViewModel posted)
        {
            var context = PostedFormUpdateModel.CreateContext(new HttpConnectionViewModel
            {
                BaseUrl = "https://api.example.com",
                AuthenticationType = HttpAuthenticationType.Bearer,
                BearerToken = posted,
            });

            var connectors = new SingleConnectorManager(new HttpApiDataConnector(httpClient: null, authenticator: null, fileFormatManager: null));
            var editor = new DataConnectionEditor(Mock.Of<IDataConnectionStore>(), new PassThroughStringLocalizer<DataConnectionEditor>());

            await new HttpConnectionDisplayDriver(connectors, SecretManager, editor, new PassThroughStringLocalizer<HttpConnectionDisplayDriver>()).UpdateAsync(_connection, context);

            return context.Updater.ModelState;
        }

        public override string Stored()
            => JsonSerializer.Serialize(_connection);

        public override Task<string> ReadAsync()
            => Task.FromResult(SecretManager.CreateReader(_connection).Get(HttpAuthenticationSecrets.BearerToken));
    }
}
