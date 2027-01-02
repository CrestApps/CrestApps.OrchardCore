using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Taxation.Core.TaxForms;
using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// Works out the lines of Form 941-X from a filed Form 941 and the amended one.
/// </summary>
public static class Form941XLines
{
    /// <summary>
    /// Lists the lines with a correction.
    /// </summary>
    /// <param name="form">Form 941, which has the rates of each year.</param>
    /// <param name="filed">The filing being corrected.</param>
    /// <param name="amended">The amended filing, with the correct amounts.</param>
    /// <returns>The lines, in the form's order; none when nothing differs.</returns>
    public static IReadOnlyList<Form941XLine> List(TaxForm form, PayrollFiling filed, PayrollFiling amended)
    {
        ArgumentNullException.ThrowIfNull(form);
        ArgumentNullException.ThrowIfNull(filed);
        ArgumentNullException.ThrowIfNull(amended);

        decimal Rate(string name)
            => TaxFormFormulaContext.ValueFor(form, name, amended.Year) ?? 0;

        // Each line of Form 941-X, the line of Form 941 it corrects and what its difference is multiplied by.
        (string Line, string Of, decimal? Rate)[] lines =
        [
            ("6", "2", null),
            ("7", "3", 1),
            ("8", "5a", Rate("SocialSecurityRate")),
            ("11", "5b", Rate("SocialSecurityRate")),
            ("12", "5c", Rate("MedicareRate")),
            ("13", "5d", Rate("AdditionalMedicareRate")),
            ("15", "7", 1),
        ];

        return
        [
            .. lines
                .Select(line => (line.Line, line.Of, line.Rate, Now: amended.Boxes.GetValueOrDefault(line.Of), Before: filed.Boxes.GetValueOrDefault(line.Of)))
                .Where(line => line.Now != line.Before)
                .Select(line => new Form941XLine(
                    line.Line,
                    line.Of,
                    line.Now,
                    line.Before,
                    line.Rate is { } rate ? Math.Round((line.Now - line.Before) * rate, 2, MidpointRounding.AwayFromZero) : null)),
        ];
    }
}
