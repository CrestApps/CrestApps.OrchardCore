using CrestApps.OrchardCore.Consent;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// The purposes the rules know.
/// </summary>
public static class OutboundPurposes
{
    private static readonly string[] _known =
    [
        ConsentPurposes.Marketing,
        ConsentPurposes.Informational,
        ConsentPurposes.Transactional,
        ConsentPurposes.RequestedCallback,
        ConsentPurposes.ConversationReply,
        ConsentPurposes.SecurityCode,
        ConsentPurposes.ServiceTransfer,
        ConsentPurposes.ComplianceReply,
    ];

    /// <summary>
    /// Gets the purposes a person can choose for a campaign, a template or a workflow task. The others follow from what
    /// the platform does.
    /// </summary>
    public static IReadOnlyList<string> Choosable { get; } =
    [
        ConsentPurposes.Marketing,
        ConsentPurposes.Informational,
        ConsentPurposes.Transactional,
    ];

    /// <summary>
    /// Returns the purpose the rules judge: a known one as it is written, and marketing, the strictest, for anything
    /// else.
    /// </summary>
    /// <param name="purpose">The purpose.</param>
    public static string Normalize(string purpose)
        => _known.FirstOrDefault(known => string.Equals(known, purpose, StringComparison.OrdinalIgnoreCase)) ?? ConsentPurposes.Marketing;
}
