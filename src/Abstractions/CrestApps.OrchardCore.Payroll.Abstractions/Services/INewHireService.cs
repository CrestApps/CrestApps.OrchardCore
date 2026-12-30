using System.Security.Claims;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Services;

/// <summary>
/// Lists the people an employer has to report to a state's directory of new hires, and keeps that they were reported. It
/// sends nothing to a state.
/// </summary>
public interface INewHireService
{
    /// <summary>
    /// Lists the employees hired in a period, and those hired again after at least 60 days away.
    /// </summary>
    /// <param name="employer">The employer.</param>
    /// <param name="from">The first hire date.</param>
    /// <param name="to">The last hire date.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The hires.</returns>
    Task<NewHireList> ListHiredAsync(Employer employer, DateOnly from, DateOnly to, CancellationToken cancellationToken = default);

    /// <summary>
    /// Keeps that a hire was reported by hand. Marking it again replaces what was kept.
    /// </summary>
    /// <param name="hire">The hire, from <see cref="ListAsync"/>.</param>
    /// <param name="reportedOn">The day it was reported, or <see langword="null"/> to take the mark back.</param>
    /// <param name="reference">The state's confirmation number, or <see langword="null"/>.</param>
    /// <param name="user">The user.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task MarkReportedAsync(NewHire hire, DateOnly? reportedOn, string reference, ClaimsPrincipal user, CancellationToken cancellationToken = default);
}
