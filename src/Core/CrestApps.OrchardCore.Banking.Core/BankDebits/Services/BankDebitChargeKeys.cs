using System.Security.Cryptography;
using System.Text;

namespace CrestApps.OrchardCore.Banking.BankDebits.Core.Services;

/// <summary>
/// The key a debit counts under on its payment authorization.
/// </summary>
internal static class BankDebitChargeKeys
{
    /// <summary>
    /// Returns the key, made from the debit's own key and not from its identifier: when the site stops after the debit was
    /// counted and before it was saved, asking again counts the same one.
    /// </summary>
    /// <param name="idempotencyKey">The debit's key.</param>
    public static string Of(string idempotencyKey)
        => "BankDebit:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(idempotencyKey)))[..40];
}
