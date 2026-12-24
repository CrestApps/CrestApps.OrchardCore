using CrestApps.Core.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Mcp.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell.Configuration;

namespace CrestApps.OrchardCore.Tests.Mcp;

public sealed class McpServerOptionsConfigurationTests
{
    [Fact]
    public void Configure_DefaultsAuthenticationTypeToOpenId_WhenNotConfigured()
    {
        var options = Configure(new McpServerSettings(), []);

        Assert.Equal(McpServerAuthenticationType.OpenId, options.AuthenticationType);
    }

    [Fact]
    public void Configure_DoesNotExposeAnyToolsByDefault()
    {
        var options = Configure(new McpServerSettings(), []);

        Assert.False(options.ExposeAllTools);
        Assert.Empty(options.Tools);
    }

    [Fact]
    public void Configure_AppliesTheStoredToolAllowList()
    {
        var settings = new McpServerSettings
        {
            ExposeAllTools = false,
            Tools = ["crestapps-docs", "weather"],
        };

        var options = Configure(settings, []);

        Assert.False(options.ExposeAllTools);
        Assert.Equal(["crestapps-docs", "weather"], options.Tools);
    }

    [Fact]
    public void Configure_AppliesThePickedPromptsResourcesHostsAndOrigins()
    {
        var settings = new McpServerSettings
        {
            ExposeAllPrompts = true,
            Prompts = ["summarize"],
            ExposeAllResources = false,
            Resources = ["resource-1"],
            AllowedHosts = ["example.com"],
            AllowedOrigins = ["https://app.example.com"],
        };

        var options = Configure(settings, []);

        Assert.True(options.ExposeAllPrompts);
        Assert.Equal(["summarize"], options.Prompts);
        Assert.False(options.ExposeAllResources);
        Assert.Equal(["resource-1"], options.Resources);
        Assert.Equal(["example.com"], options.AllowedHosts);
        Assert.Equal(["https://app.example.com"], options.AllowedOrigins);
    }

    [Fact]
    public void Configure_ExposesNoPromptsOrResourcesByDefault()
    {
        var options = Configure(new McpServerSettings(), []);

        Assert.False(options.ExposeAllPrompts);
        Assert.Empty(options.Prompts);
        Assert.False(options.ExposeAllResources);
        Assert.Empty(options.Resources);
    }

    [Fact]
    public void Configure_AppliesExposeAllToolsFromSettings()
    {
        var settings = new McpServerSettings
        {
            ExposeAllTools = true,
        };

        var options = Configure(settings, []);

        Assert.True(options.ExposeAllTools);
    }

    [Fact]
    public void Configure_PreservesExplicitAnonymousConfiguration_FromNewPath()
    {
        var options = Configure(new McpServerSettings(), new Dictionary<string, string>
        {
            ["CrestApps:AI:McpServer:AuthenticationType"] = "None",
        });

        Assert.Equal(McpServerAuthenticationType.None, options.AuthenticationType);
    }

    [Fact]
    public void Configure_PreservesExplicitAnonymousConfiguration_FromDeprecatedPath()
    {
        var options = Configure(new McpServerSettings(), new Dictionary<string, string>
        {
            ["CrestApps:McpServer:AuthenticationType"] = "None",
        });

        Assert.Equal(McpServerAuthenticationType.None, options.AuthenticationType);
    }

    [Fact]
    public void Configure_DoesNotCopyTheStoredKey_ButKeepsAKeyFromTheShellConfiguration()
    {
        // The site keeps only the hash of its key, which the authentication handler reads; the options carry only a
        // key from the shell configuration, compared as given.
        var stored = Configure(new McpServerSettings { ApiKey = "stored-key" }, []);
        var configured = Configure(new McpServerSettings { ApiKey = "stored-key" }, new Dictionary<string, string>
        {
            ["CrestApps:AI:McpServer:ApiKey"] = "configured-key",
        });

        Assert.Null(stored.ApiKey);
        Assert.Equal("configured-key", configured.ApiKey);
    }

    [Fact]
    public void Configure_ShellConfigurationOverridesStoredSettings()
    {
        var settings = new McpServerSettings
        {
            AuthenticationType = McpServerAuthenticationType.OpenId,
        };

        var options = Configure(settings, new Dictionary<string, string>
        {
            ["CrestApps:AI:McpServer:AuthenticationType"] = "ApiKey",
        });

        Assert.Equal(McpServerAuthenticationType.ApiKey, options.AuthenticationType);
    }

    [Fact]
    public void Configure_WarnsAboutAShortKeyInTheShellConfiguration_AndStillUsesIt()
    {
        // Arrange
        var logger = new global::CrestApps.OrchardCore.Tests.Telephony.Doubles.RecordingLogger<McpServerOptionsConfiguration>();
        var longKey = new string('k', McpServerApiKeys.MinimumLength);

        // Act
        var options = Configure(new McpServerSettings(), new Dictionary<string, string> { ["CrestApps:AI:McpServer:ApiKey"] = "short-key" }, logger);
        Configure(new McpServerSettings(), new Dictionary<string, string> { ["CrestApps:AI:McpServer:ApiKey"] = longKey }, logger);

        // Assert
        Assert.Equal("short-key", options.ApiKey);
        Assert.Single(logger.Entries, entry => entry.Level == LogLevel.Warning);
    }

    // The options are kept until the settings are saved: a key in them would outlive a change of the secret.
    [Fact]
    public void Configure_LeavesAKeyKeptInASecretToTheAuthenticationHandler()
    {
        var settings = new McpServerSettings { ApiKeySecretName = "McpServer.ApiKey" };

        Assert.Null(Configure(settings, []).ApiKey);
        Assert.Equal("configured-key", Configure(settings, new Dictionary<string, string> { ["CrestApps:AI:McpServer:ApiKey"] = "configured-key" }).ApiKey);
    }

    private static McpServerOptions Configure(McpServerSettings settings, Dictionary<string, string> configurationValues, ILogger<McpServerOptionsConfiguration> logger = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(configurationValues)
            .Build();

        var options = new McpServerOptions();

        new McpServerOptionsConfiguration(
            SiteServiceFactory.Create(settings),
            new MockShellConfiguration(configuration),
            logger ?? new global::CrestApps.OrchardCore.Tests.Telephony.Doubles.RecordingLogger<McpServerOptionsConfiguration>()).Configure(options);

        return options;
    }

    private sealed class MockShellConfiguration : IShellConfiguration
    {
        private readonly IConfiguration _configuration;

        public MockShellConfiguration(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        public string this[string key]
        {
            get => _configuration[key];
            set => _configuration[key] = value;
        }

        public IEnumerable<IConfigurationSection> GetChildren() => _configuration.GetChildren();

        public Microsoft.Extensions.Primitives.IChangeToken GetReloadToken() => _configuration.GetReloadToken();

        public IConfigurationSection GetSection(string key) => _configuration.GetSection(key);
    }
}
