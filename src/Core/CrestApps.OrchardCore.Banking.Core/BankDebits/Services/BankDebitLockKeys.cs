namespace CrestApps.OrchardCore.Banking.BankDebits.Core.Services;

/// <summary>
/// The locks of bank debits. A lock of an ACH file is taken before <see cref="Waiting"/>, never after it.
/// </summary>
internal static class BankDebitLockKeys
{
    /// <summary>
    /// Held while a debit that is in no bank file changes: it goes in one, or it ends.
    /// </summary>
    public const string Waiting = "BankDebits:Waiting";

    /// <summary>
    /// Held while debits of one record are made.
    /// </summary>
    /// <param name="kind">The record's kind.</param>
    /// <param name="id">The record.</param>
    public static string Source(string kind, string id)
        => $"BankDebits:Source:{kind}:{id}";

    /// <summary>
    /// Held while a debit of one key is made.
    /// </summary>
    /// <param name="key">The key.</param>
    public static string Key(string key)
        => "BankDebits:Key:" + key;

    /// <summary>
    /// Held while one account's check starts or is answered.
    /// </summary>
    /// <param name="bankAccountId">The account.</param>
    public static string Check(string bankAccountId)
        => "BankDebits:Check:" + bankAccountId;
}
