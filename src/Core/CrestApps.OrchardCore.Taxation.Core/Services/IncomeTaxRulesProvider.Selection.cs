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

// Which rules a pay owes, in which order they are worked out, and what is missing.
public sealed partial class IncomeTaxRulesProvider
{
    // The rules a payment is worked out with, in order, and what keeps a tax that may be owed from being worked out.
    private async Task<List<IncomeTaxRule>> SelectAsync(IReadOnlyList<IncomeTaxRule> all, IncomeTaxRequest request, IncomeTaxResult result, CancellationToken cancellationToken)
    {
        // A contractor has only contractor withholding, and only when it applies.
        if (request.IncomeKind == IncomeKind.Contractor && !request.ContractorWithholding)
        {
            return [];
        }

        var registered = RegisteredIn(request);
        var unplaced = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var reciprocal = await ReciprocalStatesAsync(request, cancellationToken);

        // Whom each rule is for, whatever its dates: a rule that ended must leave a trace.
        var candidates = all.Where(rule => rule.Enabled && IsFor(rule, request, registered, unplaced, reciprocal)).ToList();
        var rules = candidates.Where(rule => rule.AppliesOn(request.PayDate)).ToList();

        // Before a group picks its winner, so a city's rule can't hide another one that ended.
        AddEnded(candidates, all, request, result);
        AddMissing(all, await ExpectedAsync(cancellationToken), request, registered, unplaced, reciprocal, result);

        foreach (var place in unplaced)
        {
            result.Problems.Add(new IncomeTaxProblem(IncomeTaxProblemCodes.NoPlaceOfWork, null, place, place.Contains('-', StringComparison.Ordinal)
                ? S["The taxes of {0} were not calculated: neither the person's home address nor their place of work is known. Enter the home address on the pay profile or the jurisdictions of the work site.", place]
                : S["No place of work in {0} is known: its taxes that go by the place of work (such as a province of employment) were not calculated. Set the jurisdictions of the work site or the employer.", place]));
        }

        var selected = new List<IncomeTaxRule>();

        foreach (var rule in Exclusive(rules)
            .OrderBy(rule => rule.Jurisdiction, StringComparer.Ordinal)
            .ThenBy(rule => rule.TaxCode, StringComparer.Ordinal))
        {
            if (await UnableAsync(rule, request, cancellationToken) is { } problem)
            {
                result.Problems.Add(problem);
            }
            else
            {
                // A code that isn't in the list may be a place with no tax, or a slip: the pay goes on, and says so.
                if (!IncomeTaxLocalCodes.IsRequired(rule) && IncomeTaxLocalCodes.Has(rule) && IncomeTaxLocalCodes.Missing(rule, CertificateOf(rule, request)) is { Length: > 0 } unknown)
                {
                    result.Warnings.Add(S["{0} has no rate for the local code {1} on the person's certificate, so none was withheld. Check the code on the pay profile.", rule.Name, unknown]);
                }

                selected.Add(rule);
            }
        }

        return selected;
    }

