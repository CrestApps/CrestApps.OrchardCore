namespace CrestApps.OrchardCore.Rates;

static partial class RatesConstants
{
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
}
