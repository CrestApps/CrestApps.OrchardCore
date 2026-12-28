using CrestApps.Core.AI.Tooling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Shell.Configuration;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// Reads the options of the AI tool audit from the <c>CrestApps:AI:ToolAudit</c> section of the tenant's configuration,
/// such as <c>LogArgumentValues</c>, which keeps the (redacted) argument values of each recorded call.
/// </summary>
internal sealed class AIToolAuditOptionsConfiguration : IConfigureOptions<AIToolAuditOptions>
{
    /// <summary>
    /// The configuration section.
    /// </summary>
    public const string ConfigurationSection = "CrestApps:AI:ToolAudit";

    private readonly IShellConfiguration _shellConfiguration;

    public AIToolAuditOptionsConfiguration(IShellConfiguration shellConfiguration)
    {
        _shellConfiguration = shellConfiguration;
    }

    public void Configure(AIToolAuditOptions options)
        => _shellConfiguration.GetSection(ConfigurationSection).Bind(options);
}
