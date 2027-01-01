namespace CrestApps.OrchardCore.Bookings;

public static class BookingsConstants
{
    public const string Feature = "CrestApps.OrchardCore.Bookings";

    /// <summary>
    /// The YesSql collection that holds dates, bookings and balances.
    /// </summary>
    public const string CollectionName = "Bookings";

    public const string PartName = "BookingPart";

    /// <summary>
    /// The content type whose fields are asked for each traveler, or attendee, of a booking.
    /// </summary>
    public const string TravelerContentType = "Traveler";

    /// <summary>
    /// The tender a booking's balance is put on: owed later, and charged to the card the deposit was paid with.
    /// </summary>
    public const string BalanceTenderKey = "booking-balance";

    public const string TransactionSource = "Bookings";

    /// <summary>
    /// The purpose of the signed token in the link that takes someone on a waitlist to the places offered to them.
    /// </summary>
    public const string WaitlistOfferPurpose = "CrestApps.Bookings.WaitlistOffer";

    /// <summary>
    /// The request group of Orchard Core's Rate Limits that joining a waitlist is tagged with: a guest gives any e-mail
    /// address and is e-mailed when places free up, so one network can't fill a waitlist with addresses.
    /// </summary>
    public const string WaitlistRateLimitGroup = "booking-waitlist";

    /// <summary>
    /// The attempt policy of places asked for on a waitlist, per network, overridable in the
    /// <c>CrestApps_Throttling:AttemptPolicies</c> configuration section. Apart from the checkouts a network starts, so
    /// people who join the waitlists of a busy day from one shared network don't use up its purchases.
    /// </summary>
    public const string WaitlistJoinAttemptPolicy = "booking-waitlist-join-network";

    /// <summary>
    /// The attempt policy of places guests ask for on a waitlist from one loopback or private address, or from none, which can
    /// be a proxy's whose forwarded address no one applied, and so every guest's: 300 per hour.
    /// </summary>
    public const string WaitlistJoinProxyAttemptPolicy = "booking-waitlist-join-proxy";

    /// <summary>
    /// The keys a booking keeps on its cart and order line.
    /// </summary>
    public static class Details
    {
        /// <summary>
        /// The date of a departure or a stay's first night (<c>yyyy-MM-dd</c>), or a time slot's start (<c>yyyy-MM-ddTHH:mm</c>).
        /// </summary>
        public const string Date = "booking.date";

        /// <summary>
        /// A stay's check-out date (<c>yyyy-MM-dd</c>).
        /// </summary>
        public const string End = "booking.end";

        /// <summary>
        /// The occupancy chosen, such as a double room.
        /// </summary>
        public const string Occupancy = "booking.occupancy";

        /// <summary>
        /// How a time slot repeats, as an RFC 5545 weekly recurrence rule with a count or a last date, such as
        /// <c>FREQ=WEEKLY;INTERVAL=2;COUNT=10</c>. Made from <see cref="RepeatEvery"/>, <see cref="RepeatTimes"/> and
        /// <see cref="RepeatUntil"/> when the line is added.
        /// </summary>
        public const string Repeat = "booking.repeat";

        /// <summary>
        /// Posted with a time slot: every how many weeks it repeats, or empty when it doesn't.
        /// </summary>
        public const string RepeatEvery = "booking.repeat.every";

        /// <summary>
        /// Posted with a time slot that repeats: how many times it takes place, the first included.
        /// </summary>
        public const string RepeatTimes = "booking.repeat.times";

        /// <summary>
        /// Posted with a time slot that repeats: the last date it can take place on (<c>yyyy-MM-dd</c>), in place of a number
        /// of times.
        /// </summary>
        public const string RepeatUntil = "booking.repeat.until";

        /// <summary>
        /// The waitlist entry whose offered places the line books. Posted as the signed token of the offer's link, and kept
        /// as the entry's id once the token is checked.
        /// </summary>
        public const string Offer = "booking.offer";
    }
}
