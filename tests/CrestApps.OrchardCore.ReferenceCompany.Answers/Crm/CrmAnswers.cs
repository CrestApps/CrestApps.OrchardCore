namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// The right answers about leads, opportunities and what is planned with them, at the company's moment.
/// </summary>
public sealed class CrmAnswers
{
    private static readonly string[] _channels = ["Phone", "SMS", "Email"];

    private static readonly Dictionary<string, int> _stages = new(StringComparer.Ordinal)
    {
        ["Prospecting"] = 10,
        ["Qualification"] = 20,
        ["Proposal"] = 50,
        ["Negotiation"] = 75,
        ["Closed Won"] = 100,
        ["Closed Lost"] = 0,
    };

    private readonly ReferenceTables _tables;
    private readonly DateTime _moment;
    private readonly List<(string Kind, ReferenceRow Person, string Channel)> _optOuts;

    internal CrmAnswers(ReferenceTables tables, DateTime moment)
    {
        _tables = tables;
        _moment = moment;
        _optOuts =
        [
            .. tables["lead-opt-outs"].Select(row => ("leads", tables.Find("leads", row["lead"]), row["channel"])),
            .. tables["contact-opt-outs"].Select(row => ("contacts", tables.Find("contacts", row["contact"]), row["channel"])),
        ];

        Leads = tables["leads"].ToDictionary(row => row.Key, CreateLead, StringComparer.Ordinal);
        Planned = [.. tables["activities"].Where(row => row["outcome"] is null).Select(CreateActivity).OrderBy(activity => activity.ScheduledAt)];
        Opportunities = tables["opportunities"].ToDictionary(row => row.Key, CreateOpportunity, StringComparer.Ordinal);
    }

    /// <summary>
    /// Gets how every lead stands, by its key.
    /// </summary>
    public IReadOnlyDictionary<string, LeadAnswer> Leads { get; }

    /// <summary>
    /// Gets how every opportunity stands, by its key.
    /// </summary>
    public IReadOnlyDictionary<string, OpportunityAnswer> Opportunities { get; }

    /// <summary>
    /// Gets what is planned and not done yet, earliest first.
    /// </summary>
    public IReadOnlyList<ActivityAnswer> Planned { get; }

    /// <summary>
    /// Gets the keys of the leads that may be contacted in one way.
    /// </summary>
    /// <param name="channel">The way: Phone, SMS or Email.</param>
    /// <returns>The keys, in order.</returns>
    public IReadOnlyList<string> MayBeContacted(string channel)
    {
        ArgumentException.ThrowIfNullOrEmpty(channel);

        return [.. Leads.Values.Where(lead => lead.IsOpen && lead.Channels.Contains(channel)).Select(lead => lead.Key).Order(StringComparer.Ordinal)];
    }

    private LeadAnswer CreateLead(ReferenceRow row)
    {
        var blocks = _channels.Select(channel => (channel, Reason: GetBlock("leads", row, channel))).Where(entry => entry.Reason is not null).ToDictionary(entry => entry.channel, entry => entry.Reason, StringComparer.Ordinal);

        return new LeadAnswer(
            row.Key,
            row["status"],
            row["status"] is not ("Closed - Not Converted" or "Converted"),
            [.. _channels.Where(channel => !blocks.ContainsKey(channel))],
            blocks);
    }

    // Who shares an address is taken to be one person, so a wish not to be reached there counts for every record that has it,
    // and so does one of a lead for the contact it became, and the other way round.
    private string GetBlock(string kind, ReferenceRow person, string channel)
    {
        var address = GetAddress(person, channel);

        if (address is null)
        {
            return "NoAddress";
        }

        if (_optOuts.Any(optOut => optOut.Channel == channel && (IsSamePerson(optOut.Kind, optOut.Person, kind, person) || string.Equals(GetAddress(optOut.Person, channel), address, StringComparison.OrdinalIgnoreCase))))
        {
            return "OptedOut";
        }

        if (_tables["address-opt-outs"].Any(row => row["channel"] == channel && string.Equals(row["address"], address, StringComparison.OrdinalIgnoreCase)))
        {
            return "AddressOptedOut";
        }

        return channel == "Phone" && _tables["do-not-call-list"].Any(row => row["number"] == address) ? "DoNotCallList" : null;
    }

    // Leads that became the same contact are one person too.
    private static bool IsSamePerson(string kind, ReferenceRow person, string otherKind, ReferenceRow other)
        => (kind == otherKind && person.Key == other.Key) || (GetContact(kind, person) is { } contact && contact == GetContact(otherKind, other));

    private static string GetContact(string kind, ReferenceRow person)
        => kind == "leads" ? person["convertedContact"] : person.Key;

    private string GetAddress(ReferenceRow person, string channel)
    {
        if (channel == "Email")
        {
            return person["email"];
        }

        return person.Values.GetValueOrDefault("sharesNumberWith") is { Length: > 0 } other ? _tables.Find("leads", other)["phone"] : person["phone"];
    }

    private ActivityAnswer CreateActivity(ReferenceRow row)
    {
        var scheduledAt = row.Time("scheduledAt").Value;

        return new ActivityAnswer(row.Key, row["assignee"], scheduledAt, scheduledAt < _moment, IsAllowed(row));
    }

    private bool IsAllowed(ReferenceRow row)
    {
        var channel = row["kind"] switch
        {
            "Call" => "Phone",
            "Email" => "Email",
            _ => null,
        };
        var (kind, key) = row.Record("with");

        if (channel is null)
        {
            return true;
        }

        return GetBlock(kind, _tables.Find(kind, key), channel) is null;
    }

    // What was planned with a lead goes on with the contact it became.
    private bool IsWith(ReferenceRow activity, string contact)
    {
        if (contact is null)
        {
            return false;
        }

        var (kind, key) = activity.Record("with");

        return kind == "leads" ? _tables.Find("leads", key)["convertedContact"] == contact : kind == "contacts" && key == contact;
    }

    private OpportunityAnswer CreateOpportunity(ReferenceRow row)
    {
        var stage = row["stage"];
        var isOpen = stage is not ("Closed Won" or "Closed Lost");
        var closeDate = row.Date("closeDate").Value;

        return new OpportunityAnswer(
            row.Key,
            stage,
            isOpen,
            row.Number("amount"),
            isOpen && row.NumberOrNull("probability") is { } chosen ? (int)chosen : _stages[stage],
            closeDate,
            isOpen && closeDate < DateOnly.FromDateTime(_moment),
            _tables["activities"].Any(activity => activity["outcome"] is null && IsWith(activity, row["contact"])));
    }
}
