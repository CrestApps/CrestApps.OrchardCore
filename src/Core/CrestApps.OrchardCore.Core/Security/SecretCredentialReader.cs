using CrestApps.Core.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Core.Security;

/// <summary>
/// Reads the credentials CrestApps.Core uses itself, such as the key of an MCP connection: from the Orchard Core secret
/// the record references, or else from the protected value stored with the record.
/// </summary>
public sealed class SecretCredentialReader : ICredentialReader
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger _logger;
    private readonly DataProtectionCredentialReader _storedValueReader;

    /// <summary>
    /// Initializes a new instance of the <see cref="SecretCredentialReader"/> class.
    /// </summary>
    /// <param name="serviceProvider">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="dataProtectionProvider">The provider the stored values are protected with.</param>
    /// <param name="logger">The logger that is told why a secret can't be read.</param>
    public SecretCredentialReader(
        IServiceProvider serviceProvider,
        IDataProtectionProvider dataProtectionProvider,
        ILogger<SecretCredentialReader> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
        _storedValueReader = new DataProtectionCredentialReader(dataProtectionProvider);
    }

    /// <inheritdoc/>
    public async ValueTask<string> ReadAsync(CredentialContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var reference = context.Owner?.GetStoredSecret(context.Name, protectedValue: null) ?? default;

        // A secret that can't be read throws, so the value the record stored before is never sent in its place.
        return reference.IsSet
            ? await _serviceProvider.ReadRequiredSecretAsync(context.DataProtectionPurpose, reference, _logger)
            : await _storedValueReader.ReadAsync(context, cancellationToken);
    }

    /// <inheritdoc/>
    public bool IsReferenceProperty(string propertyName)
        => string.Equals(propertyName, nameof(SecretReferences), StringComparison.OrdinalIgnoreCase);
}
