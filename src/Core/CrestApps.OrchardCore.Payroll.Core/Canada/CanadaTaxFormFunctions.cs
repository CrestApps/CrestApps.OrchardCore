using CrestApps.OrchardCore.Payroll.Core.TaxForms;
using CrestApps.OrchardCore.Taxation.Core.TaxForms;
using OrchardCore.DataSources;
using OrchardCore.DataSources.Expressions;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

/// <summary>
/// The functions Canada Payroll Filings adds to the formulas of tax forms: DENTALCODE(), the employer's dental benefits
/// code (T4 box 45) from its Canada card, LEVY(), a figure of an employer levy, and LEVYDUE(), what the year owes of one.
/// </summary>
public sealed class CanadaTaxFormFunctions : ITaxFormFunctionProvider
{
    /// <inheritdoc />
    public string Source => PayrollConstants.TaxFormSource;

    /// <inheritdoc />
    public IEnumerable<ExpressionFunction> GetFunctions()
    {
        yield return new ExpressionFunction
        {
            Name = "DENTALCODE",
            Category = PayrollTaxFormFunctions.Category,
            Signature = "DENTALCODE()",
            Description = "The employer's dental benefits code (T4 box 45, 1 to 5) from its Canada card; nothing when it has none.",
            MinArguments = 0,
            MaxArguments = 0,
            ReturnType = _ => DataFieldType.Integer,
            Invoke = (_, expression) => TaxFormFormulaContext.DataOf<PayrollTaxFormData>(expression)?.Employer?.GetCanadaSettings().DentalBenefitsCode is { } code ? (long)code : null,
        };
        yield return new ExpressionFunction
        {
            Name = "PENSIONPLANNUMBER",
            Category = PayrollTaxFormFunctions.Category,
            Signature = "PENSIONPLANNUMBER()",
            Description = "The registration number of the employer's pension plan (T4 box 50) from its Canada card; nothing when it has none.",
            MinArguments = 0,
            MaxArguments = 0,
            ReturnType = _ => DataFieldType.Text,
            Invoke = (_, expression) => TaxFormFormulaContext.DataOf<PayrollTaxFormData>(expression)?.Employer?.GetCanadaSettings().PensionPlanNumber,
        };
        yield return Levy("LEVY", "LEVY(taxCode, field)", "A figure the employer entered on its Canada card for an employer levy, such as 'CA-ON-EHT', in the year of the period: 'Rate' (a percent), 'Exemption', 'EstimatedPayroll' or 'Credit'; nothing when it has none.", 2,
            (data, code, args) => CanadaLevies.For(data.Employer, code, data.To.Year) is { } levy ? Field(levy, TaxFormFunctions.Text(args[1])) : null);
        yield return Levy("LEVYDUE", "LEVYDUE(taxCode)", "What the payroll of the statements owes of an employer levy: the employer's rate on what is above its exemption, less its credit. Without figures on the Canada card, what the pays accrued.", 1,
            (data, code, _) => CanadaLevies.For(data.Employer, code, data.To.Year) is { } levy
                ? CanadaLevies.Due(levy, PayrollFilingSums.Taxable(data.Statements, [code]))
                : PayrollFilingSums.Tax(data.Statements, [code]));
    }

    private static decimal? Field(CanadaLevy levy, string field)
        => field?.ToUpperInvariant() switch
        {
            "RATE" => levy.Rate,
            "EXEMPTION" => levy.Exemption,
            "ESTIMATEDPAYROLL" => levy.EstimatedPayroll,
            "CREDIT" => levy.Credit,
            _ => null,
        };

    private static ExpressionFunction Levy(string name, string signature, string description, int arguments, Func<PayrollTaxFormData, string, object[], decimal?> invoke)
        => new()
        {
            Name = name,
            Category = PayrollTaxFormFunctions.Category,
            Signature = signature,
            Description = description,
            MinArguments = arguments,
            MaxArguments = arguments,
            ReturnType = _ => DataFieldType.Decimal,
            Invoke = (args, expression) => TaxFormFormulaContext.DataOf<PayrollTaxFormData>(expression) is { } data && TaxFormFunctions.Text(args[0]) is { Length: > 0 } code ? invoke(data, code, args) : null,
        };
}
