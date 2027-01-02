namespace CrestApps.OrchardCore.Rates;

static partial class RatesConstants
{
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
}
