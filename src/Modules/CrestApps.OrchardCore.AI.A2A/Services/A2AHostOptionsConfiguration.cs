using CrestApps.Core.AI.A2A.Models;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Shell.Configuration;

namespace CrestApps.OrchardCore.AI.A2A.Services;

/// <summary>
/// Configures <see cref="A2AHostOptions"/> from shell configuration,
/// supporting both the new and deprecated configuration paths.
/// </summary>
internal sealed class A2AHostOptionsConfiguration : IConfigureOptions<A2AHostOptions>
{
    private readonly IShellConfiguration _shellConfiguration;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="A2AHostOptionsConfiguration"/> class.
    /// </summary>
    /// <param name="shellConfiguration">The shell configuration.</param>
    /// <param name="logger">The logger, to warn about a short API key.</param>
    public A2AHostOptionsConfiguration(
        IShellConfiguration shellConfiguration,
        ILogger<A2AHostOptionsConfiguration> logger)
    {
        _shellConfiguration = shellConfiguration;
        _logger = logger;
    }

    /// <summary>
    /// Configures the <see cref="A2AHostOptions"/>.
    /// </summary>
    /// <param name="options">The options instance to configure.</param>
    public void Configure(A2AHostOptions options)
    {
        var deprecatedSection = _shellConfiguration.GetSection("CrestApps:A2AHost");
        var section = _shellConfiguration.GetSection("CrestApps:AI:A2AHost");

        deprecatedSection.Bind(options);
        section.Bind(options);

        if (string.IsNullOrWhiteSpace(section[nameof(A2AHostOptions.AuthenticationType)]) &&
            string.IsNullOrWhiteSpace(deprecatedSection[nameof(A2AHostOptions.AuthenticationType)]))
        {
            options.AuthenticationType = A2AHostAuthenticationType.OpenId;
        }

        // The key is set only in the shell configuration, as the MCP server's may be: a short one is still used, as the
        // MCP server's is, so the site says it is weak.
        if (AIApiKeys.IsHostKeyTooShort(options.ApiKey))
        {
            _logger.LogWarning("The A2A host API key in the shell configuration has fewer than {MinimumLength} characters. Use a longer, random key.", AIApiKeys.MinimumHostKeyLength);
        }
    }
}
