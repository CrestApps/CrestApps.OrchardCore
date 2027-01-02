using CrestApps.OrchardCore.Payroll.Core.TaxForms;
using CrestApps.OrchardCore.Taxation.Core.TaxForms;
using OrchardCore.DataSources;
using OrchardCore.DataSources.Expressions;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// The functions the United States tax forms call on top of Payroll's: the occupation codes of a person's tips, the
/// overtime premium federal law requires, and the federal unemployment wages by quarter and state.
/// </summary>
public sealed class UnitedStatesTaxFormFunctions : ITaxFormFunctionProvider
{
    /// <summary>The category the functions are listed under.</summary>
    public const string Category = "United States";

    /// <inheritdoc />
    public string Source => PayrollConstants.TaxFormSource;

    /// <inheritdoc />
    public IEnumerable<ExpressionFunction> GetFunctions()
    {
        yield return new ExpressionFunction
        {
            Name = "TIPPEDOCCUPATIONS",
            Category = Category,
            Signature = "TIPPEDOCCUPATIONS()",
            Description = "The occupation codes of the person's tips from their pay profile, such as 102, or 102, 101; an empty text when it has none.",
            MinArguments = 0,
            MaxArguments = 0,
            ReturnType = _ => DataFieldType.Text,
            Invoke = (_, expression) => TaxFormFormulaContext.DataOf<PayrollTaxFormData>(expression) is { } data
                ? string.Join(", ", (data.Profile?.TippedOccupationCodes ?? []).Where(TippedOccupationCodes.IsCode).Take(TippedOccupationCodes.Maximum))
                : null,
        };
        yield return new ExpressionFunction
        {
            Name = "QUALIFIEDOVERTIME",
            Category = Category,
            Signature = "QUALIFIEDOVERTIME()",
            Description = "The part of the person's overtime pay that federal law requires above the regular rate: the part and the hours a week of the federal income tax rule, such as half the regular rate for each hour over 40.",
            MinArguments = 0,
            MaxArguments = 0,
            ReturnType = _ => DataFieldType.Decimal,
            Invoke = (_, expression) => TaxFormFormulaContext.DataOf<PayrollTaxFormData>(expression) is { } data
                ? QualifiedOvertime.Of(data.Statements, data.Codes, data.Profile, QualifiedOvertime.RuleOn(data.Rules, data.To))
                : null,
        };
        yield return new ExpressionFunction
        {
            Name = "OVERTIMERECORDED",
            Category = Category,
            Signature = "OVERTIMERECORDED()",
            Description = "True when the federal part of every overtime line was recorded when it was paid, so none of QUALIFIEDOVERTIME() was worked out afterwards.",
            MinArguments = 0,
            MaxArguments = 0,
            ReturnType = _ => DataFieldType.Boolean,
            Invoke = (_, expression) => TaxFormFormulaContext.DataOf<PayrollTaxFormData>(expression) is { } data
                ? QualifiedOvertime.IsRecorded(data.Statements, data.Codes, data.Profile)
                : null,
        };
        yield return new ExpressionFunction
        {
            Name = "OVERTIMERULE",
            Category = Category,
            Signature = "OVERTIMERULE()",
            Description = "True when a federal income tax rule in effect at the end of the filing's period says which overtime is qualified, so QUALIFIEDOVERTIME() can work out what was not recorded.",
            MinArguments = 0,
            MaxArguments = 0,
            ReturnType = _ => DataFieldType.Boolean,
            Invoke = (_, expression) => TaxFormFormulaContext.DataOf<PayrollTaxFormData>(expression) is { } data
                ? QualifiedOvertime.RuleOn(data.Rules, data.To) is not null
                : null,
        };
        yield return new ExpressionFunction
        {
            Name = "FUTAWAGES",
            Category = Category,
            Signature = "FUTAWAGES(quarter)",
            Description = "The federal unemployment wages of a quarter, 1 to 4: each person's wages up to the wage base, in the order they were paid.",
            MinArguments = 1,
            MaxArguments = 1,
            ReturnType = _ => DataFieldType.Decimal,
            Invoke = (args, expression) => Futa(expression)?.Quarter((int)(TaxFormFunctions.Decimal(args[0]) ?? 0)),
        };
        yield return new ExpressionFunction
        {
            Name = "CREDITREDUCTION",
            Category = Category,
            Signature = "CREDITREDUCTION()",
            Description = "The credit reduction of Form 940's Schedule A: the federal unemployment wages of each state times the state's yearly value for the filing's year, such as CreditReduction.CA.",
            MinArguments = 0,
            MaxArguments = 0,
            ReturnType = _ => DataFieldType.Decimal,
            Invoke = (_, expression) => Futa(expression)?.Reductions(FutaWages.RatesFor(TaxFormFormulaContext.Current(expression).Form, TaxFormFormulaContext.Current(expression).Year)).Sum(reduction => reduction.Amount),
        };
        yield return new ExpressionFunction
        {
            Name = "CREDITREDUCTIONRATES",
            Category = Category,
            Signature = "CREDITREDUCTIONRATES()",
            Description = "True when the form has a yearly value named CreditReduction and a state, such as CreditReduction.CA, for the filing's own year.",
            MinArguments = 0,
            MaxArguments = 0,
            ReturnType = _ => DataFieldType.Boolean,
            Invoke = (_, expression) => TaxFormFormulaContext.Current(expression) is { } context ? FutaWages.RatesFor(context.Form, context.Year).Count > 0 : null,
        };
        yield return new ExpressionFunction
        {
            Name = "STATEGUESSED",
            Category = Category,
            Signature = "STATEGUESSED()",
            Description = "True when a pay statement with federal unemployment wages has no state unemployment tax, so its state is that of the person's work site.",
            MinArguments = 0,
            MaxArguments = 0,
            ReturnType = _ => DataFieldType.Boolean,
            Invoke = (_, expression) => Futa(expression) is { } futa ? futa.Guessed.Count > 0 : null,
        };
        yield return new ExpressionFunction
        {
            Name = "FILES944",
            Category = Category,
            Signature = "FILES944()",
            Description = "True when the employer files Form 944 for the filing's year, in place of Form 941 each quarter, as its United States settings say.",
            MinArguments = 0,
            MaxArguments = 0,
            ReturnType = _ => DataFieldType.Boolean,
            Invoke = (_, expression) => TaxFormFormulaContext.Current(expression) is { } context
                && TaxFormFormulaContext.DataOf<PayrollTaxFormData>(expression)?.Employer?.GetUnitedStatesSettings().Form944Years.Contains(context.Year) == true,
        };
    }

    private static FutaWages Futa(ExpressionContext expression)
        => TaxFormFormulaContext.DataOf<PayrollTaxFormData>(expression) is { } data && TaxFormFormulaContext.Current(expression) is { } context
            ? FutaWages.Of(data.Statements, data.Codes, data.WorkJurisdictions, FutaWages.WageBase(context.Form, context.Year, data.Rules))
            : null;
}
