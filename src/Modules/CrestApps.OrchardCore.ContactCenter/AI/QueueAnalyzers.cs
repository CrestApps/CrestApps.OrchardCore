using CrestApps.OrchardCore.ContactCenter.Core.Models.Dispatch;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Reports.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Models;

namespace CrestApps.OrchardCore.ContactCenter.AI;

/// <summary>
/// Words the reasons a record is held back, for a model to read.
/// </summary>
internal static class BlockerWords
{
    /// <summary>
    /// Describes a reason a record or a queue is not being dispatched.
    /// </summary>
    /// <param name="blocker">The reason.</param>
    /// <returns>The words for it.</returns>
    public static string Describe(DispatchBlocker blocker)
        => blocker switch
        {
            DispatchBlocker.DialableNow => "dialable now",
            DispatchBlocker.QueueDisabled => "the queue is turned off",
            DispatchBlocker.BusinessHoursClosed => "the queue's business hours are closed",
            DispatchBlocker.NotQueued => "not in the queue, so routing never sees it",
            DispatchBlocker.ProfileDisabled => "the dialer profile is turned off",
            DispatchBlocker.ScheduledForLater => "scheduled for later",
            DispatchBlocker.RetryCoolDown => "waiting out the retry delay",
            DispatchBlocker.AttemptsExhausted => "out of attempts",
            DispatchBlocker.NoDestination => "no number to dial",
            DispatchBlocker.DoNotCall => "do not call",
            DispatchBlocker.NationalDoNotCallRegistry => "on the national do-not-call registry",
            DispatchBlocker.OutsideCallingWindow => "outside the calling window",
            DispatchBlocker.NumberNotInService => "number not in service",
            DispatchBlocker.ComplianceScreeningUnavailable => "compliance check unavailable",
            DispatchBlocker.AbandonmentRateExceeded => "abandonment rate cap reached",
            DispatchBlocker.ProfileMissing => "the dialer profile it is stamped with no longer exists",
            DispatchBlocker.AssignedToUser => "assigned to a user for manual work",
            DispatchBlocker.ConsentMissing => "no consent covers the call",
            DispatchBlocker.CallingRulesNotConfirmed => "the calling rules of the person's place are not confirmed",
            DispatchBlocker.ContactedTooOften => "contacted too often for now",
            DispatchBlocker.CallerIdNotAllowed => "the caller ID is not allowed",
            DispatchBlocker.DestinationNotAllowed => "the destination is not allowed",
            DispatchBlocker.CallbackExpired => "the callback was asked for too long ago",
            DispatchBlocker.PossibleStopRequest => "a possible stop request waits for review",
            _ => blocker.ToString(),
        };

    /// <summary>
    /// Says whether a reason only means the record is not due yet, which time settles by itself.
    /// </summary>
    /// <param name="blocker">The reason.</param>
    /// <returns><see langword="true"/> when nobody has to do anything about it.</returns>
    public static bool IsNotDueYet(DispatchBlocker blocker)
        => blocker is DispatchBlocker.ScheduledForLater or DispatchBlocker.RetryCoolDown or DispatchBlocker.OutsideCallingWindow;
}

/// <summary>
/// Tells the records the AI works apart from the ones that are dialed for agents. The automated processor picks an AI
/// record up by its time, so it is never in a queue, and being in none is no problem.
/// </summary>
internal static class AutomatedRecords
{
    /// <summary>
    /// Counts the AI's records.
    /// </summary>
    /// <param name="mix">The pending records grouped by source, interaction type and channel.</param>
    /// <returns>How many of them the AI works.</returns>
    public static int Count(IEnumerable<DispatchActivityGroup> mix)
        => (mix ?? [])
            .Where(group => string.Equals(group.InteractionType, nameof(ActivityInteractionType.Automated), StringComparison.Ordinal))
            .Sum(group => group.Count);

