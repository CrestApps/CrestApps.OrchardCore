using CrestApps.Core;
using CrestApps.Core.AI.DataSources;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.AI.Core.Extensions;

/// <summary>
/// Reads the credentials of an AI data source.
/// </summary>
public static class AIDataSourceSecretExtensions
{
    /// <summary>
    /// Returns a credential of a data source in clear text: the Orchard Core secret the data source references, or else
    /// the value its metadata holds. A value a recipe stored unprotected is returned as it is.
    /// </summary>
    /// <param name="dataSource">The data source.</param>
    /// <param name="services">The tenant's services.</param>
    /// <param name="credential">The name of the credential, such as <c>ApiKey</c>.</param>
    /// <param name="storedValue">The value the data source's metadata holds, if any.</param>
    /// <param name="logger">The logger the reason is written to when the credential can't be read.</param>
    public static async Task<string> ReadCredentialAsync(
        this AIDataSource dataSource,
        IServiceProvider services,
        string credential,
        string storedValue,
        ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(services);

        var stored = dataSource.GetStoredSecret(credential, storedValue);

        if (!string.IsNullOrWhiteSpace(stored.SecretName))
        {
            var secret = await services.ReadSecretAsync(AIDataSourceProtectionConstants.SourceSecretPurpose, stored with { ProtectedValue = null }, logger);

            if (!string.IsNullOrEmpty(secret))
            {
                return secret;
            }
        }

        return DataProtectionHelper.Unprotect(
            services.GetRequiredService<IDataProtectionProvider>().CreateProtector(AIDataSourceProtectionConstants.SourceSecretPurpose),
            storedValue,
            logger,
            "Failed to unprotect AI data source field '{FieldName}' for data source '{DataSourceId}'.",
            credential,
            dataSource.ItemId);
    }
}
