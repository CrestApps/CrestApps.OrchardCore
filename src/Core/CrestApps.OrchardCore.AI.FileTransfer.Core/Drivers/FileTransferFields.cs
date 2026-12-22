using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.FileTransfer.Core.Drivers;

/// <summary>
/// Small helpers the FTP and SFTP connection editors share.
/// </summary>
internal static class FileTransferFields
{
    /// <summary>
    /// Trims a posted value and stores a blank one as <see langword="null"/>.
    /// </summary>
    /// <param name="value">The posted value.</param>
    /// <returns>The value to store.</returns>
    public static string Trimmed(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>
    /// Applies a posted secret: a new value is protected, and a blank one keeps the stored one, unless the connection
    /// moves to another server. A stored secret is never shown, so whoever moves the connection may not know it; it is
    /// not sent to a server it was not entered for, and has to be entered again.
    /// </summary>
    /// <param name="dataProtectionProvider">The provider the secret is protected with.</param>
    /// <param name="purpose">The purpose the secret is protected for.</param>
    /// <param name="existing">The stored, protected secret.</param>
    /// <param name="posted">The posted secret, blank when none was entered.</param>
    /// <param name="moved">Whether the server the secret is sent to changes.</param>
    /// <param name="context">The editor update context the validation error is added to.</param>
    /// <param name="prefix">The prefix of the editor's fields.</param>
    /// <param name="fieldName">The name of the secret's field.</param>
    /// <param name="S">The localizer of the editor.</param>
    /// <returns>The protected value to store.</returns>
    public static string ApplySecret(
        IDataProtectionProvider dataProtectionProvider,
        string purpose,
        string existing,
        string posted,
        bool moved,
        UpdateEditorContext context,
        string prefix,
        string fieldName,
        IStringLocalizer S)
    {
        if (moved && ProtectedSettingExtensions.HasSecret(existing) && string.IsNullOrWhiteSpace(posted))
        {
            context.Updater.ModelState.AddModelError(prefix, fieldName, S["The connection moved to another server, so enter this credential again. The saved one is not sent to a new server."]);
        }

        return dataProtectionProvider.ApplySecret(purpose, moved ? null : existing, posted);
    }
}
