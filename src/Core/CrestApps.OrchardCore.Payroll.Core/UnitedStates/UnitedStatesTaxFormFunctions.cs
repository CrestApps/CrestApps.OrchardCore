using CrestApps.OrchardCore.Payroll.Core.TaxForms;
using CrestApps.OrchardCore.Taxation.Core.TaxForms;
using OrchardCore.DataSources;
using OrchardCore.DataSources.Expressions;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// The functions the United States tax forms call on top of Payroll's: the occupation codes of a person's tips and
/// the overtime premium federal law requires.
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
                ? string.Join(", ", (data.Profile?.TippedOccupationCodes ?? []).Where(UnitedStatesTippedOccupations.IsCode).Take(UnitedStatesTippedOccupations.MaximumCodes))
                : null,
        };
        yield return new ExpressionFunction
        {
            Name = "QUALIFIEDOVERTIME",
            Category = Category,
            Signature = "QUALIFIEDOVERTIME()",
            Description = "The part of the person's overtime pay that federal law requires above the regular rate: half the regular rate for each hour over 40 in a week.",
            MinArguments = 0,
            MaxArguments = 0,
            ReturnType = _ => DataFieldType.Decimal,
            Invoke = (_, expression) => TaxFormFormulaContext.DataOf<PayrollTaxFormData>(expression) is { } data
                ? QualifiedOvertime.Of(data.Statements, data.Codes, data.Profile)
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
    }
}
