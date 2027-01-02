using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// What a state's return asks for besides the lines of the form, read from the pay runs of its period.
/// </summary>
public sealed class TaxBanditsStateDetail
{
    /// <summary>
    /// Gets or sets how often the employer deposits the state's withholding, one of <see cref="DepositSchedules"/>.
    /// </summary>
    public string Schedule { get; init; }

    /// <summary>
    /// Gets or sets the state's income tax withheld on each pay day, the first one first.
    /// </summary>
    public IReadOnlyList<(DateOnly Day, decimal Amount)> Days { get; init; } = [];

    /// <summary>
    /// Gets or sets the deposits of the state's withholding for the period.
    /// </summary>
    public IReadOnlyList<TaxDeposit> Deposits { get; init; } = [];

    /// <summary>
    /// Gets or sets the people paid, by name.
    /// </summary>
    public IReadOnlyList<TaxBanditsStatePerson> People { get; init; } = [];

    /// <summary>
    /// Gets or sets how many of them don't work full time.
    /// </summary>
    public int PartTime { get; init; }

    /// <summary>
    /// Gets or sets the rate of the state's unemployment insurance the agency gave the employer, as a percent.
    /// </summary>
    public decimal? UnemploymentRate { get; init; }
}
