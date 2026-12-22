using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Core.Security;

/// <summary>
/// Applies the credential a connection editor posts. The editor never shows a stored credential, so a blank field keeps
/// it, but only while the connection stays on the server it was entered for; see <see cref="CredentialDestination"/>.
/// </summary>
public static class CredentialEditor
{
    /// <summary>
    /// Applies a posted credential: a new value is protected, and a blank one keeps the stored one, unless the connection
    /// moves to another server. The stored one is then dropped, and the editor asks for it again under its field.
    /// </summary>
    /// <param name="context">The editor update context the validation error is added to.</param>
    /// <param name="dataProtectionProvider">The provider the credential is protected with.</param>
    /// <param name="purpose">The purpose the credential is protected for.</param>
    /// <param name="existing">The stored, protected credential.</param>
    /// <param name="posted">The posted credential, blank when none was entered.</param>
    /// <param name="moved">Whether the server the credential is sent to changes.</param>
    /// <param name="prefix">The prefix of the editor's fields.</param>
    /// <param name="fieldName">The name of the credential's field.</param>
    /// <param name="S">The localizer of the editor.</param>
    /// <param name="requiredMessage">The error for a missing credential, or <see langword="null"/> when it is optional.</param>
    /// <returns>The protected value to store.</returns>
    public static string ApplySecret(
        UpdateEditorContext context,
        IDataProtectionProvider dataProtectionProvider,
        string purpose,
        string existing,
        string posted,
        bool moved,
        string prefix,
        string fieldName,
        IStringLocalizer S,
        LocalizedString requiredMessage = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(S);

        var value = dataProtectionProvider.ApplySecret(purpose, moved ? null : existing, posted);

        if (ProtectedSettingExtensions.HasSecret(value))
        {
            return value;
        }

        if (moved && ProtectedSettingExtensions.HasSecret(existing))
        {
            context.Updater.ModelState.AddModelError(prefix, fieldName, S["The address changed to another server, so enter this credential again. The saved one is not sent to a new server."]);
        }
        else if (requiredMessage is not null)
        {
            context.Updater.ModelState.AddModelError(prefix, fieldName, requiredMessage);
        }

        return value;
    }
}
