using CrestApps.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Gives the income tax withheld from pay to a state's combined return, such as Michigan's sales, use and withholding
/// return. Only an employer whose registration names the return's registration
/// (<see cref="EmployerTaxRegistration.CombinedReturnRegistrationId"/>) adds a line, and one per jurisdiction, so the
/// withholding is on one return and once. It adds nothing about sales.
/// </summary>
public sealed class PayrollTaxReturnDataProvider : ITaxReturnDataProvider
{
    private readonly IEmployerManager _employers;
    private readonly PayStatementStore _statements;
    private readonly INamedCatalog<TaxJurisdiction> _jurisdictions;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PayrollTaxReturnDataProvider"/> class.
    /// </summary>
    /// <param name="employers">The employers.</param>
    /// <param name="statements">The statements.</param>
    /// <param name="jurisdictions">The tax jurisdictions.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public PayrollTaxReturnDataProvider(IEmployerManager employers, PayStatementStore statements, INamedCatalog<TaxJurisdiction> jurisdictions, IStringLocalizer<PayrollTaxReturnDataProvider> stringLocalizer)
    {
        _employers = employers;
        _statements = statements;
        _jurisdictions = jurisdictions;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public string Name
        => "Payroll";

    /// <inheritdoc />
    public async Task ContributeAsync(TaxReturnDataContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var employer in await _employers.GetAllAsync(cancellationToken))
        {
            var jurisdictions = employer.Registrations
                .Where(registration => !string.IsNullOrEmpty(registration.Jurisdiction) && !string.IsNullOrEmpty(registration.CombinedReturnRegistrationId) && registration.CombinedReturnRegistrationId == context.Registration.ItemId)
                .Select(registration => registration.Jurisdiction)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (jurisdictions.Count == 0)
            {
                continue;
            }

            var statements = await _statements.ListByTaxDayAsync(employer.ItemId, context.Period.Start, context.Period.End, cancellationToken);

            foreach (var jurisdiction in jurisdictions)
            {
                // A city's or a county's tax the state collects is on the state's return, but its wages are the state's.
                var taxes = statements
                    .SelectMany(statement => statement.Lines)
                    .Where(line => line.Type == PayLineType.Tax && line.Payer == PayLinePayer.Employee && line.TaxCategory == IncomeTaxCategories.IncomeTax
                        && string.Equals(string.IsNullOrEmpty(line.RemittedTo) ? line.Jurisdiction : line.RemittedTo, jurisdiction, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                // The link is checked here too: an employer may have been stored before its registration was.
                if (taxes.Count == 0 || !await EmployerCombinedReturns.IsOfAsync(_jurisdictions, context.Registration, jurisdiction, cancellationToken))
                {
                    continue;
                }

                context.Lines.Add(new TaxReturnLine
                {
                    Kind = TaxReturnLineKinds.Withholding,
                    Description = S["Income tax withheld by {0}", employer.Name],
                    Amount = taxes.Where(line => string.Equals(line.Jurisdiction, jurisdiction, StringComparison.OrdinalIgnoreCase)).Sum(line => line.TaxableWages ?? 0),
                    TaxAmount = taxes.Sum(line => line.Amount),
                });
            }
        }
    }
}
