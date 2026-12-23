using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Logging;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Services;

/// <summary>
/// The default <see cref="IEmailSecretProtector"/>, over the tenant's data protection keys through
/// <see cref="ProtectedSettingExtensions"/>, with the channel's one purpose so the secrets already stored stay readable.
/// </summary>
public sealed class EmailSecretProtector : IEmailSecretProtector
{
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="EmailSecretProtector"/> class.
    /// </summary>
    /// <param name="dataProtectionProvider">The tenant's data protection provider.</param>
    /// <param name="serviceProvider">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="logger">The logger.</param>
    public EmailSecretProtector(
        IDataProtectionProvider dataProtectionProvider,
        IServiceProvider serviceProvider,
        ILogger<EmailSecretProtector> logger)
    {
        _dataProtectionProvider = dataProtectionProvider;
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    /// <inheritdoc/>
    public string Protect(string secret)
        => string.IsNullOrEmpty(secret) ? null : _dataProtectionProvider.ProtectSetting(EmailChannelConstants.SecretProtectorPurpose, secret);

    /// <inheritdoc/>
    public string Unprotect(string protectedSecret)
        // A secret protected with keys the tenant no longer has (a copied database, a reset key ring) has to be entered
        // again; it reads as not entered, with a warning, rather than failing every send with an unexplained error.
        => _dataProtectionProvider.UnprotectSettingOrDefault(EmailChannelConstants.SecretProtectorPurpose, protectedSecret, _logger, "email channel secret");

    /// <inheritdoc/>
    public Task<string> ReadAsync(StoredSecret stored)
        => _serviceProvider.ReadSecretAsync(EmailChannelConstants.SecretProtectorPurpose, stored, _logger);

    /// <inheritdoc/>
    public Task<StoredSecret> ApplyAsync(StoredSecret stored, SecretInputViewModel posted, ModelStateDictionary modelState, string htmlFieldName, bool remove)
        => _serviceProvider.ApplySecretAsync(EmailChannelConstants.SecretProtectorPurpose, stored, posted, modelState, htmlFieldName, remove);
}
