using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Taxation.Core.TaxForms;
using CrestApps.OrchardCore.Taxation.Models;
using OrchardCore.DataSources;
using OrchardCore.DataSources.Expressions;

namespace CrestApps.OrchardCore.Payroll.Core.TaxForms;

/// <summary>
/// What a formula of a payroll tax form reads: the pay statements of a person (a recipient field) or of every reported
/// person (a filing field), and the period's pay codes, deposits, income tax rules and employer.
/// </summary>
public sealed record PayrollTaxFormData
{
    /// <summary>Gets the statements.</summary>
    public required IReadOnlyList<PayStatement> Statements { get; init; }

    /// <summary>Gets the statements paid shortly after the period, for the counts of people who worked in it.</summary>
    public IReadOnlyList<PayStatement> LaterStatements { get; init; } = [];

    /// <summary>Gets the pay codes, by id.</summary>
    public required IReadOnlyDictionary<string, PayCode> Codes { get; init; }

    /// <summary>Gets the deposits of the period.</summary>
    public required IReadOnlyList<TaxDeposit> Deposits { get; init; }

    /// <summary>Gets the income tax rules that apply on the period's last day.</summary>
    public required IReadOnlyList<IncomeTaxRule> Rules { get; init; }

    /// <summary>Gets the employer.</summary>
    public required Employer Employer { get; init; }

    /// <summary>Gets the last day of the period.</summary>
    public required DateOnly To { get; init; }

    /// <summary>Gets the pay profiles of the people in the statements, by id.</summary>
    public IReadOnlyDictionary<string, EmployeePayProfile> Profiles { get; init; } = new Dictionary<string, EmployeePayProfile>(StringComparer.Ordinal);

    /// <summary>Gets the jurisdictions of the people's work sites, by pay profile.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> WorkJurisdictions { get; init; } = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);

    /// <summary>Gets the pay that states count differently.</summary>
    public IReadOnlyList<PayCodeStateRule> StateRules { get; init; } = [];

    /// <summary>
    /// Gets the pay profile of the person the statements are of, for a recipient field; <see langword="null"/> for a
    /// filing field or a person whose profile is gone.
    /// </summary>
    public EmployeePayProfile Profile { get; init; }
}

/// <summary>
/// The functions Payroll's tax forms call to read pay statements, on top of every tax form's (VALUE, TOTAL, RECIPIENTS,
/// ISACCOUNT...) and the formula language's own.
/// </summary>
public sealed class PayrollTaxFormFunctions : ITaxFormFunctionProvider
{
    /// <summary>The category the functions are listed under.</summary>
    public const string Category = "Payroll";

    /// <inheritdoc />
    public string Source => PayrollConstants.TaxFormSource;

