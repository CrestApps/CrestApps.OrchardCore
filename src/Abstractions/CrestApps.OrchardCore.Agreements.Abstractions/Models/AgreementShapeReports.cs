using System.Text.Json.Serialization;

namespace CrestApps.OrchardCore.Agreements.Models;

/// <summary>
/// The verification report of the step that writes entitlements from agreements' earlier hours (decision D-19): what it
/// read, wrote and skipped, and the balances before and after on the days it checked.
/// </summary>
public sealed class AgreementEntitlementsReport
{
    /// <summary>
    /// The step the report is of.
    /// </summary>
    public const string StepName = "AgreementEntitlementsFromHours";

    /// <summary>
    /// Gets or sets the step the report is of.
    /// </summary>
    public string Step { get; set; } = StepName;

    /// <summary>
    /// How many of the balances that differ are stored.
    /// </summary>
    public const int MaxDifferences = 200;

    /// <summary>
    /// Gets or sets how many agreements the step read.
    /// </summary>
    public int AgreementsRead { get; set; }

    /// <summary>
    /// Gets or sets the agreements that received an entitlement.
    /// </summary>
    [JsonIgnore]
    public List<string> WrittenIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the agreements that cover no hours, so nothing was written.
    /// </summary>
    [JsonIgnore]
    public List<string> SkippedNoHoursIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the agreements that already had entitlements and were left as they were.
    /// </summary>
    [JsonIgnore]
    public List<string> SkippedAlreadyMigratedIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the balances compared, before (earlier hours) and after (entitlements).
    /// </summary>
    [JsonIgnore]
    public List<AgreementBalanceCheck> Balances { get; set; } = [];

    /// <summary>
    /// Gets or sets how many agreements were written, kept when the report is stored without their ids.
    /// </summary>
    public int Written { get; set; }

    /// <summary>
    /// Gets or sets how many agreements had no hours.
    /// </summary>
    public int SkippedNoHours { get; set; }

    /// <summary>
    /// Gets or sets how many agreements had entitlements already.
    /// </summary>
    public int SkippedAlreadyMigrated { get; set; }

    /// <summary>
    /// Gets or sets how many balances were compared.
    /// </summary>
    public int BalancesCompared { get; set; }

    /// <summary>
    /// Gets or sets how many balances differ.
    /// </summary>
    public int Mismatches { get; set; }

    /// <summary>
    /// Gets or sets the first <see cref="MaxDifferences"/> balances that differ, the only ones stored.
    /// </summary>
    public List<AgreementBalanceCheck> Differences { get; set; } = [];

    /// <summary>
    /// Gets or sets when the step finished, in UTC.
    /// </summary>
    public DateTime CompletedUtc { get; set; }

    /// <summary>
    /// Gets whether every balance compared is the same before and after.
    /// </summary>
    public bool Verified
        => Mismatches == 0;
}

/// <summary>
/// An agreement's balance on a day, before and after the step.
/// </summary>
public sealed class AgreementBalanceCheck
{
    /// <summary>
    /// Gets or sets the agreement.
    /// </summary>
    public string AgreementId { get; set; }

    /// <summary>
    /// Gets or sets the day.
    /// </summary>
    public DateOnly Date { get; set; }

    /// <summary>
    /// Gets or sets the balance read from the earlier hours, or <see langword="null"/> when they cover none.
    /// </summary>
    public AgreementBalanceSnapshot Before { get; set; }

    /// <summary>
    /// Gets or sets the balance read from the entitlements, or <see langword="null"/> when there is no Hours one.
    /// </summary>
    public AgreementBalanceSnapshot After { get; set; }

    /// <summary>
    /// Gets or sets whether both are the same.
    /// </summary>
    public bool Match { get; set; }
}

/// <summary>
/// The figures of an hours balance that the step compares.
/// </summary>
public sealed class AgreementBalanceSnapshot
{
    /// <summary>
    /// Gets or sets the period's first day.
    /// </summary>
    public DateOnly PeriodStart { get; set; }

    /// <summary>
    /// Gets or sets the period's last day; <see langword="null"/> for an open block.
    /// </summary>
    public DateOnly? PeriodEnd { get; set; }

    /// <summary>
    /// Gets or sets the minutes covered.
    /// </summary>
    public double CoveredMinutes { get; set; }