    /// <summary>
    /// Leaves the AI's records out of the ones that are held back for not being in the queue.
    /// </summary>
    /// <param name="buckets">The records by what holds them back.</param>
    /// <param name="automated">How many of them the AI works.</param>
    /// <returns>The records held back, without the ones that can be dialed now.</returns>
    public static IReadOnlyList<DispatchBucket> HeldBackWithout(IEnumerable<DispatchBucket> buckets, int automated)
        => [.. (buckets ?? [])
            .Where(bucket => bucket.Blocker != DispatchBlocker.DialableNow)
            .Select(bucket => bucket.Blocker == DispatchBlocker.NotQueued
                ? new DispatchBucket { Blocker = bucket.Blocker, Count = bucket.Count - automated, NextDueUtc = bucket.NextDueUtc }
                : bucket)
            .Where(bucket => bucket.Count > 0)];

    /// <summary>
    /// Says that the AI works some records.
    /// </summary>
    /// <param name="count">How many.</param>
    /// <returns>The finding.</returns>
    public static ToolFinding Describe(int count)
        => new(
            "HandledByAI",
            Likelihood.Informational,
            $"{count} pending record(s) are worked by the AI, not by agents: the automated processor starts each one when it is due, so they are in no queue and need none.",
            new { count });
}

/// <summary>
/// What was read about one campaign for the inventory.
/// </summary>
/// <param name="CampaignId">The campaign's identifier.</param>
/// <param name="Name">The campaign's name.</param>
/// <param name="Summary">Its pending records split by what the dialer can do with them.</param>
/// <param name="Rows">Its queue rows: the stamped dialer profiles with what waits, is reserved and is assigned.</param>
/// <param name="SignedInAgents">How many agents are signed in to it.</param>
/// <param name="AvailableAgents">How many of them are Available.</param>
/// <param name="BusyAgents">How many of them hold an offer, are on a call or are in after-call work.</param>
internal sealed record CampaignInventoryFacts(
    string CampaignId,
    string Name,
    DialerCampaignDispatchSummary Summary,
    IReadOnlyList<DialerQueueInventoryRow> Rows,
    int SignedInAgents,
    int AvailableAgents,
    int BusyAgents);

/// <summary>
/// What the analyzer concluded about a campaign.
/// </summary>
/// <param name="Verdict">The answer.</param>
/// <param name="Findings">The findings, most likely first.</param>
internal sealed record InventoryAnalysis(string Verdict, IReadOnlyList<ToolFinding> Findings);

/// <summary>
/// Explains what a campaign holds: how many records wait, are held back and why, are not in any queue and are assigned to
/// a user for manual work.
/// </summary>
internal static class CampaignInventoryAnalyzer
{
    /// <summary>
    /// Analyzes one campaign.
    /// </summary>
    /// <param name="facts">What was read about it.</param>
    /// <param name="times">The clock that writes times in the time zone of the person who asks.</param>
    /// <returns>The verdict and findings.</returns>
    public static InventoryAnalysis Analyze(CampaignInventoryFacts facts, ToolClock times)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(times);

        var summary = facts.Summary;
        var queued = facts.Rows.Where(row => row.QueueId is not null).ToArray();
        var inQueue = queued.Sum(row => row.WaitingCount + row.ReservedCount + row.AssignedCount);
        var findings = new List<ToolFinding>();
        var automated = CountAutomated(facts.Rows);
        var pending = summary.PendingCount - automated;
        var notInAnyQueue = Math.Max(0, summary.NotInAnyQueueCount - automated);

        if (automated > 0)
        {
            findings.Add(AutomatedRecords.Describe(automated));
        }

        if (pending > 0 && inQueue == 0)
        {
            findings.Add(new ToolFinding(
                "NoQueue",
                Likelihood.Certain,
                $"Campaign '{facts.Name}' has {pending} pending record(s) for agents but no queue holds any of them: nothing is waiting, reserved or assigned in its queue, so no agent can be offered work from it. " +
                    $"{summary.AssignedToUserCount} are assigned to a user for manual work from their own list, {notInAnyQueue} are in no queue at all.",
                new { pendingCount = pending, notInAnyQueueCount = notInAnyQueue, summary.AssignedToUserCount }));
        }
        else if (notInAnyQueue > 0)
        {
            findings.Add(new ToolFinding(
                "NotInAnyQueue",
                Likelihood.Certain,
                $"{notInAnyQueue} pending record(s) of campaign '{facts.Name}' are in no queue, so routing never sees them. {inQueue} other record(s) are in its queue.",
                new { notInAnyQueueCount = notInAnyQueue, inQueue }));
        }

