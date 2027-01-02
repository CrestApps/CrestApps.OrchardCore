using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Says before a run is processed that the site has no way to make some of its payments.
/// </summary>
internal static class PayRunPaymentIssues
{
    /// <summary>
    /// Lists the people whose net pay can't be paid with the features that are on, and what the employer still lacks to pay.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="employer">The employer.</param>
    /// <param name="statements">The run's statements.</param>
    /// <param name="only">The people calculated now, or <see langword="null"/> for everyone.</param>
    /// <param name="S">The localizer.</param>
    /// <returns>A warning for each person and way to pay, and for each thing the employer lacks.</returns>
    public static IEnumerable<PayRunIssue> Of(IServiceProvider services, Employer employer, IReadOnlyCollection<PayStatement> statements, HashSet<string> only, IStringLocalizer S)
    {
        var methods = services.GetServices<IPayStatementPaymentMethod>().DistinctBy(method => method.Method).ToDictionary(method => method.Method);

        // A deposit with no feature to make it is paid by check.
        var lacking = statements.SelectMany(statement => statement.Payments ?? [])
            .Where(payment => payment.Amount > 0)
            .Select(payment => (methods.GetValueOrDefault(payment.Method) ?? methods.GetValueOrDefault(NetPayMethod.Check))?.ProblemOf(employer))
            .Where(problem => !string.IsNullOrEmpty(problem))
            .Distinct(StringComparer.Ordinal)
            .Select(problem => new PayRunIssue { Message = problem });

        return lacking.Concat(statements.Where(statement => only is null || only.Contains(statement.StaffMemberId)).SelectMany(statement => (statement.Payments ?? [])
            .Where(payment => payment.Amount > 0 && !methods.ContainsKey(payment.Method) && !methods.ContainsKey(NetPayMethod.Check))
            .Select(payment => payment.Method)
            .Distinct()
            .Select(method => new PayRunIssue { StaffMemberId = statement.StaffMemberId, Message = NotOn(method, S) })));
    }

    /// <summary>
    /// Says which feature makes a payment.
    /// </summary>
    /// <param name="method">How it is paid.</param>
    /// <param name="S">The localizer.</param>
    /// <returns>The message.</returns>
    public static string NotOn(NetPayMethod method, IStringLocalizer S)
        => method == NetPayMethod.Check ? S["Turn on the 'Checks' feature to pay by check."] : S["Turn on the 'Direct Deposit' feature to pay to a bank account."];
}
