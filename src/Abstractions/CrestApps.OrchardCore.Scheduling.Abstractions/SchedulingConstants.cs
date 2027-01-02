namespace CrestApps.OrchardCore.Scheduling;

/// <summary>
/// Names shared by the scheduling module and the modules that integrate with it.
/// </summary>
public static class SchedulingConstants
{
    /// <summary>
    /// The YesSql collection that holds resources, appointment types, appointments and waitlist entries.
    /// </summary>
    public const string CollectionName = "Scheduling";

    /// <summary>
    /// The source of the calendar events appointments create.
    /// </summary>
    public const string EventSource = "Scheduling";

    /// <summary>
    /// The calendar type of the calendars scheduling creates for resources.
    /// </summary>
    public const string CalendarType = "Appointments";

    /// <summary>
    /// The name of the recipe step, and of the deployment step, that carries the scheduling setup.
    /// </summary>
    public const string RecipeStepName = "Scheduling";

    /// <summary>
    /// The feature identifiers of the scheduling module.
    /// </summary>
    public static class Features
    {
        /// <summary>
        /// The base Scheduling feature.
        /// </summary>
        public const string Scheduling = "CrestApps.OrchardCore.Scheduling";

        /// <summary>
        /// Public booking pages and manage links.
        /// </summary>
        public const string SelfService = "CrestApps.OrchardCore.Scheduling.SelfService";

        /// <summary>
        /// The scheduling HTTP API.
        /// </summary>
        public const string Api = "CrestApps.OrchardCore.Scheduling.Api";

    }

    /// <summary>
    /// The rate-limit groups of the scheduling endpoints. A Rate Limits policy can target them.
    /// </summary>
    public static class RateLimitGroups
    {
        /// <summary>
        /// The public booking page's booking post.
        /// </summary>
        public const string Booking = "scheduling-booking";

        /// <summary>
        /// The posts for a booking a customer has: confirm it, and move or cancel it from the manage link.
        /// </summary>
        public const string ManageBooking = "scheduling-booking-manage";
    }

    /// <summary>
    /// The attempt policies of the scheduling endpoints, overridable in the <c>CrestApps_Throttling:AttemptPolicies</c>
    /// configuration section.
    /// </summary>
    public static class AttemptPolicies
    {
        /// <summary>
        /// Bookings customers make on the public booking page and through the AI tools, per network, or per phone call or
        /// sender of a text or an e-mail. From a private or loopback address, or from none, which can be a proxy's that every
        /// visitor shares, only signed-in customers are counted, each by their account.
        /// </summary>
        public const string BookingNetwork = "scheduling-booking-network";

        /// <summary>
        /// The same bookings, per private or loopback address, or from no address: everybody's behind a proxy whose forwarded
        /// address no one applied. Also per address of a client that speaks for many customers: MCP, A2A, a
        /// server API key or a workflow's AI task.
        /// </summary>
        public const string BookingProxy = "scheduling-booking-proxy";
    }
}