        if (summary.AssignedToUserCount > 0 && inQueue > 0)
        {
            findings.Add(new ToolFinding(
                "AssignedToUsers",
                Likelihood.Informational,
                $"{summary.AssignedToUserCount} pending record(s) are assigned to a user for manual work from their own list, so the dialer never offers them to anyone else.",
                new { summary.AssignedToUserCount }));
        }

        if (pending > 0 && summary.DialableNowCount == 0 && notInAnyQueue == 0 && summary.AssignedToUserCount == 0)
        {
            var heldBack = AutomatedRecords.HeldBackWithout(summary.Buckets, automated);
            var reasons = string.Join(", ", heldBack.Take(5).Select(bucket => $"{bucket.Count} {BlockerWords.Describe(bucket.Blocker)}"));

            findings.Add(new ToolFinding(
                "NothingDialable",
                DispatchAnalyzer.IsNothingDueYet(heldBack) ? Likelihood.Informational : Likelihood.Certain,
                $"None of the {pending} pending record(s) of campaign '{facts.Name}' can be dialed right now: {reasons}.",
                new { buckets = heldBack.Select(bucket => new { reason = bucket.Blocker.ToString(), bucket.Count, bucket.NextDueUtc }) }));
        }

        if (summary.ScheduledForLaterCount > 0)
        {
            findings.Add(new ToolFinding(
                "ScheduledForLater",
                Likelihood.Informational,
                $"{summary.ScheduledForLaterCount} record(s) wait for a time set on them" +
                    (summary.NextDueUtc.HasValue ? $"; the first is due at {times.Format(summary.NextDueUtc)}." : "."),
                new { count = summary.ScheduledForLaterCount, summary.NextDueUtc }));
        }

        foreach (var bucket in summary.OtherHeldBackReasons.Take(5))
        {
            findings.Add(new ToolFinding(
                $"HeldBack.{bucket.Blocker}",
                bucket.Blocker is DispatchBlocker.NoDestination or DispatchBlocker.ProfileDisabled or DispatchBlocker.ProfileMissing or DispatchBlocker.QueueDisabled
                    ? Likelihood.Certain
                    : BlockerWords.IsNotDueYet(bucket.Blocker) ? Likelihood.Informational : Likelihood.Likely,
                $"{bucket.Count} record(s) are held back because {BlockerWords.Describe(bucket.Blocker)}" +
                    (bucket.NextDueUtc.HasValue ? $"; the first becomes due at {times.Format(bucket.NextDueUtc)}." : "."),
                new { reason = bucket.Blocker.ToString(), bucket.Count, bucket.NextDueUtc }));
        }

        if (summary.DialableNowCount > 0 && facts.SignedInAgents == 0)
        {
            findings.Add(new ToolFinding(
                "NobodySignedIn",
                Likelihood.Certain,
                $"{summary.DialableNowCount} record(s) of campaign '{facts.Name}' can be dialed now but no agent is signed in to it.",
                new { summary.DialableNowCount }));
        }
        else if (summary.DialableNowCount > 0 && facts.AvailableAgents == 0 && facts.BusyAgents > 0)
        {
            findings.Add(new ToolFinding(
                "AgentsBusy",
                Likelihood.Informational,
                $"{summary.DialableNowCount} record(s) of campaign '{facts.Name}' can be dialed now and {DispatchAnalyzer.DescribeBusy(facts.BusyAgents, facts.SignedInAgents)}",
                new { summary.DialableNowCount, facts.BusyAgents, facts.SignedInAgents }));
        }
        else if (summary.DialableNowCount > 0 && facts.AvailableAgents == 0)
        {
            findings.Add(new ToolFinding(
                "NoAvailableAgent",
                Likelihood.Likely,
                $"{summary.DialableNowCount} record(s) of campaign '{facts.Name}' can be dialed now; {facts.SignedInAgents} agent(s) are signed in but none is Available.",
                new { summary.DialableNowCount, facts.SignedInAgents }));
        }
        else if (summary.DialableNowCount > 0)
        {
            findings.Add(new ToolFinding(
                "Dialable",
                Likelihood.Informational,
                $"{summary.DialableNowCount} record(s) can be dialed now and {facts.AvailableAgents} of {facts.SignedInAgents} signed-in agent(s) are Available.",
                new { summary.DialableNowCount, facts.AvailableAgents, facts.SignedInAgents }));
        }

