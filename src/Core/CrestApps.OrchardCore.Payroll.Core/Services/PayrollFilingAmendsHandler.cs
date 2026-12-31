using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Payroll.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Checks that an amendment, such as one a recipe adds, corrects a filing of the same employer, form and period: a
/// correction lists the people of the filing it amends.
/// </summary>
public sealed class PayrollFilingAmendsHandler : CatalogEntryHandlerBase<PayrollFiling>
{
    private readonly PayrollFilingStore _store;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PayrollFilingAmendsHandler"/> class.
    /// </summary>
    /// <param name="store">The filings.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public PayrollFilingAmendsHandler(PayrollFilingStore store, IStringLocalizer<PayrollFilingAmendsHandler> stringLocalizer)
    {
        _store = store;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override async Task ValidatingAsync(ValidatingContext<PayrollFiling> context, CancellationToken cancellationToken = default)
    {
        var filing = context.Model;

        if (!string.IsNullOrEmpty(filing.AmendsId)
            && await _store.FindByIdAsync(filing.AmendsId, cancellationToken) is { } amended
            && (amended.EmployerId != filing.EmployerId || amended.Year != filing.Year || amended.Quarter != filing.Quarter || !string.Equals(amended.Form, filing.Form, StringComparison.OrdinalIgnoreCase)))
        {
            context.Result.Fail(new ValidationResult(S["A filing amends one of the same employer, form and period."], [nameof(PayrollFiling.AmendsId)]));
        }
    }
}
