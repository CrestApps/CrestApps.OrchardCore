using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Services;

/// <summary>
/// Protects the secrets the email channel keeps: mailbox passwords and webhook keys. They are stored protected with the
/// tenant's data protection keys and only ever read back in memory, when they are used.
/// </summary>
public interface IEmailSecretProtector
{
    /// <summary>
    /// Protects a secret for storage.
    /// </summary>
    /// <param name="secret">The secret in clear text.</param>
    /// <returns>The protected secret, or <see langword="null"/> when <paramref name="secret"/> is empty.</returns>
    string Protect(string secret);

    /// <summary>
    /// Reads a protected secret back.
    /// </summary>
    /// <param name="protectedSecret">The protected secret.</param>
    /// <returns>The secret in clear text, or <see langword="null"/> when it is empty or can no longer be read (the
    /// keys it was protected with are gone).</returns>
    string Unprotect(string protectedSecret);

    /// <summary>
    /// Reads a credential that is either protected by <see cref="Protect"/> or kept in an Orchard Core secret.
    /// </summary>
    /// <param name="stored">The stored credential.</param>
    /// <returns>The credential in clear text, or <see langword="null"/> when none is stored or it can't be read.</returns>
    Task<string> ReadAsync(StoredSecret stored);

    /// <summary>
    /// Applies what a settings form posted for a credential and returns what to store.
    /// </summary>
    /// <param name="stored">The credential as it is stored now.</param>
    /// <param name="posted">The posted credential.</param>
    /// <param name="modelState">The model state that receives the validation errors.</param>
    /// <param name="htmlFieldName">The full HTML field name of the credential.</param>
    /// <param name="remove">Whether the user asked to remove the stored credential.</param>
    Task<StoredSecret> ApplyAsync(StoredSecret stored, SecretInputViewModel posted, ModelStateDictionary modelState, string htmlFieldName, bool remove);
}
