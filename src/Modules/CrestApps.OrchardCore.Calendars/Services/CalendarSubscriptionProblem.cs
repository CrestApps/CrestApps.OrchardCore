namespace CrestApps.OrchardCore.Calendars.Services;

/// <summary>
/// What is wrong with a calendar subscription before it is stored.
/// </summary>
[Flags]
internal enum CalendarSubscriptionProblem
{
    /// <summary>
    /// Nothing: the subscription can be stored.
    /// </summary>
    None = 0,

    /// <summary>
    /// The subscription is enabled but its provider is not available.
    /// </summary>
    ProviderNotAvailable = 1,

    /// <summary>
    /// The address does not start with https://, http:// or webcal://.
    /// </summary>
    AddressScheme = 2,
}