    /// <summary>
    /// Gets or sets the minutes used.
    /// </summary>
    public double UsedMinutes { get; set; }

    /// <summary>
    /// Gets or sets the minutes left.
    /// </summary>
    public double LeftMinutes { get; set; }

    /// <summary>
    /// Gets or sets the minutes beyond what is covered.
    /// </summary>
    public double OverageMinutes { get; set; }

    /// <summary>
    /// Takes a balance's figures.
    /// </summary>
    /// <param name="balance">The balance.</param>
    /// <returns>The figures, or <see langword="null"/>.</returns>
    public static AgreementBalanceSnapshot Of(AgreementBalance balance)
        => balance is null
            ? null
            : new AgreementBalanceSnapshot
            {
                PeriodStart = balance.PeriodStart,
                PeriodEnd = balance.PeriodEnd,
                CoveredMinutes = balance.CoveredMinutes,
                UsedMinutes = balance.UsedMinutes,
                LeftMinutes = balance.LeftMinutes,
                OverageMinutes = balance.OverageMinutes,
            };

    /// <summary>
    /// Compares two balances' figures, to a millionth of a minute.
    /// </summary>
    /// <param name="first">The first.</param>
    /// <param name="second">The second.</param>
    /// <returns>Whether they are the same.</returns>
    public static bool Same(AgreementBalanceSnapshot first, AgreementBalanceSnapshot second)
        => first is null || second is null
            ? first is null && second is null
            : first.PeriodStart == second.PeriodStart
                && first.PeriodEnd == second.PeriodEnd
                && Math.Abs(first.CoveredMinutes - second.CoveredMinutes) < 1e-6
                && Math.Abs(first.UsedMinutes - second.UsedMinutes) < 1e-6
                && Math.Abs(first.LeftMinutes - second.LeftMinutes) < 1e-6
                && Math.Abs(first.OverageMinutes - second.OverageMinutes) < 1e-6;
}

/// <summary>
/// The verification report of the step that writes coverage rules from the terms another module keeps on agreements,
/// such as Tickets' ticket terms (decision D-19).
/// </summary>
public sealed class AgreementCoverageReport
{
    /// <summary>
    /// Gets or sets the step the report is of, such as <c>AgreementCoverageFromTicketTerms</c>.
    /// </summary>
    public string Step { get; set; }

    /// <summary>
    /// Gets or sets how many agreements the step read.
    /// </summary>
    public int AgreementsRead { get; set; }

    /// <summary>
    /// Gets or sets the agreements that received coverage rules.
    /// </summary>
    public List<string> WrittenIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the agreements without terms, so nothing was written.
    /// </summary>
    public List<string> SkippedNoTermsIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the agreements that already had coverage rules and were left as they were.
    /// </summary>
    public List<string> SkippedAlreadyMigratedIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the agreements whose rules don't read back as the rules their terms make.
    /// </summary>
    public List<string> DifferentIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the lookups compared, before (the terms) and after (the coverage rules).
    /// </summary>
    public List<AgreementCoverageProbe> Probes { get; set; } = [];

    /// <summary>
    /// Gets or sets when the step finished, in UTC.
    /// </summary>
    public DateTime CompletedUtc { get; set; }

    /// <summary>
    /// Gets how many lookups choose another agreement: reported, not hidden, since the most specific coverage now wins.
    /// </summary>
    public int CoverageChanges
        => Probes.Count(probe => probe.Changed);

    /// <summary>
    /// Gets whether every rule written reads back as the rules its terms make.
    /// </summary>
    public bool Verified
        => DifferentIds.Count == 0;
}

/// <summary>
/// A coverage lookup compared before and after the coverage step.
/// </summary>
public sealed class AgreementCoverageProbe
{
    /// <summary>
    /// Gets or sets the lookup's name.
    /// </summary>
    public string Probe { get; set; }

    /// <summary>
    /// Gets or sets the agreement the terms chose, if any.
    /// </summary>
    public string Before { get; set; }

    /// <summary>
    /// Gets or sets the agreement the coverage rules chose, if any.
    /// </summary>
    public string After { get; set; }

    /// <summary>
    /// Gets or sets why the coverage rules chose it.
    /// </summary>
    public string AfterReason { get; set; }

    /// <summary>
    /// Gets whether the choice changed.
    /// </summary>
    public bool Changed
        => !string.Equals(Before, After, StringComparison.Ordinal);
}
