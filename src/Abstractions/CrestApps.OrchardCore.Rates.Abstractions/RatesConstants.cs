namespace CrestApps.OrchardCore.Rates;

/// <summary>
/// The constants of the Rates module.
/// </summary>
public static class RatesConstants
{
    /// <summary>
    /// The YesSql collection work roles and rate cards are kept in.
    /// </summary>
    public const string CollectionName = "Rates";

    /// <summary>
    /// The code (or name) of the Time Tracker category a billed stage counts toward. A stage outside it bills zero; with
    /// no such category, every stage is billed.
    /// </summary>
    public const string BillableCategory = "Billable";

    /// <summary>
    /// The record kinds of Rates, for references to its records (such as the usages that keep one from being deleted).
    /// </summary>
    public static class RecordKinds
    {
        /// <summary>A work role.</summary>
        public const string WorkRole = "WorkRole";

        /// <summary>A rate card.</summary>
        public const string RateCard = "RateCard";
    }

    /// <summary>
    /// The names of the recipe and deployment steps.
    /// </summary>
    public static class RecipeSteps
    {
        /// <summary>The work roles step.</summary>
        public const string WorkRoles = "WorkRoles";

        /// <summary>The rate cards step.</summary>
        public const string RateCards = "RateCards";
    }

    /// <summary>
    /// The scope kinds of a rate card. The resolver walks them from the most specific to the least: project, agreement,
    /// party, then default. Modules that own agreements and projects register theirs with <c>AddRateScope</c>, so the
    /// editor offers them only when those modules are on.
    /// </summary>
    public static class ScopeKinds
    {
        /// <summary>The default card of a currency: applies to every request.</summary>
        public const string Default = "Default";

        /// <summary>A party, such as an account: applies to work for it.</summary>
        public const string Party = "Party";

        /// <summary>An agreement: applies to work charged to it.</summary>
        public const string Agreement = "Agreement";

        /// <summary>A project: applies to work on it.</summary>
        public const string Project = "Project";
    }

    /// <summary>
    /// Why a rate could not be resolved. The codes are part of the API, so they never change.
    /// </summary>
    public static class Errors
    {
        /// <summary>No card, line or default rate gives a rate.</summary>
        public const string NoRate = "no-rate";

        /// <summary>The rate is in another currency and no exchange rate converts it on the work date.</summary>
        public const string NoExchangeRate = "no-exchange-rate";

        /// <summary>No currency was asked for and a scope has cards in more than one currency.</summary>
        public const string CurrencyRequired = "currency-required";
    }

    /// <summary>
    /// What decided a rate (<see cref="Models.RateSnapshot.SourceKind"/>).
    /// </summary>
    public static class SourceKinds
    {
        /// <summary>The rate typed on the entry.</summary>
        public const string Override = "Override";

        /// <summary>A rate card.</summary>
        public const string RateCard = "RateCard";

        /// <summary>Nothing: a non-billable entry no card matched.</summary>
        public const string None = "None";
    }

    /// <summary>
    /// The feature identifiers.
    /// </summary>
    public static class Features
    {
        /// <summary>
        /// Rates: work roles, rate cards and the rate resolver.
        /// </summary>
        public const string Rates = "CrestApps.OrchardCore.Rates";

        /// <summary>
        /// The rates JSON API, <c>api/rates/v1</c>.
        /// </summary>
        public const string Api = "CrestApps.OrchardCore.Rates.Api";
    }
}
