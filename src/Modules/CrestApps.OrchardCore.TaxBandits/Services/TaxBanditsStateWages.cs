using CrestApps.OrchardCore.Payroll.Core.TaxForms;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates.WageFiles;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// The wages a state's unemployment return lists, worked out the way the state's own wage file has them.
/// </summary>
/// <param name="filing">The filing.</param>
/// <param name="employer">The employer.</param>
/// <param name="layout">The state's wage file, or an empty one for a state whose file Payroll doesn't write.</param>
/// <param name="context">The pay of the year up to the quarter, and of the weeks after it.</param>
/// <param name="creditWeekWages">The least earned in a week the state credits, when its form says it.</param>
internal sealed class TaxBanditsStateWages(PayrollFiling filing, Employer employer, StateWageFileLayout layout, PayrollFilingContext context, decimal? creditWeekWages)
{
    /// <summary>The value of a form that says what someone earns in a week the state credits.</summary>
    public const string CreditWeekWages = "CreditWeekWages";

    /// <summary>
    /// Gets what the state's wage file says of a person.
    /// </summary>
    /// <param name="profileId">The pay profile's id.</param>
    /// <param name="staffMemberId">The staff member's id.</param>
    /// <param name="profile">The pay profile.</param>
    /// <returns>The person, or <see langword="null"/> when the state has nothing of them.</returns>
    public StateWagePerson Of(string profileId, string staffMemberId, EmployeePayProfile profile)
        => StateWageSums.Of(layout, StatementsOf(profileId, staffMemberId), context.Codes, employer, profile, filing.Year, filing.Quarter);

    /// <summary>
    /// Counts the weeks of the quarter the state credits a person with.
    /// </summary>
    /// <param name="profileId">The pay profile's id.</param>
    /// <param name="staffMemberId">The staff member's id.</param>
    /// <returns>The weeks, or <see langword="null"/> when the form doesn't say what counts.</returns>
    public int? CreditWeeksOf(string profileId, string staffMemberId)
        => creditWeekWages is { } wages
            ? StateCreditWeeks.Count(StatementsOf(profileId, staffMemberId), $"{layout.State}-SUI", wages, new DateOnly(filing.Year, (filing.Quarter * 3) - 2, 1), context.To)
            : null;

    /// <summary>
    /// Gets a person's last hourly rate.
    /// </summary>
    /// <param name="statements">The person's statements of the quarter.</param>
    /// <returns>The rate, or <see langword="null"/> for one paid a salary.</returns>
    public decimal? HourlyRateOf(IEnumerable<PayStatement> statements)
        => PayrollFilingSums.WithoutVoided(statements)
            .Where(statement => statement.SalariedHours is null)
            .OrderByDescending(statement => statement.PayDate)
            .SelectMany(statement => statement.Lines)
            .FirstOrDefault(line => line.Type == PayLineType.Earning && line.Hours > 0 && line.Rate > 0 && context.Codes.GetValueOrDefault(line.PayCodeId ?? string.Empty)?.Kind == PayCodeKinds.Regular)
            ?.Rate;

    private IEnumerable<PayStatement> StatementsOf(string profileId, string staffMemberId)
        => context.Statements.Concat(context.LaterStatements).Where(statement => statement.ProfileId == profileId && statement.StaffMemberId == staffMemberId);
}