    /// <inheritdoc />
    public IEnumerable<ExpressionFunction> GetFunctions()
    {
        yield return Number("WAGES", "WAGES(category)", "The wages of a tax category, such as 'IncomeTax', 'SocialInsurance' or 'Unemployment', from the pay code lines: pre-tax deductions taken off as each pay code's tax treatment says, a voided statement taken off.", 1, 1,
            (args, data) => PayrollFilingSums.Wages(data.Statements, data.Codes, TaxFormFunctions.Text(args[0]), data.StateRules));
        yield return Number("PAYBEFOREDEDUCTIONS", "PAYBEFOREDEDUCTIONS(category)", "The pay a tax category taxes, such as 'IncomeTax' or 'IncomeTax@CA-QC', before any deduction: what WAGES adds up without the pre-tax deductions it takes off.", 1, 1,
            (args, data) => PayrollFilingSums.PayBeforeDeductions(data.Statements, data.Codes, TaxFormFunctions.Text(args[0]), data.StateRules));
        yield return Number("TAX", "TAX(taxCode, ...)", "The amount of the taxes with these codes; * matches any characters, such as 'CA-*-PIT'.", 1, 50,
            (args, data) => PayrollFilingSums.Tax(data.Statements, Texts(args)));
        yield return Number("TAXABLE", "TAXABLE(taxCode, ...)", "The wages the taxes with these codes were worked out on; * matches any characters.", 1, 50,
            (args, data) => PayrollFilingSums.Taxable(data.Statements, Texts(args)));
        yield return Number("SUBJECT", "SUBJECT(taxCode, ...)", "The wages the taxes with these codes apply to, those above a wage base included; * matches any characters.", 1, 50,
            (args, data) => PayrollFilingSums.Subject(data.Statements, Texts(args)));
        yield return OfMonth("MONTHTAX", "MONTHTAX(month, taxCode, ...)", "The amount of the taxes with these codes on what was paid in a month of the filing's period: 1 is its first month.",
            (statements, codes) => PayrollFilingSums.Tax(statements, codes));
        yield return OfMonth("MONTHTAXABLE", "MONTHTAXABLE(month, taxCode, ...)", "The wages the taxes with these codes were worked out on, of what was paid in a month of the filing's period: 1 is its first month.",
            (statements, codes) => PayrollFilingSums.Taxable(statements, codes));
        yield return Number("PEOPLE", "PEOPLE(taxCode, ...)", "The number of people with a line of a tax with one of these codes.", 1, 50,
            (args, data) => PayrollFilingSums.WithoutVoided(PayrollFilingSums.WithTax(data.Statements, Texts(args))).Select(statement => statement.StaffMemberId).Distinct(StringComparer.Ordinal).Count());
        yield return Number("PEOPLEWITHHELD", "PEOPLEWITHHELD(taxCode, ...)", "The number of people with an amount of a tax with one of these codes: someone whose tax came to nothing isn't counted, unlike with PEOPLE.", 1, 50,
            (args, data) => PayrollFilingSums.WithoutVoided(data.Statements).GroupBy(statement => statement.StaffMemberId, StringComparer.Ordinal).Count(person => PayrollFilingSums.Tax(person, Texts(args)) > 0));
        yield return Number("WORKERS", "WORKERS(month, taxCode, ...)", "The number of people paid for the pay period that includes the 12th of a month of the filing's period (1 is its first), also when it was paid after the filing's period, with a line of a tax with one of these codes.", 2, 50,
            (args, data, context) => Month(args[0], context) is { } month
                ? PayrollFilingSums.Headcount(PayrollFilingSums.WithTax(Worked(data), Texts(args[1..])), month, 12)
                : 0);
        yield return Number("HOURS", "HOURS(taxCode, ...)", "The hours paid on the statements with a line of a tax with one of these codes, each hour once.", 1, 50,
            (args, data) => PayrollFilingSums.Hours(PayrollFilingSums.WithTax(data.Statements, Texts(args)), data.Codes) ?? 0);
        yield return Number("HOURSWORKED", "HOURSWORKED(taxCode, ...)", "The hours worked, without paid leave, on the statements with a line of a tax with one of these codes, each hour once.", 1, 50,
            (args, data) => PayrollFilingSums.HoursWorked(PayrollFilingSums.WithTax(data.Statements, Texts(args)), data.Codes));
        yield return Boolean("HASTAX", "HASTAX(taxCode, ...)", "True when the statements have a line of a tax with one of these codes.", 1, 50,
            (args, data) => PayrollFilingSums.HasTax(data.Statements, Texts(args)));
        yield return Number("PAYKIND", "PAYKIND(kind, ...)", "The earnings and imputed income of pay codes of these kinds, such as 'Tips'.", 1, 50,
            (args, data) => PayrollFilingSums.OfKind(data.Statements, data.Codes, Texts(args)));
        yield return Number("PAYKINDTAXED", "PAYKINDTAXED(kind, taxCode)", "The pay of a kind that a tax was worked out on, such as PAYKINDTAXED('Tips', 'US-SS-EE'): each statement's pay of that kind, up to its taxable wages of the tax, so the quarters add up to the year.", 2, 2,
            (args, data) => data.Statements.Sum(statement => Within(PayrollFilingSums.OfKind([statement], data.Codes, TaxFormFunctions.Text(args[0])), PayrollFilingSums.Taxable([statement], TaxFormFunctions.Text(args[1])))));
        yield return Number("PAYCODEFIELD", "PAYCODEFIELD(name)", "The amounts of the pay codes that report to a tax form field, such as 'W2:12D'.", 1, 1,
            (args, data) => PayrollFilingSums.ReportedTo(data.Statements, data.Codes, TaxFormFunctions.Text(args[0])));
        yield return Number("REGIONWAGES", "REGIONWAGES()", "The wages of the employee's income taxes of the regions below the country, such as the states (a W-3's box 16).", 0, 0,
            (_, data) => PayrollFilingSums.BelowCountry(data.Statements, local: false, tax: false));
        yield return Number("REGIONTAX", "REGIONTAX()", "The employee's income taxes of the regions below the country, such as the states (a W-3's box 17).", 0, 0,
            (_, data) => PayrollFilingSums.BelowCountry(data.Statements, local: false, tax: true));
        yield return Number("LOCALWAGES", "LOCALWAGES()", "The wages of the employee's local income taxes, such as a county's or a city's (a W-3's box 18).", 0, 0,
            (_, data) => PayrollFilingSums.BelowCountry(data.Statements, local: true, tax: false));
        yield return Number("LOCALTAX", "LOCALTAX()", "The employee's local income taxes, such as a county's or a city's (a W-3's box 19).", 0, 0,
            (_, data) => PayrollFilingSums.BelowCountry(data.Statements, local: true, tax: true));
        yield return Number("GROSS", "GROSS()", "The gross pay of the statements.", 0, 0,
            (_, data) => data.Statements.Sum(statement => statement.Gross));
        yield return Number("PAYMENTS", "PAYMENTS(category)", "All that was paid to or for the people, taxed or not: gross pay, imputed income (such as cash tips and fringe benefits) and employer contributions (such as to a retirement plan), with the reimbursements and memo lines that are wages of a tax category, such as 'Unemployment'.", 1, 1,
            (args, data) => PayrollFilingSums.Payments(data.Statements, data.Codes, TaxFormFunctions.Text(args[0])));
        yield return Number("HEADCOUNT", "HEADCOUNT(day, [month])", "The number of people paid for a pay period that includes that day of the last month of the period, or of the month given, such as 12, also when it was paid after the period.", 1, 2,
            (args, data) => PayrollFilingSums.Headcount(
                Worked(data),
                args.Length > 1 && TaxFormFunctions.Decimal(args[1]) is { } month ? new DateOnly(data.To.Year, Math.Clamp((int)month, 1, 12), 1) : data.To,
                (int)(TaxFormFunctions.Decimal(args[0]) ?? 12)));
        yield return Number("DEPOSITS", "DEPOSITS(jurisdiction, [group])", "The deposits of the period to a jurisdiction, of a group of taxes ('Withholding', 'FarmWithholding', 'Unemployment', 'NonPayrollWithholding') or of all.", 1, 2,
            (args, data) => PayrollFilingSums.Deposited(data.Deposits, TaxFormFunctions.Text(args[0]), args.Length > 1 ? TaxFormFunctions.Text(args[1]) : null));
        yield return Number("MONTHDEPOSITS", "MONTHDEPOSITS(month, jurisdiction, [group])", "The deposits to a jurisdiction for what was paid in a month of the filing's period: 1 is its first month.", 2, 3,
            (args, data, context) => Month(args[0], context) is { } month
                ? PayrollFilingSums.Deposited(data.Deposits.Where(deposit => deposit.PeriodEnd.Year == month.Year && deposit.PeriodEnd.Month == month.Month), TaxFormFunctions.Text(args[1]), args.Length > 2 ? TaxFormFunctions.Text(args[2]) : null)
                : 0);
        yield return new ExpressionFunction
        {
            Name = "RULE",
            Category = Category,
            Signature = "RULE(taxCode, field)",
            Description = "A figure of the income tax rule with this code that applies on the period's last day: 'Rate', 'WageBase', 'WageThreshold', 'YearlyMaximum', 'YearlyExemption', 'FixedAmount', 'HourlyAmount', 'QuarterlyAmount' or one of its parameters; nothing when there is none.",
            MinArguments = 2,
            MaxArguments = 2,
            ReturnType = _ => DataFieldType.Decimal,
            Invoke = (args, expression) => TaxFormFormulaContext.DataOf<PayrollTaxFormData>(expression) is { } data
                ? RuleField(data.Rules.FirstOrDefault(rule => string.Equals(rule.TaxCode, TaxFormFunctions.Text(args[0]), StringComparison.OrdinalIgnoreCase)), TaxFormFunctions.Text(args[1]))
                : null,
        };
        yield return new ExpressionFunction
        {
            Name = "RATE",
            Category = Category,
            Signature = "RATE(taxCode)",
            Description = "The rate of a tax on the period's last day, as a percent: the one the agency gave the employer, or else the tax rule's; nothing when there is none.",
            MinArguments = 1,
            MaxArguments = 1,
            ReturnType = _ => DataFieldType.Decimal,
            Invoke = (args, expression) => TaxFormFormulaContext.DataOf<PayrollTaxFormData>(expression) is { } data ? EmployerRate(data, TaxFormFunctions.Text(args[0])) : null,
        };
        yield return new ExpressionFunction
        {
            Name = "ACCOUNT",
            Category = Category,
            Signature = "ACCOUNT(jurisdiction)",
            Description = "The account number of the employer's registration in a jurisdiction, such as ACCOUNT('CA').",
            MinArguments = 1,
            MaxArguments = 1,
            ReturnType = _ => DataFieldType.Text,
            Invoke = (args, expression) => TaxFormFormulaContext.DataOf<PayrollTaxFormData>(expression)?.Employer?.Registrations
                .FirstOrDefault(registration => string.Equals(registration.Jurisdiction, TaxFormFunctions.Text(args[0]), StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(registration.AccountId))?.AccountId?.Trim(),
        };
    }

    // The part of a person's pay that is in their taxable wages. A reversal takes back what was in them.
    private static decimal Within(decimal pay, decimal taxable)
        => pay >= 0 ? Math.Clamp(taxable, 0, pay)
            : taxable < 0 ? Math.Max(pay, taxable)
            : taxable > 0 ? pay
            : 0;

    private static decimal? EmployerRate(PayrollTaxFormData data, string taxCode)
        => data.Employer?.TaxValues?.FirstOrDefault(value => string.Equals(value.TaxCode, taxCode, StringComparison.OrdinalIgnoreCase))?.RateOn(data.To)
            ?? data.Rules.FirstOrDefault(rule => string.Equals(rule.TaxCode, taxCode, StringComparison.OrdinalIgnoreCase))?.Rate;

    // A month of the filing's period, 1 being its first, or null when the period has no such month.
    private static DateOnly? Month(object value, TaxFormFormulaContext context)
        => context is not null && TaxFormFunctions.Decimal(value) is >= 1 and { } number && context.From.AddMonths((int)number - 1) is var month && month <= context.To ? month : null;

    // What was paid in the period or shortly after it: someone's pay period can end in a month and be paid in the next.
    private static IReadOnlyList<PayStatement> Worked(PayrollTaxFormData data)
        => PayrollFilingSums.WithoutVoided(data.Statements.Concat(data.LaterStatements));

    private static string[] Texts(object[] args)
        => [.. args.Select(TaxFormFunctions.Text).Where(text => !string.IsNullOrEmpty(text))];

    private static decimal? RuleField(IncomeTaxRule rule, string field)
        => rule is null ? null : field?.ToUpperInvariant() switch
        {
            "RATE" => rule.Rate,
            "WAGEBASE" => rule.WageBase,
            "WAGETHRESHOLD" => rule.WageThreshold,
            "YEARLYMAXIMUM" => rule.YearlyMaximum,
            "YEARLYEXEMPTION" => rule.YearlyExemption,
            "FIXEDAMOUNT" => rule.FixedAmount,
            "HOURLYAMOUNT" => rule.HourlyAmount,
            "QUARTERLYAMOUNT" => rule.QuarterlyAmount,
            _ => rule.Parameters.FirstOrDefault(parameter => string.Equals(parameter.Key, field, StringComparison.OrdinalIgnoreCase)) is { Key: not null } parameter ? parameter.Value : null,
        };

    private static ExpressionFunction Number(string name, string signature, string description, int min, int max, Func<object[], PayrollTaxFormData, decimal> invoke)
        => new()
        {
            Name = name,
            Category = Category,
            Signature = signature,
            Description = description,
            MinArguments = min,
            MaxArguments = max,
            ReturnType = _ => DataFieldType.Decimal,
            Invoke = (args, expression) => TaxFormFormulaContext.DataOf<PayrollTaxFormData>(expression) is { } data ? invoke(args, data) : null,
        };

    private static ExpressionFunction Number(string name, string signature, string description, int min, int max, Func<object[], PayrollTaxFormData, TaxFormFormulaContext, decimal> invoke)
        => new()
        {
            Name = name,
            Category = Category,
            Signature = signature,
            Description = description,
            MinArguments = min,
            MaxArguments = max,
            ReturnType = _ => DataFieldType.Decimal,
            Invoke = (args, expression) => TaxFormFormulaContext.DataOf<PayrollTaxFormData>(expression) is { } data ? invoke(args, data, TaxFormFormulaContext.Current(expression)) : null,
        };

    private static ExpressionFunction OfMonth(string name, string signature, string description, Func<IEnumerable<PayStatement>, string[], decimal> sum)
        => Number(name, signature, description, 2, 50, (args, data, context) => Month(args[0], context) is { } month ? sum(PayrollFilingSums.PaidIn(data.Statements, month), Texts(args[1..])) : 0);

    private static ExpressionFunction Boolean(string name, string signature, string description, int min, int max, Func<object[], PayrollTaxFormData, bool> invoke)
        => new()
        {
            Name = name,
            Category = Category,
            Signature = signature,
            Description = description,
            MinArguments = min,
            MaxArguments = max,
            ReturnType = _ => DataFieldType.Boolean,
            Invoke = (args, expression) => TaxFormFormulaContext.DataOf<PayrollTaxFormData>(expression) is { } data ? invoke(args, data) : null,
        };
}
