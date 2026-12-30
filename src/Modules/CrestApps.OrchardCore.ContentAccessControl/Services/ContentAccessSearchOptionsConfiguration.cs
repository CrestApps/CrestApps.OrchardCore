using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Shell.Configuration;

namespace CrestApps.OrchardCore.ContentAccessControl.Services;

/// <summary>
/// Reads <see cref="ContentAccessSearchOptions"/> from the <c>CrestApps:ContentAccessControl:Search</c> configuration
/// section of the tenant.
/// </summary>
internal sealed class ContentAccessSearchOptionsConfiguration : IConfigureOptions<ContentAccessSearchOptions>
{
    private readonly IShellConfiguration _shellConfiguration;

    public ContentAccessSearchOptionsConfiguration(IShellConfiguration shellConfiguration)
    {
        _shellConfiguration = shellConfiguration;
    }

    public void Configure(ContentAccessSearchOptions options)
    {
        _shellConfiguration.GetSection(ContentAccessSearchOptions.ConfigurationSection).Bind(options);
    }
}
