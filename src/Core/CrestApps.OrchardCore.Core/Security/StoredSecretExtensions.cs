using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.Core.Security;

/// <summary>
/// Saves and reads a credential that an editor renders with the <c>&lt;secret-input&gt;</c> tag helper. It works with and
/// without the Orchard Core Secrets feature: without it, the credential is a protected value as before.
/// </summary>
/// <remarks>
/// Keep the data protection purpose a credential was first stored with, so the values sites already hold stay readable.
/// A private key in PEM format does not fit here: the tag helper and the editor of a text secret are single-line
/// password inputs, and a browser removes the line breaks of what is pasted in them.
/// </remarks>
public static class StoredSecretExtensions
{
    /// <summary>
    /// Applies what a form posted for a credential and returns what to store. A new value is protected, a blank value
    /// keeps the stored one, a chosen secret replaces the stored value with its name, and <paramref name="remove"/>
    /// clears both. When the post is not valid, the error is added to <paramref name="modelState"/> for the field itself,
    /// so the view needs an <c>asp-validation-for</c> of the credential, and the stored credential is returned unchanged.
    /// </summary>
    /// <remarks>
    /// Choosing a secret other than the stored one takes the <b>View secrets</b> permission. The picker offers every text
    /// secret of the tenant, so without this check anyone who may edit a field with an address next to it could send any
    /// of them to a server of their own. Saving the page again with the secret it already uses takes no permission.
    /// </remarks>
    /// <param name="services">The tenant's services.</param>
    /// <param name="purpose">The data protection purpose of the protected value.</param>
    /// <param name="stored">The credential as it is stored now.</param>
    /// <param name="posted">The posted credential; <see langword="null"/>, when the form did not hold it, changes nothing.</param>
    /// <param name="modelState">The model state that receives the validation errors.</param>
    /// <param name="htmlFieldName">The full HTML field name of the credential.</param>
    /// <param name="remove">Whether the user asked to remove the stored credential.</param>
    /// <param name="trim">
    /// Whether white space around a new value is removed. Leave it on for keys and tokens, which a service refuses with a
    /// space or a line break around them; turn it off for a password that may hold one.
    /// </param>
    public static async Task<StoredSecret> ApplySecretAsync(
        this IServiceProvider services,
        string purpose,
        StoredSecret stored,
        SecretInputViewModel posted,
        ModelStateDictionary modelState,
        string htmlFieldName,
        bool remove = false,
        bool trim = true)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrEmpty(purpose);

        if (remove)
        {
            return default;
        }

        if (posted is null)
        {
            return stored;
        }

        if (ChoosesAnotherSecret(services, stored, posted) && !await CanChooseSecretsAsync(services))
        {
            var S = services.GetRequiredService<IStringLocalizer<StoredSecret>>();

            modelState.AddModelError(htmlFieldName, S["You need the 'View secrets' permission to choose a secret."]);

            return stored;
        }

        if (trim)
        {
            posted.Value = posted.Value?.Trim();
        }

        var protector = services.GetRequiredService<IDataProtectionProvider>().CreateProtector(purpose);
        var result = await posted.UpdateAsync(new SecretInputUpdateContext(services, protector, modelState, htmlFieldName)
        {
            ProtectedValue = stored.ProtectedValue,
            SecretName = stored.SecretName,
        });

        if (result.Succeeded)
        {
            return new StoredSecret(result.ProtectedValue, result.SecretName);
        }

        ReportOnField(modelState, htmlFieldName);

