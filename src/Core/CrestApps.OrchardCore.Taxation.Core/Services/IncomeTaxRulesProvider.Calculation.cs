using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Localization;
using OrchardCore.Modules;
using YesSql.Indexes;
using YesSql.Sql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Taxation.Core.Services;

// What one rule comes to on a pay.
public sealed partial class IncomeTaxRulesProvider
{
    /// <summary>
    /// Gets the value the payer has for a rule's tax on the pay date, by the rule's tax code, or <see langword="null"/>.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <param name="request">The request, with the payer's values.</param>
    /// <returns>The value, or <see langword="null"/>.</returns>
    public static decimal? PayerValueFor(IncomeTaxRule rule, IncomeTaxRequest request)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(request);

        return string.IsNullOrEmpty(rule.TaxCode)
            ? null
            : (request.PayerValues ?? []).FirstOrDefault(value => string.Equals(value?.TaxCode, rule.TaxCode, StringComparison.OrdinalIgnoreCase))?.Value;
    }

    // The limits of a year that depend on more than the rule: the wages other states' unemployment insurance took, and the
    // most the tax comes to for this person.
    private readonly record struct YearLimits(decimal OtherStatesWages, decimal? Maximum);

    // The months of the pay date's year a person owes a tax for: all of them, but for a tax prorated by months.
    private static ContributionMonths MonthsOwed(IncomeTaxRule rule, IncomeTaxRequest request)
        => rule.ProratedByMonths ? ContributionMonths.Of(CertificateOf(rule, request), request.PayDate.Year) : ContributionMonths.AllYear;

    // The most a tax comes to in a year for this person, before what was taken of it: the rule's maximum for the months it is
    // owed, less what taxes that share it took, each turned into this rule's rate.
    private static decimal? YearlyMaximum(IncomeTaxRule rule, IReadOnlyList<IncomeTaxRule> all, IncomeTaxRequest request)
    {
        if (rule.YearlyMaximum is not { } maximum)
        {
            return null;
        }

        maximum *= MonthsOwed(rule, request).Share;

        foreach (var code in rule.MaximumSharedWith ?? [])
        {
            var taken = request.ToDate(code).YearTax;
            var rate = RateOf(code);

            if (taken != 0 && rate > 0)
            {
                maximum -= taken * RateOf(rule.TaxCode) / rate;
            }
        }

        return Math.Round(Math.Max(0, maximum), 2, MidpointRounding.AwayFromZero);

        // The rate of a tax on the pay date; a share's is its part of the tax it is a share of.
        decimal RateOf(string code)
        {
            var found = all.FirstOrDefault(other => other.Enabled && other.AppliesOn(request.PayDate) && string.Equals(other.TaxCode, code, StringComparison.OrdinalIgnoreCase));

            return found?.ShareOfTaxCode is { } of && !string.Equals(of, code, StringComparison.OrdinalIgnoreCase)
                ? RateOf(of) * (found.ShareMultiplier ?? 1m)
                : found?.Rate ?? 0m;
        }
    }

    // What was taken of a tax earlier: from the person, and by the payer in their place, which counts toward its limits too.
    private static IncomeTaxToDate ToDate(IncomeTaxRule rule, IncomeTaxRequest request)
    {
        var toDate = request.ToDate(rule.TaxCode);

        if (rule.PayerValue != IncomeTaxPayerValueKinds.PaidShare)
        {
            return toDate;
        }

        var paid = request.ToDate(IncomeTaxPayerValueKinds.PaidCode(rule.TaxCode));

        return new IncomeTaxToDate
        {
            YearTaxableIncome = toDate.YearTaxableIncome,
            YearTax = toDate.YearTax + paid.YearTax,
            QuarterTax = toDate.QuarterTax + paid.QuarterTax,
            PeriodTaxableIncome = toDate.PeriodTaxableIncome,
            PeriodTax = toDate.PeriodTax + paid.PeriodTax,
            PeriodFlatIncome = toDate.PeriodFlatIncome,
        };
    }

    // The part of an employee's tax the payer pays itself: it leaves the employee's line for one the employer pays.
    private static IncomeTaxLine PaidByPayer(IncomeTaxRule rule, IncomeTaxRequest request, IncomeTaxLine line)
    {
        if (rule.PayerValue != IncomeTaxPayerValueKinds.PaidShare || PayerValueFor(rule, request) is not { } percent || percent <= 0)
        {
            return null;
        }

        var tax = Math.Round(line.Amount, 2, MidpointRounding.AwayFromZero);
        var amount = Math.Round(tax * Math.Min(percent, 100m) / 100m, 2, MidpointRounding.AwayFromZero);

        line.Amount = tax - amount;

        return new IncomeTaxLine
        {
            TaxCode = IncomeTaxPayerValueKinds.PaidCode(line.TaxCode),
            Name = line.Name,
            Jurisdiction = line.Jurisdiction,
            CollectedBy = line.CollectedBy,
            Category = line.Category,
            Program = line.Program,
            Payer = IncomeTaxPayer.Employer,
            SubjectIncome = line.SubjectIncome,
            TaxableIncome = line.TaxableIncome,
            FlatIncome = line.FlatIncome,
            Amount = amount,
        };
    }

    // Whether no other pay of the quarter is expected: the next pay date, the frequency's when the schedule's isn't known,
    // is in another quarter.
    private static bool IsLastOfQuarter(IncomeTaxRequest request)
    {
        var periods = Math.Max(1, request.PeriodsPerYear);
        var next = request.NextPayDate is { } known && known > request.PayDate ? known : periods >= 26 ? request.PayDate.AddDays(364 / periods) : periods >= 13 ? request.PayDate.AddDays(15) : request.PayDate.AddMonths(Math.Max(1, 12 / periods));

        return next.Year != request.PayDate.Year || (next.Month - 1) / 3 != (request.PayDate.Month - 1) / 3;
    }

    private IIncomeTaxWithholdingMethod WithholdingMethod(IncomeTaxRule rule)
        => _withholdingMethods.FirstOrDefault(method => string.Equals(method.Name, rule.Method, StringComparison.OrdinalIgnoreCase));

    // A share of another tax of the same payment, such as an employer's share of a contribution, within its maximum.
    private static IncomeTaxLine Share(IncomeTaxRule rule, IncomeTaxRequest request, IEnumerable<IncomeTaxLine> lines, decimal? yearlyMaximum)
    {
        var of = lines.Where(line => string.Equals(line.TaxCode, rule.ShareOfTaxCode, StringComparison.OrdinalIgnoreCase)).ToList();

        if (of.Count == 0)
        {
            return null;
        }

        // The payer's own multiplier, such as a reduced Employment Insurance employer rate, replaces the rule's.
        var multiplier = rule.PayerValue == IncomeTaxPayerValueKinds.Multiplier && PayerValueFor(rule, request) is { } payerMultiplier
            ? payerMultiplier
            : rule.ShareMultiplier ?? 1m;
        var tax = Math.Round(of.Sum(line => line.Amount), 2, MidpointRounding.AwayFromZero) * multiplier;

        if (yearlyMaximum is { } maximum)
        {
            tax = Math.Min(tax, Math.Max(0, maximum - request.ToDate(rule.TaxCode).YearTax));
        }

        return Line(rule, of.Sum(line => line.TaxableIncome), tax, of.Sum(line => line.FlatIncome), of.Sum(line => line.SubjectIncome));
    }

    private async Task<IncomeTaxLine> CalculateRuleAsync(IncomeTaxRule rule, IIncomeTaxWithholdingMethod withholding, IncomeTaxRequest request, IReadOnlyList<IncomeTaxLine> others, YearLimits limits, CancellationToken cancellationToken)
    {
        // The payer's own rate or amount, the value it has for the tax's code on the pay date.
        if (rule.PayerValue is IncomeTaxPayerValueKinds.Rate or IncomeTaxPayerValueKinds.HourlyAmount && PayerValueFor(rule, request) is { } value)
        {
            rule = rule.WithPayerValue(value);
        }

        return await CalculateAsync(rule, withholding, request, others, limits, cancellationToken);
    }

    private async Task<IncomeTaxLine> CalculateAsync(IncomeTaxRule rule, IIncomeTaxWithholdingMethod withholding, IncomeTaxRequest request, IReadOnlyList<IncomeTaxLine> others, YearLimits limits, CancellationToken cancellationToken)
    {
        // The election of the rule's jurisdiction, or of the one it reads its election from (a city's tax that takes the
        // state certificate's exemptions).
        var certificate = CertificateOf(rule, request);
        var election = rule.UsesElections ? certificate : null;
        var exemptions = rule.ExemptionAllowance is { } exemptionAllowance && certificate?.Value(ExemptFieldName) != "true"
            && int.TryParse(certificate?.Value(ExemptionsFieldName), NumberStyles.Integer, CultureInfo.InvariantCulture, out var exemptionCount)
            ? Math.Max(0, exemptionCount) * exemptionAllowance
            : 0m;
        var share = ShareOfWork(rule, request) * (1m - ShareTaxedElsewhere(rule, request, others));
        var regular = Math.Round(IncomeOf(request.Income, rule) * share, 2, MidpointRounding.AwayFromZero);
        var supplemental = Math.Round(IncomeOf(request.SupplementalIncome, rule) * share, 2, MidpointRounding.AwayFromZero);
        var subject = regular + supplemental;

        if (IsSettledWithoutARate(rule, request, certificate, subject, out var settled))
        {
            return settled;
        }

        var periods = Math.Max(1, request.PeriodsPerYear);
        var toDate = ToDate(rule, request);

        var excess = SupplementalExcess(rule, request, supplemental);

        supplemental -= excess;

        var excessTax = excess * (rule.SupplementalExcessRate ?? 0) / 100m;

        if (election?.Value("Exempt") == "true")
        {
            // Opted out of a local tax's formula, with an amount of their own for it on the state's certificate.
            var named = rule.ElectionsFrom is not null && toDate.PeriodTax == 0 && decimal.TryParse(election.Value(ExtraWithholdingFieldName), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount) ? amount : 0m;

            return subject > 0 ? Line(rule, subject, excessTax + named, excess, subject) : null;
        }

        var ownSupplemental = withholding?.HandlesSupplementalIncome == true;
        var flat = !ownSupplemental && request.SupplementalMethod == SupplementalWithholdingMethod.Flat && rule.SupplementalRate is not null;

        // Supplemental income paid alone and aggregated is withheld on with the regular pay of a period (the latest one,
        // when no earlier payment of this period had any), as an income tax table expects a whole period.
        var aloneWith = !flat && !ownSupplemental && regular <= 0 && supplemental > 0 && request.RegularIncomePerPeriod is not null
            ? Math.Max(0, IncomeOf(request.RegularIncomePerPeriod, rule) * share)
            : 0m;

        // Paid apart, for a state that doesn't withhold on it with the pay of a period.
        var byYear = !flat && !ownSupplemental && withholding is not null && supplemental > 0 && rule.SupplementalBasis == IncomeTaxSupplementalBasis.YearToDate;
        var apart = byYear || (!flat && !ownSupplemental && withholding is not null && regular <= 0 && supplemental > 0) ? rule.SupplementalBasis : IncomeTaxSupplementalBasis.Period;

        if (!flat && !ownSupplemental && !byYear)
        {
            regular += supplemental;
            supplemental = 0;
        }

        // What is reported as worked out on: the income before a basic exemption.
        var reported = regular + supplemental;

        // A threshold taxes only the part of the year's income over it.
        if (rule.WageThreshold is { } threshold)
        {
            // Owed for some months only: the threshold is their part of the year's, on the income of those months.
            var months = MonthsOwed(rule, request);
            var before = months.Count < 12 && rule.ThresholdIncomeOf is { Count: > 0 } codes
                ? codes.Sum(code => request.ToDate(code).YearTaxableIncome)
                : IncomeOf(request.YearIncome, rule);
            var total = regular + supplemental;

            threshold *= months.Share;
            regular = Math.Max(0, before + total - threshold) - Math.Max(0, before - threshold);
            supplemental = 0;
            reported = regular;
        }

        // A wage base taxes only the income left under it this year: regular income first, then supplemental.
        if (rule.WageBase is { } wageBase)
        {
            var room = Math.Max(0, wageBase - toDate.YearTaxableIncome - limits.OtherStatesWages);

            regular = Math.Min(regular, room);
            supplemental = Math.Min(supplemental, room - regular);
            reported = regular + supplemental;
        }

        // A yearly exemption is taken off each pay in proportion to the periods of a year (regular income first), cut to
        // cents as the CRA and Revenu Québec do (3,500 ÷ 26 = 134.61).
        if (rule.YearlyExemption is { } exemption && exemption > 0)
        {
            // An earlier pay of the same period already used its part.
            var exempt = Math.Max(0, (Math.Truncate(exemption / periods * 100m) / 100m) - toDate.PeriodTaxableIncome);
            var fromRegular = Math.Min(regular, exempt);

            regular -= fromRegular;

            if (!ownSupplemental)
            {
                supplemental = Math.Max(0, supplemental - (exempt - fromRegular));
            }
        }

        // A second payment in a period (a bonus paid on its own, a correction) is withheld on the period's total less
        // what the earlier payments of the period were withheld on, as an income tax table expects a whole period.
        // Income an earlier payment withheld on at the flat supplemental rate is not part of that total.
        var earlier = Math.Max(0, toDate.PeriodTaxableIncome - toDate.PeriodFlatIncome);
        var prior = !ownSupplemental && (rule.Annualize || withholding is not null) ? earlier : 0;

        if (prior == 0 && (rule.Annualize || withholding is not null))
        {
            prior = aloneWith;
        }

        var tax = await PeriodTaxAsync(rule, withholding, request, election, new PeriodPay(regular, supplemental, prior, exemptions, share, ownSupplemental, apart), others, cancellationToken);

        // Extra withholding is once a period, with the income the tables withhold on: never on supplemental income
        // withheld on at the flat rate. A bonus paid alone before the period's regular pay leaves it to that one.
        var extra = election is not null && aloneWith == 0 && (earlier == 0 || request.ExtraWithholdingLeft || (ownSupplemental && request.EarlierPayWasSupplemental)) && regular > 0
            && decimal.TryParse(election.Value(ExtraWithholdingFieldName), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var asked)
            ? asked
            : 0m;

        tax = WithinLimits(rule, request, tax + excessTax, extra, others, limits.Maximum);

        var taxable = reported + excess;

        // A tax that applied and came to nothing keeps its wages: a return and a year-end form report them.
        if ((tax <= 0 && taxable <= 0 && subject <= 0) || (rule.WageThreshold is not null && tax <= 0))
        {
            return null;
        }

        var line = Line(rule, taxable, tax, flat || byYear ? supplemental + excess : excess, subject);

        line.LocalCode = IncomeTaxLocalCodes.Used(rule, election);

        return line;
    }

    // What a pay period is withheld on, once the thresholds, the wage base and the yearly exemption are taken.
    private readonly record struct PeriodPay(decimal Regular, decimal Supplemental, decimal Prior, decimal Exemptions, decimal Share, bool MethodTakesSupplemental, IncomeTaxSupplementalBasis Apart);

    // Whether a tax isn't worked out by a rate on this pay: it isn't owed this month, it is a set amount or an amount an
    // hour, or the year's payments are too small. The line is null when nothing is reported.
    private static bool IsSettledWithoutARate(IncomeTaxRule rule, IncomeTaxRequest request, IncomeTaxElection certificate, decimal subject, out IncomeTaxLine line)
    {
        line = null;

        // Outside the months the person owes it, there is no tax and nothing to report.
        if (!MonthsOwed(rule, request).Includes(request.PayDate.Month))
        {
            return true;
        }

        // Once a quarter, for someone still paid at its end.
        if (rule.QuarterlyAmount is { } quarterly)
        {
            line = subject <= 0 || !IsLastOfQuarter(request) || ToDate(rule, request).QuarterTax > 0 ? null : Line(rule, subject, quarterly, 0, subject);

            return true;
        }

        // Once a month, on the pay that brings the month's to the amount from which it is owed. Until then the pay is kept
        // on the line, for the next one of the month to add to.
        if (rule.MonthlyAmount is { } monthly)
        {
            var month = ToDate(rule, request);
            var owed = month.MonthTax <= 0 && month.MonthTaxableIncome + subject >= (rule.MonthlyThreshold ?? 0m);

            line = subject <= 0 ? null : Line(rule, subject, owed ? monthly : 0m, 0, subject);

            return true;
        }

        // An amount for each week of the period, however much is earned in it.
        if (rule.WeeklyAmount is { } weekly)
        {
            var toDate = ToDate(rule, request);
            var weeks = Math.Max(0m, WeeksOf(rule, weekly, request) - toDate.PeriodTax);

            line = subject <= 0 ? null : Line(rule, subject, rule.YearlyMaximum is { } weekMaximum ? Math.Min(weeks, Math.Max(0m, weekMaximum - toDate.YearTax)) : weeks, 0, subject);

            return true;
        }

        // An amount a year by the place of work, such as Pennsylvania's local services tax: a small one at once, a larger
        // one in equal parts of the year's pays, never more than the year's in all.
        if (IncomeTaxLocalCodes.YearlyAmount(rule, certificate) is { } localAmount)
        {
            var part = localAmount <= IncomeTaxLocalCodes.AtOnce(rule) ? localAmount : Math.Truncate(localAmount / Math.Max(1, request.PeriodsPerYear) * 100m) / 100m;
            var left = Math.Max(0m, localAmount - ToDate(rule, request).YearTax);

            line = subject <= 0 || certificate?.Value(ExemptFieldName) == "true" ? null : Line(rule, subject, Math.Min(part, left), 0, subject);

            return true;
        }

        // A tax on hours, whatever the wages.
        if (rule.HourlyAmount is { } hourly)
        {
            var hours = HoursFor(rule, request);
            var hourTax = hourly * hours;

            line = hours <= 0 ? null : Line(rule, subject, rule.YearlyMaximum is { } hourMaximum ? Math.Min(hourTax, Math.Max(0, hourMaximum - ToDate(rule, request).YearTax)) : hourTax, 0, subject);

            return true;
        }

        // Nothing is taken from small yearly totals; the payment that reaches the amount is taxed in full.
        if (rule.PaymentThreshold is { } paymentThreshold && !request.PaymentThresholdReached
            && IncomeOf(request.YearIncome, rule) + subject < paymentThreshold)
        {
            return true;
        }

        return false;
    }

    // The part of the year's supplemental income above a threshold is withheld at its own rate, whatever the method and the
    // election (such as a mandatory rate on supplemental wages over a million).
    private static decimal SupplementalExcess(IncomeTaxRule rule, IncomeTaxRequest request, decimal supplemental)
    {
        if (rule.SupplementalExcessRate is null || rule.SupplementalExcessThreshold is not { } threshold || supplemental <= 0)
        {
            return 0m;
        }

        var before = IncomeOf(request.YearSupplementalIncome, rule);

        return Math.Min(supplemental, Math.Max(0, before + supplemental - threshold) - Math.Max(0, before - threshold));
    }

    // The tax of a pay before extra withholding and limits.
    private async Task<decimal> PeriodTaxAsync(IncomeTaxRule rule, IIncomeTaxWithholdingMethod withholding, IncomeTaxRequest request, IncomeTaxElection election, PeriodPay pay, IReadOnlyList<IncomeTaxLine> others, CancellationToken cancellationToken)
    {
        var periods = Math.Max(1, request.PeriodsPerYear);
        var tax = 0m;

        if (pay.MethodTakesSupplemental)
        {
            if (pay.Regular > 0 || pay.Supplemental > 0)
            {
                tax = await WithholdAsync(rule, withholding, request, election, pay.Regular, pay.Supplemental, others, cancellationToken);
            }
        }
        else if (pay.Apart == IncomeTaxSupplementalBasis.Year)
        {
            var year = pay.Prior * periods;

            tax = Math.Max(0, await WithholdAsync(rule, withholding, request, election, year + pay.Regular, 0, others, cancellationToken, periods: 1) - await WithholdAsync(rule, withholding, request, election, year, 0, others, cancellationToken, periods: 1));
        }
        else if (pay.Apart == IncomeTaxSupplementalBasis.Alone)
        {
            tax = await WithholdAsync(rule, withholding, request, WithoutAllowances(election), pay.Regular, 0, others, cancellationToken);
        }
        else
        {
            if (pay.Regular > 0)
            {
                tax = pay.Prior > 0
                    ? Math.Max(0, await RegularAsync(rule, withholding, request, election, pay.Exemptions, pay.Prior + pay.Regular, WithPeriodTaxes(rule, request, others, withThisPay: true), cancellationToken) - await RegularAsync(rule, withholding, request, election, pay.Exemptions, pay.Prior, WithPeriodTaxes(rule, request, others, withThisPay: false), cancellationToken))
                    : await RegularAsync(rule, withholding, request, election, pay.Exemptions, pay.Regular, others, cancellationToken);
            }

            if (pay.Supplemental > 0)
            {
                tax += pay.Apart == IncomeTaxSupplementalBasis.YearToDate
                    ? await SupplementalOfYearAsync(rule, withholding, request, election, pay, others, cancellationToken)
                    : FlatSupplemental(rule, request, pay.Supplemental, pay.Share);
            }
        }

        return tax;
    }

    // Supplemental income over a year of the regular pay and the year's earlier supplemental income: the year's tax with
    // it less the year's tax without it. With no regular pay to go by, all of it is taxed, with no allowances.
    private async Task<decimal> SupplementalOfYearAsync(IncomeTaxRule rule, IIncomeTaxWithholdingMethod withholding, IncomeTaxRequest request, IncomeTaxElection election, PeriodPay pay, IReadOnlyList<IncomeTaxLine> others, CancellationToken cancellationToken)
    {
        var periods = Math.Max(1, request.PeriodsPerYear);
        var regular = (pay.Prior + pay.Regular) * periods;
        var year = regular + (IncomeOf(request.YearSupplementalIncome, rule) * pay.Share);
        var certificate = regular > 0 ? election : WithoutAllowances(election);
        IReadOnlyList<IncomeTaxLine> taxes = regular > 0
            ? [.. others.Where(line => rule.DeductedTaxCodes?.Contains(line.TaxCode, StringComparer.OrdinalIgnoreCase) == true).Select(line => new IncomeTaxLine { TaxCode = line.TaxCode, Amount = line.Amount * periods })]
            : [];

        return Math.Max(0, await WithholdAsync(rule, withholding, request, certificate, year + pay.Supplemental, 0, taxes, cancellationToken, periods: 1)
            - await WithholdAsync(rule, withholding, request, certificate, year, 0, taxes, cancellationToken, periods: 1));
    }

    // The tax less the credit for the state a person worked in, with the extra withholding, and never over the most of a week or a year.
    private static decimal WithinLimits(IncomeTaxRule rule, IncomeTaxRequest request, decimal tax, decimal extra, IReadOnlyList<IncomeTaxLine> others, decimal? yearlyMaximum)
    {
        var toDate = ToDate(rule, request);

        // The state (or city) a person lives in takes what is left after the one they worked in, on the same wages.
        if (rule.ResidentCredit == IncomeTaxResidentCredit.Difference)
        {
            var credited = others.Where(line => IsCredited(rule, line, request)).ToList();
            var most = Math.Max(0, tax) * ShareWorkedIn(credited, request) * (rule.ResidentCreditMaximumShare ?? 100m) / 100m;

            tax -= Math.Min(most, credited.Sum(line => line.Amount));
        }

        // A tax the law counts toward this one, never to less than nothing.
        if (rule.CreditedTaxCodes is { Count: > 0 } codes)
        {
            tax -= Math.Min(Math.Max(0, tax), others.Where(line => line.Payer == IncomeTaxPayer.Employee && codes.Contains(line.TaxCode, StringComparer.OrdinalIgnoreCase)).Sum(line => line.Amount));
        }

        // What the person asked for on top is theirs whatever the credit is.
        tax += extra;

        if (rule.WeeklyMaximum is { } weeklyMaximum)
        {
            tax = Math.Min(tax, Math.Max(0, (weeklyMaximum * 52m / Math.Max(1, request.PeriodsPerYear)) - toDate.PeriodTax));
        }

        if (yearlyMaximum is { } maximum)
        {
            tax = Math.Min(tax, Math.Max(0, maximum - toDate.YearTax));
        }

        return tax;
    }

    // The weeks of the pay period at the weekly amount, or the amount the agency prints for that period
    // (WeeklyAmount/12), which can be a cent off.
    private static decimal WeeksOf(IncomeTaxRule rule, decimal weekly, IncomeTaxRequest request)
    {
        var periods = Math.Max(1, request.PeriodsPerYear);

        return rule.Parameters?.TryGetValue(string.Create(CultureInfo.InvariantCulture, $"{nameof(IncomeTaxRule.WeeklyAmount)}/{periods}"), out var printed) == true
            ? printed
            : Math.Round(weekly * 52m / periods, 2, MidpointRounding.AwayFromZero);
    }

    // Supplemental income at the flat rate of its kind, or the rule's when its kind has none.
    private static decimal FlatSupplemental(IncomeTaxRule rule, IncomeTaxRequest request, decimal supplemental, decimal share)
    {
        var tax = 0m;
        var left = supplemental;

        foreach (var (kind, rate) in rule.SupplementalRates ?? [])
        {
            if (request.SupplementalIncomeByKind?.TryGetValue(kind, out var income) == true)
            {
                var amount = Math.Min(left, Math.Round(IncomeOf(income, rule) * share, 2, MidpointRounding.AwayFromZero));

                tax += amount * rate / 100m;
                left -= amount;
            }
        }

        return tax + (left * rule.SupplementalRate.Value / 100m);
    }

    // A later pay of a period is worked out on the period's total: the taxes it deducts are the period's too.
    private static IReadOnlyList<IncomeTaxLine> WithPeriodTaxes(IncomeTaxRule rule, IncomeTaxRequest request, IReadOnlyList<IncomeTaxLine> others, bool withThisPay)
    {
        var earlier = (rule.DeductedTaxCodes ?? [])
            .Select(code => new IncomeTaxLine { TaxCode = code, Amount = request.ToDate(code).PeriodTax })
            .Where(line => line.Amount != 0)
            .ToList();

        return earlier.Count == 0 ? others : withThisPay ? [.. others, .. earlier] : earlier;
    }

    private static IncomeTaxLine Line(IncomeTaxRule rule, decimal taxableIncome, decimal tax, decimal flatIncome, decimal subjectIncome)
        => new()
        {
            SubjectIncome = subjectIncome,
            FlatIncome = flatIncome,
            TaxCode = rule.TaxCode,
            Name = rule.Name,
            Jurisdiction = rule.Jurisdiction,
            CollectedBy = rule.CollectedBy ?? rule.Jurisdiction,
            Category = rule.Category,
            Program = rule.Program,
            Payer = rule.Payer,
            TaxableIncome = taxableIncome,
            Amount = Math.Max(0, tax),
        };

    // The tax of a period's regular income: by the withholding method, or by Taxation's method (annualized, less
    // allowances and the yearly amount of the exemptions claimed).
    private async Task<decimal> RegularAsync(IncomeTaxRule rule, IIncomeTaxWithholdingMethod withholding, IncomeTaxRequest request, IncomeTaxElection election, decimal exemptions, decimal regular, IReadOnlyList<IncomeTaxLine> others, CancellationToken cancellationToken)
    {
        if (regular <= 0)
        {
            return 0;
        }

        var periods = Math.Max(1, request.PeriodsPerYear);

        if (withholding is not null)
        {
            return await WithholdAsync(rule, withholding, request, election, regular, 0, others, cancellationToken);
        }

        var allowances = exemptions + (election is not null && decimal.TryParse(election.Value("Allowances"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var count)
            ? count * (rule.AllowanceAmount ?? 0)
            : 0);

        return rule.Annualize
            ? await ComputeAsync(rule, Math.Max(0, (regular * periods) - allowances), cancellationToken) / periods
            : await ComputeAsync(rule, Math.Max(0, regular - (allowances / periods)), cancellationToken);
    }

    // A certificate read without what it claims, for pay taxed on its own.
    private static IncomeTaxElection WithoutAllowances(IncomeTaxElection election)
        => election is null
            ? null
            : new IncomeTaxElection
            {
                Jurisdiction = election.Jurisdiction,
                EffectiveFrom = election.EffectiveFrom,
                Values = election.Values.Where(value => value.Key.Split(':')[0] is not "Allowances" and not "Exemptions").ToDictionary(StringComparer.Ordinal),
            };

    private async Task<decimal> WithholdAsync(IncomeTaxRule rule, IIncomeTaxWithholdingMethod withholding, IncomeTaxRequest request, IncomeTaxElection election, decimal regular, decimal supplemental, IReadOnlyList<IncomeTaxLine> others, CancellationToken cancellationToken, int? periods = null)
        => Math.Max(0, await withholding.CalculateAsync(new IncomeTaxWithholdingContext
        {
            Rule = rule,
            Request = request,
            Election = election,
            Income = regular,
            SupplementalIncome = supplemental,
            PeriodsPerYear = Math.Max(1, periods ?? request.PeriodsPerYear),
            OtherTaxes = others,
            ComputeTableAsync = (key, amount, token) => ComputeTableAsync(rule, key, amount, token),
            LowestRateAsync = (key, token) => LowestRateAsync(rule, key, token),
            RateAtAsync = (key, amount, token) => RateAtAsync(rule, key, amount, token),
            AmountAtAsync = (key, amount, token) => AmountAtAsync(rule, key, amount, token),
        }, cancellationToken));

    private async Task<TaxTable> TableAsync(IncomeTaxRule rule, string key, CancellationToken cancellationToken)
    {
        var tableId = rule.Tables?.GetValueOrDefault(key);
        var table = string.IsNullOrEmpty(tableId) ? null : await _tables.FindByIdAsync(tableId, cancellationToken);

        return table ?? throw new InvalidOperationException(S["The income tax {0} names no tax table for {1}.", rule.TaxCode, key]);
    }

    // Works out one of a withholding method's tables as progressive brackets.
    private async Task<decimal> ComputeTableAsync(IncomeTaxRule rule, string key, decimal amount, CancellationToken cancellationToken)
    {
        var table = await TableAsync(rule, key, cancellationToken);
        var method = _methods.GetMethod(TaxCalculationMethodNames.Progressive) ?? throw new InvalidOperationException(S["Taxation's progressive calculation method is not there."]);

        return method.Compute(new TaxComputationRequest { TaxableBase = Math.Max(0, amount), Table = table }).TaxAmount;
    }

    // A table read as an amount: brackets, or the row's printed base amount and the row's rate on what is over its start.
    private async Task<decimal> AmountAtAsync(IncomeTaxRule rule, string key, decimal amount, CancellationToken cancellationToken)
    {
        var table = await TableAsync(rule, key, cancellationToken);

        return table.Rows.All(row => row.BaseAmount == 0)
            ? await ComputeTableAsync(rule, key, amount, cancellationToken)
            : table.Rows
                .Where(row => amount >= row.Minimum && (row.Maximum is null || amount < row.Maximum))
                .OrderBy(row => row.Minimum)
                .Select(row => row.BaseAmount + ((amount - row.Minimum) * row.Rate))
                .FirstOrDefault();
    }

    // The rate of a table's lowest bracket: credits are worked out at it.
    private async Task<decimal> LowestRateAsync(IncomeTaxRule rule, string key, CancellationToken cancellationToken)
        => (await TableAsync(rule, key, cancellationToken)).Rows.OrderBy(row => row.Minimum).Select(row => row.Rate).FirstOrDefault(rate => rate > 0);

    // The rate of the bracket an amount falls in: the marginal rate.
    private async Task<decimal> RateAtAsync(IncomeTaxRule rule, string key, decimal amount, CancellationToken cancellationToken)
        => (await TableAsync(rule, key, cancellationToken)).Rows
            .Where(row => amount > row.Minimum || (row.Minimum == 0 && amount >= 0))
            .OrderByDescending(row => row.Minimum)
            .Select(row => row.Rate)
            .FirstOrDefault();

    private async Task<decimal> ComputeAsync(IncomeTaxRule rule, decimal income, CancellationToken cancellationToken)
    {
        var method = _methods.GetMethod(rule.Method) ?? throw new InvalidOperationException(S["The income tax {0} names a calculation method that is not there: {1}.", rule.TaxCode, rule.Method]);
        var table = string.IsNullOrEmpty(rule.TaxTableId) ? null : await _tables.FindByIdAsync(rule.TaxTableId, cancellationToken);

        if (method.Inputs.HasFlag(TaxCalculationMethodInputs.TaxTable) && table is null)
        {
            throw new InvalidOperationException(S["The income tax {0} names a tax table that is not there.", rule.TaxCode]);
        }

        return method.Compute(new TaxComputationRequest
        {
            TaxableBase = income,
            Rate = rule.Rate / 100m,
            FixedAmount = rule.FixedAmount,
            Table = table,
        }).TaxAmount;
    }
}