    private static HashSet<string> RegisteredIn(IncomeTaxRequest request)
        => (request.RegisteredJurisdictions ?? [])
            .Concat((request.Registrations ?? []).Select(registration => registration?.Jurisdiction))
            .Where(jurisdiction => !string.IsNullOrEmpty(jurisdiction))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    // Whether a rule is for the payer, the kind of income and the person, whatever its dates. A rule that would apply
    // but for not knowing where the person is adds its place to the unplaced ones.
    private static bool IsFor(IncomeTaxRule rule, IncomeTaxRequest request, HashSet<string> registered, SortedSet<string> unplaced, IReadOnlySet<string> reciprocal)
    {
        if (!registered.Contains(rule.CollectedBy ?? rule.Jurisdiction) || !rule.AppliesTo(request.IncomeKind) || !IsForPayer(rule, request))
        {
            return false;
        }

        // One state insures a person's work, whatever other states they live or work in.
        if (GoesByUnemploymentState(rule, request))
        {
            return string.Equals(StateOf(rule.Jurisdiction), StateOf(request.UnemploymentJurisdiction), StringComparison.OrdinalIgnoreCase);
        }

        if (IsReciprocal(rule, reciprocal))
        {
            return false;
        }

        var belowCountry = rule.Jurisdiction.Contains('-', StringComparison.Ordinal);

        // Where the person is, for this rule: where they work, when the rule goes by it (Canada's province of
        // employment), never where they live; with no place of work known, a rule below the country applies nowhere.
        HashSet<string> place;

        // A county or a city taxes the work done in it, wherever else the person worked in the period.
        if (IsByEachPlace(rule) && PlacesTaxedBy(rule, request).Any())
        {
            return AppliesToResidency(rule, request);
        }

        if (rule.ByPlaceOfWork)
        {
            place = PlaceOfWork(request, rule.Jurisdiction);

            // Someone known to work in another country only is not in this one.
            if (place is null && WorksOnlyElsewhere(request, rule.Jurisdiction))
            {
                return false;
            }

            // The tax of a district within a state, for someone with no work site: they work where they live.
            if (place is null && rule.Jurisdiction.Split('-').Length > 2 && request.HomeJurisdictions is { Count: > 0 } home)
            {
                place = home.ToHashSet(StringComparer.OrdinalIgnoreCase);
            }

            if (place is null && belowCountry)
            {
                unplaced.Add(rule.Jurisdiction.Split('-')[0]);

                return false;
            }

            place ??= [];
        }
        else
        {
            place = (request.HomeJurisdictions ?? []).Concat(WorkedIn(request)).ToHashSet(StringComparer.OrdinalIgnoreCase);

            // With neither a home nor a place of work, every state the payer is registered in would match.
            if (place.Count == 0 && belowCountry)
            {
                unplaced.Add(StateOf(rule.Jurisdiction));

                return false;
            }
        }

        return (!belowCountry || place.Contains(PlaceOf(rule)))
            && (IsByWorkDone(rule) ? ShareLeftOut(rule, request) < 1m : !(rule.ExceptJurisdictions ?? []).Any(place.Contains))
            && AppliesToResidency(rule, request);
    }

    // Where a rule applies. One rule of a state holds every county's or school district's rate: whoever lives or works in
    // the state may owe it, and the code on their certificate says at which rate.
    private static string PlaceOf(IncomeTaxRule rule)
        => IncomeTaxLocalCodes.Has(rule) ? StateOf(rule.Jurisdiction) : rule.Jurisdiction;