        if (summary.NotEvaluatedCount > 0)
        {
            findings.Add(new ToolFinding(
                "NotEvaluated",
                Likelihood.Informational,
                $"{summary.NotEvaluatedCount} record(s) were counted but not explained, because one pass reads a limited number of records.",
                new { summary.NotEvaluatedCount }));
        }

        var ordered = ToolFinding.Order(findings);

        // A campaign with nothing due has no problem, but why nothing is dialed is still the answer.
        var first = ordered.FirstOrDefault(finding => finding.Likelihood is Likelihood.Certain or Likelihood.Likely) ??
            ordered.FirstOrDefault(finding => finding.Code == "NothingDialable");
        var counts = $"Campaign '{facts.Name}': {summary.PendingCount} pending, {summary.DialableNowCount} dialable now, {summary.HeldBackCount - automated} held back" +
            (automated > 0 ? $", {automated} worked by the AI." : ".");

        return new InventoryAnalysis(first is null ? counts : $"{counts} {first.Summary}", ordered);
    }

    /// <summary>
    /// Counts the pending records the AI works, which are in no queue.
    /// </summary>
    /// <param name="rows">The campaign's rows.</param>
    /// <returns>How many there are.</returns>
    public static int CountAutomated(IEnumerable<DialerQueueInventoryRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        return rows.Where(row => row.QueueId is null).Sum(row => AutomatedRecords.Count(row.ActivityMix));
    }
}

/// <summary>
/// What was read about one queue or campaign for the dispatch diagnostics.
/// </summary>
/// <param name="Diagnosis">What the dispatch diagnostics service found.</param>
/// <param name="Name">The queue's or campaign's name.</param>
/// <param name="LastRoutingDecisionUtc">When routing last decided for the queue, or <see langword="null"/> when it never has.</param>
/// <param name="SignedInAgents">How many agents are signed in to it.</param>
/// <param name="AvailableAgents">How many of them are Available.</param>
/// <param name="BusyAgents">How many of them hold an offer, are on a call or are in after-call work.</param>
/// <param name="PacingState">What the paced dialer is doing for it, when it is paced; otherwise <see langword="null"/>.</param>
/// <param name="PacingStalledMinutes">How long no pacing cycle completed, when the dialer stalled.</param>
/// <param name="PacingLockNotAcquiredSinceUtc">Since when every pacing cycle skipped itself for want of the lock.</param>
/// <param name="NowUtc">The time it was read.</param>
internal sealed record QueueDispatchFacts(
    QueueDispatchDiagnostics Diagnosis,
    string Name,
    DateTime? LastRoutingDecisionUtc,
    int SignedInAgents,
    int AvailableAgents,
    int BusyAgents,
    string PacingState,
    int? PacingStalledMinutes,
    DateTime? PacingLockNotAcquiredSinceUtc,
    DateTime NowUtc);

/// <summary>
/// Says whether routing and the dialer are doing anything for a queue that has work, and if not why.
/// </summary>
internal static class DispatchAnalyzer
{
    /// <summary>
    /// How long a queue with work due may go without a routing decision before it counts as quiet.
    /// </summary>
    public static readonly TimeSpan QuietAfter = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Analyzes one queue.
    /// </summary>
    /// <param name="facts">What was read about it.</param>
    /// <param name="times">The clock that writes times in the time zone of the person who asks.</param>
    /// <returns>The verdict and findings.</returns>
    public static InventoryAnalysis Analyze(QueueDispatchFacts facts, ToolClock times)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(times);

        var diagnosis = facts.Diagnosis;
        var label = diagnosis.CampaignId is null ? $"Queue '{facts.Name}'" : $"Campaign '{facts.Name}'";
        var findings = new List<ToolFinding>();
        var automated = AutomatedRecords.Count(diagnosis.ActivityMix);
        var heldBack = AutomatedRecords.HeldBackWithout(diagnosis.Buckets, automated);

