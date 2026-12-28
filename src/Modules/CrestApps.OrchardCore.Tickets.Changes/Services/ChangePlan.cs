using System.Security.Cryptography;
using System.Text.Json;
using CrestApps.OrchardCore.Tickets.Models;

namespace CrestApps.OrchardCore.Tickets.Changes.Services;

/// <summary>
/// The plan of a change, which is what its approval is about: its reason, impact, implementation, back-out and test
/// plans, and its risk answers. The planned window is not part of it, since each standard change sets its own.
/// </summary>
public static class ChangePlan
{
    /// <summary>
    /// Returns the version of a change's plan: two changes with the same plan have the same version. Line endings and
    /// spaces around a text make no difference, because a browser posts them differently from how they were stored.
    /// </summary>
    /// <param name="part">The change.</param>
    /// <returns>The version.</returns>
    public static string VersionOf(ChangePart part)
    {
        ArgumentNullException.ThrowIfNull(part);

        var answers = Answers(part)
            .Select(answer => new[] { answer.Key.ToUpperInvariant(), answer.Value })
            .OrderBy(answer => answer[0], StringComparer.Ordinal);

        string[][] content = [Texts(part), .. answers];

        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(content)));
    }

    /// <summary>
    /// Returns whether nothing of a change's plan is written yet.
    /// </summary>
    /// <param name="part">The change.</param>
    /// <returns><see langword="true"/> when it is blank.</returns>
    public static bool IsBlank(ChangePart part)
    {
        ArgumentNullException.ThrowIfNull(part);

        return Texts(part).All(text => text.Length == 0) && !Answers(part).Any();
    }

    /// <summary>
    /// Returns whether standard changes may be made from a ticket: it is a standard change template whose plan, as it is
    /// now, someone other than its writer approved.
    /// </summary>
    /// <param name="part">The change.</param>
    /// <returns><see langword="true"/> when they may.</returns>
    public static bool IsApprovedTemplate(ChangePart part)
    {
        ArgumentNullException.ThrowIfNull(part);

        return part.IsTemplate
            && part.Type == ChangeType.Standard
            && part.TemplateApproval is { } approval
            && string.Equals(approval.PlanVersion, VersionOf(part), StringComparison.Ordinal);
    }

    /// <summary>
    /// Returns whether a person may approve a change's plan as a template as far as who wrote it goes: the plan is
    /// written, everyone who wrote it is known, and the person is none of them. Whether the person holds the permission
    /// to approve changes is the caller's check.
    /// </summary>
    /// <param name="part">The change.</param>
    /// <param name="userId">The person.</param>
    /// <returns><see langword="true"/> when they may.</returns>
    public static bool IsWrittenByOthers(ChangePart part, string userId)
    {
        ArgumentNullException.ThrowIfNull(part);

        return !string.IsNullOrEmpty(userId)
            && part.PlanWriterIds is { Count: > 0 } writers
            && !writers.Any(string.IsNullOrEmpty)
            && !writers.Contains(userId, StringComparer.OrdinalIgnoreCase);
    }

    private static string[] Texts(ChangePart part)
        => [Text(part.Reason), Text(part.Impact), Text(part.ImplementationPlan), Text(part.BackoutPlan), Text(part.TestPlan)];

    private static IEnumerable<KeyValuePair<string, string>> Answers(ChangePart part)
        => (part.RiskAnswers ?? []).Where(answer => !string.IsNullOrEmpty(answer.Value));

    private static string Text(string value)
        => (value ?? string.Empty).ReplaceLineEndings("\n").Trim();
}
