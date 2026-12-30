using System.Globalization;
using System.Security.Claims;
using CrestApps.Core;
using CrestApps.OrchardCore.Payroll.Core.Calculation;
using CrestApps.OrchardCore.Payroll.Core.Indexes;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Works out the taxes of final statements again: each statement's own earnings and deductions go through the taxes step
/// of the pay engine, with the year's totals as they should have been by then.
/// </summary>
public sealed class MissingTaxService : IMissingTaxService
{
    private readonly PayStatementStore _statements;
    private readonly IPayProfileManager _profiles;
    private readonly IPayRunManager _runs;
    private readonly IPayRunInputManager _inputs;
    private readonly PayCalculationContextFactory _contexts;
    private readonly IEnumerable<IPayCalculationStep> _steps;
    private readonly PayTaxReviewStore _reviews;
    private readonly IPayRunService _runService;
    private readonly IPayrollFilingManager _filings;
    private readonly IPayrollFilingService _filingService;
    private readonly EmployerStore _employers;
    private readonly ILocalClock _localClock;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MissingTaxService"/> class.
    /// </summary>
    /// <param name="statements">The statements.</param>
    /// <param name="profiles">The pay profiles.</param>
    /// <param name="runs">The pay runs.</param>
    /// <param name="inputs">The pay runs' inputs.</param>
    /// <param name="contexts">Builds what a pay is worked out from.</param>
    /// <param name="steps">The pay engine's steps, for its taxes step.</param>
    /// <param name="reviews">The reviews that keep what was decided.</param>
    /// <param name="runService">Opens a correction run.</param>
    /// <param name="filings">The filings, to say which returns were filed with a pay.</param>
    /// <param name="filingService">The forms, for whose taxes they report.</param>
    /// <param name="employers">The employers a rule applies to.</param>
    /// <param name="localClock">The site's clock, for its day.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MissingTaxService(
        PayStatementStore statements,
        IPayProfileManager profiles,
        IPayRunManager runs,
        IPayRunInputManager inputs,
        PayCalculationContextFactory contexts,
        IEnumerable<IPayCalculationStep> steps,
        PayTaxReviewStore reviews,
        IPayRunService runService,
        IPayrollFilingManager filings,
        IPayrollFilingService filingService,
        EmployerStore employers,
        ILocalClock localClock,
        IClock clock,
        IStringLocalizer<MissingTaxService> stringLocalizer)
    {
        _statements = statements;
        _profiles = profiles;
        _runs = runs;
        _inputs = inputs;
        _contexts = contexts;
        _steps = steps;
        _reviews = reviews;
        _runService = runService;
        _filings = filings;
        _filingService = filingService;
        _employers = employers;
        _localClock = localClock;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<PayTaxCheck>> FindAsync(Employer employer, DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(employer);

        if (_steps.LastOrDefault(step => step.Order == PayCalculationOrder.Taxes) is not { } taxes)
        {
            return [];
        }

        var employerId = employer.ItemId;
        var runs = (await _runs.ListByEmployersAsync([employerId], cancellationToken)).ToDictionary(run => run.ItemId, StringComparer.Ordinal);

        // The whole first year, for its running totals, and everything later, for the adjustments of these statements.
        var firstDay = PayrollPayStatementLineIndex.DayNumber(new DateOnly(from.Year, 1, 1));
        var all = (await _statements.ListAsync(index => index.EmployerId == employerId && index.PayDay >= firstDay, cancellationToken))
            .Where(statement => statement.Status is not PayStatementStatus.Draft)
            .ToList();
        var recorded = all.SelectMany(statement => statement.Lines).Where(line => line.Type == PayLineType.Tax && line.CorrectsStatementId is not null).ToLookup(line => line.CorrectsStatementId, StringComparer.Ordinal);
        var planned = await PlannedAsync(runs.Values, cancellationToken);
        var today = await TodayAsync();
        var checks = new List<PayTaxCheck>();

        foreach (var person in all
            .Where(statement => statement.VoidOf is null && string.IsNullOrEmpty(statement.VoidedBy) && statement.PayDate <= to)
            .GroupBy(statement => statement.ProfileId, StringComparer.Ordinal))
        {
            // Nothing to check for this person: the year's totals aren't needed either.
            if (string.IsNullOrEmpty(person.Key) || !person.Any(statement => IsChecked(statement, from, runs)) || await _profiles.FindByIdAsync(person.Key, cancellationToken) is not { } profile)
            {
                continue;
            }

            var before = new List<(PayStatement Statement, IReadOnlyList<PayStatementLine> Taxes)>();

            foreach (var statement in person.OrderBy(statement => statement.PayDate).ThenBy(statement => statement.ProcessedUtc ?? statement.CreatedUtc))
            {
                var own = statement.Lines.Where(line => line.Type == PayLineType.Tax && line.CorrectsStatementId is null).Concat(recorded[statement.ItemId]).ToList();

                if (!IsChecked(statement, from, runs))
                {
                    before.Add((statement, own));

                    continue;
                }

                var context = await ContextAsync(profile, statement, runs.GetValueOrDefault(statement.RunId ?? string.Empty), before, cancellationToken);

                await taxes.ExecuteAsync(context, cancellationToken);

                var check = Compare(statement, context, own, planned[statement.ItemId].ToList(), today);

                if (check.Taxes.Count > 0 || check.Problems.Count > 0)
                {
                    checks.Add(check);
                }

                before.Add((statement, [.. context.Lines.Where(line => line.Type == PayLineType.Tax)]));
            }
        }

        await DescribeAsync(employerId, checks, cancellationToken);

        return [.. checks.OrderBy(check => check.PayDate).ThenBy(check => check.EmployeeName, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <inheritdoc />
    public async Task<PayRunResult> DecideAsync(Employer employer, PayTaxCorrection correction, ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(employer);
        ArgumentNullException.ThrowIfNull(correction);

        var result = new PayRunResult();
        var statements = new List<PayStatement>();

        foreach (var statementId in correction.StatementIds.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal))
        {
            if (await _statements.FindByIdAsync(statementId, cancellationToken) is { } statement && statement.EmployerId == employer.ItemId)
            {
                statements.Add(statement);
            }
        }

        if (statements.Count == 0)
        {
            result.Errors.Add(S["Choose the pay to decide about."]);

            return result;
        }

        var note = string.IsNullOrWhiteSpace(correction.Note) ? null : correction.Note.Trim();

        if (correction.Choice == PayTaxChoice.Leave)
        {
            if (note is null)
            {
                result.Errors.Add(S["Say why the taxes are left as they are."]);

                return result;
            }
        }
        else
        {
            await PlanAsync(employer, correction, statements, user, result, cancellationToken);

            if (!result.Succeeded)
            {
                return result;
            }
        }

        await RecordAsync(employer, statements, new PayTaxReviewDecision
        {
            StatementIds = [.. statements.Select(statement => statement.ItemId)],
            Choice = correction.Choice,
            RunId = result.Run?.ItemId,
            RunNumber = result.Run?.Number,
            Note = note,
            By = user?.Identity?.Name,
            Utc = _clock.UtcNow,
        }, cancellationToken);

        return result;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> OpenReviewsAsync(IncomeTaxRule rule, bool added, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rule);

        var today = await TodayAsync();

        if (rule.EffectiveFrom > today)
        {
            return [];
        }

        var last = rule.EffectiveTo is { } end && end < today ? end : today;
        var opened = new List<string>();

        foreach (var employer in (await _employers.ListAsync(cancellationToken)).Where(employer => EmployerIncomeTaxPayerSource.IsRegisteredFor(employer, rule)))
        {
            if (await _statements.FirstPayDateAsync(employer.ItemId, rule.EffectiveFrom, last, cancellationToken) is not { } first)
            {
                continue;
            }

            var review = (await _reviews.ListAsync([employer.ItemId], openOnly: true, cancellationToken)).FirstOrDefault(candidate => candidate.Causes.Count > 0);
            var isNew = review is null;

            review ??= NewReview(employer.ItemId, first, last);
            review.From = first < review.From ? first : review.From;
            review.To = last > review.To ? last : review.To;

            // The same rule saved again is one reason, with its last change.
            var cause = review.Causes.FirstOrDefault(candidate => candidate.RuleId == rule.ItemId);

            if (cause is null)
            {
                review.Causes.Add(cause = new PayTaxReviewCause { RuleId = rule.ItemId, Added = added });
            }

            cause.TaxCode = rule.TaxCode;
            cause.Name = rule.Name;
            cause.EffectiveFrom = rule.EffectiveFrom;
            cause.Utc = _clock.UtcNow;

            await SaveAsync(review, isNew, cancellationToken);
            opened.Add(employer.ItemId);
        }

        return opened;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<PayTaxReview>> ListReviewsAsync(IReadOnlyCollection<string> employerIds, bool openOnly, CancellationToken cancellationToken = default)
        => _reviews.ListAsync(employerIds, openOnly, cancellationToken);

    /// <inheritdoc />
    public async Task CloseReviewAsync(PayTaxReview review, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(review);

        review.ClosedUtc ??= _clock.UtcNow;
        await SaveAsync(review, isNew: false, cancellationToken);
    }

    private async Task PlanAsync(Employer employer, PayTaxCorrection correction, List<PayStatement> statements, ClaimsPrincipal user, PayRunResult result, CancellationToken cancellationToken)
    {
        if (correction.Pays is < 1 or > 52)
        {
            result.Errors.Add(S["Take it over 1 to 52 pays."]);

            return;
        }

        foreach (var year in statements.Select(statement => statement.PayDate.Year).Distinct().Where(year => employer.ClosedYears.Contains(year)))
        {
            result.Errors.Add(S["The employer's year {0} is closed: reopen it at year end first.", year]);
        }

        PayRun run = null;

        if (correction.Choice != PayTaxChoice.CorrectionRun)
        {
            run = string.IsNullOrEmpty(correction.RunId) ? null : await _runs.FindByIdAsync(correction.RunId, cancellationToken);

            if (run is null || run.EmployerId != employer.ItemId || !run.IsOpen)
            {
                result.Errors.Add(S["Choose an open pay run of the employer."]);
            }
            else if (statements.Any(statement => statement.PayDate > run.PayDate))
            {
                result.Errors.Add(S["The pay run is paid before the pay it would correct: choose a later one."]);
            }
        }

        if (!result.Succeeded)
        {
            return;
        }

        var payDate = run?.PayDate ?? await TodayAsync();
        var chosen = statements.Select(statement => statement.ItemId).ToHashSet(StringComparer.Ordinal);
        var checks = (await FindAsync(employer, statements.Min(statement => statement.PayDate), statements.Max(statement => statement.PayDate), cancellationToken))
            .Where(check => chosen.Contains(check.StatementId))
            .ToList();
        var paid = run is null ? null : await PaidByAsync(run, checks.Select(check => check.StaffMemberId), cancellationToken);
        var adjustments = new List<(string StaffMemberId, PayTaxAdjustment Adjustment)>();

        foreach (var check in checks)
        {
            if (paid?.Contains(check.StaffMemberId) == false)
            {
                result.Errors.Add(S["The pay run doesn't pay {0}: choose a run of their pay schedule, or one that names them.", check.EmployeeName ?? check.StaffMemberId]);

                continue;
            }

            adjustments.AddRange(check.Taxes
                .Where(tax => tax.Open != 0 && (tax.Payer == PayLinePayer.Employer || PayTaxRecovery.CanRecord(tax.TaxCode, tax.TaxCategory, check.PayDate, payDate)))
                .Select(tax => (check.StaffMemberId, Adjust(check, tax, correction))));
        }

        if (result.Succeeded && adjustments.Count == 0)
        {
            result.Errors.Add(S["Nothing is left to correct: the taxes are recorded or planned already."]);
        }

        if (!result.Succeeded)
        {
            return;
        }

        if (run is null)
        {
            run = await _runs.NewAsync(cancellationToken: cancellationToken);
            run.EmployerId = employer.ItemId;
            run.Type = PayRunType.OffCycle;
            run.Title = S["Tax correction"];
            run.PeriodStart = payDate;
            run.PeriodEnd = payDate;
            run.PayDate = payDate;
            run.StaffMemberIds = [.. adjustments.Select(pair => pair.StaffMemberId).Distinct(StringComparer.Ordinal)];

            var opened = await _runService.OpenAsync(run, user, cancellationToken);

            if (!opened.Succeeded)
            {
                foreach (var error in opened.Errors)
                {
                    result.Errors.Add(error);
                }

                return;
            }
        }

        foreach (var (staffMemberId, adjustment) in adjustments)
        {
            var input = await _inputs.NewAsync(cancellationToken: cancellationToken);

            input.RunId = run.ItemId;
            input.StaffMemberId = staffMemberId;
            input.TaxAdjustment = adjustment;
            input.Note = S["For the pay of {0}", adjustment.PayDate.ToString("d", CultureInfo.CurrentCulture)];
            await _inputs.CreateAsync(input, cancellationToken);
        }

        result.Run = run;
    }

    // Keeps a decision with the open reviews that cover the pay, or as a closed one of its own. A review closes when
    // nothing it covers is left to decide.
    private async Task RecordAsync(Employer employer, List<PayStatement> statements, PayTaxReviewDecision decision, CancellationToken cancellationToken)
    {
        var from = statements.Min(statement => statement.PayDate);
        var to = statements.Max(statement => statement.PayDate);
        var covering = (await _reviews.ListAsync([employer.ItemId], openOnly: true, cancellationToken))
            .Where(review => statements.Any(statement => statement.PayDate >= review.From && statement.PayDate <= review.To))
            .ToList();

        if (covering.Count == 0)
        {
            var own = NewReview(employer.ItemId, from, to);

            own.Decisions.Add(decision);
            own.ClosedUtc = _clock.UtcNow;
            await SaveAsync(own, isNew: true, cancellationToken);

            return;
        }

        foreach (var review in covering)
        {
            review.Decisions.Add(decision);
            await SaveAsync(review, isNew: false, cancellationToken);

            if (!(await FindAsync(employer, review.From, review.To, cancellationToken)).Any(check => check.IsOpen))
            {
                await CloseReviewAsync(review, cancellationToken);
            }
        }
    }

    // What was decided to leave as it is, and the returns that were filed with each pay.
    private async Task DescribeAsync(string employerId, List<PayTaxCheck> checks, CancellationToken cancellationToken)
    {
        if (checks.Count == 0)
        {
            return;
        }

        var reviews = await _reviews.ListAsync([employerId], openOnly: false, cancellationToken);
        var filed = (await _filings.ListByEmployersAsync([employerId], cancellationToken)).Where(filing => filing.Status == PayrollFilingStatus.Filed).ToList();
        var jurisdictions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var form in filed.Select(filing => filing.Form).Where(form => form is not null).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            jurisdictions[form] = (await _filingService.FindFormAsync(form, cancellationToken))?.Jurisdiction;
        }

        foreach (var check in checks)
        {
            var decision = reviews.SelectMany(review => review.Decisions).Where(candidate => candidate.StatementIds.Contains(check.StatementId)).MaxBy(candidate => candidate.Utc);

            // A rule changed since then asks again.
            if (decision?.Choice == PayTaxChoice.Leave
                && !reviews.Any(review => review.From <= check.PayDate && review.To >= check.PayDate && review.Causes.Any(cause => cause.Utc > decision.Utc)))
            {
                check.Left = decision;
            }

            check.FiledReturns = [.. filed.Where(filing => filing.Year == check.PayDate.Year
                && (filing.Quarter == 0 || filing.Quarter == ((check.PayDate.Month - 1) / 3) + 1)
                && filing.Form is not null
                && jurisdictions.GetValueOrDefault(filing.Form) is { } jurisdiction
                && check.Taxes.Any(tax => string.Equals(string.IsNullOrEmpty(tax.RemittedTo) ? tax.Jurisdiction : tax.RemittedTo, jurisdiction, StringComparison.OrdinalIgnoreCase)))];
        }
    }

    private PayTaxReview NewReview(string employerId, DateOnly from, DateOnly to)
        => new()
        {
            ItemId = UniqueId.GenerateId(),
            EmployerId = employerId,
            From = from,
            To = to,
            CreatedUtc = _clock.UtcNow,
        };

    private async Task SaveAsync(PayTaxReview review, bool isNew, CancellationToken cancellationToken)
    {
        review.ModifiedUtc = _clock.UtcNow;

        if (isNew)
        {
            await _reviews.CreateAsync(review, cancellationToken);
        }
        else
        {
            await _reviews.UpdateAsync(review, cancellationToken);
        }
    }

    private async Task<DateOnly> TodayAsync()
        => DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);

    private static PayTaxAdjustment Adjust(PayTaxCheck check, PayTaxDifference tax, PayTaxCorrection correction)
    {
        // What was withheld too much is always given back to the person, at once.
        var takes = tax.Payer == PayLinePayer.Employee && (correction.Choice == PayTaxChoice.TakeFromPay || tax.Open < 0);
        var share = !takes ? 0 : tax.Open < 0 || correction.Pays == 1 ? tax.Open : Math.Ceiling(tax.Open / correction.Pays * 100) / 100;

        return new PayTaxAdjustment
        {
            StatementId = check.StatementId,
            PayDate = check.PayDate,
            TaxCode = tax.TaxCode,
            Name = tax.Name,
            TaxCategory = tax.TaxCategory,
            Jurisdiction = tax.Jurisdiction,
            RemittedTo = tax.RemittedTo,
            Payer = tax.Payer,
            TaxableWages = tax.ExpectedWages - tax.RecordedWages,
            SubjectWages = tax.ExpectedSubjectWages - tax.RecordedSubjectWages,
            EmployeeAmount = share,
            EmployerAmount = takes ? 0 : tax.Open,
        };
    }

    // The people a run would pay when they have an input: named by it, or active on its schedule.
    private async Task<HashSet<string>> PaidByAsync(PayRun run, IEnumerable<string> staffMemberIds, CancellationToken cancellationToken)
    {
        if (run.StaffMemberIds.Count > 0)
        {
            return [.. staffMemberIds.Where(run.StaffMemberIds.Contains)];
        }

        return [.. (await _profiles.ListByEmployersAsync([run.EmployerId], cancellationToken))
            .Where(profile => profile.PayScheduleId == run.PayScheduleId && profile.Status == PayProfileStatus.Active)
            .Select(profile => profile.StaffMemberId)];
    }

    private async Task<ILookup<string, PayTaxAdjustment>> PlannedAsync(IEnumerable<PayRun> runs, CancellationToken cancellationToken)
    {
        var adjustments = new List<PayTaxAdjustment>();

        foreach (var run in runs.Where(run => run.IsOpen))
        {
            adjustments.AddRange((await _inputs.ListByRunAsync(run.ItemId, cancellationToken)).Where(input => input.TaxAdjustment is not null).Select(input => input.TaxAdjustment));
        }

        return adjustments.ToLookup(adjustment => adjustment.StatementId, StringComparer.Ordinal);
    }

    // History imported from another system has the taxes that system withheld.
    private static bool IsChecked(PayStatement statement, DateOnly from, Dictionary<string, PayRun> runs)
        => statement.PayDate >= from && !(statement.RunId is { } runId && runs.TryGetValue(runId, out var run) && run.Type == PayRunType.Historical);

    private async Task<PayCalculationContext> ContextAsync(EmployeePayProfile profile, PayStatement statement, PayRun run, List<(PayStatement Statement, IReadOnlyList<PayStatementLine> Taxes)> before, CancellationToken cancellationToken)
    {
        var context = await _contexts.CreateAsync(profile, new PayCalculationRequest
        {
            PeriodStart = statement.PeriodStart,
            PeriodEnd = statement.PeriodEnd,
            PayDate = statement.PayDate,
            Regular = false,
            IncludeSourceInputs = false,
            SupplementalMethod = run?.SupplementalMethod ?? default,
        }, cancellationToken);

        context.Lines.AddRange(statement.Lines.Where(line => line.Type != PayLineType.Tax && line.CorrectsStatementId is null));
        context.History = [.. before.Select(earlier => earlier.Statement)];
        context.Accumulators = PayAccumulatorService.Sum(
            before.SelectMany(earlier => PayStatementLineIndexProvider.Rows(earlier.Statement, earlier.Statement.Lines.Where(line => line.Type != PayLineType.Tax && line.CorrectsStatementId is null).Concat(earlier.Taxes.Select(tax => tax.CorrectsPayDate is null ? tax : Own(tax))))),
            statement.PayDate,
            PayrollPayStatementLineIndex.DayNumber(statement.PeriodStart),
            PayrollPayStatementLineIndex.DayNumber(statement.PeriodEnd),
            statement.Currency);

        return context;
    }

    // An adjustment as a line of the pay it corrects.
    private static PayStatementLine Own(PayStatementLine line)
        => new() { Type = line.Type, TaxCode = line.TaxCode, TaxCategory = line.TaxCategory, Jurisdiction = line.Jurisdiction, Payer = line.Payer, Amount = line.Amount, TaxableWages = line.TaxableWages, SubjectWages = line.SubjectWages, FlatWages = line.FlatWages };

    private static PayTaxCheck Compare(PayStatement statement, PayCalculationContext context, List<PayStatementLine> recorded, List<PayTaxAdjustment> planned, DateOnly today)
    {
        var check = new PayTaxCheck
        {
            StatementId = statement.ItemId,
            Number = statement.Number,
            EmployerId = statement.EmployerId,
            StaffMemberId = statement.StaffMemberId,
            EmployeeName = statement.Snapshot?.EmployeeName,
            PayDate = statement.PayDate,
            Currency = statement.Currency,
            Problems = [.. context.Blockers.Select(blocker => blocker.Message).Distinct(StringComparer.Ordinal)],
        };

        // A tax that can't be worked out now isn't known to differ.
        bool IsUnknown(PayStatementLine line)
            => context.Blockers.Any(blocker => string.IsNullOrEmpty(blocker.TaxCode)
                ? string.IsNullOrEmpty(blocker.Jurisdiction) || string.Equals(blocker.Jurisdiction, line.Jurisdiction, StringComparison.OrdinalIgnoreCase)
                : string.Equals(blocker.TaxCode, line.TaxCode, StringComparison.OrdinalIgnoreCase));

        foreach (var tax in context.Lines.Where(line => line.Type == PayLineType.Tax).Select(line => (Line: line, Expected: true))
            .Concat(recorded.Select(line => (Line: line, Expected: false)))
            .Where(pair => !string.IsNullOrEmpty(pair.Line.TaxCode) && !IsUnknown(pair.Line))
            .GroupBy(pair => (Code: pair.Line.TaxCode.ToUpperInvariant(), pair.Line.Payer))
            .OrderBy(group => group.Key.Payer))
        {
            var line = tax.OrderByDescending(pair => pair.Expected).First().Line;
            var plannedHere = planned.Where(adjustment => string.Equals(adjustment.TaxCode, line.TaxCode, StringComparison.OrdinalIgnoreCase) && adjustment.Payer == line.Payer).ToList();
            var difference = new PayTaxDifference
            {
                TaxCode = line.TaxCode,
                Name = line.Description ?? line.TaxCode,
                TaxCategory = line.TaxCategory,
                Jurisdiction = line.Jurisdiction,
                RemittedTo = line.RemittedTo,
                Payer = line.Payer,
                Expected = tax.Where(pair => pair.Expected).Sum(pair => pair.Line.Amount),
                Recorded = tax.Where(pair => !pair.Expected).Sum(pair => pair.Line.Amount),
                Planned = plannedHere.Sum(adjustment => adjustment.EmployeeAmount + adjustment.EmployerAmount),
                ExpectedWages = tax.Where(pair => pair.Expected).Sum(pair => pair.Line.TaxableWages ?? 0),
                RecordedWages = tax.Where(pair => !pair.Expected).Sum(pair => pair.Line.TaxableWages ?? 0) + plannedHere.Sum(adjustment => adjustment.TaxableWages),
                ExpectedSubjectWages = tax.Where(pair => pair.Expected).Sum(pair => pair.Line.SubjectWages ?? pair.Line.TaxableWages ?? 0),
                RecordedSubjectWages = tax.Where(pair => !pair.Expected).Sum(pair => pair.Line.SubjectWages ?? pair.Line.TaxableWages ?? 0) + plannedHere.Sum(adjustment => adjustment.SubjectWages ?? adjustment.TaxableWages),
                CanCorrect = line.Payer == PayLinePayer.Employer || PayTaxRecovery.CanRecord(line.TaxCode, line.TaxCategory, statement.PayDate, today),
            };

            if (difference.Missing != 0)
            {
                check.Taxes.Add(difference);
            }
        }

        return check;
    }
}