        // What waits in a campaign's queue includes the records that are not due yet, so only what can be dialed is due. The
        // records are read earliest first: when one of the ones read is set for later, so are the ones that were not read.
        var workDue = diagnosis.CampaignId is null
            ? diagnosis.WaitingItemCount > 0 || diagnosis.PendingCount > 0
            : diagnosis.DialableNowCount > 0 ||
                (diagnosis.PendingCount > diagnosis.EvaluatedCount && heldBack.All(bucket => bucket.Blocker != DispatchBlocker.ScheduledForLater));

        // Agents who hold an offer or are on a call are the work happening, not a reason nothing does.
        var agentsBusy = facts.AvailableAgents == 0 && facts.BusyAgents > 0;

        if (diagnosis.QueueBlocker is { } blocker)
        {
            findings.Add(new ToolFinding(
                $"Queue.{blocker}",
                Likelihood.Certain,
                $"{label} hands nobody work because {BlockerWords.Describe(blocker)}.",
                new { blocker = blocker.ToString() }));
        }

        if (facts.PacingLockNotAcquiredSinceUtc.HasValue)
        {
            findings.Add(new ToolFinding(
                "Pacing.LockNotAcquired",
                Likelihood.Certain,
                $"{label}: the paced dialer cannot take the queue's pacing lock, so every cycle skips itself. This has lasted since {times.Format(facts.PacingLockNotAcquiredSinceUtc)}. Calls are not placed until the lock holder is cleared.",
                new { sinceUtc = facts.PacingLockNotAcquiredSinceUtc }));
        }
        else if (facts.PacingStalledMinutes is { } stalled)
        {
            findings.Add(new ToolFinding(
                "Pacing.Stalled",
                Likelihood.Certain,
                $"{label}: work is waiting but no pacing cycle completed for {stalled} minute(s). The dialer for this campaign has stopped.",
                new { stalledMinutes = stalled }));
        }

        if (automated > 0)
        {
            findings.Add(AutomatedRecords.Describe(automated));
        }

        if (workDue && facts.SignedInAgents == 0)
        {
            findings.Add(new ToolFinding(
                "NobodySignedIn",
                Likelihood.Certain,
                $"{label} has work due but no agent is signed in to it.",
                new { diagnosis.WaitingItemCount, diagnosis.DialableNowCount }));
        }
        else if (workDue && agentsBusy)
        {
            findings.Add(new ToolFinding(
                "AgentsBusy",
                Likelihood.Informational,
                $"{label} has work due and {DescribeBusy(facts.BusyAgents, facts.SignedInAgents)}",
                new { facts.BusyAgents, facts.SignedInAgents }));
        }
        else if (workDue && facts.AvailableAgents == 0)
        {
            findings.Add(new ToolFinding(
                "NoAvailableAgent",
                Likelihood.Likely,
                $"{label} has work due; {facts.SignedInAgents} agent(s) are signed in but none is Available.",
                new { facts.SignedInAgents }));
        }

        if (diagnosis.RoutingFinding is { } routing)
        {
            var reason = DecisionPatterns.NameOf(routing.Reason);
            var meaning = DecisionPatterns.Explain(reason);

            findings.Add(new ToolFinding(
                "Routing.LastDecision",
                !workDue || (agentsBusy && reason is nameof(ActivityRoutingReasons.NoAgentsAvailable)) ? Likelihood.Informational : Likelihood.Likely,
                $"Routing's latest decision for {label} was {reason} at {times.Format(routing.OccurredUtc)} with {routing.CandidateCount} candidate agent(s)." +
                    (meaning is null ? string.Empty : $" {meaning}") +
                    (routing.CandidateReasons.Count == 0 ? string.Empty : $" Why candidates were passed over: {string.Join(", ", routing.CandidateReasons.Select(reason => $"{reason.AgentCount} x {reason.Reason}"))}."),
                routing));
        }

