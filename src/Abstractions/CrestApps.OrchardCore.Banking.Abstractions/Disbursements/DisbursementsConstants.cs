namespace CrestApps.OrchardCore.Banking.Disbursements;

/// <summary>
/// Names shared by the Disbursements module and the modules that build on it.
/// </summary>
public static class DisbursementsConstants
{
    /// <summary>
    /// The YesSql collection that holds disbursements and batches.
    /// </summary>
    public const string CollectionName = "Disbursements";

    /// <summary>
    /// The name of the recipe and deployment step that carries disbursements (opt-in history).
    /// </summary>
    public const string RecipeStepName = "Disbursements";

    /// <summary>
    /// The data protection purpose of batch files, which hold account numbers.
    /// </summary>
    public const string FileProtectionPurpose = "Disbursements.Files";

    /// <summary>
    /// The folder of the tenant file store that holds batch files.
    /// </summary>
    public const string FileStoreFolder = "Disbursements";

    /// <summary>
    /// The feature ids of Banking's money-out features.
    /// </summary>
    public static class Features
    {
        /// <summary>
        /// The Disbursements feature: disbursements, batches, the manual provider and, with Checks on, the check provider.
        /// </summary>
        public const string Disbursements = "CrestApps.OrchardCore.Banking.Disbursements";

        /// <summary>
        /// Direct Deposit: the bank file (Nacha) provider for US dollar accounts, with ACH files, prenotes, returns and
        /// change notices.
        /// </summary>
        public const string DirectDeposit = "CrestApps.OrchardCore.Banking.DirectDeposit";

        /// <summary>
        /// Direct Deposit (EFT, Canada): the bank file (CPA Standard 005) provider for Canadian accounts, with EFT
        /// originators and returns recorded by hand.
        /// </summary>
        public const string EftDirectDeposit = "CrestApps.OrchardCore.Banking.EftDirectDeposit";
    }

    /// <summary>
    /// How a disbursement is paid. Open: a provider can add its own method.
    /// </summary>
    public static class Methods
    {
        /// <summary>
        /// A bank transfer through a bank file: an ACH credit in the United States, an EFT credit in Canada.
        /// </summary>
        public const string Ach = "Ach";

        /// <summary>
        /// A printed check.
        /// </summary>
        public const string Check = "Check";

        /// <summary>
        /// Paid outside the system, and recorded.
        /// </summary>
        public const string Manual = "Manual";

        /// <summary>
        /// Through a payment provider's payout API.
        /// </summary>
        public const string Provider = "Provider";
    }

    /// <summary>
    /// The names of the built-in providers.
    /// </summary>
    public static class Providers
    {
        /// <summary>
        /// The bank file (Nacha) provider.
        /// </summary>
        public const string Nacha = "Nacha";

        /// <summary>
        /// The Canadian bank file (CPA Standard 005) provider.
        /// </summary>
        public const string Cpa005 = "Cpa005";

        /// <summary>
        /// The check provider.
        /// </summary>
        public const string Check = "Check";

        /// <summary>
        /// The manual provider.
        /// </summary>
        public const string Manual = "Manual";
    }

    /// <summary>
    /// The source kind of the disbursements and checks that pay pay statements. A Canadian bank file gives them the
    /// payroll transaction code.
    /// </summary>
    public const string PayStatementSourceKind = "PayStatement";

    /// <summary>
    /// The source kind of the zero-amount test entries that verify bank accounts.
    /// </summary>
    public const string PrenoteSourceKind = "Prenote";

    /// <summary>
    /// The source kind of the small deposits that check whether someone controls a bank account. They go to an account that
    /// isn't verified yet, are always less than a dollar, and their amounts are the secret the account holder proves they
    /// know, so no page, report, event, export or message shows them.
    /// </summary>
    public const string AccountCheckSourceKind = "AccountCheck";

    /// <summary>
    /// The amount every small deposit of an account check stays below.
    /// </summary>
    public const decimal AccountCheckAmountLimit = 1m;

    /// <summary>
    /// The entry description the Nacha rules ask for on the small deposits of an account check.
    /// </summary>
    public const string AccountCheckEntryDescription = "ACCTVERIFY";

    /// <summary>
    /// The kind of record a disbursement is to ACH Origination, which names the handler that closes it when the bank
    /// returns its entry. Never change it: files and entries are stored with it.
    /// </summary>
    public const string AchOwnerKind = "Disbursement";
}