    // Whether a rule is for a payer of this size, without a private plan in its place, and a person not exempt from it. An
    // unknown size keeps the rule, for the calculation to say what is missing.
    private static bool IsForPayer(IncomeTaxRule rule, IncomeTaxRequest request)
    {
        var program = string.IsNullOrEmpty(rule.Program) ? rule.TaxCode : rule.Program;

        if ((request.PayerFacts?.PrivatePlans ?? []).Contains(program, StringComparer.OrdinalIgnoreCase)
            || (request.ExemptPrograms ?? []).Any(exempt => string.Equals(exempt, program, StringComparison.OrdinalIgnoreCase) || string.Equals(exempt, rule.TaxCode, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        return request.PayerFacts?.EmployeesIn(rule.Jurisdiction) is not { } employees
            || (employees >= (rule.MinimumEmployees ?? 0) && employees <= (rule.MaximumEmployees ?? int.MaxValue));
    }

    // A state's unemployment insurance and the programs that follow its rules go by the state that insures the work, when
    // the caller knows it. Income tax and rules by place of work don't.
    private static bool GoesByUnemploymentState(IncomeTaxRule rule, IncomeTaxRequest request)
        => !string.IsNullOrEmpty(request.UnemploymentJurisdiction)
            && !rule.ByPlaceOfWork
            && rule.Jurisdiction.Contains('-', StringComparison.Ordinal)
            && string.Equals(rule.Jurisdiction.Split('-')[0], request.UnemploymentJurisdiction.Split('-')[0], StringComparison.OrdinalIgnoreCase)
            && !string.Equals(rule.Category, IncomeTaxCategories.IncomeTax, StringComparison.OrdinalIgnoreCase);

    // The states that leave the tax on these wages to the state the person lives in: the two have an agreement on the pay
    // date and the person's certificate of nonresidence is on file. The agreements are only read for such a certificate.
    private async Task<IReadOnlySet<string>> ReciprocalStatesAsync(IncomeTaxRequest request, CancellationToken cancellationToken)
    {
        var homes = request.HomeJurisdictions ?? [];
        var certificates = (request.Elections ?? [])
            .Where(election => !string.IsNullOrEmpty(election?.Jurisdiction) && ReferenceEquals(election, ElectionFor(election.Jurisdiction, request)))
            .Where(election => election.Value(IncomeTaxReciprocity.CertificateFieldName) == "true" && !homes.Contains(election.Jurisdiction, StringComparer.OrdinalIgnoreCase))
            .Select(election => election.Jurisdiction)
            .ToList();

        if (_reciprocity is null || certificates.Count == 0)
        {
            return new HashSet<string>();
        }

        var agreements = await _reciprocity.ListAsync(cancellationToken);

        return certificates
            .Where(work => homes.Any(home => agreements.Any(agreement => agreement.Covers(home, work, request.PayDate))))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    // An agreement covers a state's income tax, not a county's or a city's.
    private static bool IsReciprocal(IncomeTaxRule rule, IReadOnlySet<string> reciprocal)
        => string.Equals(rule.Category, IncomeTaxCategories.IncomeTax, StringComparison.OrdinalIgnoreCase)
            && rule.Jurisdiction.Split('-').Length == 2
            && reciprocal.Contains(rule.Jurisdiction);

    private static IncomeTaxElection ElectionFor(string jurisdiction, IncomeTaxRequest request)
        => (request.Elections ?? []).FirstOrDefault(candidate => string.Equals(candidate?.Jurisdiction, jurisdiction, StringComparison.OrdinalIgnoreCase));

    // The places of the rules in the list, each after the rules whose taxes it reads; the list's own order otherwise. A
    // circle can't be saved; were there one, its rules keep the list's order.
    private List<int> InOrder(List<IncomeTaxRule> rules, IncomeTaxRequest request)
    {
        var usesOthers = rules.ConvertAll(rule => WithholdingMethod(rule)?.UsesOtherTaxes == true);
        var remaining = Enumerable.Range(0, rules.Count).ToList();
        var ordered = new List<int>(rules.Count);

        bool Reads(int reader, int read)
        {
            var rule = rules[reader];
            var other = rules[read];

            if (reader == read)
            {
                return false;
            }

            if (rule.ShareOfTaxCode is not null)
            {
                return other.ShareOfTaxCode is null || string.Equals(rule.ShareOfTaxCode, other.TaxCode, StringComparison.OrdinalIgnoreCase);
            }

            return other.ShareOfTaxCode is null
                && ((usesOthers[reader] && !usesOthers[read] && !IsCredited(other, rule, request) && !(other.CreditedTaxCodes ?? []).Contains(rule.TaxCode, StringComparer.OrdinalIgnoreCase))
                    || (rule.DeductedTaxCodes ?? []).Contains(other.TaxCode, StringComparer.OrdinalIgnoreCase)
                    || (rule.CreditedTaxCodes ?? []).Contains(other.TaxCode, StringComparer.OrdinalIgnoreCase)
                    || IsCredited(rule, other, request));
        }

        while (remaining.Count > 0)
        {
            var next = remaining.FindIndex(index => !remaining.Any(other => Reads(index, other)));
            var place = Math.Max(0, next);

            ordered.Add(remaining[place]);
            remaining.RemoveAt(place);
        }

        return ordered;
    }

    // Whether the tax of the state a person lives in is lowered by another state's tax on the same wages, or the tax of
    // their city by that of another city of the state.
    private static bool IsCredited(IncomeTaxRule home, IncomeTaxLine work, IncomeTaxRequest request)
        => IsCredited(home, new IncomeTaxRule { Jurisdiction = work.Jurisdiction, Category = work.Category, Payer = work.Payer, Program = work.Program }, request);

    private static bool IsCredited(IncomeTaxRule home, IncomeTaxRule work, IncomeTaxRequest request)
        => home.ResidentCredit != IncomeTaxResidentCredit.None
            && work.Payer == IncomeTaxPayer.Employee
            && string.IsNullOrEmpty(work.Program)
            && string.Equals(work.Category, IncomeTaxCategories.IncomeTax, StringComparison.OrdinalIgnoreCase)
            && (IsState(home.Jurisdiction)
                ? IsState(work.Jurisdiction) && !string.Equals(StateOf(home.Jurisdiction), StateOf(work.Jurisdiction), StringComparison.OrdinalIgnoreCase)
                : !IsState(work.Jurisdiction) && string.Equals(StateOf(home.Jurisdiction), StateOf(work.Jurisdiction), StringComparison.OrdinalIgnoreCase))
            && string.Equals(home.Jurisdiction.Split('-')[0], work.Jurisdiction.Split('-')[0], StringComparison.OrdinalIgnoreCase)
            && (request.HomeJurisdictions ?? []).Contains(home.Jurisdiction, StringComparer.OrdinalIgnoreCase)
            && !(request.HomeJurisdictions ?? []).Contains(work.Jurisdiction, StringComparer.OrdinalIgnoreCase);

    // The wages other states' unemployment insurance already took from the same payer this year: they use up this
    // state's wage base too. Several taxes of one state are on the same wages, so its largest counts.
    private static decimal OtherStatesWages(IncomeTaxRule rule, IReadOnlyList<IncomeTaxRule> all, IncomeTaxRequest request)
        => rule.WageBase is null || !string.Equals(rule.Category, IncomeTaxCategories.Unemployment, StringComparison.OrdinalIgnoreCase) || !GoesByUnemploymentState(rule, request)
            ? 0m
            : all.Where(other => string.Equals(other.Category, rule.Category, StringComparison.OrdinalIgnoreCase)
                    && other.Payer == rule.Payer
                    && other.WageBase is not null
                    && GoesByUnemploymentState(other, request)
                    && !string.Equals(StateOf(other.Jurisdiction), StateOf(rule.Jurisdiction), StringComparison.OrdinalIgnoreCase))
                .GroupBy(other => StateOf(other.Jurisdiction), StringComparer.OrdinalIgnoreCase)
                .Sum(state => state.Max(other => request.ToDate(other.TaxCode).YearTaxableIncome));

    // A claim to be exempt that lasts for a year: after its last day the person is withheld on as if the form had nothing
    // on it but its default status, and the pay says so.
    private async Task<IncomeTaxRequest> EndExemptionsAsync(IncomeTaxRequest request, IncomeTaxResult result, CancellationToken cancellationToken)
    {
        var claims = (request.Elections ?? []).Where(election => election?.Value(ExemptFieldName) == "true").ToList();

        if (claims.Count == 0)
        {
            return request;
        }

        var certificates = _certificates is null ? _registeredElections : await _certificates.GetElectionsAsync(request.PayDate, cancellationToken);

        foreach (var election in claims)
        {
            var certificate = certificates.For(election.Jurisdiction);

            // The fields of any jurisdiction stand for a certificate that is lost: it can't be said whether the claim ended.
            if (_coverageOptions.Covers(election.Jurisdiction) && certificate?.Jurisdiction is null or "*")
            {
                result.Problems.Add(new IncomeTaxProblem(IncomeTaxProblemCodes.NoCertificate, null, election.Jurisdiction, S["The person claims to be exempt in {0}, and this site has no withholding certificate for it, so it can't be known whether the claim still holds. Run the recipe with the withholding certificates, or add it under 'Withholding certificates'.", election.Jurisdiction]));
            }
            else if (election.EffectiveFrom is { } claimed
                && certificate?.ExemptionEndsOn(claimed) is { } last
                && request.PayDate > last)
            {
                election.Values = new Dictionary<string, string>(StringComparer.Ordinal);
                result.Warnings.Add(S["The claim to be exempt from {0} income tax withholding ended on {1}: tax was withheld as for a single person with no adjustments. Ask for a new form.", election.Jurisdiction, last.ToString("d", CultureInfo.CurrentCulture)]);
            }
        }

        return request;
    }

    // The election a rule reads. A city or county tax that reads the state's certificate takes the certificate's own line
    // for it (Allowances:US-NY-NYC) in place of the state's, and never the state's extra withholding.
    private static IncomeTaxElection CertificateOf(IncomeTaxRule rule, IncomeTaxRequest request)
    {
        var election = ElectionFor(rule.ElectionsFrom ?? rule.Jurisdiction, request);

        if (election is null || rule.ElectionsFrom is null || string.Equals(rule.ElectionsFrom, rule.Jurisdiction, StringComparison.OrdinalIgnoreCase))
        {
            return election;
        }

        var suffix = ":" + rule.Jurisdiction;
        var values = new Dictionary<string, string>(election.Values ?? [], StringComparer.Ordinal);

        values.Remove(ExtraWithholdingFieldName);

        foreach (var (name, value) in election.Values ?? [])
        {
            if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                values[name[..^suffix.Length]] = value;
            }
        }

        return new IncomeTaxElection { Jurisdiction = election.Jurisdiction, EffectiveFrom = election.EffectiveFrom, Values = values };
    }

    // The part of the pay a state leaves to the states that withheld from it, for a resident who works elsewhere.
    private static decimal ShareTaxedElsewhere(IncomeTaxRule rule, IncomeTaxRequest request, IReadOnlyList<IncomeTaxLine> others)
        => rule.ResidentCredit == IncomeTaxResidentCredit.NotWithheld
            ? ShareWorkedIn(others.Where(line => IsCredited(rule, line, request)), request)
            : 0m;

    // The part of the period worked where these taxes are: all of it when nobody said how it was divided.
    private static decimal ShareWorkedIn(IEnumerable<IncomeTaxLine> lines, IncomeTaxRequest request)
    {
        var taxed = lines.Select(line => line.Jurisdiction).ToHashSet(StringComparer.OrdinalIgnoreCase);

        return taxed.Count == 0
            ? 0m
            : request.Places is not { Count: > 0 } places
                ? 1m
                : Math.Clamp(places.Where(place => (place?.Jurisdictions ?? []).Any(taxed.Contains)).Sum(place => place.Share), 0m, 1m);
    }

    // What is taxed of a category: the figure for the rule's place when some pay is taxed differently there
    // (IncomeTax@US-PA), else the category's.
    private static decimal IncomeOf(IDictionary<string, decimal> income, IncomeTaxRule rule)
        => income is null
            ? 0m
            : income.TryGetValue($"{rule.Category}@{rule.Jurisdiction}", out var amount)
                || income.TryGetValue($"{rule.Category}@{StateOf(rule.Jurisdiction)}", out amount)
                || income.TryGetValue(rule.Category, out amount) ? amount : 0m;

    private static bool IsState(string jurisdiction)
        => jurisdiction.Split('-').Length == 2;

    // The state or province of a jurisdiction: US-MI for US-MI-DETROIT.
    private static string StateOf(string jurisdiction)
    {
        var parts = jurisdiction.Split('-');

        return parts.Length < 2 ? jurisdiction : parts[0] + "-" + parts[1];
    }

    // A tax whose latest rule ended before the pay date may still be owed: a version that starts later, or none at all,
    // doesn't make up for the missing one. A tax that only starts after the pay date is information.
    private void AddEnded(List<IncomeTaxRule> candidates, IReadOnlyList<IncomeTaxRule> all, IncomeTaxRequest request, IncomeTaxResult result)
    {
        foreach (var versions in candidates
            .GroupBy(rule => rule.TaxCode ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            .OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            // A version in effect that isn't for this person means the tax isn't either.
            if (all.Any(rule => string.Equals(rule.TaxCode ?? string.Empty, versions.Key, StringComparison.OrdinalIgnoreCase) && rule.AppliesOn(request.PayDate)))
            {
                continue;
            }

            var ended = versions.Where(rule => rule.EffectiveTo < request.PayDate).OrderByDescending(rule => rule.EffectiveTo).FirstOrDefault();

            if (ended is null)
            {
                var first = versions.OrderBy(rule => rule.EffectiveFrom).First();

                result.Warnings.Add(S["{0} ({1}) starts on {2}, after the pay date: it was not calculated.", first.Name, first.TaxCode, first.EffectiveFrom.ToString("d", CultureInfo.CurrentCulture)]);
            }
            else if (!ended.EndsForGood)
            {
                result.Problems.Add(new IncomeTaxProblem(IncomeTaxProblemCodes.RuleEnded, ended.TaxCode, ended.Jurisdiction, S["{0} ({1}) was not calculated: its last rule ended on {2}. Run the recipe with the new year's rules, or add a version from the next day. If the tax was repealed or replaced, mark the rule as ended for good.", ended.Name, ended.TaxCode, ended.EffectiveTo.Value.ToString("d", CultureInfo.CurrentCulture)]));
            }
        }
    }

    private async Task<IReadOnlyList<IncomeTaxCoverage>> ExpectedAsync(CancellationToken cancellationToken)
        => _expected ??= _coverage is null ? [] : await _coverage.ListAsync(cancellationToken);

    // A tax the site is expected to have, with no rule here at all; and a registration nothing is known about.
    private void AddMissing(IReadOnlyList<IncomeTaxRule> all, IReadOnlyList<IncomeTaxCoverage> expected, IncomeTaxRequest request, HashSet<string> registered, SortedSet<string> unplaced, IReadOnlySet<string> reciprocal, IncomeTaxResult result)
    {
        var codes = all.Select(rule => rule.TaxCode).Where(code => !string.IsNullOrEmpty(code)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var warned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // No list for a country whose pack is on: a tax could be missing without anyone knowing.
        foreach (var country in registered
            .Where(_coverageOptions.Covers)
            .Select(CountryOf)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(country => !expected.Any(tax => string.Equals(CountryOf(tax.Jurisdiction), country, StringComparison.OrdinalIgnoreCase)))
            .Order(StringComparer.Ordinal))
        {
            result.Problems.Add(new IncomeTaxProblem(IncomeTaxProblemCodes.NoExpectedTaxes, null, country, S["The list of the taxes to expect in {0} is empty, so a missing tax can't be noticed. Run the recipe with the taxes to expect, or add them under 'Expected taxes'.", country]));
        }

        var known = expected.Select(tax => tax.TaxCode).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var tax in expected.Where(tax => tax.AppliesOn(request.PayDate)).OrderBy(tax => tax.TaxCode, StringComparer.Ordinal))
        {
            var rule = tax.ToRule();

            if (codes.Contains(tax.TaxCode) || !IsFor(rule, request, registered, unplaced, reciprocal))
            {
                continue;
            }

            // Someone may have entered the tax under a code of their own, or the payer may be registered in the state for
            // another tax only: say it, and stop nothing.
            var ownRule = rule.Jurisdiction.Contains('-', StringComparison.Ordinal)
                && all.Any(other => other.AppliesOn(request.PayDate)
                    && !known.Contains(other.TaxCode)
                    && string.Equals(other.Jurisdiction, rule.Jurisdiction, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(other.Category, rule.Category, StringComparison.OrdinalIgnoreCase));

            if (tax.Optional || ownRule || !RegistersFor(rule, request))
            {
                if (warned.Add(rule.Jurisdiction + "|" + rule.Category))
                {
                    result.Warnings.Add(S["{0} has no income tax rule for {1}, so it was not calculated. Add it if the employer owes it.", rule.TaxCode, rule.Jurisdiction]);
                }

                continue;
            }

            result.Problems.Add(new IncomeTaxProblem(IncomeTaxProblemCodes.NoRuleForJurisdiction, rule.TaxCode, rule.Jurisdiction, S["{0} was not calculated: this site has no rule for it. Run the recipe with the rules of {1}, or record on the employer that the tax is calculated elsewhere.", rule.TaxCode, rule.Jurisdiction]));
        }

        var personal = (request.HomeJurisdictions ?? []).Concat(WorkedIn(request)).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var jurisdiction in registered.Order(StringComparer.Ordinal))
        {
            if (expected.Any(tax => tax.IsOf(jurisdiction))
                || (jurisdiction.Contains('-', StringComparison.Ordinal) && !personal.Contains(jurisdiction))
                || all.Any(rule => string.Equals(rule.CollectedBy ?? rule.Jurisdiction, jurisdiction, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            result.Warnings.Add(S["The employer is registered in {0}, but there is no income tax rule for it: no tax of {0} was calculated.", jurisdiction]);
        }

        // A city or district of a state where most places tax pay, that nobody entered a rule for.
        var withUnlistedPlaces = expected.Where(tax => tax.HasUnlistedPlaces && tax.AppliesOn(request.PayDate)).Select(tax => tax.Jurisdiction).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var place in personal
            .Where(jurisdiction => jurisdiction.Split('-').Length > 2 && withUnlistedPlaces.Contains(StateOf(jurisdiction)) && registered.Contains(StateOf(jurisdiction)))
            .Where(jurisdiction => !expected.Any(tax => tax.IsOf(jurisdiction)) && !all.Any(rule => string.Equals(rule.Jurisdiction, jurisdiction, StringComparison.OrdinalIgnoreCase)))
            .Order(StringComparer.Ordinal))
        {
            result.Warnings.Add(S["This site has no rule for a local income tax of {0}, so none was calculated. If the place has one, add its rule.", place]);
        }

        // A state with an income tax the person lives or works in, where the payer isn't registered: it may have to be.
        if (request.IncomeKind == IncomeKind.Contractor || registered.Count == 0)
        {
            return;
        }

        foreach (var state in personal
            .Where(jurisdiction => jurisdiction.Split('-').Length == 2 && !registered.Contains(jurisdiction))
            .Where(jurisdiction => expected.Any(tax => tax.AppliesOn(request.PayDate)
                && string.Equals(tax.Jurisdiction, jurisdiction, StringComparison.OrdinalIgnoreCase)
                && string.Equals(tax.Category, IncomeTaxCategories.IncomeTax, StringComparison.OrdinalIgnoreCase)
                && !registered.Contains(tax.CollectedBy ?? tax.Jurisdiction)))
            .Order(StringComparer.Ordinal))
        {
            result.Warnings.Add(S["The person lives or works in {0}, where the employer isn't registered: no tax of {0} was calculated. Add the registration if the employer has to withhold there.", state]);
        }
    }

    private static string CountryOf(string jurisdiction)
        => jurisdiction?.Split('-')[0];

    // Whether the payer's registration covers the rule's tax category: one with no category covers every tax.
    private static bool RegistersFor(IncomeTaxRule rule, IncomeTaxRequest request)
    {
        var collector = rule.CollectedBy ?? rule.Jurisdiction;
        var registrations = (request.Registrations ?? []).Where(registration => string.Equals(registration?.Jurisdiction, collector, StringComparison.OrdinalIgnoreCase)).ToList();

        return registrations.Count == 0
            || registrations.Any(registration => registration.Categories is not { Count: > 0 } || registration.Categories.Contains(rule.Category, StringComparer.OrdinalIgnoreCase));
    }

    // What keeps a rule in effect from being worked out: its table, or the payer's own rate.
    private async Task<IncomeTaxProblem> UnableAsync(IncomeTaxRule rule, IncomeTaxRequest request, CancellationToken cancellationToken)
    {
        if (rule.ShareOfTaxCode is not null)
        {
            return null;
        }

        var withholding = WithholdingMethod(rule);
        List<string> tableIds = withholding is not null
            ? [.. withholding.Tables.Where(table => table.Required).Select(table => rule.Tables?.GetValueOrDefault(table.Key)), .. (rule.Tables?.Values ?? Enumerable.Empty<string>()).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.OrdinalIgnoreCase)]
            : _methods.GetMethod(rule.Method) is { } method && method.Inputs.HasFlag(TaxCalculationMethodInputs.TaxTable) ? [rule.TaxTableId] : [];
        var day = request.PayDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

        foreach (var tableId in tableIds)
        {
            var table = string.IsNullOrEmpty(tableId) ? null : await _tables.FindByIdAsync(tableId, cancellationToken);

            if (table is null || (table.EffectiveFromUtc is { } from && from.Date > day) || (table.EffectiveToUtc is { } to && to.Date < day))
            {
                return new IncomeTaxProblem(IncomeTaxProblemCodes.TableNotInEffect, rule.TaxCode, rule.Jurisdiction, S["{0} ({1}) was not calculated: its tax table is missing or not in effect on the pay date.", rule.Name, rule.TaxCode]);
            }
        }

        if (withholding?.RequiredParameters(request).FirstOrDefault(key => rule.Parameters?.ContainsKey(key) != true) is { } parameter)
        {
            return new IncomeTaxProblem(IncomeTaxProblemCodes.NoParameter, rule.TaxCode, rule.Jurisdiction, S["{0} ({1}) was not calculated: its rule has no value for {2}. Add the shipped rule from 'Payroll tax updates', or enter the value on the rule.", rule.Name, rule.TaxCode, parameter]);
        }

        if (IncomeTaxLocalCodes.IsRequired(rule) && CertificateOf(rule, request)?.Value(ExemptFieldName) != "true" && IncomeTaxLocalCodes.Missing(rule, CertificateOf(rule, request)) is { } missing)
        {
            return new IncomeTaxProblem(IncomeTaxProblemCodes.NoLocalCode, rule.TaxCode, rule.Jurisdiction, missing.Length == 0
                ? S["{0} ({1}) was not calculated: the person's certificate has no local code. Enter it on the pay profile.", rule.Name, rule.TaxCode]
                : S["{0} ({1}) was not calculated: the local code {2} on the person's certificate isn't one it has a rate for. Check it on the pay profile.", rule.Name, rule.TaxCode, missing]);
        }

        if ((rule.MinimumEmployees is not null || rule.MaximumEmployees is not null) && request.PayerFacts?.EmployeesIn(rule.Jurisdiction) is null)
        {
            return new IncomeTaxProblem(IncomeTaxProblemCodes.NoPayerValue, rule.TaxCode, rule.Jurisdiction, S["{0} ({1}) was not calculated: it goes by how many people the employer has in {2}, which isn't known. Enter the number on the employer's page.", rule.Name, rule.TaxCode, rule.Jurisdiction]);
        }

        if ((rule.HourlyAmount is not null || rule.PayerValue == IncomeTaxPayerValueKinds.HourlyAmount) && request.Hours is null && !(request.Places ?? []).Any(place => place?.Hours is not null) && !IsSupplementalAlone(request))
        {
            return new IncomeTaxProblem(IncomeTaxProblemCodes.NoHours, rule.TaxCode, rule.Jurisdiction, S["{0} ({1}) was not calculated: it goes by the hours worked, and this pay has none. Enter the hours of the period.", rule.Name, rule.TaxCode]);
        }

        if (rule.PayerValue == IncomeTaxPayerValueKinds.HourlyAmount && rule.HourlyAmount is null && PayerValueFor(rule, request) is null)
        {
            return new IncomeTaxProblem(IncomeTaxProblemCodes.NoPayerValue, rule.TaxCode, rule.Jurisdiction, S["{0} ({1}) was not calculated: the employer has no amount for each hour on the pay date. Enter the amount from the agency's notice on the employer's page.", rule.Name, rule.TaxCode]);
        }

        return rule.PayerValue == IncomeTaxPayerValueKinds.Rate && rule.Rate is null && PayerValueFor(rule, request) is null
            ? new IncomeTaxProblem(IncomeTaxProblemCodes.NoPayerValue, rule.TaxCode, rule.Jurisdiction, S["{0} ({1}) was not calculated: the employer has no rate for it on the pay date. Enter the rate the agency assigned on the employer's page.", rule.Name, rule.TaxCode])
            : null;
    }

    /// <summary>
    /// Gets whether a rule applies to a person by where they live and work: any rule of <see cref="IncomeTaxResidency.Any"/>;
    /// a resident's rule only when its jurisdiction is among the person's home jurisdictions; a nonresident's rule only
    /// when it is among their work jurisdictions and not among their home ones.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <param name="request">The request.</param>
    /// <returns>Whether it applies.</returns>
    public static bool AppliesToResidency(IncomeTaxRule rule, IncomeTaxRequest request)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(request);

        var home = (request.HomeJurisdictions ?? []).Contains(PlaceOf(rule), StringComparer.OrdinalIgnoreCase);

        return rule.Residency switch
        {
            IncomeTaxResidency.Resident => home,
            IncomeTaxResidency.Nonresident => !home && WorkedIn(request).Contains(PlaceOf(rule), StringComparer.OrdinalIgnoreCase),
            _ => true,
        };
    }

    /// <summary>
    /// Keeps, of the rules that share an exclusive group, only the one with the lowest group priority (then the lowest
    /// jurisdiction and tax code); a rule of no group is always kept.
    /// </summary>
    /// <param name="rules">The rules that apply.</param>
    /// <returns>The rules worked out.</returns>
    public static IEnumerable<IncomeTaxRule> Exclusive(IEnumerable<IncomeTaxRule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);

        var list = rules.ToList();
        var winners = list
            .Where(rule => !string.IsNullOrWhiteSpace(rule.ExclusiveGroup))
            .GroupBy(rule => rule.ExclusiveGroup.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(group => group
                .OrderBy(rule => rule.GroupPriority)
                .ThenBy(rule => rule.Jurisdiction, StringComparer.Ordinal)
                .ThenBy(rule => rule.TaxCode, StringComparer.Ordinal)
                .First())
            .ToHashSet();

        return list.Where(rule => string.IsNullOrWhiteSpace(rule.ExclusiveGroup) || winners.Contains(rule));
    }

    /// <summary>
    /// Gets the payer's registration that covers a rule's tax: of the registrations with the jurisdiction that collects
    /// the tax, the one that covers the rule's tax category, else one that names no category, else the first.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <param name="registrations">The payer's registrations.</param>
    /// <returns>The registration, or <see langword="null"/>.</returns>
    public static IncomeTaxRegistration RegistrationFor(IncomeTaxRule rule, IEnumerable<IncomeTaxRegistration> registrations)
    {
        ArgumentNullException.ThrowIfNull(rule);

        var collector = rule.CollectedBy ?? rule.Jurisdiction;
        var candidates = (registrations ?? [])
            .Where(registration => string.Equals(registration?.Jurisdiction, collector, StringComparison.OrdinalIgnoreCase))
            .ToList();

        return candidates.FirstOrDefault(registration => (registration.Categories ?? []).Contains(rule.Category, StringComparer.OrdinalIgnoreCase))
            ?? candidates.FirstOrDefault(registration => registration.Categories is not { Count: > 0 })
            ?? candidates.FirstOrDefault();
    }
}
