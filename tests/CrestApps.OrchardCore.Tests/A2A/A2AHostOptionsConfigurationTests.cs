using CrestApps.Core.AI.A2A.Models;
using CrestApps.OrchardCore.AI.A2A.Services;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OrchardCore.Environment.Shell.Configuration;

namespace CrestApps.OrchardCore.Tests.A2A;

public sealed class A2AHostOptionsConfigurationTests
{
    [Fact]
    public void Configure_DefaultsAuthenticationTypeToOpenId_WhenNotConfigured()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([])
            .Build();
        var options = new A2AHostOptions();

        new A2AHostOptionsConfiguration(
            new MockShellConfiguration(configuration),
            NullLogger<A2AHostOptionsConfiguration>.Instance).Configure(options);

        Assert.Equal(A2AHostAuthenticationType.OpenId, options.AuthenticationType);
    }

    [Fact]
    public void Configure_PreservesExplicitAnonymousConfiguration_FromNewPath()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string>
            {
                ["CrestApps:AI:A2AHost:AuthenticationType"] = "None",
            })
            .Build();
        var options = new A2AHostOptions();

        new A2AHostOptionsConfiguration(
            new MockShellConfiguration(configuration),
            NullLogger<A2AHostOptionsConfiguration>.Instance).Configure(options);

        Assert.Equal(A2AHostAuthenticationType.None, options.AuthenticationType);
    }

    [Fact]
    public void Configure_PreservesExplicitAnonymousConfiguration_FromDeprecatedPath()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string>
            {
                ["CrestApps:A2AHost:AuthenticationType"] = "None",
            })
            .Build();
        var options = new A2AHostOptions();

        new A2AHostOptionsConfiguration(
            new MockShellConfiguration(configuration),
            NullLogger<A2AHostOptionsConfiguration>.Instance).Configure(options);

        Assert.Equal(A2AHostAuthenticationType.None, options.AuthenticationType);
    }

    [Fact]
    public void Configure_WarnsAboutAShortApiKey_AndStillUsesIt()
    {
        // Arrange: the MCP server's key needs as many characters; the A2A host's key is set only in the configuration.
        var logger = new global::CrestApps.OrchardCore.Tests.Telephony.Doubles.RecordingLogger<A2AHostOptionsConfiguration>();
        var shortKey = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string> { ["CrestApps:AI:A2AHost:ApiKey"] = "short-key" })
            .Build();
        var longKey = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string> { ["CrestApps:AI:A2AHost:ApiKey"] = new string('k', AIApiKeys.MinimumHostKeyLength) })
            .Build();
        var options = new A2AHostOptions();

        // Act
        new A2AHostOptionsConfiguration(new MockShellConfiguration(shortKey), logger).Configure(options);
        new A2AHostOptionsConfiguration(new MockShellConfiguration(longKey), logger).Configure(new A2AHostOptions());

        // Assert
        Assert.Equal("short-key", options.ApiKey);
        Assert.Single(logger.Entries, entry => entry.Level == LogLevel.Warning);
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