        // The pacing health says whether a paced campaign's cycles run, and names it when they don't. Its routing decisions
        // don't: a predictive dialer that calls ahead of its agents places its calls without one.
        if (workDue && diagnosis.QueueBlocker is null && facts.PacingState is null && facts.SignedInAgents > 0)
        {
            var quiet = facts.LastRoutingDecisionUtc is null || facts.NowUtc - facts.LastRoutingDecisionUtc.Value > QuietAfter;

            if (quiet)
            {
                findings.Add(new ToolFinding(
                    "Routing.Quiet",
                    Likelihood.Likely,
                    facts.LastRoutingDecisionUtc is null
                        ? $"{label} has work due and agents signed in, but routing has never recorded a decision for it. Routing may not be running for it."
                        : $"{label} has work due and agents signed in, but routing last decided for it at {times.Format(facts.LastRoutingDecisionUtc)}, more than {QuietAfter.TotalMinutes:0} minutes ago. Routing may not be running for it.",
                    new { facts.LastRoutingDecisionUtc }));
            }
        }

        if (diagnosis.CampaignId is not null && diagnosis.PendingCount > automated && diagnosis.DialableNowCount == 0)
        {
            var reasons = string.Join(", ", heldBack.Take(5).Select(bucket => $"{bucket.Count} {BlockerWords.Describe(bucket.Blocker)}"));

            findings.Add(new ToolFinding(
                "NothingDialable",
                IsNothingDueYet(heldBack) ? Likelihood.Informational : Likelihood.Certain,
                $"None of {label}'s {diagnosis.PendingCount - automated} pending record(s) for agents can be dialed now: {(reasons.Length == 0 ? "none were explained" : reasons)}.",
                new { buckets = heldBack.Select(bucket => new { reason = bucket.Blocker.ToString(), bucket.Count, bucket.NextDueUtc }) }));
        }

        var ordered = ToolFinding.Order(findings);
        var problem = ordered.FirstOrDefault(finding => finding.Likelihood is Likelihood.Certain or Likelihood.Likely);

        return new InventoryAnalysis(
            problem is null
                ? $"{label} is working: {(workDue ? "work is due and nothing blocks it" : "no work is due")}." +
                    (ordered.FirstOrDefault(finding => finding.Code == "NothingDialable") is { } notDue ? $" {notDue.Summary}" : string.Empty)
                : $"{label} has a problem. {problem.Summary}",
            ordered);
    }

    /// <summary>
    /// Says whether every record that is held back is only waiting for its time, so there is nothing to fix.
    /// </summary>
    /// <param name="heldBack">The records by what holds them back.</param>
    /// <returns><see langword="true"/> when each is set for later, in its retry delay or outside its calling hours.</returns>
    public static bool IsNothingDueYet(IReadOnlyCollection<DispatchBucket> heldBack)
    {
        ArgumentNullException.ThrowIfNull(heldBack);

        return heldBack.Count > 0 && heldBack.All(bucket => BlockerWords.IsNotDueYet(bucket.Blocker));
    }

    /// <summary>
    /// Says that work waits for agents who are at work.
    /// </summary>
    /// <param name="busyAgents">How many signed-in agents hold an offer, are on a call or are in after-call work.</param>
    /// <param name="signedInAgents">How many agents are signed in.</param>
    /// <returns>The end of a sentence that says work is due.</returns>
    public static string DescribeBusy(int busyAgents, int signedInAgents)
        => $"waits for an agent to be free: {busyAgents} of {signedInAgents} signed-in agent(s) hold an offer, are on a call or are finishing after-call work, and none is Available. If that doesn't change, check for stuck work.";

    /// <summary>
    /// Says whether a queue is quiet: it has work due, nobody is handling it and no blocker or routing problem explains it.
    /// </summary>
    /// <param name="analysis">The queue's analysis.</param>
    /// <returns><see langword="true"/> when the queue has a finding that says work is due and nothing is happening.</returns>
    public static bool IsQuiet(InventoryAnalysis analysis)
    {
        ArgumentNullException.ThrowIfNull(analysis);

        return analysis.Findings.Any(finding => finding.Code is "Routing.Quiet" or "Pacing.Stalled" or "Pacing.LockNotAcquired" or "NobodySignedIn" or "NoAvailableAgent");
    }
}
