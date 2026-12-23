using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.Proposals.Services;

/// <summary>
/// The merge fields the terms of a proposal can use.
/// </summary>
internal static partial class ProposalMergeFields
{
    /// <summary>
    /// The fields, as the terms write them.
    /// </summary>
    public static readonly string[] Names =
    [
        "Client.Name",
        "Client.SignerName",
        "Client.Email",
        "Proposal.Number",
        "Proposal.Date",
        "Proposal.ValidUntil",
        "Proposal.OneTimeTotal",
        "Plan.Name",
        "Plan.Price",
        "Plan.IncludedHours",
        "Plan.OverageRate",
        "Term.StartDate",
        "Term.Length",
        "Term.Renewal",
    ];

    /// <summary>
    /// The fields a text prints that have no value here: a name that doesn't exist, or one with nothing to say in this
    /// proposal.
    /// </summary>
    public static List<string> FindUnknown(string text, IReadOnlyDictionary<string, Dictionary<string, string>> values)
    {
        ArgumentNullException.ThrowIfNull(values);

        return [.. Outputs().Matches(text ?? string.Empty)
            .Select(match => match.Groups["path"].Value)
            // A literal, or a variable the text assigns itself.
            .Where(path => char.IsLetter(path[0]) && !IsAssigned(text, path.Split('.')[0]))
            .Where(path => path.Split('.') is not [var group, var name] || !values.TryGetValue(group, out var fields) || !fields.TryGetValue(name, out var value) || string.IsNullOrEmpty(value))
            .Distinct(StringComparer.Ordinal)];
    }

    private static bool IsAssigned(string text, string name)
        => Regex.IsMatch(text, @"\{%-?\s*(assign|capture|for)\s+" + Regex.Escape(name) + @"\b", RegexOptions.None, TimeSpan.FromSeconds(1));

    [GeneratedRegex(@"\{\{-?\s*(?<path>[A-Za-z_][\w.\-]*)", RegexOptions.None, 1000)]
    private static partial Regex Outputs();
}
