using System.Globalization;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Core.TaxForms;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Payroll.Core.TaxForms;

/// <summary>
/// A Taxation tax form whose source is Payroll, as a form employers file: each reported person (or each person and
/// jurisdiction) is a recipient whose pay statements the recipient fields read, every reported statement is what the
/// filing fields read, and pay codes report amounts to the fields that accept them.
/// </summary>
public sealed class PayrollTaxFormFiling : IPayrollFilingForm
{
    private readonly TaxFormFunctionCatalog _functions;
    private readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PayrollTaxFormFiling"/> class.
    /// </summary>
    /// <param name="form">The form.</param>
    /// <param name="functions">The functions of the formulas.</param>
    /// <param name="localizer">The localizer of the messages.</param>
    public PayrollTaxFormFiling(TaxForm form, TaxFormFunctionCatalog functions, IStringLocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(form);
        ArgumentNullException.ThrowIfNull(functions);
        ArgumentNullException.ThrowIfNull(localizer);

        Form = form;
        _functions = functions;
        S = localizer;
        DisplayName = TitleOf(form);
    }

    /// <summary>
    /// Gets a form's title, or its short name when it has none.
    /// </summary>
    /// <param name="form">The form.</param>
    /// <returns>The title.</returns>
    public static LocalizationSource TitleOf(TaxForm form)
    {
        ArgumentNullException.ThrowIfNull(form);

        // The title is what the site's administrator typed, so there is no template to extract.
#pragma warning disable OCLOC103 // The value of the localization source is not a compile-time constant
        return LocalizationSource.Create<PayrollTaxFormFiling>(string.IsNullOrWhiteSpace(form.DisplayName) ? form.Name : form.DisplayName);
#pragma warning restore OCLOC103
    }

    /// <summary>Gets the form record.</summary>
    [JsonIgnore]
    public TaxForm Form { get; }

    /// <inheritdoc />
    public string Name => Form.Name;

    /// <inheritdoc />
    [JsonIgnore]
    public LocalizationSource DisplayName { get; }

    /// <inheritdoc />
    public string Jurisdiction => Form.Jurisdiction;

    /// <inheritdoc />
    public bool IsQuarterly => Form.IsQuarterly;

    /// <inheritdoc />
    public bool HasPersonStatements => Form.HasRecipientStatements;

    /// <inheritdoc />
    [JsonIgnore]
    public int? DueMonths
        => Form.GetPayrollSettings().DueMonths ?? (Form.Jurisdiction == "US" || Form.Jurisdiction?.StartsWith("US-", StringComparison.OrdinalIgnoreCase) == true ? 1 : null);

    /// <inheritdoc />
    [JsonIgnore]
    public int? DueDay => Form.GetPayrollSettings().DueDay;

    /// <inheritdoc />
    public bool IsFiledFor(int quarter, string depositSchedule)
    {
        var settings = Form.GetPayrollSettings();

        return (quarter == 0 || settings.Quarters is not { Count: > 0 } quarters || quarters.Contains(quarter))
            && (settings.DepositSchedules is not { Count: > 0 } schedules || schedules.Contains(depositSchedule, StringComparer.OrdinalIgnoreCase));
    }

