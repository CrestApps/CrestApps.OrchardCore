using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

/// <summary>
/// An employer's figures for a levy in a year, from the province's notice or guide.
/// </summary>
public sealed class CanadaLevy
{
    /// <summary>
    /// Gets or sets the levy's tax code, the code of an agency with <see cref="TaxAgency.EmployerLevy"/>.
    /// </summary>
    public string TaxCode { get; set; }

    /// <summary>
    /// Gets or sets the year the figures are for.
    /// </summary>
    public int Year { get; set; }

    /// <summary>
    /// Gets or sets the rate, a percent.
    /// </summary>
    public decimal Rate { get; set; }

    /// <summary>
    /// Gets or sets the payroll of the year the levy isn't owed on, the employer's part when it shares it with
    /// associated employers; 0 for none.
    /// </summary>
    public decimal Exemption { get; set; }

    /// <summary>
    /// Gets or sets the year's estimated payroll, which spreads the exemption and the credit over the pays. Required with
    /// either.
    /// </summary>
    public decimal? EstimatedPayroll { get; set; }

    /// <summary>
    /// Gets or sets what is taken off the year's levy, such as eligible training spending for the workforce skills
    /// contribution; 0 for nothing.
    /// </summary>
    public decimal Credit { get; set; }
}
