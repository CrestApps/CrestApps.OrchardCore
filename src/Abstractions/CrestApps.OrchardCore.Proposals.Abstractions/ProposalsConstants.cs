namespace CrestApps.OrchardCore.Proposals;

/// <summary>
/// The names the Proposals module uses.
/// </summary>
public static class ProposalsConstants
{
    /// <summary>
    /// The settings group of proposals.
    /// </summary>
    public const string SettingsGroupId = "proposals";

    /// <summary>
    /// The follow-up kind that reminds a client of a proposal that isn't signed.
    /// </summary>
    public const string FollowUpKind = "ProposalFollowUp";

    /// <summary>
    /// The source of an estimate's line that renews a recurring line of an agreement; its source ID is that line's ID.
    /// </summary>
    public const string AgreementLineSource = "AgreementLine";

    /// <summary>
    /// The group the e-mails of proposals are listed in.
    /// </summary>
    public const string EmailGroup = "Proposals";

    /// <summary>
    /// The kind of the e-mail that tells a client that what they signed was closed without an agreement.
    /// </summary>
    public const string ClosedEmailKind = "ProposalClosed";

    /// <summary>
    /// The most characters of the reason a signed proposal is closed for.
    /// </summary>
    public const int MaxReasonLength = 1000;

    /// <summary>
    /// The longest term an agreement made from a proposal may have, in months.
    /// </summary>
    public const int MaxTermMonths = 120;

    /// <summary>
    /// The names of the public routes.
    /// </summary>
    public static class RouteNames
    {
        /// <summary>
        /// The page where a client reads and signs a proposal.
        /// </summary>
        public const string View = "ProposalsView";

        /// <summary>
        /// Where the signing page posts a signature.
        /// </summary>
        public const string Sign = "ProposalsSign";

        /// <summary>
        /// Where the signing page posts a refusal.
        /// </summary>
        public const string Decline = "ProposalsDecline";

        /// <summary>
        /// The signed copy of a document.
        /// </summary>
        public const string SignedCopy = "ProposalsSignedCopy";
    }

    /// <summary>
    /// The features of the module.
    /// </summary>
    public static class Features
    {
        /// <summary>
        /// Proposals signed online that become an agreement and its first invoice.
        /// </summary>
        public const string Area = "CrestApps.OrchardCore.Proposals";
    }
}
