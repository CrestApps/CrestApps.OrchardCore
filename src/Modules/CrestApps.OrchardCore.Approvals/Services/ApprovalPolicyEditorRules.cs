using CrestApps.OrchardCore.Approvals.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;

namespace CrestApps.OrchardCore.Approvals.Services;

/// <summary>
/// The rules the approval policy editor applies to what is posted, shared by its display drivers and the
/// <c>saveApprovalPolicy</c> AI tool so both save a policy the same way: the standard conditions a policy's type opts
/// into (others are cleared, so they can't keep choosing the policy unseen), the stages (a rule without a kind and a
/// stage without rules are dropped, and the fields of a policy saved before stages are cleared), and the stages fewer
/// people can decide today than they need. The policy handler (<c>ApprovalPolicyHandler</c>) then checks the ranges, as
/// for a recipe.
/// </summary>
internal static class ApprovalPolicyEditorRules
{
    /// <summary>
    /// Gets the standard conditions a policy is chosen by: those of its type, or all of them for a general policy (one
    /// saved before policies had one type), so nothing it holds is hidden.
    /// </summary>
    /// <param name="types">The approval types.</param>
    /// <param name="policy">The policy.</param>
    /// <returns>The conditions.</returns>
    public static ApprovalConditions ConditionsOf(IApprovalTypeCatalog types, ApprovalPolicy policy)
        => string.IsNullOrEmpty(policy?.Type)
            ? ApprovalConditions.Amount | ApprovalConditions.Scope
            : types?.Find(policy.Type)?.Conditions ?? ApprovalConditions.None;

    /// <summary>
    /// Sets the standard conditions; a condition the policy's type doesn't use is cleared.
    /// </summary>
    /// <param name="policy">The policy.</param>
    /// <param name="conditions">The conditions the policy's type uses (<see cref="ConditionsOf"/>).</param>
    /// <param name="minimumAmount">The least amount, or <see langword="null"/>.</param>
    /// <param name="maximumAmount">The most amount, or <see langword="null"/>.</param>
    /// <param name="currency">The currency code, or empty for any.</param>
    /// <param name="accessScope">The access scope, or empty for any.</param>
    public static void ApplyConditions(ApprovalPolicy policy, ApprovalConditions conditions, decimal? minimumAmount, decimal? maximumAmount, string currency, string accessScope)
    {
        ArgumentNullException.ThrowIfNull(policy);

        var amount = conditions.HasFlag(ApprovalConditions.Amount);
        var scope = conditions.HasFlag(ApprovalConditions.Scope);

        policy.MinimumAmount = amount ? minimumAmount : null;
        policy.MaximumAmount = amount ? maximumAmount : null;
        policy.Currency = amount && !string.IsNullOrWhiteSpace(currency) ? currency.Trim().ToUpperInvariant() : null;
        policy.AccessScope = scope && !string.IsNullOrWhiteSpace(accessScope) ? accessScope.Trim() : null;
    }

    /// <summary>
    /// Sets the stages, decided one after the other. Each rule keeps its kind and value, trimmed; a rule without a kind
    /// is dropped, and so is a stage left without rules. The stages are the policy's approvers from now on, so the
    /// fields of a policy saved before stages are cleared. The handler refuses more than ten stages, or ten rules in a
    /// stage.
    /// </summary>
    /// <param name="policy">The policy.</param>
    /// <param name="stages">The stages, in order.</param>
    public static void ApplyStages(ApprovalPolicy policy, IEnumerable<ApprovalStage> stages)
    {
        ArgumentNullException.ThrowIfNull(policy);

        policy.Stages = [.. (stages ?? [])
            .Where(stage => stage is not null)
            .Select(stage => new ApprovalStage
            {
                Title = Clean(stage.Title),
                RequiredApprovals = stage.RequiredApprovals,
                Approvers = [.. (stage.Approvers ?? [])
                    .Where(rule => !string.IsNullOrWhiteSpace(rule?.Kind))
                    .Select(rule => new ApproverRule
                    {
                        Kind = rule.Kind.Trim(),
                        Value = Clean(rule.Value),
                    })],
            })
            .Where(stage => stage.Approvers.Count > 0)];
        policy.Approvers = [];
        policy.RequiredApprovals = policy.Stages.FirstOrDefault()?.RequiredApprovals ?? 1;
    }

    /// <summary>
    /// Lists the stages fewer people can decide today than they need. Such a stage is saved, with a warning: the people
    /// may come later. A stage whose rules depend on the request (the subject's manager) can't be counted ahead.
    /// </summary>
    /// <param name="directory">The approver directory.</param>
    /// <param name="policy">The policy.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Each short stage's number (from 1), the approvals it needs and the people who can decide it.</returns>
    public static async Task<IReadOnlyList<ShortStage>> FindShortStagesAsync(IApproverDirectory directory, ApprovalPolicy policy, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(policy);

        var shortStages = new List<ShortStage>();

        foreach (var (stage, number) in (policy.Stages ?? []).Select((stage, index) => (stage, index + 1)))
        {
            if (await directory.CountPeopleAsync(stage, cancellationToken) is { } people && people < stage.RequiredApprovals)
            {
                shortStages.Add(new ShortStage(number, stage.RequiredApprovals, people));
            }
        }

        return shortStages;
    }

    /// <summary>
    /// Trims a text; a blank one is <see langword="null"/>.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns>The trimmed text.</returns>
    public static string Clean(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>
/// A stage fewer people can decide today than it needs.
/// </summary>
/// <param name="Number">The stage's number, from 1.</param>
/// <param name="RequiredApprovals">The approvals it needs.</param>
/// <param name="People">The people who can decide it today.</param>
internal sealed record ShortStage(int Number, int RequiredApprovals, int People);
