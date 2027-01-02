using CrestApps.OrchardCore.Payroll.Core.Calculation;
using CrestApps.OrchardCore.Payroll.Core.TaxForms;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Staff.Models;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// Records the federal overtime premium of each overtime line, for Form W-2's box 12 code TT, when the employer is
/// registered in the United States.
/// </summary>
public sealed class QualifiedOvertimePayCalculationStep : IPayCalculationStep
{
    /// <inheritdoc />
    public int Order => PayCalculationOrder.QualifiedOvertime;

    /// <inheritdoc />
    public Task ExecuteAsync(PayCalculationContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        QualifiedOvertime.Record(context);

        return Task.CompletedTask;
    }
}
