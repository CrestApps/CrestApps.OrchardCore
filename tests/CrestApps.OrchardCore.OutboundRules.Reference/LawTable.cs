namespace CrestApps.OrchardCore.OutboundRules.Reference;

/// <summary>
/// The laws, one line for each. Read from the sheets a lawyer gets, not from the files the gate reads. See there for the
/// sources and for what is uncertain.
/// </summary>
public static class LawTable
{
    /// <summary>
    /// Gets the time zones of a place.
    /// </summary>
    public static IReadOnlyDictionary<string, string[]> TimeZones { get; } = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["US"] = ["America/New_York", "America/Chicago", "America/Denver", "America/Phoenix", "America/Los_Angeles", "America/Anchorage", "America/Adak", "Pacific/Honolulu"],
        ["US-AL"] = ["America/Chicago"],
        ["US-AZ"] = ["America/Phoenix", "America/Denver"],
        ["US-CA"] = ["America/Los_Angeles"],
        ["US-CO"] = ["America/Denver"],
        ["US-CT"] = ["America/New_York"],
        ["US-FL"] = ["America/New_York", "America/Chicago"],
        ["US-GA"] = ["America/New_York"],
        ["US-HI"] = ["Pacific/Honolulu"],
        ["US-IL"] = ["America/Chicago"],
        ["US-IN"] = ["America/New_York", "America/Chicago"],
        ["US-KY"] = ["America/New_York", "America/Chicago"],
        ["US-LA"] = ["America/Chicago"],
        ["US-MA"] = ["America/New_York"],
        ["US-MD"] = ["America/New_York"],
        ["US-ME"] = ["America/New_York"],
        ["US-MI"] = ["America/New_York", "America/Chicago"],
        ["US-MN"] = ["America/Chicago"],
        ["US-MS"] = ["America/Chicago"],
        ["US-NE"] = ["America/Chicago", "America/Denver"],
        ["US-NM"] = ["America/Denver"],
        ["US-NV"] = ["America/Los_Angeles", "America/Denver"],
        ["US-NY"] = ["America/New_York"],
        ["US-OK"] = ["America/Chicago"],
        ["US-OR"] = ["America/Los_Angeles", "America/Denver"],
        ["US-PA"] = ["America/New_York"],
        ["US-RI"] = ["America/New_York"],
        ["US-SD"] = ["America/Chicago", "America/Denver"],
        ["US-TX"] = ["America/Chicago", "America/Denver"],
        ["US-UT"] = ["America/Denver"],
        ["US-VA"] = ["America/New_York"],
        ["US-WA"] = ["America/Los_Angeles"],
        ["US-WY"] = ["America/Denver"],
        ["CA"] = ["America/St_Johns", "America/Halifax", "America/Toronto", "America/Winnipeg", "America/Regina", "America/Edmonton", "America/Vancouver", "America/Whitehorse"],
        ["CA-AB"] = ["America/Edmonton"],
        ["CA-BC"] = ["America/Vancouver", "America/Edmonton"],
        ["CA-NL"] = ["America/St_Johns", "America/Halifax"],
        ["CA-ON"] = ["America/Toronto", "America/Winnipeg"],
        ["CA-QC"] = ["America/Toronto", "America/Halifax"],
    };

    /// <summary>
    /// Gets when something may be sold in a place, by a call or a text.
    /// </summary>
    /// <param name="place">The place.</param>
    /// <param name="day">The day there.</param>
    /// <param name="isText">Whether it is a text.</param>
    /// <returns>The hours, all of which have to allow it.</returns>
    public static IEnumerable<SellingHours> GetSellingHours(string place, DateOnly day, bool isText)
    {
        if (place.StartsWith("CA", StringComparison.Ordinal))
        {
            // The Unsolicited Telecommunications Rules are about calls.
            if (!isText)
            {
                yield return SellingHours.Week((9, 21.5), (10, 18), (10, 18));
            }

            yield break;
        }

        // Everywhere in the country: 8 to 9.
        yield return SellingHours.EveryDay(8, 21);

        var ofTheState = place switch
        {
            "US-AL" or "US-LA" or "US-MS" => SellingHours.Week((8, 20), (8, 20), null, place),
            "US-CT" or "US-NV" => SellingHours.EveryDay(9, 20),
            "US-FL" or "US-MA" or "US-MD" or "US-OK" or "US-OR" or "US-WA" or "US-WY" => SellingHours.EveryDay(8, 20),
            "US-KY" => SellingHours.EveryDay(10, 21),
            "US-MI" or "US-MN" or "US-NM" => SellingHours.EveryDay(9, 21),
            "US-PA" when day >= new DateOnly(2026, 10, 18) => SellingHours.Week((9, 19), (9, 19), null, place),
            "US-PA" => SellingHours.Week((8, 21), (8, 21), (8, 21), place),
            "US-RI" => SellingHours.Week((9, 18), (10, 17), null, place),
            "US-SD" => SellingHours.Week((9, 21), (9, 21), null),
            "US-TX" => SellingHours.Week((9, 21), (9, 21), (12, 21)),
            "US-UT" => SellingHours.Week((8, 21), (8, 21), null, place),
            _ => null,
        };

        if (ofTheState is not null)
        {
            yield return ofTheState;
        }
    }

    /// <summary>
    /// Gets when a machine may call a place, on top of the hours for everybody.
    /// </summary>
    /// <param name="place">The place.</param>
    /// <param name="reason">What the call is for.</param>
    /// <param name="hasMadeVoice">Whether the voice isn't a live person's.</param>
    /// <param name="isFromAList">Whether a system chooses the number.</param>
    /// <returns>The hours, or nothing when there are none of their own.</returns>
    public static SellingHours GetMachineHours(string place, ContactReason reason, bool hasMadeVoice, bool isFromAList)
    {
        if (place.StartsWith("CA", StringComparison.Ordinal))
        {
            // What is told without selling has the hours of selling when a machine speaks.
            return hasMadeVoice && reason == ContactReason.Telling ? SellingHours.Week((9, 21.5), (10, 18), (10, 18)) : null;
        }

        if (reason != ContactReason.Selling)
        {
            return null;
        }

        return place switch
        {
            "US-CA" when hasMadeVoice => SellingHours.EveryDay(9, 21),
            "US-IN" when hasMadeVoice => SellingHours.EveryDay(9, 20),
            "US-ME" when hasMadeVoice => SellingHours.Week((9, 17), null, null),
            "US-NE" when hasMadeVoice => SellingHours.EveryDay(8, 21),
            "US-IL" when hasMadeVoice || isFromAList => SellingHours.EveryDay(9, 21),
            "US-SD" when hasMadeVoice || isFromAList => SellingHours.Week((9, 21), null, null),
            _ => null,
        };
    }

    /// <summary>
    /// Gets how often something may be sold to one person in a place.
    /// </summary>
    /// <param name="place">The place.</param>
    /// <param name="hasMadeVoice">Whether a call is made with a voice that isn't a live person's.</param>
    /// <returns>The largest number, in how many hours, whether only attempts about the same subject count, and whether texts count too.</returns>
    public static (int Times, int Hours, bool SameSubject, bool WithTexts)? GetLargestNumber(string place, bool hasMadeVoice)
        => place switch
        {
            "US-FL" or "US-MD" or "US-OK" => (3, 24, true, true),
            "US-OR" => (3, 24, false, true),

            // A law about devices that call. A text in between doesn't count.
            "US-ME" when hasMadeVoice => (1, 8, false, false),
            _ => null,
        };

    /// <summary>
    /// Whether a state asks for a signature before a system that chooses numbers from a list sells something.
    /// </summary>
    /// <param name="place">The place.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public static bool NeedsSignatureForLists(string place)
        => place is "US-CT" or "US-FL" or "US-MD" or "US-OK";
}
