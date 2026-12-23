namespace CrestApps.OrchardCore.Banking.BankDebits;

/// <summary>
/// Constants of bank debits: money a business collects from the bank accounts of the people and organizations that owe it.
/// </summary>
public static class BankDebitsConstants
{
    /// <summary>
    /// The YesSql collection of the debits and the account checks.
    /// </summary>
    public const string CollectionName = "BankDebits";

    /// <summary>
    /// The YesSql collection of the observers that still have to be told of a change.
    /// </summary>
    public const string WorkCollectionName = "BankDebitWork";

    /// <summary>
    /// The owner kind and the source kind of the ACH entries and files that collect bank debits.
    /// </summary>
    public const string AchOwnerKind = "BankDebit";

    /// <summary>
    /// The settings group.
    /// </summary>
    public const string SettingsGroupId = "bank-debits";

    /// <summary>
    /// The name of the recipe and deployment step of the settings.
    /// </summary>
    public const string SettingsRecipeStep = "BankDebitSettings";

    /// <summary>
    /// The currency bank files collect.
    /// </summary>
    public const string Currency = "USD";

    /// <summary>
    /// The entry description the Nacha rules ask for when a debit returned for insufficient funds is presented again.
    /// </summary>
    public const string RetryEntryDescription = "RETRY PYMT";

    /// <summary>
    /// The name of the verifier that sends two small deposits whose amounts the account holder reports back.
    /// </summary>
    public const string SmallDepositsVerifier = "SmallDeposits";

    /// <summary>
    /// The purpose the amounts of the small deposits are protected with.
    /// </summary>
    public const string CheckAmountPurpose = "Banking.AccountCheckAmount";

    /// <summary>
    /// The most characters an idempotency key may have.
    /// </summary>
    public const int MaxKeyLength = 128;

    /// <summary>
    /// The largest amount one ACH entry can carry.
    /// </summary>
    public const decimal MaxEntryAmount = 99_999_999.99m;

    /// <summary>
    /// The features.
    /// </summary>
    public static class Features
    {
        /// <summary>
        /// Bank Debits.
        /// </summary>
        public const string BankDebits = "CrestApps.OrchardCore.Banking.BankDebits";
    }

    /// <summary>
    /// The built-in providers.
    /// </summary>
    public static class Providers
    {
        /// <summary>
        /// Collects by bank file (ACH).
        /// </summary>
        public const string Nacha = "Nacha";
    }
}
