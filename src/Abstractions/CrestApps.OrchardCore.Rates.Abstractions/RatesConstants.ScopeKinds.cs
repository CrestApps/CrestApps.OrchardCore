namespace CrestApps.OrchardCore.Rates;

static partial class RatesConstants
{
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
}