    /// <inheritdoc />
    public bool IsExpected(Employer employer, int year, IReadOnlyCollection<EmployeePayProfile> paid)
    {
        ArgumentNullException.ThrowIfNull(paid);

        var filesForm944 = employer?.GetUnitedStatesSettings().Form944Years.Contains(year) == true;

        // One of the two for the employees that aren't farm workers, as the employer's settings say.
        if ((filesForm944 && string.Equals(Name, UnitedStatesTaxForms.Form941, StringComparison.OrdinalIgnoreCase))
            || (!filesForm944 && string.Equals(Name, UnitedStatesTaxForms.Form944, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        return Form.GetPayrollSettings().Workers switch
        {
            PayrollTaxFormWorkers.Employees => paid.Any(profile => profile.WorkerType != PayWorkerType.Contractor),
            PayrollTaxFormWorkers.Contractors => paid.Any(profile => profile.WorkerType == PayWorkerType.Contractor),
            PayrollTaxFormWorkers.NonfarmEmployees => paid.Any(profile => profile.WorkerType != PayWorkerType.Contractor && !profile.FarmWorker),
            PayrollTaxFormWorkers.FarmEmployees => paid.Any(profile => profile.WorkerType != PayWorkerType.Contractor && profile.FarmWorker),
            _ => true,
        };
    }

    /// <inheritdoc />
    public async Task PrepareAsync(PayrollFilingContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var formulas = TaxFormFormulas.Compile(Form, _functions.For(Form.Source), S, out var errors)
            ?? throw new InvalidOperationException(S["The formulas of {0} don't work: {1}", Form.Name, string.Join(" ", errors.Select(error => error.Message))]);
        var rules = context.Services.GetService<IIncomeTaxRuleManager>() is { } manager
            ? (await manager.ListAsync(cancellationToken)).Where(rule => rule.AppliesOn(context.To)).ToList()
            : [];

        Prepare(formulas, context, rules);

        foreach (var value in context.Filing.OldValues)
        {
            context.Filing.Notes.Add(S["{0} is {1}, the figure of {2}: the form has none for {3}. Check whether the agency has set a new one and add it to the form's yearly values before filing.", value.Name, value.Amount.ToString(CultureInfo.CurrentCulture), value.Year, context.Filing.Year]);
        }
    }

    /// <summary>
    /// Prepares a filing from compiled formulas.
    /// </summary>
    /// <param name="formulas">The form's compiled formulas.</param>
    /// <param name="context">The filing context.</param>
    /// <param name="rules">The income tax rules that apply on the period's last day.</param>
    public static void Prepare(TaxFormFormulas formulas, PayrollFilingContext context, IReadOnlyList<IncomeTaxRule> rules)
    {
        ArgumentNullException.ThrowIfNull(formulas);
        ArgumentNullException.ThrowIfNull(context);

        var form = formulas.Form;
        var settings = form.GetPayrollSettings();
        var reported = Reported(form, context);
        var later = Reported(form, context, context.LaterStatements);
        var filingData = Data(context, rules, reported, later);
        var recipients = new List<TaxFormRecipientInput>();

        foreach (var person in reported
            .GroupBy(statement => statement.ProfileId ?? statement.StaffMemberId, StringComparer.Ordinal)
            .OrderBy(group => group.Last().Snapshot?.EmployeeName, StringComparer.CurrentCultureIgnoreCase))
        {
            var all = person.ToList();
            var latest = all.Where(statement => statement.VoidOf is null).OrderBy(statement => statement.PayDate).LastOrDefault() ?? all[^1];
            var profile = latest.ProfileId is not null && context.Profiles.TryGetValue(latest.ProfileId, out var found) ? found : null;
            IReadOnlyList<(string Jurisdiction, IReadOnlyList<PayStatement> Statements)> parts = form.StatementPerJurisdiction
                ? PayrollFilingSums.ByJurisdictionUnder(all, form.Jurisdiction)
                : [(null, all)];

            foreach (var (jurisdiction, statements) in parts)
            {
                recipients.Add(new TaxFormRecipientInput
                {
                    Data = filingData with { Statements = statements, LaterStatements = [.. later.Where(statement => string.Equals(statement.ProfileId ?? statement.StaffMemberId, person.Key, StringComparison.Ordinal))], Profile = profile },
                    Tag = new Recipient(person.Key, latest, profile, jurisdiction, statements),
                });
            }
        }

        var result = TaxFormEvaluator.Evaluate(new TaxFormEvaluation
        {
            Formulas = formulas,
            Context = new TaxFormFormulaContext
            {
                Form = form,
                Year = context.Filing.Year,
                Quarter = context.Filing.Quarter,
                From = context.From,
                To = context.To,
                Services = context.Services,
            },
            Recipients = recipients,
            FilingData = filingData,
            CorrectedAmount = (field, recipient) => context.Filing.Corrections.FirstOrDefault(correction => IsFor(correction, field.Number, recipient?.Tag as Recipient))?.Amount,
            ReportedAmount = (field, data) => PayrollFilingSums.ReportedTo(((PayrollTaxFormData)data).Statements, context.Codes, form.PayCodeFieldPrefix() + field.Number),
        });

        // A failed check is noted before what the people's statements noted.
        foreach (var note in result.FailedChecks)
        {
            context.Filing.Notes.Add(note);
        }

        // A line can be worked out from one below it, so the results come in another order than the form's.
        var order = form.Fields.Select((field, index) => (field.Number, index)).Where(field => !string.IsNullOrEmpty(field.Number)).DistinctBy(field => field.Number, StringComparer.Ordinal).ToDictionary(field => field.Number, field => field.index, StringComparer.Ordinal);
        var noted = new HashSet<string>(StringComparer.Ordinal);

        foreach (var reportedRecipient in result.Recipients)
        {
            var recipient = (Recipient)reportedRecipient.Input.Tag;

            if (recipient.Profile?.TaxId is null && !string.IsNullOrWhiteSpace(form.MissingTaxIdNote) && noted.Add(recipient.Key ?? string.Empty))
            {
                context.Filing.Notes.Add(string.Format(CultureInfo.CurrentCulture, form.MissingTaxIdNote, recipient.Latest.Snapshot?.EmployeeName));
            }

            foreach (var check in reportedRecipient.FailedChecks)
            {
                context.Filing.Notes.Add(string.Format(CultureInfo.CurrentCulture, check.Note ?? "{0}", recipient.Latest.Snapshot?.EmployeeName));
            }

            if (form.HasRecipientStatements)
            {
                context.Filing.People.Add(new PayrollFilingPerson
                {
                    StaffMemberId = recipient.Latest.StaffMemberId,
                    ProfileId = recipient.Latest.ProfileId,
                    Name = string.IsNullOrEmpty(recipient.Profile?.LegalName) ? recipient.Latest.Snapshot?.EmployeeName : recipient.Profile.LegalName,
                    Address = [.. recipient.Latest.Snapshot?.EmployeeAddress ?? []],
                    TaxIdHint = recipient.Profile?.TaxId?.Hint,
                    TaxIdHash = recipient.Profile?.TaxIdHash,
                    Jurisdiction = recipient.Jurisdiction,
                    Boxes = new Dictionary<string, decimal>(reportedRecipient.Fields.OrderBy(field => order.GetValueOrDefault(field.Key, int.MaxValue)), StringComparer.Ordinal),
                    Codes = new Dictionary<string, string>(reportedRecipient.Texts, StringComparer.Ordinal),
                    ToCheck = [.. reportedRecipient.FailedChecks.Select(check => check.Field).Where(field => !string.IsNullOrEmpty(field)).Distinct(StringComparer.Ordinal)],
                    JurisdictionAmounts = !settings.ListJurisdictionAmounts
                        ? []
                        : settings.Workers == PayrollTaxFormWorkers.Contractors
                            ? [.. ContractorJurisdictionAmounts.List(form.Jurisdiction, recipient.Statements, recipient.Profile, context)]
                            : [.. PayrollFilingSums.JurisdictionAmounts(recipient.Statements, context.Employer)],
                });
            }
        }

        foreach (var (number, value) in result.Fields.OrderBy(field => order.GetValueOrDefault(field.Key, int.MaxValue)))
        {
            context.Filing.Boxes[number] = value;
        }

        foreach (var value in TaxFormFormulaContext.OldValues(form, context.Filing.Year))
        {
            context.Filing.OldValues.Add(new PayrollFilingOldValue(value.Name, value.Year, value.Amount));
        }
    }

    /// <summary>
    /// Works out a person's fields from their statements, as a filing would, whoever the form reports.
    /// </summary>
    /// <param name="formulas">The form's compiled formulas.</param>
    /// <param name="context">The formula context.</param>
    /// <param name="data">The person's statements and the period's pay codes, deposits, rules and employer.</param>
    /// <returns>Every recipient field, zero or not.</returns>
    public static IReadOnlyDictionary<string, decimal> PersonFields(TaxFormFormulas formulas, TaxFormFormulaContext context, PayrollTaxFormData data)
    {
        ArgumentNullException.ThrowIfNull(formulas);
        ArgumentNullException.ThrowIfNull(data);

        return TaxFormEvaluator.RecipientFields(formulas, context, data, (field, scope) => PayrollFilingSums.ReportedTo(((PayrollTaxFormData)scope).Statements, data.Codes, formulas.Form.PayCodeFieldPrefix() + field.Number));
    }

    /// <summary>
    /// Gets the statements a form reports: those of its workers, of people with a tax line of its people's jurisdiction.
    /// </summary>
    /// <param name="form">The form.</param>
    /// <param name="context">The filing context.</param>
    /// <returns>The statements, by pay date.</returns>
    public static IReadOnlyList<PayStatement> Reported(TaxForm form, PayrollFilingContext context)
    {
        ArgumentNullException.ThrowIfNull(form);
        ArgumentNullException.ThrowIfNull(context);

        return Reported(form, context, context.Statements);
    }

    private static List<PayStatement> Reported(TaxForm form, PayrollFilingContext context, IReadOnlyList<PayStatement> paid)
    {
        var settings = form.GetPayrollSettings();
        var statements = paid.Where(statement => settings.Workers switch
        {
            PayrollTaxFormWorkers.Employees => !IsContractor(context, statement),
            PayrollTaxFormWorkers.Contractors => IsContractor(context, statement),
            PayrollTaxFormWorkers.NonfarmEmployees => !IsContractor(context, statement) && !IsFarmWorker(context, statement),
            PayrollTaxFormWorkers.FarmEmployees => !IsContractor(context, statement) && IsFarmWorker(context, statement),
            _ => true,
        }).ToList();

        if (string.IsNullOrWhiteSpace(settings.PeopleJurisdiction))
        {
            return statements;
        }

        var jurisdiction = settings.PeopleJurisdiction.Trim();
        var people = statements
            .Where(statement => statement.Lines.Any(line => line.Type == PayLineType.Tax && line.Jurisdiction is { } candidate
                && (string.Equals(candidate, jurisdiction, StringComparison.OrdinalIgnoreCase) || candidate.StartsWith(jurisdiction + "-", StringComparison.OrdinalIgnoreCase))))
            .Select(statement => statement.ProfileId ?? statement.StaffMemberId)
            .ToHashSet(StringComparer.Ordinal);

        return [.. statements.Where(statement => people.Contains(statement.ProfileId ?? statement.StaffMemberId))];
    }

    private static PayrollTaxFormData Data(PayrollFilingContext context, IReadOnlyList<IncomeTaxRule> rules, IReadOnlyList<PayStatement> statements, IReadOnlyList<PayStatement> later)
        => new()
        {
            Statements = statements,
            LaterStatements = later,
            Codes = context.Codes,
            StateRules = context.StateRules,
            Deposits = context.Deposits,
            Rules = rules ?? [],
            Employer = context.Employer,
            To = context.To,
            Profiles = context.Profiles,
            WorkJurisdictions = context.WorkJurisdictions,
        };

    // Whether a typed amount is for a field of a person's statement or, with no person, of the filing.
    private static bool IsFor(PayrollFilingCorrection correction, string field, Recipient recipient)
        => string.Equals(correction.Box, field, StringComparison.Ordinal)
            && (recipient is null
                ? string.IsNullOrEmpty(correction.ProfileId)
                : !string.IsNullOrEmpty(correction.ProfileId)
                    && string.Equals(correction.ProfileId, recipient.Latest.ProfileId, StringComparison.Ordinal)
                    && string.Equals(correction.Jurisdiction ?? string.Empty, recipient.Jurisdiction ?? string.Empty, StringComparison.OrdinalIgnoreCase));

    private static bool IsFarmWorker(PayrollFilingContext context, PayStatement statement)
        => statement.ProfileId is not null && context.Profiles.TryGetValue(statement.ProfileId, out var profile) && profile.FarmWorker;

    private static bool IsContractor(PayrollFilingContext context, PayStatement statement)
        => statement.ProfileId is not null && context.Profiles.TryGetValue(statement.ProfileId, out var profile) && profile.WorkerType == PayWorkerType.Contractor;

    // A person's statement (or one of them, for a form with a statement per jurisdiction).
    private sealed record Recipient(string Key, PayStatement Latest, EmployeePayProfile Profile, string Jurisdiction, IReadOnlyList<PayStatement> Statements);
}
