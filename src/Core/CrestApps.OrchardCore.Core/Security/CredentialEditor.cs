using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.Core.Security;

/// <summary>
/// Applies the credential a connection editor posts. The editor never shows a stored credential, so a blank field keeps
/// it, but only while the connection stays on the server it was entered for; see <see cref="CredentialDestination"/>.
/// </summary>
public static class CredentialEditor
{
    /// <summary>
    /// Applies a posted credential as <see cref="StoredSecretExtensions.ApplySecretAsync"/> does, unless the connection moves
    /// to another server. The stored credential is then dropped, and the editor asks for it again under its field.
    /// </summary>
    /// <remarks>
    /// An Orchard Core secret the connection uses follows the same rule: sending it to another server is choosing it again,
    /// which takes the <b>View secrets</b> permission. Someone who may edit the connection, but not see the site's secrets,
    /// could otherwise have the secret sent to a server of their own.
    /// </remarks>
    /// <param name="context">The editor update context the validation error is added to.</param>
    /// <param name="services">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="purpose">The purpose the credential is protected for.</param>
    /// <param name="existing">The stored credential.</param>
    /// <param name="posted">The posted credential, blank when none was entered.</param>
    /// <param name="moved">Whether the server the credential is sent to changes.</param>
    /// <param name="prefix">The prefix of the editor's fields.</param>
    /// <param name="fieldName">The name of the credential's field.</param>
    /// <param name="S">The localizer of the editor.</param>
    /// <param name="requiredMessage">The error for a missing credential, or <see langword="null"/> when it is optional.</param>
    /// <param name="remove">Whether the user asked to remove the stored credential.</param>
    /// <returns>The credential to store.</returns>
    public static async Task<StoredSecret> ApplySecretAsync(
        UpdateEditorContext context,
        IServiceProvider services,
        string purpose,
        StoredSecret existing,
        SecretInputViewModel posted,
        bool moved,
        string prefix,
        string fieldName,
        IStringLocalizer S,
        LocalizedString requiredMessage = null,
        bool remove = false)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(S);

        var modelState = context.Updater.ModelState;
        var field = $"{prefix}.{fieldName}";

        // To the check below, a connection that moves has no credential yet: the secret it names is a new choice.
        var value = await services.ApplySecretAsync(purpose, moved ? default : existing, posted, modelState, field, remove);

        // A refused choice has its error on the field already.
        if (value.IsSet || modelState.GetFieldValidationState(field) == ModelValidationState.Invalid)
        {
            return value;
        }

        if (moved && existing.IsSet && !remove)
        {
            modelState.AddModelError(prefix, fieldName, S["The address changed to another server, so enter this credential again. The saved one is not sent to a new server."]);
        }
        else if (requiredMessage is not null)
        {
            modelState.AddModelError(prefix, fieldName, requiredMessage);
        }

        return value;
    }

    /// <summary>
    /// Applies a posted credential that can't be kept in an Orchard Core secret, such as a private key in PEM format, whose
    /// line breaks the box of a secret drops. A new value is protected, and a blank one keeps the stored one, unless the
    /// connection moves to another server.
    /// </summary>
    /// <param name="context">The editor update context the validation error is added to.</param>
    /// <param name="services">The tenant's services.</param>
    /// <param name="purpose">The purpose the credential is protected for.</param>
    /// <param name="existing">The stored, protected credential.</param>
    /// <param name="posted">The posted credential, blank when none was entered.</param>
    /// <param name="moved">Whether the server the credential is sent to changes.</param>
    /// <param name="prefix">The prefix of the editor's fields.</param>
    /// <param name="fieldName">The name of the credential's field.</param>
    /// <param name="S">The localizer of the editor.</param>
    /// <param name="requiredMessage">The error for a missing credential, or <see langword="null"/> when it is optional.</param>
    /// <returns>The protected value to store.</returns>
    public static string ApplyProtected(
        UpdateEditorContext context,
        IServiceProvider services,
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

        var value = services.GetRequiredService<IDataProtectionProvider>().ApplySecret(purpose, moved ? null : existing, posted);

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