        return stored;
    }

    /// <summary>
    /// Reads a credential in clear text: the referenced secret, or the protected value when no secret is referenced. A
    /// credential that is missing or can't be read is logged, without its value, and treated as not entered.
    /// </summary>
    /// <remarks>
    /// The result does not tell "none is stored" from "can't be read". A caller that checks something with the credential,
    /// such as the signature of a webhook call, must refuse when <see cref="StoredSecret.IsSet"/> is
    /// <see langword="true"/> and nothing is returned.
    /// </remarks>
    /// <param name="services">The tenant's services.</param>
    /// <param name="purpose">The data protection purpose of the protected value.</param>
    /// <param name="stored">The stored credential.</param>
    /// <param name="logger">The logger the reason is written to, if any.</param>
    /// <returns>The credential in clear text, or <see langword="null"/>.</returns>
    public static async Task<string> ReadSecretAsync(
        this IServiceProvider services,
        string purpose,
        StoredSecret stored,
        ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrEmpty(purpose);

        if (!stored.IsSet)
        {
            return null;
        }

        try
        {
            var value = await ReadValueAsync(services, purpose, stored, logger);

            if (string.IsNullOrEmpty(value))
            {
                // Orchard Core has already logged why the secret is missing or empty. A second warning here, with a stack
                // trace, would be written by every call that reads the credential, such as each request that sends an API key.
                if (logger?.IsEnabled(LogLevel.Debug) == true)
                {
                    logger.LogDebug("The credential stored for '{Purpose}' is not stored, or the secret that holds it is missing or empty.", purpose);
                }

                return null;
            }

            return value;
        }
        catch (CryptographicException exception)
        {
            logger?.LogWarning(exception, "The credential stored for '{Purpose}' couldn't be read; enter it again, or choose its secret again, in its settings.", purpose);

            return null;
        }
    }

    /// <summary>
    /// Reads a credential as <see cref="ReadSecretAsync"/> does, for a caller that must stop when there is none.
    /// </summary>
    /// <param name="services">The tenant's services.</param>
    /// <param name="purpose">The data protection purpose of the protected value.</param>
    /// <param name="stored">The stored credential.</param>
    /// <param name="logger">The logger that is told why a referenced secret can't be read, if any.</param>
    /// <returns>The credential in clear text.</returns>
    /// <exception cref="CryptographicException">
    /// The credential is missing, can't be read with the tenant's data protection keys, or its store doesn't answer.
    /// </exception>
    public static async Task<string> ReadRequiredSecretAsync(
        this IServiceProvider services,
        string purpose,
        StoredSecret stored,
        ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrEmpty(purpose);

        var value = await ReadValueAsync(services, purpose, stored, logger);

        return string.IsNullOrEmpty(value)
            ? throw new CryptographicException("The credential is not stored, or the secret that holds it is missing or empty.")
            : value;
    }

    /// <summary>
    /// Reads a credential as <see cref="ReadSecretAsync"/> does, for a caller that can't wait asynchronously, such as an
    /// <c>IConfigureOptions&lt;T&gt;</c>. Orchard Core reads the secrets of its own options the same way.
    /// </summary>
    /// <param name="services">The tenant's services.</param>
    /// <param name="purpose">The data protection purpose of the protected value.</param>
    /// <param name="stored">The stored credential.</param>
    /// <param name="logger">The logger the reason is written to.</param>
    public static string ReadSecret(
        this IServiceProvider services,
        string purpose,
        StoredSecret stored,
        ILogger logger)
        => services.ReadSecretAsync(purpose, stored, logger).GetAwaiter().GetResult();

    // Returns nothing when the credential is missing or empty, and throws when it can't be read.
    private static async Task<string> ReadValueAsync(IServiceProvider services, string purpose, StoredSecret stored, ILogger logger)
    {
        // A protected value stored next to the name of a secret, as an import can leave behind, is never used in its place:
        // a key that was replaced by a secret must not come back when the secret is deleted or can't be read.
        return string.IsNullOrWhiteSpace(stored.SecretName)
            ? services.GetRequiredService<IDataProtectionProvider>().UnprotectSetting(purpose, stored.ProtectedValue)
            : await ReadReferencedSecretAsync(services, stored.SecretName, logger);
    }

    // Orchard Core logs why a secret is missing or empty. A store that can't be reached, such as a key vault that is down,
    // throws whatever its client throws, a timeout included, which callers see as a credential that can't be read.
    private static async Task<string> ReadReferencedSecretAsync(IServiceProvider services, string secretName, ILogger logger)
    {
        try
        {
            return await services.GetSecretValueAsync(secretName, protectedValue: null, protector: null, logger);
        }
        catch (Exception exception) when (exception is not CryptographicException && !exception.IsFatal())
        {
            throw new CryptographicException($"The secret '{secretName}' couldn't be read from its store.", exception);
        }
    }

    // The secret box shows an error inside the choice it belongs to, and the page comes back with the stored choice open and
    // the other one hidden, error included. On the field itself the error is always visible.
    private static void ReportOnField(ModelStateDictionary modelState, string htmlFieldName)
    {
        foreach (var member in new[] { nameof(SecretInputViewModel.SecretName), nameof(SecretInputViewModel.Value) })
        {
            var key = $"{htmlFieldName}.{member}";

            if (!modelState.TryGetValue(key, out var entry) || entry.Errors.Count == 0)
            {
                continue;
            }

            var messages = entry.Errors.Select(error => error.ErrorMessage).ToArray();

            modelState.Remove(key);

            foreach (var message in messages)
            {
                modelState.AddModelError(htmlFieldName, message);
            }
        }
    }

    // Without the Secrets feature there is nothing to choose: the posted source is ignored.
    private static bool ChoosesAnotherSecret(IServiceProvider services, StoredSecret stored, SecretInputViewModel posted)
        => posted.Source == SecretInputSource.Secret &&
            !string.IsNullOrWhiteSpace(posted.SecretName) &&
            !string.Equals(posted.SecretName.Trim(), stored.SecretName, StringComparison.OrdinalIgnoreCase) &&
            services.GetService<ISecretManager>() is not null;

    private static async Task<bool> CanChooseSecretsAsync(IServiceProvider services)
    {
        var httpContext = services.GetService<IHttpContextAccessor>()?.HttpContext;

        return httpContext?.User is not null &&
            await httpContext.RequestServices.GetRequiredService<IAuthorizationService>().AuthorizeAsync(httpContext.User, SecretPermissions.ViewSecrets);
    }
}
